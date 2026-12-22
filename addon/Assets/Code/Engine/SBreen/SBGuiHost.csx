/// <summary>Connection-bound display leases. Recompute live authority before every ingress, push and refresh.</summary>
public sealed class SBGuiHost
{
	SBInstance _script;
	Dictionary<Guid, SBGuiGrant> _grants = new Dictionary<Guid, SBGuiGrant>();
	List<Guid> _gone = new List<Guid>();
	SBWindowLimit _writes = new SBWindowLimit( 32, 5 );
	int _stamp;
	int _peers = -1, _settings, _catalog;
	int _labels;
	Dictionary<int, string> _sources = new Dictionary<int, string>();
	SBWindowLimit _messages = new SBWindowLimit( 64, 5 );
	Guid _hub;
	public SBGuiHost( SBInstance script ) { _script = script; }

	int Mask( string actor )
	{
		var state = _script.State;
		if ( actor is null || !_script.Enabled( "" ) || !_script.Program.Enabled ) return 0;
		var definition = _script.Program.Gui;
		var chat = SBOverrides.Allowed( state, "chat" );
		var input = SBOverrides.Allowed( state, "client_input" );
		var tags = SBOverrides.Allowed( state, "nametags" );
		var hud = SBOverrides.Allowed( state, "hud" );
		var replace = !definition.Stock || SBOverrides.Allowed( state, "replace_hud" );
		var board = SBOverrides.Allowed( state, "scoreboard" );
		var mask = 0;
		foreach ( var surface in definition.Surfaces.Values )
		{
			if ( !SBGuiPolicy.Visible( definition, hud, replace, chat, board, input, tags, surface.Id ) ) continue;
			if ( surface.Perm != "" && !state.Has( actor, surface.Perm ) ) continue;
			if ( definition.Gates is not null && definition.Gates.ContainsKey( surface.Id ) )
			{
				var key = definition.Gates[surface.Id];
				var enabled = false;
				foreach ( var setting in _script.Program.Settings )
					if ( setting.Name == key && setting.Type == "bool" ) { enabled = _script.Enabled( key ); break; }
				if ( !enabled ) continue;
			}
			if ( surface.Layer == "nameplate" && !tags || surface.Layer == "panel" && !input ) continue;
			mask |= surface.Bit;
		}
		if ( mask == 0 ) return 0;
		if ( input ) mask |= SBGuiGrant.Input;
		if ( chat ) mask |= SBGuiGrant.Chat;
		if ( SBOverrides.Allowed( state, "images" ) ) mask |= SBGuiGrant.Images;
		if ( SBOverrides.Allowed( state, "keys" ) ) mask |= SBGuiGrant.Keys;
		return mask;
	}

	public bool Allowed( Connection player ) => Mask( SuperuserHostState.PlayerId( player ) ) != 0;

	public SBGuiGrant PublicGrant( Guid id ) => _grants.ContainsKey( id ) ? _grants[id] : null;

	public Guid PublicLease( Connection player, string actor ) => _grants.ContainsKey( player.Id ) && _grants[player.Id].Mask != 0 && _grants[player.Id].Mask == Mask( actor ) ? _grants[player.Id].Version : Guid.Empty;

	public bool Current( Connection caller, string actor, string surface, Guid version )
	{
		if ( !_grants.ContainsKey( caller.Id ) || !_script.Program.Gui.Surfaces.ContainsKey( surface ) ) return false;
		var grant = _grants[caller.Id];
		return grant.Version == version && grant.Mask == Mask( actor ) && (grant.Mask & _script.Program.Gui.Surfaces[surface].Bit) != 0;
	}

	public void Update( SBHub hub, SuperuserHost host, int peers )
	{
		var state = _script.State;
		if ( _hub != hub.GameObject.Id )
		{
			_grants.Clear();
			_peers = -1;
			_hub = hub.GameObject.Id;
		}
		if ( _peers == peers && _settings == state.Settings.Version && _catalog == state.CatalogsSent && _labels == host.LabelVersion ) return;
		_peers = peers;
		_settings = state.Settings.Version;
		_catalog = state.CatalogsSent;
		_labels = host.LabelVersion;
		_stamp++;
		foreach ( var player in Connection.All )
		{
			if ( player.IsDedicatedServer ) continue;
			var actor = SuperuserHostState.PlayerId( player );
			if ( actor is null ) continue;
			if ( state.FindPlayer( actor ) != player ) { _peers = -1; continue; }
			Ensure( hub, player, actor );
		}
		foreach ( var grant in _grants.Values ) if ( grant.Seen != _stamp ) _gone.Add( grant.Connection );
		foreach ( var id in _gone )
		{
			_script.Designs?.Forget( hub, id );
			_grants.Remove( id );
		}
		_gone.Clear();
	}

	SBGuiGrant Ensure( SBHub hub, Connection player, string actor )
	{
		_hub = hub.GameObject.Id;
		var mask = Mask( actor );
		var key = player.Id;
		if ( !_grants.ContainsKey( key ) )
		{
			if ( mask == 0 ) return null;
			if ( _grants.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) { _peers = -1; return null; }
			_grants[key] = new SBGuiGrant { Connection = key, LiveMask = viewer => Mask( viewer ) };
		}
		var grant = _grants[key];
		grant.Seen = _stamp;
		var previous = grant.Version;
		if ( !grant.Change( mask ) )
		{
			if ( mask != 0 ) _script.Designs?.Refresh( hub, player, grant.Version );
			return mask == 0 ? null : grant;
		}
		if ( previous != Guid.Empty )
		{
			_script.Designs?.Forget( hub, player.Id );
			Deliver( hub, player, previous, 0, 0, "" );
		}
		if ( mask == 0 ) return null;
		var bits = mask & SBGuiGrant.SurfaceBits;
		if ( !_sources.ContainsKey( bits ) )
		{
			if ( _sources.Count >= 8 ) _sources.Clear();
			_sources[bits] = SBGuiSource.Filter( _script.Program, bits );
		}
		var parts = SBHub.Pieces( SBGuiGrant.ProjectedMask( mask ) + "\n" + _sources[bits] );
		for ( int i = 0; i < parts.Count; i++ ) Deliver( hub, player, grant.Version, i, parts.Count, parts[i] );
		_script.Data?.Mounted( player );
		_script.Designs?.Mounted( hub, player, grant.Version );
		return grant;
	}

	void Deliver( SBHub hub, Connection player, Guid version, int index, int count, string data )
	{
		if ( player == Connection.Local ) hub.Gui.Part( hub, _script.Program.Id, version, index, count, data );
		else using ( Rpc.FilterInclude( player ) ) hub.GuiPart( _script.Program.Id, version, index, count, data );
	}

	public void Stop()
	{
		var hub = SBHub.Find();
		if ( hub is not null ) _script.Designs?.Stop( hub );
		if ( hub is not null && SuperuserHost.IsHostMachine() )
			foreach ( var player in Connection.All )
			{
				if ( !_grants.ContainsKey( player.Id ) ) continue;
				var grant = _grants[player.Id];
				Deliver( hub, player, grant.Version, 0, 0, "" );
			}
		_grants.Clear();
	}

	public static void Receive( SBHub hub, Connection caller, string module, Guid version, string surface, string kind, string topic, string value )
	{
		if ( !SuperuserHost.IsHostMachine() || caller is null || hub.GameObject.Network.Owner is not null || string.IsNullOrEmpty( module ) || module.Length > 48 || !SBParser.IsId( module ) ) return;
		var state = SuperuserHost.Find( hub.Scene )?.State;
		var actor = SuperuserHostState.PlayerId( caller );
		if ( state is null || !state.IsReady || actor is null || state.FindPlayer( actor ) != caller || state.Vanish.IsVanished( actor ) ) return;
		if ( !SBOverrides.Allowed( state, "client_input" ) || kind is null || kind.Length > 4 ) return;
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( script.Program.Id != module ) continue;
			var host = script.Gui;
			if ( host is null || !host._grants.ContainsKey( caller.Id ) ) return;
			var grant = host._grants[caller.Id];
			if ( !grant.Accept( script.Program.Gui, caller.Id, version, actor, surface, kind, topic, value, RealTime.NowDouble ) ) return;
			if ( kind == "send" )
			{
				if ( host._messages.Allow( RealTime.NowDouble ) ) script.Observer( "gui.message", SBGuiGrant.Message( actor, topic, value ) );
			}
			else
			{
				if ( !state.SpendRequest( caller ) ) return;
				var tokens = SuperuserTokenizer.Tokenize( value );
				if ( !tokens.IsSuccess || tokens.Tokens.Count > 8 ) return;
				var result = SuperuserCommandRunner.RunModule( state, caller, module, topic, tokens.Tokens, surface, grant );
				if ( result.Outcome != "review" && !string.IsNullOrEmpty( result.Message ) ) state.Notify( SuperuserHost.Find( hub.Scene ), caller, result.Message );
			}
			return;
		}
	}

	public static SBValue Call( SBInstance script, string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		var self = script.Gui;
		if ( self is null || !SuperuserHost.IsHostMachine() || !SBOverrides.Allowed( script.State, "hud" ) ) return null;
		var push = new SBGuiPush( script.Program.Gui, name, args, named );
		if ( !self._writes.Allow( RealTime.NowDouble ) ) throw script.Over( "GUI push rate exceeded." );
		var hub = SBHub.Find();
		if ( hub is null )
		{
			var host = SuperuserHost.Find( Game.ActiveScene );
			if ( host is null ) return null;
			hub = SBHub.Ensure( host );
		}
		var packet = push.Op == 3 ? push.Key + "\n" + push.Value : push.Key;
		foreach ( var player in Connection.All )
		{
			var actor = SuperuserHostState.PlayerId( player );
			if ( actor is null || !push.All && actor != push.Player || script.State.FindPlayer( actor ) != player ) continue;
			var grant = self.Ensure( hub, player, actor );
			if ( grant is null || !push.Permits( actor, grant.Mask ) ) continue;
			self.Deliver( hub, player, grant.Version, push.Op, 0, packet );
		}
		return null;
	}
}
