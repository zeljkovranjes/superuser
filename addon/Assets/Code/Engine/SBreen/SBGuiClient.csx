/// <summary>Per-hub service, including the listen host. No mutable global UI state survives a host migration.</summary>
public sealed class SBGuiClient
{
	Dictionary<string, SBGuiTransfer> _pending = new Dictionary<string, SBGuiTransfer>();
	List<SBGuiApp> _apps = new List<SBGuiApp>();
	List<string> _expired = new List<string>();
	Dictionary<string, string> _routes = new Dictionary<string, string>();
	SBGuiScreen _screen;
	SuperuserHost _host;
	public bool Suspended;
	public bool Typing;
	bool _score;
	public bool Hidden;
	public SBGuiFrame Frame = new SBGuiFrame();
	public SBWindowLimit Audio = new SBWindowLimit( 4, 1 );
	public double FrameStart;
	int _first;
	double _held = -1;

	public void Preference( bool hidden )
	{
		Hidden = hidden;
		_held = -1;
		foreach ( var app in _apps )
		{
			if ( hidden ) app.Suspend();
			else app.Retry();
		}
		if ( hidden ) Suspended = true;
	}
	SBGuiPeers _peers = new SBGuiPeers();
	public Dictionary<Guid, SBGuiPending> Reviews = new Dictionary<Guid, SBGuiPending>();
	List<Guid> _stale = new List<Guid>();

	public void Stop()
	{
		for ( int i = 0; i < _apps.Count; i++ ) _apps[i].Stop();
		_apps.Clear();
		_pending.Clear();
		Reviews.Clear();
		_routes.Clear();
		if ( _screen is not null && _screen.IsValid() ) _screen.GameObject.Destroy();
		_screen = null;
		_host = null;
		Typing = false;
		_score = false;
	}

	SBGuiApp Find( string module )
	{
		for ( int i = 0; i < _apps.Count; i++ ) if ( _apps[i].Program.Id == module ) return _apps[i];
		return null;
	}

	public void Part( SBHub hub, string module, Guid version, int index, int count, string data )
	{
		if ( !SuperuserHost.HasLocalPlayer() || !SBParser.IsId( module ) || version == Guid.Empty || data is null ) return;
		var app = Find( module );
		if ( count == 0 )
		{
			if ( index == 0 && _pending.ContainsKey( module ) && _pending[module].Version == version ) _pending.Remove( module );
			if ( app is null || app.Version != version || data.Length > 1073 ) return;
			if ( index == 0 ) { app.Stop(); _apps.Remove( app ); }
			else if ( index == 1 || index == 2 ) app.Show( data, index == 1 );
			else if ( index == 3 )
			{
				var split = data.IndexOf( '\n' );
				if ( split <= 0 ) return;
				var key = data.Substring( 0, split );
				var value = data.Substring( split + 1 );
				if ( SBGuiGrant.Payload( key, value ) ) State( module, key, value );
			}
			return;
		}
		if ( index == 0 && !_pending.ContainsKey( module ) && _pending.Count < 32 ) _pending[module] = new SBGuiTransfer();
		if ( !_pending.ContainsKey( module ) ) return;
		var packet = _pending[module].Add( version, index, count, data, RealTime.NowDouble );
		if ( packet is null ) return;
		_pending.Remove( module );
		if ( app is not null ) { app.Stop(); _apps.Remove( app ); }
		if ( _apps.Count >= 32 ) return;
		try
		{
			var split = packet.IndexOf( '\n' );
			if ( split < 1 || split > 4 || !SuperuserSteamId.IsDigits( packet.Substring( 0, split ) ) ) return;
			var mask = (int)SuperuserArgumentParser.ReadInteger( packet.Substring( 0, split ) );
			if ( (mask & SBGuiGrant.SurfaceBits) == 0 || mask > 4095 ) return;
			var program = SBCompiler.Compile( packet.Substring( split + 1 ) );
			if ( program.Id != module || program.Commands.Count != 0 || program.Gui.Surfaces.Count == 0 ) return;
			foreach ( var handler in program.Events ) if ( !SBGuiCatalog.ClientEvent( handler.Name ) ) return;
			_apps.Add( new SBGuiApp( this, hub, version, mask, program ) );
		}
		catch ( Exception error ) { Log.Warning( "GUI program rejected: " + SBChatText.Clean( error.Message, 220 ) ); }
	}

	public void State( string module, string key, string value )
	{
		var app = Find( module );
		if ( app is null || app.Failed || key is null || value is null || key.Length > 256 || value.Length > SBVm.MaximumText ) return;
		app.State.Revision++;
		app.Enqueue( null, "gui.state", SBDataValue.Text( key ), SBDataValue.Text( value ) );
	}

	public void Show( string module, string surface, bool visible )
	{
		var app = Find( module );
		if ( app is null || Hidden ) return;
		foreach ( var mount in app.Mounts )
		{
			if ( mount.Run.Surface.Id != surface || mount.Menu == visible ) continue;
			mount.Menu = visible;
			if ( visible && app.InputAllowed ) app.Gesture();
			mount.Request( visible, true );
		}
	}

	public void Key( string module, string action )
	{
		var app = Find( module );
		if ( app is not null && (app.Mask & SBGuiGrant.Keys) != 0 && !Typing ) app.Key( action );
	}

	public void Place( string module, string surface, string subject, Sandbox.UI.Panel parent )
	{
		var app = Find( module );
		if ( app is null || app.Failed || parent is null || !parent.IsValid() || !app.Program.Gui.Surfaces.ContainsKey( surface ) ) return;
		var spec = app.Program.Gui.Surfaces[surface];
		if ( (app.Mask & spec.Bit) == 0 || subject != "" && !SuperuserSteamId.IsValid( subject ) ) return;
		for ( int i = 0; i < app.Mounts.Count; i++ )
		{
			var mount = app.Mounts[i];
			if ( !mount.External || mount.Parent != parent ) continue;
			if ( mount.Run.Surface.Id == surface && mount.Run.Subject == subject ) return;
			mount.Remove();
			app.Mounts.RemoveAt( i );
			break;
		}
		if ( app.Mounts.Count < 72 ) app.Mounts.Add( new SBGuiMount( app, spec, parent, subject ) );
	}

	public bool Replaces( string area )
	{
		if ( Suspended || area == "chat" && !Sandbox.Platform.Chat.Enabled ) return false;
		for ( int i = 0; i < _apps.Count; i++ )
		{
			var app = _apps[i];
			if ( app.Active( area ) ) return true;
		}
		return false;
	}

	public void Replacements( HashSet<string> areas )
	{
		for ( int i = 0; i < _apps.Count; i++ )
		{
			var app = _apps[i];
			foreach ( var area in app.Program.Gui.Replaces ) if ( app.Active( area ) ) areas.Add( area );
		}
	}

	public string ReplacementOwner( string area )
	{
		for ( int i = 0; i < _apps.Count; i++ )
		{
			var app = _apps[i];
			if ( app.Active( area ) ) return app.Program.Id;
		}
		return "";
	}

	public void Routes( Dictionary<string, string> routes ) => _routes = routes;

	public void Say( string text, string channel )
	{
		if ( !Sandbox.Platform.Chat.Enabled || Suspended || !SBChatText.CanQuote( text ) || SBChatText.Message( text, SBChatText.MaxText ) != text ) return;
		if ( channel != "public" )
		{
			if ( !_routes.ContainsKey( channel ) ) return;
			text = _routes[channel] + " " + text;
		}
		if ( text.Length <= Sandbox.Platform.Chat.MaxMessageLength ) Sandbox.Platform.Chat.Say( text );
	}

	public bool Chat( string sender, string name, string channel, string text )
	{
		if ( Hidden || !SuperuserSteamId.IsValid( sender ) || channel == "private" || !Sandbox.Platform.Chat.Enabled ) return false;
		var replaced = false;
		for ( int i = 0; i < _apps.Count; i++ )
		{
			var app = _apps[i];
			if ( (app.Mask & SBGuiGrant.Chat) == 0 || app.Failed ) continue;
			var ownsLine = !replaced && app.Active( "chat" );
			if ( app.Enqueue( null, "gui.chat", new SBValue( "player", sender ), SBDataValue.Text( name ), SBDataValue.Text( channel == "" ? "public" : channel ), SBDataValue.Text( text ), ownsLine )
				&& ownsLine ) replaced = true;
		}
		return replaced;
	}

	static bool Busy( Scene scene )
	{
		if ( Game.IsPaused || Game.IsOnMenu || Game.IsMainMenuVisible ) return true;
		if ( scene.Get<SuperuserMenu>()?.IsOpen == true || scene.Get<SuperuserCommandBar>()?.IsOpen == true ) return true;
		if ( scene.GetSystem<SBDocumentInput>()?.Reader is not null || scene.Get<SBGuiReview>() is not null ) return true;
		var warning = scene.Get<SuperuserWarningScreen>();
		if ( warning is not null && warning.Count > 0 ) return true;
		return scene.Get<SBChatScreen>()?.View?.Typing == true;
	}

	public void Tick( SBHub hub )
	{
		if ( _host is null || !_host.IsValid() ) _host = SuperuserHost.Find( hub.Scene );
		if ( SuperuserHost.IsHostMachine() && _host?.State?.IsReady == true )
		{
			var scripts = _host.State.Modules.Scripts.Active;
			foreach ( var player in Connection.All ) if ( !player.IsDedicatedServer ) _peers.Visit( player.Id );
			_peers.Finish();
			for ( int i = 0; i < scripts.Count; i++ ) scripts[i].Gui?.Update( hub, _host, _peers.Revision );
		}
		var now = RealTime.NowDouble;
		if ( Reviews.Count != 0 )
		{
			foreach ( var id in Reviews.Keys ) if ( !Reviews[id].Alive( id, now ) ) _stale.Add( id );
			foreach ( var id in _stale ) Reviews.Remove( id );
			_stale.Clear();
		}
		if ( _pending.Count != 0 )
		{
			foreach ( var key in _pending.Keys ) if ( _pending[key].Until < now ) _expired.Add( key );
			foreach ( var key in _expired ) _pending.Remove( key );
			_expired.Clear();
		}
		if ( !SuperuserHost.HasLocalPlayer() ) return;
		Frame.Begin();
		FrameStart = now;
		Hidden = SBGuiPreferences.Hidden();
		Suspended = Hidden || Busy( hub.Scene );
		Typing = false;
		if ( _apps.Count == 0 )
		{
			if ( _screen is not null && _screen.IsValid() ) _screen.GameObject.Destroy();
			_screen = null;
			return;
		}
		if ( _screen is null || !_screen.IsValid() ) _screen = SBGuiScreen.Create( hub );
		if ( !_screen.Ready ) return;
		for ( int n = _apps.Count; n > 0 && _apps.Count > 0; n-- )
		{
			if ( _first >= _apps.Count ) _first = 0;
			var app = _apps[_first++];
			app.Tick( _screen.Panel, now );
			if ( !Suspended && Frame.Full ) break;
		}
		for ( int i = 0; i < _apps.Count; i++ ) if ( _apps[i].Typing ) Typing = true;
	}

	void Emergency()
	{
		if ( !Input.Keyboard.Down( "escape" ) ) { _held = -1; return; }
		var now = RealTime.NowDouble;
		if ( _held < 0 )
		{
			foreach ( var app in _apps )
				foreach ( var mount in app.Mounts ) if ( mount.Active ) { _held = now; return; }
		}
		else if ( now - _held >= 2.0 ) SBGuiPreferences.Set( true, false );
	}

	public bool HandleInput()
	{
		if ( _apps.Count == 0 || _screen is null || !_screen.IsValid() || Hidden ) return false;
		Emergency();
		if ( Suspended || Busy( _screen.Scene ) ) return false;
		var score = Input.Down( "Score" );
		var escape = Input.EscapePressed || Input.Keyboard.Pressed( "escape" );
		var chat = !escape && !Typing && Replaces( "chat" ) && (Input.Pressed( "chat" ) || !Mouse.Visible
			&& (Input.Keyboard.Pressed( "enter" ) || Input.Keyboard.Pressed( "y" ) || Input.Keyboard.Pressed( "u" )));
		var used = false;
		var board = false;
		for ( int i = 0; i < _apps.Count; i++ )
		{
			var app = _apps[i];
			if ( !app.InputAllowed ) continue;
			if ( app.Board && score != _score )
			{
				app.Key( score ? "scoreboard" : "scoreboard-up" );
				foreach ( var mount in app.Mounts )
					if ( !mount.External && mount.Run.Surface.Layer == "panel" && app.ScoreSurface( mount.Run.Surface.Id ) ) mount.Request( score, score );
			}
			if ( app.Chat && chat && app.Active( "chat" ) ) { app.Key( "chat" ); chat = false; Input.Clear( "chat" ); Input.ReleaseAction( "chat" ); }
			for ( int j = 0; j < app.Mounts.Count; j++ )
			{
				var mount = app.Mounts[j];
				if ( !mount.Active || mount.External ) continue;
				if ( app.Board && app.Active( "scoreboard" ) ) board = true;
				if ( !mount.View.Interactive && mount.Run.Surface.Layer != "panel" ) continue;
				if ( escape ) { app.Escape(); Input.EscapePressed = false; break; }
				used = true;
			}
		}
		_score = score;
		if ( used )
		{
			Input.AnalogLook = Angles.Zero;
			Input.MouseWheel = Vector2.Zero;
			Input.Clear( "attack1" );
			Input.Clear( "attack2" );
		}
		if ( board ) Input.Clear( "Score" );
		return board;
	}
}
