/// <summary>Per hub. Replicate only permitted declarations, never command text or arguments. Every activation round-trips.</summary>
public sealed class SBMenuService
{
	public SBHub Hub;
	public List<SBMenuChoice> Choices = new List<SBMenuChoice>();
	public SBBindClient Binds = new SBBindClient();
	public SBTagHost Tags = new SBTagHost();
	public SBMenuInventory Inventory = new SBMenuInventory();
	public SBHudPanels Panels = new SBHudPanels();
	public Dictionary<Guid, SBMenuProperty> Properties = new Dictionary<Guid, SBMenuProperty>();
	public HashSet<string> MissingProperties = new HashSet<string>();
	public SBWindowLimit Reads = new SBWindowLimit( 64, 1 );
	public int Revision;
	SBTagScreen _screen;
	SBMenuEvents _events = new SBMenuEvents();
	Dictionary<Guid, SBMenuPeer> _peers = new Dictionary<Guid, SBMenuPeer>();
	SuperuserHost _host;
	SuperuserGameAdapter _adapter;
	double _next;
	int _settings = -1;
	bool _listening;
	bool _typed;
	double _sendAt;

	public static void Send( SBHub hub, Connection player, string module, string data, GameObject target )
	{
		if ( player == Connection.Local ) hub.Menus.Receive( hub, module, data, target );
		else using ( Rpc.FilterInclude( player ) ) hub.GameReply( module, data, target );
	}

	public void Ask( string module, int slot, Guid token, GameObject target )
	{
		if ( SuperuserHost.IsHostMachine() ) Request( Hub, Connection.Local, module, slot, token, target );
		else Hub.GameRequest( module, slot, token, target );
	}

	public void Frame( SBHub hub )
	{
		Hub = hub;
		if ( !_host.IsValid() || _host.GameObject.IsDestroyed ) _host = SuperuserHost.Find( hub.Scene );
		if ( _host is null || hub.GameObject.Network.Owner is not null || Game.ActiveScene != hub.Scene )
		{
			Panels.Clear();
			return;
		}
		if ( _adapter != _host.Adapter )
		{
			if ( _adapter.IsValid() ) _adapter.ScriptMenusClosed();
			_adapter = _host.Adapter;
		}
		var state = _host.State;
		if ( SuperuserHost.IsHostMachine() && state is not null && state.IsReady && !state.IsMigrated && !hub.Scene.IsLoading )
		{
			_events.Frame( _host );
			if ( RealTime.NowDouble >= _next || _settings != state.Settings.Version ) Refresh( state );
		}
		if ( !SuperuserHost.HasLocalPlayer() ) return;
		Binds.Frame( this );
		Panels.Frame( hub, _adapter );
		if ( _adapter.IsValid() ) _adapter.ScriptMenus( this );
		if ( !_listening ) return;
		var typing = SBChatScreen.IsTyping( hub.Scene ) || !hub.Gui.Suspended && hub.Gui.Typing;
		if ( typing == _typed && (!typing || RealTime.NowDouble < _sendAt) ) return;
		_typed = typing;
		_sendAt = RealTime.NowDouble + 2.0;
		Ask( "", typing ? -1 : -2, Guid.Empty, null );
	}

	void Refresh( SuperuserHostState state )
	{
		_next = RealTime.NowDouble + 0.25;
		if ( _settings != state.Settings.Version ) Hub.Hud.Refresh( state );
		_settings = state.Settings.Version;
		var chat = _events.WatchChat && SBOverrides.Allowed( state, "chat" ) && SBOverrides.Allowed( state, "client_input" );
		var needed = chat || _peers.Count != 0;
		if ( !needed ) foreach ( var script in state.Modules.Scripts.Active ) if ( script.Program.GameEntries.Count != 0 ) { needed = true; break; }
		Tags.Frame( Hub, _host );
		if ( !needed ) return;
		var seen = 0;
		foreach ( var player in state.Players() )
		{
			if ( ++seen > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			var id = SuperuserHostState.PlayerId( player );
			if ( id is null || state.FindPlayer( id ) != player ) continue;
			if ( !_peers.ContainsKey( player.Id ) ) _peers[player.Id] = new SBMenuPeer();
			var peer = _peers[player.Id];
			foreach ( var script in state.Modules.Scripts.Active ) if ( !script.Failed ) peer.Refresh( Hub, player, id, script );
			if ( peer.Listening != chat )
			{
				peer.Listening = chat;
				Send( Hub, player, "", chat ? "on" : "off", null );
			}
			if ( peer.TypingUntil > 0 && (!chat || peer.TypingUntil <= RealTime.NowDouble) ) _events.Typing( peer, player, false );
		}
	}

	public void Request( SBHub hub, Connection caller, string module, int slot, Guid token, GameObject target )
	{
		if ( !SuperuserHost.IsHostMachine() || hub.GameObject.Network.Owner is not null || hub.Scene != Game.ActiveScene || hub.Scene.IsLoading
			|| caller is null || module is null || module.Length > 112 ) return;
		var host = SuperuserHost.Find( hub.Scene );
		var state = host?.State;
		var actor = SuperuserHostState.PlayerId( caller );
		if ( state is null || !state.IsReady || state.IsMigrated || actor is null || state.FindPlayer( actor ) != caller || state.Vanish.IsVanished( actor ) ) return;
		if ( slot == -3 )
		{
			if ( target is null && token == Guid.Empty ) Panels.Report( state, caller, module );
			return;
		}
		if ( !_peers.ContainsKey( caller.Id ) || module.Length > 48 || !SBOverrides.Allowed( state, "client_input" ) ) return;
		var peer = _peers[caller.Id];
		if ( module == "" )
		{
			if ( !peer.Listening || !_events.WatchChat || token != Guid.Empty || target is not null || slot != -1 && slot != -2
				|| !SBOverrides.Allowed( state, "chat" ) || !peer.Typing.Allow( RealTime.NowDouble ) || !state.SpendRequest( caller ) ) return;
			_events.Typing( peer, caller, slot == -1 );
			return;
		}
		if ( !peer.Offers.ContainsKey( module ) || !peer.Clicks.Allow( RealTime.NowDouble ) || !state.SpendRequest( caller ) ) return;
		var offer = peer.Offers[module];
		if ( !SBMenuGuard.Offered( offer.Token, token, offer.Mask, slot, offer.Script.Program.GameEntries.Count ) ) return;
		offer.Run( hub, host, caller, actor, slot, target );
	}

	public void Receive( SBHub hub, string module, string data, GameObject target )
	{
		if ( !SuperuserHost.HasLocalPlayer() || data is null || data.Length > 16384 || module is null || hub.GameObject.Network.Owner is not null ) return;
		Hub = hub;
		if ( module == "" ) { _listening = data == "on"; _typed = false; return; }
		if ( !SBParser.IsId( module ) ) return;
		if ( data.StartsWith( "+" ) )
		{
			foreach ( var choice in Choices )
				if ( module == choice.Module && data == "+" + choice.Token.ToString() + ":" + choice.Slot ) { choice.Approve(); return; }
			return;
		}
		if ( data.StartsWith( "-" ) ) { if ( _screen.IsValid() ) _screen.Remove( module, data.Substring( 1 ) ); return; }
		try
		{
			if ( data.StartsWith( "@" ) )
			{
				var tag = SBTagMarker.Read( module, SuperuserJson.Parse( data.Substring( 1 ) ), target );
				if ( tag is null ) return;
				if ( !_screen.IsValid() || _screen.GameObject.IsDestroyed ) _screen = SBTagScreen.Create( hub );
				_screen.Put( tag );
				return;
			}
			Replace( module, data );
		}
		catch ( Exception error ) { Log.Warning( "Rejected sBreen game display: " + error.Message ); }
	}

	void Replace( string module, string data )
	{
		for ( int i = Choices.Count - 1; i >= 0; i-- ) if ( Choices[i].Module == module ) Choices.RemoveAt( i );
		Revision++;
		Binds.Changed();
		if ( data == "" ) return;
		var json = SuperuserJson.Parse( data );
		var token = Guid.Parse( SuperuserJson.Text( json, "token", 36, "menu" ) );
		var rows = SuperuserJson.Array( json, "rows", 16, "menu" );
		for ( int i = 0; i < rows.Count && Choices.Count < 384; i++ )
		{
			var row = SuperuserJson.Item( rows, i, "menu" );
			var choice = new SBMenuChoice { Service = this, Module = module, Token = token, Slot = row["slot"].GetValue<int>() };
			choice.Kind = SuperuserJson.Text( row, "kind", 16, "menu" );
			choice.Label = SuperuserJson.Text( row, "label", 48, "menu" );
			choice.Id = SuperuserJson.Text( row, "id", 48, "menu" );
			choice.Group = SuperuserJson.Text( row, "group", 48, "menu" );
			choice.Icon = SuperuserJson.Text( row, "icon", 48, "menu" );
			if ( choice.Slot < 0 || choice.Slot >= 16 || !SBHudPacket.Plain( choice.Label, 48 ) ) continue;
			if ( choice.Kind == "bind.key" && (!SBParser.IsId( choice.Id ) || !SBBindKeys.Allowed( choice.Group )) ) continue;
			Choices.Add( choice );
		}
	}

	public static void Stop( SBInstance script )
	{
		var hub = SBHub.Find();
		if ( hub is null || !SuperuserHost.IsHostMachine() ) return;
		var service = hub.Menus;
		service.Tags.Forget( hub, script );
		service._events.Forget( script );
		var module = script.Program.Id;
		foreach ( var pair in service._peers )
		{
			var offers = pair.Value.Offers;
			if ( !offers.ContainsKey( module ) || offers[module].Script != script ) continue;
			offers.Remove( module );
			var player = Connection.Find( pair.Key );
			if ( player is not null ) Send( hub, player, module, "", null );
		}
	}

	public void Disconnect( Connection player )
	{
		_peers.Remove( player.Id );
		Properties.Remove( player.Id );
		_events.Disconnect( player );
		Tags.Disconnect( player );
	}

	public void Reset()
	{
		if ( _adapter.IsValid() ) { _adapter.ScriptMenusClosed(); _adapter.ScriptPropEvents( null ); }
		if ( _screen.IsValid() ) _screen.GameObject.Destroy();
		Binds.Changed();
		_screen = null;
		Panels.Clear();
		_peers.Clear();
		Properties.Clear();
		MissingProperties.Clear();
		Choices.Clear();
		Revision++;
		_listening = false;
		_typed = false;
		_events = new SBMenuEvents();
		Tags = new SBTagHost();
		_adapter = null;
		_host = null;
		Hub = null;
	}
}
