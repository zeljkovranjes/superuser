/// <summary>Registered providers are host code, not script-addressable services. A module binds one declared
/// provider. As with stat catalogs, one controller owns its temporary changes; other modules can observe it.</summary>
public sealed class SBAppearance
{
	static readonly Dictionary<string, SBAppearanceProvider> Providers = new Dictionary<string, SBAppearanceProvider>();
	static readonly HashSet<string> Clearing = new HashSet<string>();
	const string ApplyingEvent = "appearance.applying";
	const string Unavailable = "The appearance provider is no longer available.";
	SBInstance _script;
	string _ident;
	bool _controls;
	SBAppearanceProvider _ready;
	SuperuserRankResolver _ranks;
	int _settings = -1;
	List<SBAppearanceInfo> _sources;
	Dictionary<string, int> _usage;
	public SBAppearanceRule Decision;

	public static bool Available( string ident ) => Providers.ContainsKey( ident )
		&& SBAddons.Owns( ident, Providers[ident] ) && SBAddons.IsActive( ident );

	public static void Register( SBAppearanceProvider provider )
	{
		if ( !SuperuserHost.IsHostMachine() || !provider.Active() ) return;
		var id = provider.Ident();
		if ( Providers.ContainsKey( id ) )
		{
			if ( Providers[id] == provider ) return;
			Unregister( Providers[id] );
		}
		SBAddons.Register( id, provider, provider.Active );
		Providers.Add( id, provider );
	}

	public static void Unregister( SBAppearanceProvider provider )
	{
		var id = provider.Ident();
		if ( !Providers.ContainsKey( id ) || Providers[id] != provider ) return;
		Providers.Remove( id );
		SBAddons.Unregister( id, provider );
		if ( SuperuserHost.IsHostMachine() ) Clear( provider );
	}

	static void Clear( SBAppearanceProvider provider )
	{
		var id = provider.Ident();
		if ( !Clearing.Add( id ) ) return;
		try { provider.Clear(); }
		catch ( Exception error ) { Log.Warning( "sBreen appearance cleanup: " + error.Message ); }
		finally { Clearing.Remove( id ); }
	}

	public SBAppearance( SBInstance script )
	{
		_script = script;
		foreach ( var id in script.Program.RequiredAddons.Keys )
		{
			if ( !Available( id ) ) continue;
			if ( _ident is not null ) throw new Exception( "Declare exactly one appearance provider." );
			_ident = id;
		}
		if ( _ident is null ) throw new Exception( Unavailable );
		_controls = script.Program.Capabilities.Contains( "events.appearance.applying" );
		foreach ( var handler in script.Program.Commands ) if ( handler.ObservationAction.StartsWith( "appearance." ) ) _controls = true;
		if ( !_controls ) return;
		foreach ( var active in script.State.Modules.Scripts.Active )
			if ( active.Appearance is not null && active.Appearance._ident == _ident && active.Appearance._controls && active.Enabled( "" ) )
				throw new Exception( "Appearance is already managed by " + active.Program.Id + "." );
	}

	static SBRuntime Runtime( SBAppearanceProvider provider )
	{
		var id = provider.Ident();
		if ( Clearing.Contains( id ) || !Available( id ) || Providers[id] != provider ) return null;
		var host = SuperuserHost.Find( Game.ActiveScene );
		return host is null || host.State is null || !host.State.IsReady ? null : host.State.Modules.Scripts;
	}

	static SBAppearance Controller( SBAppearanceProvider provider )
	{
		var runtime = Runtime( provider );
		if ( runtime is null ) return null;
		var id = provider.Ident();
		foreach ( var script in runtime.Active )
		{
			var binding = script.Appearance;
			if ( binding is not null && binding._controls && binding._ident == id && script.Enabled( "" ) ) return binding;
		}
		return null;
	}

	public static bool Enabled( SBAppearanceProvider provider )
	{
		var runtime = Runtime( provider );
		if ( runtime is null ) return false;
		var id = provider.Ident();
		foreach ( var script in runtime.Active )
			if ( script.Appearance is not null && script.Appearance._ident == id && script.Enabled( "" ) ) return true;
		return false;
	}

	// Called synchronously before the provider publishes anything, including during revalidation.
	// Neither an outer command nor the player making a selection lends authority to this event.
	public static SBAppearanceRule Applying( SBAppearanceProvider provider, Connection player, SBAppearanceInfo info )
	{
		var rule = new SBAppearanceRule();
		var binding = Controller( provider );
		if ( binding is null || !binding._script.ListensAfterRun( ApplyingEvent ) ) return rule;
		var script = binding._script;
		rule.Subject = SuperuserHostState.PlayerId( player );
		if ( rule.Subject is null || !script.Listens( ApplyingEvent ) || !info.Canonical() )
		{
			rule.Deny( "The appearance could not be reviewed." );
			return rule;
		}
		binding.Decision = rule;
		try
		{
			script.Observer( ApplyingEvent, new List<SBValue> { new SBValue( "player", rule.Subject ), info.Snapshot() } );
			if ( script.Failed ) rule.Deny( "The appearance review failed." );
		}
		finally { binding.Decision = null; }
		return rule;
	}

	public static void Changed( SBAppearanceProvider provider, Connection player )
	{
		var runtime = Runtime( provider );
		if ( runtime is null ) return;
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null ) return;
		foreach ( var script in runtime.Active )
			if ( script.Appearance is not null && script.Appearance._ident == provider.Ident() && script.Listens( "appearance.changed" ) )
				script.Observer( "appearance.changed", new List<SBValue> { new SBValue( "player", id ) } );
	}

	// The host replaces its rank resolver whenever ranks or permissions change. Recheck only after
	// initial registration and outside the VM so a script can never skip its own synchronous review.
	public void Refresh()
	{
		if ( !Available( _ident ) ) throw new Exception( Unavailable );
		var provider = Providers[_ident];
		var state = _script.State;
		var attached = _ready != provider;
		if ( !attached && _ranks == state.Resolver && _settings == state.Settings.Version ) return;
		_ready = provider;
		_ranks = state.Resolver;
		_settings = state.Settings.Version;
		if ( attached && _script.Listens( "appearance.ready" ) ) _script.Observer( "appearance.ready", new List<SBValue>() );
		if ( _controls && !_script.Failed ) provider.Revalidate();
	}

	public void Stop()
	{
		if ( _controls && Providers.ContainsKey( _ident ) && SuperuserHost.IsHostMachine() ) Clear( Providers[_ident] );
	}

	public void EndRun()
	{
		_sources = null;
		_usage = null;
	}

	// Count only the roster visible to this caller, never the provider's global player count.
	SBValue Sources( SBAppearanceProvider provider, long offset )
	{
		if ( _sources is null )
		{
			_sources = new List<SBAppearanceInfo>();
			provider.Sources( _sources );
			_usage = new Dictionary<string, int>();
			_script.People ??= SBDataApi.VisibleRoster( _script.State, SuperuserHostState.PlayerId( _script.Caller ) );
			foreach ( var id in _script.People )
			{
				var selected = new SBAppearanceInfo();
				provider.Get( _script.State.FindPlayer( id ), selected );
				var key = selected.SourceType + ":" + selected.SourceId;
				_usage[key] = _usage.ContainsKey( key ) ? _usage[key] + 1 : 1;
			}
		}
		var page = new SBValue( "sources", "" ) { Items = new List<SBValue>() };
		if ( offset < 0 || offset >= _sources.Count ) return page;
		for ( int i = (int)offset; i < _sources.Count && page.Items.Count < SBVm.MaximumItems; i++ )
		{
			var source = _sources[i];
			var key = source.SourceType + ":" + source.SourceId;
			page.Items.Add( source.Source( _usage.ContainsKey( key ) ? _usage[key] : 0 ) );
		}
		return page;
	}

	public SBValue Call( string name, List<SBValue> args )
	{
		if ( _script.EventName == ApplyingEvent && Decision is not null )
		{
			if ( name == "appearance.deny" ) Decision.Deny( args[0].Text );
			else if ( name == "appearance.limit" ) Decision.Limit( args );
			else throw new Exception( "Only policy decisions are available here." );
			return null;
		}
		if ( name == "appearance.count" ) return SBDataValue.Int( args[0].Items.Count );
		if ( name == "appearance.at" )
		{
			var index = SuperuserArgumentParser.ReadInteger( args[1].Text );
			if ( index < 0 || index >= args[0].Items.Count ) throw new Exception( "Source index outside this page." );
			return args[0].Items[(int)index];
		}
		if ( !Available( _ident ) ) throw new Exception( Unavailable );
		var provider = Providers[_ident];
		if ( name == "appearance.sources" ) return Sources( provider, args.Count == 0 ? 0 : SuperuserArgumentParser.ReadInteger( args[0].Text ) );
		if ( name != "appearance.get" ) throw new Exception( "An authorized appearance command is required." );
		var state = _script.State;
		var id = SBDataValue.Handle( args[0] );
		var actor = SuperuserHostState.PlayerId( _script.Caller );
		var player = state.FindPlayer( id );
		var info = new SBAppearanceInfo();
		if ( player is not null && (!state.Vanish.IsVanished( id ) || actor is not null && state.Vanish.MayFind( state, actor )) ) provider.Get( player, info );
		return info.Snapshot();
	}

	public SuperuserCommandResult Execute( Connection caller, SBHandler handler, List<SBValue> args )
	{
		var actor = SuperuserHostState.PlayerId( caller );
		var state = _script.State;
		if ( !_controls || !Providers.ContainsKey( _ident ) || Controller( Providers[_ident] ) != this || !_script.Enabled( handler.Gate )
			|| actor is null || state.FindPlayer( actor ) != caller || !state.Has( actor, handler.Perm ) )
			return SuperuserCommandResult.Refused( "denied", "Appearance access is no longer available." );
		var provider = Providers[_ident];
		var name = handler.ObservationAction;
		if ( name == "appearance.revalidate" )
		{
			provider.Revalidate();
			return _script.Failed ? SuperuserCommandResult.Refused( "failed", _script.Problem ) : SuperuserCommandResult.Success( "Active appearances rechecked." );
		}
		var id = SBDataValue.Handle( args[0] );
		var player = state.FindPlayer( id );
		if ( player is null || !handler.Immunity || state.Vanish.IsVanished( id ) && !state.Vanish.MayFind( state, actor )
			|| state.Resolver.Immunity( actor ) <= state.Resolver.Immunity( id ) || !state.Resolver.MayAct( actor, handler.Perm, id ).IsAllowed )
			return SuperuserCommandResult.Refused( "denied", "Choose an online player you can manage." );
		string error;
		switch ( name )
		{
			case "appearance.reset": error = provider.Reset( player, SBChatText.Clean( args[1].Text, 180 ) ); break;
			case "appearance.apply": error = provider.Apply( player, args[1].Text, args[2].Text ); break;
			case "appearance.release": error = provider.Release( player ); break;
			case "appearance.stripEffects": error = provider.StripEffects( player ); break;
			default: throw new Exception( "Unknown appearance operation." );
		}
		if ( _script.Failed ) return SuperuserCommandResult.Refused( "failed", _script.Problem );
		if ( error != "" ) return SuperuserCommandResult.Refused( "denied", SBChatText.Clean( error, 220 ) );
		return SuperuserCommandResult.Success( "Session appearance updated for " + SBChatText.Clean( player.DisplayName, 80 ) + "." );
	}
}
