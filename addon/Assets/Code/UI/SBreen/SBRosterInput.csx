/// <summary>One input owner per playing scene. Start runs before the camera, weapons and game HUD.
/// An absent or malformed public declaration always leaves the game's Score action alone.</summary>
public sealed class SBRosterInput : GameObjectSystem, Component.ISceneStage
{
	SBHub _hub;
	SuperuserHost _host;
	SBRosterGame _game;
	SBRosterScreen _screen;
	SBRosterLive _surface;
	SBScoreboardLayout _layout;
	string _wire;
	bool _native;
	bool _down;
	bool _open;
	double _pressedAt;

	public SBRosterInput( Scene scene ) : base( scene ) { }

	bool Busy()
	{
		if ( Game.IsMainMenuVisible || Game.IsOnMenu || Game.IsPaused || _game.Busy( Scene ) ) return true;
		var menu = Scene.Get<SuperuserMenu>();
		if ( menu is not null && menu.IsOpen ) return true;
		var bar = Scene.Get<SuperuserCommandBar>();
		if ( bar is not null && bar.IsOpen ) return true;
		var chat = Scene.Get<SBChatScreen>();
		return chat is not null && chat.View is not null && chat.View.Typing;
	}

	public void Start()
	{
		if ( Scene != Game.ActiveScene || !SuperuserHost.HasLocalPlayer() ) return;
		var gui = Scene.Get<SBGuiScreen>();
		if ( gui is not null && gui.Hub.IsValid() && gui.Hub.Gui.HandleInput() )
		{
			if ( _open || _down ) { Close(); _down = false; }
			return;
		}
		var down = Input.Down( "Score" );
		if ( !down && !_down && !_open ) return;
		var pressed = down && !_down;
		var released = !down && _down;
		_down = down;
		if ( !down && !_open ) { Close(); return; }
		if ( _hub is null || !_hub.IsValid() || _hub.GameObject.IsDestroyed || (Networking.IsActive && _hub.GameObject.Network.Owner is not null) ) _hub = SBHub.Find();
		var wire = _hub is null || !_hub.Enabled || SBGuiPreferences.Hidden() ? "" : _hub.Board;
		if ( _wire != wire )
		{
			Close();
			_wire = wire;
			_layout = SBScoreboardLayout.Read( wire );
			_native = _layout is not null && SBRosterLive.Native( _layout );
			pressed = down;
		}
		if ( _layout is null ) return;
		try
		{
			if ( _host is null || !_host.IsValid() || _host.GameObject.IsDestroyed )
			{
				_host = SuperuserHost.Find( Scene );
				if ( _host is null ) { Close(); return; }
				var adapter = _host.Adapter;
				_game = adapter is null ? null : adapter.ScriptRoster();
				_game ??= new SBRosterGame();
			}
			// Prefer the real localized theme, map header, native row controls and show/hide behavior.
			// If the adapter can't identify that HUD, the same layout runs on a standalone layer.
			if ( _native && !_open && (pressed || _game.Adapting) && _game.NativeBoard( Scene ) is not null )
			{
				_game.Adapting = true;
				return;
			}
			if ( _game.Adapting ) { _game.Adapting = false; pressed = down; }
			if ( pressed )
			{
				_pressedAt = RealTime.NowDouble;
				_open = !_open || _layout.Mode == "hold";
			}
			if ( released && (_layout.Mode == "hold" || _layout.Mode == "tap" && RealTime.NowDouble - _pressedAt > 0.25) ) _open = false;
			var escape = Input.EscapePressed || Input.Keyboard.Pressed( "escape" );
			if ( escape && _surface is not null && _surface.IsValid() && SuperuserLayer.CloseTop( _surface ) )
			{
				Input.EscapePressed = false;
				escape = false;
			}
			if ( !_open || Busy() || escape || _surface is not null && _surface.CloseRequested )
			{
				if ( escape && _open ) Input.EscapePressed = false;
				if ( down ) Input.ReleaseAction( "Score" );
				Close();
				return;
			}
			if ( _screen is null || !_screen.IsValid() || _screen.GameObject.IsDestroyed ) _screen = SBRosterScreen.CreateIn( Scene );
			// Don't start the native fade-in while the standalone screen builds its first tree.
			if ( !_screen.Ready ) { Input.Clear( "Score" ); return; }
			if ( _surface is null || !_surface.IsValid() || !_surface.Attached( _host ) )
			{
				if ( _surface is not null && _surface.IsValid() ) _surface.Delete( true );
				_surface = _screen.Panel.AddChild( new SBRosterLive( _host, _game, _layout ) );
				_surface.Mount( _game.NativeBoard( Scene ) );
				_game.Surface = _surface;
			}
			else _surface.Pulse();
			_surface.Steer();
			// Clear just this frame, not the physical key: tap versus hold still uses the real release.
			Input.Clear( "Score" );
		}
		catch ( Exception e )
		{
			Close();
			_layout = null;
			Log.Warning( "Superuser: restoring the game scoreboard: " + e.Message );
		}
	}

	void Close()
	{
		_open = false;
		if ( _surface is not null && _surface.IsValid() ) _surface.Dismiss();
		_surface = null;
		if ( _game is not null ) { _game.Adapting = false; _game.Surface = null; }
		_game = null;
		_host = null;
		_hub = null;
	}

	public void End() { }
}
