/// <summary>One authority barrier and one sampling clock for the entire host. No delayed delivery crosses a barrier.</summary>
public sealed class SBPublicSamples
{
	public readonly SBPublicSharing Sharing = new SBPublicSharing();
	public readonly SBPublicFrame Frame = new SBPublicFrame();
	public readonly List<SBPublicPlayer> Roster = new List<SBPublicPlayer>();
	public readonly List<SBPublicPlayer> Visible = new List<SBPublicPlayer>();
	public readonly Dictionary<string, SBPublicRow> VisibleRows = new Dictionary<string, SBPublicRow>();
	public readonly List<SBPublicValues> Consumers = new List<SBPublicValues>();
	public readonly List<SBPublicStore> Producers = new List<SBPublicStore>();
	readonly List<SBInstance> _sources = new List<SBInstance>();
	public readonly List<SBPublicChannel> Groups = new List<SBPublicChannel>();
	public readonly Dictionary<string, string> Catalog = new Dictionary<string, string>();
	public readonly Dictionary<string, string> Approved = new Dictionary<string, string>();
	public readonly Dictionary<string, string> Prefixes = new Dictionary<string, string>();
	public SBStyleBook Styles;
	public readonly Dictionary<string, HashSet<string>> Permissions = new Dictionary<string, HashSet<string>>();
	public readonly Dictionary<string, string> Aliases = new Dictionary<string, string>();
	public SBPublicKeys Keys = new SBPublicKeys();
	public SBRosterGame Game;
	const int Remembered = 64;
	public int ApprovalVersion;
	public bool Enabled, Dirty = true, Range, Inspect;
	public string BuddyVersion;
	readonly Dictionary<Guid, SBPublicPlayer> _players = new Dictionary<Guid, SBPublicPlayer>();
	readonly Dictionary<Guid, GameObject> _controllers = new Dictionary<Guid, GameObject>();
	readonly List<int> _free = new List<int>();
	readonly HashSet<string> _removed = new HashSet<string>();
	readonly Dictionary<string, HashSet<string>> _withdraw = new Dictionary<string, HashSet<string>>();
	readonly HashSet<string> _previous = new HashSet<string>();
	int _slot, _settings, _labels, _catalog = -1, _peers = -1;
	SuperuserRankResolver _resolver;
	string _hidden;
	double _range;
	bool _generic, _running, _sampled;
	double _last;

	public void Disconnect( Guid id )
	{
		if ( !_players.ContainsKey( id ) ) return;
		var player = _players[id];
		_free.Add( player.Row.Slot );
		_players.Remove( id );
		Dirty = true;
	}

	// Most writes only change a value. A full authority pass is for keys or permissions no viewer was checked for yet.
	public void Published( Guid connection, string key, string before, string gate )
	{
		if ( before is not null ) Withhold( connection, key );
		if ( gate is null || !_players.ContainsKey( connection ) || !Frame.Tickets.Contains( _players[connection].Ticket ) ) return;
		if ( !Known( key, gate ) ) Dirty = true;
	}

	bool Known( string key, string gate )
	{
		if ( gate != "" ) return Permissions.ContainsKey( gate ) && Permissions[gate].Contains( key );
		return Catalog.ContainsKey( key ) && string.IsNullOrEmpty( Catalog[key] );
	}

	void Withhold( Guid connection, string key )
	{
		if ( !_players.ContainsKey( connection ) ) return;
		var ticket = _players[connection].Ticket;
		if ( !Frame.Tickets.Contains( ticket ) ) return;
		var row = _players[connection].Row;
		if ( row.SentRevision != -1 ) row.SentRevision = -2;
		if ( !_withdraw.ContainsKey( ticket ) ) _withdraw[ticket] = new HashSet<string>();
		_withdraw[ticket].Add( key );
	}

	void Cut( string ticket, string key )
	{
		var slot = Frame.Withdraw( ticket, key );
		foreach ( var consumer in Consumers ) consumer.Withdraw( ticket, slot, key );
	}

	// Always before anything else is sampled or sent.
	void Withdraw()
	{
		if ( _removed.Count == 0 && _withdraw.Count == 0 ) return;
		foreach ( var ticket in _removed ) Cut( ticket, "" );
		foreach ( var ticket in _withdraw.Keys ) foreach ( var key in _withdraw[ticket] ) Cut( ticket, key );
		_removed.Clear();
		_withdraw.Clear();
	}

	void Scripts( List<SBInstance> scripts )
	{
		Consumers.Clear();
		foreach ( var script in scripts )
		{
			if ( script.Gui is null || !SBPublicValues.Uses( script.Program ) ) continue;
			var values = script.Public ??= new SBPublicValues();
			values.Script = script;
			Consumers.Add( values );
		}
	}

	void RosterChanged( SuperuserHost host )
	{
		var state = host.State;
		Roster.Clear();
		Visible.Clear();
		VisibleRows.Clear();
		Frame.Tickets.Clear();
		foreach ( var connection in Connection.All )
		{
			if ( connection.IsDedicatedServer || !connection.IsActive && !connection.IsHost ) continue;
			if ( !_players.ContainsKey( connection.Id ) )
			{
				var id = SuperuserHostState.PlayerId( connection );
				if ( id is null || state.FindPlayer( id ) != connection || _players.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) continue;
				var fresh = new SBPublicPlayer { Id = id, Client = connection, Ticket = connection.Id.ToString() };
				fresh.Row.Ticket = fresh.Ticket;
				fresh.Row.Slot = _free.Count > 0 ? _free[_free.Count - 1] : _slot++;
				if ( _free.Count > 0 ) _free.RemoveAt( _free.Count - 1 );
				_players[connection.Id] = fresh;
			}
			var subject = _players[connection.Id];
			if ( state.FindPlayer( subject.Id ) != connection ) continue;
			Roster.Add( subject );
			if ( !Frame.Subject( subject.Ticket, state.Vanish.IsVanished( subject.Id ) ) ) continue;
			if ( !_previous.Contains( subject.Ticket ) ) subject.Row.SentRevision = -1;
			Visible.Add( subject );
			VisibleRows[subject.Id] = subject.Row;
			if ( Keys.Ranks && subject.Ranks( state, host.LabelVersion ) )
			{
				Withhold( connection.Id, "role" );
				Withhold( connection.Id, "roles" );
				Withhold( connection.Id, "rank" );
			}
		}
		foreach ( var ticket in _previous ) if ( !Frame.Tickets.Contains( ticket ) ) _removed.Add( ticket );
		_previous.Clear();
		foreach ( var subject in Visible ) _previous.Add( subject.Ticket );
	}

	void Register( string key, string gate )
	{
		Catalog[key] = Catalog.ContainsKey( key ) && Catalog[key] != gate ? null : gate;
		if ( string.IsNullOrEmpty( gate ) ) return;
		if ( !Permissions.ContainsKey( gate ) ) Permissions[gate] = new HashSet<string>();
		Permissions[gate].Add( key );
	}

	void ReadPolicy( SuperuserHost host, List<SBInstance> scripts )
	{
		Sharing.Open( host.State );
		var before = new Dictionary<string, string>( Catalog );
		Catalog.Clear();
		Aliases.Clear();
		Permissions.Clear();
		Producers.Clear();
		_sources.Clear();
		foreach ( var script in scripts )
		{
			var store = script.Public?.Store;
			if ( store is null || !script.Enabled( "" ) || !script.Program.Enabled ) continue;
			Producers.Add( store );
			_sources.Add( script );
			foreach ( var subject in Visible )
			{
				var row = store.Published( subject.Client.Id );
				if ( row is null ) continue;
				foreach ( var key in row.Values.Keys ) Register( key, row.Gate( key ) );
			}
			// A value that comes and goes keeps its place while its module runs.
			var owned = script.Program.Id + ":";
			var kept = 0;
			foreach ( var key in before.Keys )
			{
				if ( !key.StartsWith( owned ) || before[key] is null || Catalog.ContainsKey( key ) ) continue;
				if ( ++kept > Remembered ) break;
				Register( key, before[key] );
			}
		}
		Sharing.Policy.Resolve( Producers, Approved );
		foreach ( var path in Approved.Keys )
		{
			Register( path, Approved[path] );
			var alias = SBPublicRow.Alias( path.Substring( path.IndexOf( '.' ) + 1 ) );
			if ( alias != "" ) Aliases[alias] = Aliases.ContainsKey( alias ) ? null : path;
		}
		foreach ( var alias in Aliases.Keys )
			if ( Aliases[alias] is not null ) Register( alias, Approved[Aliases[alias]] );
		foreach ( var key in before.Keys )
			if ( !Catalog.ContainsKey( key ) || !key.Contains( ':' ) && Catalog[key] != before[key] )
				foreach ( var subject in Visible ) Withhold( subject.Client.Id, key );
		ApprovalVersion++;
	}

	void Labels( List<SBInstance> scripts )
	{
		Prefixes.Clear();
		Styles = null;
		if ( !Keys.Labels ) return;
		foreach ( var script in scripts )
		{
			if ( script.Failed || string.IsNullOrEmpty( script.Program.PlayerTag ) || !script.Program.Labels.Contains( script.Program.PlayerTag ) ) continue;
			var book = script.Styles.Book;
			Styles = book;
			if ( !Keys.Has( "prefixName" ) ) break;
			foreach ( var key in book.Keys( "preset" ) ) Prefixes[book.Get( "preset", key )] = key;
			foreach ( var spec in script.Program.Ui )
			{
				if ( spec.Kind != "ui.stylePreset" ) continue;
				var view = new SBViewWire { Spec = spec };
				var source = view.Arg( "source", 1, "" );
				if ( !Prefixes.ContainsKey( source ) ) Prefixes[source] = view.Arg( "title", 0, "" );
			}
			break;
		}
	}

	void Authority( SuperuserHost host, SBHub hub, List<SBInstance> scripts, int peers, double now )
	{
		var state = host.State;
		_settings = state.Settings.Version;
		_labels = host.LabelVersion;
		_hidden = host.Vanished;
		_resolver = state.Resolver;
		_peers = peers;
		Enabled = SBOverrides.Allowed( state, "hud" );
		RosterChanged( host );
		ReadPolicy( host, scripts );
		// A partial send may contain a now-hidden row. Cut it out before moving anyone between groups. Everyone whose
		// access stayed the same keeps receiving the round in progress.
		Withdraw();
		Groups.Clear();
		Keys = new SBPublicKeys();
		foreach ( var consumer in Consumers ) consumer.Authorize( hub, this );
		Frame.Regroup( Groups );
		if ( Groups.Count == 0 ) _running = false;
		Inspect = false;
		foreach ( var path in Approved.Keys )
		{
			var alias = SBPublicRow.Alias( path.Substring( path.IndexOf( '.' ) + 1 ) );
			if ( !Keys.Has( path ) && (alias == "" || Aliases[alias] != path || !Keys.Has( alias )) ) continue;
			var gate = Approved[path];
			if ( gate != "" )
			{
				var held = false;
				foreach ( var group in Groups ) if ( group.Access.Allows( gate ) ) { held = true; break; }
				if ( !held ) { Approved[path] = null; continue; }
			}
			Inspect = true;
		}
		Range = Visible.Count > 1 && Roster.Count <= 4 && Keys.Far > 0 && Keys.Far < 8192;
		_range = now + 0.5;
		Labels( scripts );
		Dirty = false;
	}

	void Begin( SuperuserHost host )
	{
		_running = true;
		_sampled = false;
		Frame.Begin( Keys.Hot );
		if ( Keys.Number( SBPublicRow.Kills ) || Keys.Number( SBPublicRow.Deaths ) ) Game.Collect( host.Scene );
		var inventory = host.State.Modules.Scripts.Inventory;
		_generic = inventory is null || !inventory.Features.Contains( "bodies" );
		_controllers.Clear();
		if ( !_generic || !Inspect ) return;
		var seen = 0;
		foreach ( var pawn in host.Scene.GetAllComponents<PlayerController>() )
		{
			if ( ++seen > SuperuserArgumentParser.MaximumOnlinePlayers ) { _controllers.Clear(); break; }
			if ( !pawn.Active || pawn.Network.Owner is null ) continue;
			var id = pawn.Network.Owner.Id;
			_controllers[id] = _controllers.ContainsKey( id ) ? null : pawn.GameObject;
		}
	}

	public void Tick( SuperuserHost host, SBHub hub, List<SBInstance> scripts, int peers, double now )
	{
		var elapsed = now - _last;
		_last = now;
		var deadline = DateTime.UtcNow.Ticks + SBPublicFrame.Budget( elapsed );
		if ( _catalog != hub.CatalogVersion ) { _catalog = hub.CatalogVersion; Scripts( scripts ); Dirty = true; }
		foreach ( var consumer in Consumers ) if ( consumer.Prepare( hub, deadline ) ) Dirty = true;
		if ( Consumers.Count == 0 ) return;
		Game ??= host.Adapter?.ScriptRoster() ?? new SBRosterGame();
		var state = host.State;
		for ( int i = 0; i < _sources.Count && !Dirty; i++ )
			if ( !_sources[i].Enabled( "" ) || !_sources[i].Program.Enabled ) Dirty = true;
		var buddy = Keys.Buddy ? Game.BuddyVersion( host.Scene ) : null;
		if ( buddy != BuddyVersion ) { BuddyVersion = buddy; Dirty = true; }
		if ( Dirty || _resolver != state.Resolver || _settings != state.Settings.Version || _hidden != host.Vanished || _labels != host.LabelVersion || _peers != peers || Range && !_running && now >= _range )
		{
			Authority( host, hub, scripts, peers, now );
			// Even a change every frame leaves time to send.
			deadline = Math.Max( deadline, DateTime.UtcNow.Ticks + 2000L );
		}
		else Withdraw();
		if ( Groups.Count == 0 || DateTime.UtcNow.Ticks >= deadline || !_running && !Frame.Due( now ) ) return;
		if ( !_running ) Begin( host );
		if ( !_sampled )
		{
			// The list can change between two frames of one round. Take whoever this round doesn't have yet.
			var complete = true;
			foreach ( var subject in Visible )
			{
				if ( subject.Row.Round == Frame.Round ) continue;
				if ( DateTime.UtcNow.Ticks >= deadline ) { complete = false; break; }
				if ( state.FindPlayer( subject.Id ) != subject.Client || state.Vanish.IsVanished( subject.Id ) ) { Dirty = true; complete = false; break; }
				subject.Sample( host, this );
				Frame.Add( subject.Row );
			}
			if ( complete ) { Frame.Finish(); _sampled = true; }
		}
		if ( _sampled && Frame.Dispatch( Groups, deadline, SBPublicFrame.Burst( elapsed ) ) ) _running = false;
	}

	public GameObject Body( SuperuserHost host, Connection player )
	{
		var body = host.Adapter?.Body( player );
		if ( body is null && _generic && _controllers.ContainsKey( player.Id ) ) body = _controllers[player.Id];
		return body.IsValid() && !body.IsDestroyed && body.Active && body.Scene == host.Scene && body.Network.Owner == player ? body : null;
	}
}
