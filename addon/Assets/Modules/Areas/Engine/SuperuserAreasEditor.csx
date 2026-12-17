/// <summary>
/// The area builder on the editing player's machine: draws the draft's outline for them alone (debug lines, nothing
/// networked or kept), the help HUD, and sends their keys to the host. No world objects. Starting a draft with the admin
/// menu open (the Area Manager's Edit shape) puts the menu aside; saving or cancelling brings it back. The areas' own
/// windows go too, pinned ones as well (a pinned window would sit in the view the shape is drawn in), and come back
/// with it.
/// </summary>
public sealed class SuperuserAreasEditor
{
	const float Reach = 16384f;
	const int MostWindows = 64;
	// The crosshair is on point 1 when it is this close to its pin on screen (pixels at 1080 high; the pin is 24 wide)
	const float PinReach = 16f;
	List<SuperuserWindow> _aside = new List<SuperuserWindow>();
	SuperuserAreaGame _game;
	bool _gameFound;
	bool _reopen;
	SuperuserAreaVolume _draft;
	List<Vector3> _corners = new List<Vector3>();
	Color _colour;
	SuperuserAreasHud _hud;
	bool _changed;
	Vector3 _aim;
	bool _hit;
	bool _close;

	/// <summary>The host sent this player's draft (JSON), or "" when they stopped editing.</summary>
	public void Show( string json )
	{
		var had = _draft is not null;
		_draft = null;
		_hit = false;
		_close = false;
		if ( !string.IsNullOrEmpty( json ) )
		{
			try { _draft = SuperuserAreaVolume.ReadDraft( SuperuserJson.Parse( json ) ); }
			catch ( Exception e ) { Log.Warning( "Areas: couldn't show the draft: " + e.Message ); }
		}
		if ( _draft is null )
		{
			if ( _hud is not null && _hud.IsValid ) _hud.Delete( true );
			_hud = null;
			_corners.Clear();
			for ( var i = 0; i < _aside.Count; i++ )
				if ( _aside[i] is not null && _aside[i].IsValid() ) _aside[i].SetAside( false );
			_aside.Clear();
			if ( had && _reopen ) SuperuserMenu.OpenIn( Game.ActiveScene );
			_reopen = false;
			return;
		}
		if ( !had ) StepAside();
		_corners.Clear();
		for ( var i = 0; i < _draft.Count; i++ ) _corners.Add( new Vector3( _draft.PointX( i ), _draft.PointY( i ), _draft.Ground( i ) ) );
		_colour = Color.Parse( _draft.Colour ) ?? Color.White;
		_changed = true;
	}

	// The menu goes while the shape is drawn (the builder needs the mouse), to come back after
	void StepAside()
	{
		var scene = Game.ActiveScene;
		if ( scene is null ) return;
		foreach ( var menu in scene.GetAllComponents<SuperuserMenu>() )
		{
			if ( !menu.IsValid() || menu.Root is null ) continue;
			// The areas' windows on screen now (with the menu open, or pinned while it is closed)
			foreach ( var child in menu.Root.Children )
			{
				if ( _aside.Count >= MostWindows ) break;
				if ( child is SuperuserWindow window && window.HasClass( "area-window" ) ) _aside.Add( window );
			}

			if ( !menu.IsOpen ) continue;
			menu.Root.SetOpen( false );
			_reopen = true;
		}

		// After the walk: putting a window aside takes it out of the menu's children
		for ( var i = 0; i < _aside.Count; i++ ) _aside[i].SetAside( true );
	}

	void UpdateHud( Scene scene, CameraComponent camera )
	{
		if ( _hud is null || !_hud.IsValid )
		{
			if ( !_gameFound )
			{
				_gameFound = true;
				_game = SuperuserAreasExtensions.FindGame();
			}
			// Beside the game's own HUD (its scale), else on the areas' own screen
			var parent = _game is null ? null : _game.HudParent( scene );
			if ( parent is null ) parent = SuperuserAreasScreen.Root( scene );
			if ( parent is null ) return;
			_hud = parent.AddChild( new SuperuserAreasHud() );
			_changed = true;
		}
		if ( _changed )
		{
			_hud.Present( _draft, _colour );
			_changed = false;
		}
		_hud.Aim( camera, _corners, _close, _hit );
	}

	/// <summary>At the start of each tick, before the player's controller reads input: the builder's keys.</summary>
	public void Capture( SuperuserAreasNet net )
	{
		if ( _draft is null || Mouse.Visible ) return;
		var place = Input.Pressed( "attack1" );
		var undo = Input.Pressed( "attack2" );
		var save = Input.Pressed( "reload" );
		var colour = Input.Pressed( "use" );
		Input.Clear( "attack1" );
		Input.Clear( "attack2" );
		Input.Clear( "reload" );
		Input.Clear( "use" );
		if ( Input.EscapePressed || Input.Keyboard.Pressed( "escape" ) )
		{
			Input.EscapePressed = false;
			net.AreaAction( "cancel", Vector3.Zero );
		}
		else if ( save || (place && _close) ) net.AreaAction( "save", Vector3.Zero );
		else if ( undo ) net.AreaAction( "undo", Vector3.Zero );
		else if ( colour ) net.AreaAction( "color", Vector3.Zero );
		else if ( place && _hit ) net.AreaAction( "point", _aim );
	}

	// This machine's own body (the game adapter's), left out of the aim trace; null while not spawned
	static GameObject LocalBody( Scene scene )
	{
		var host = SuperuserHost.Find( scene );
		var adapter = host is null ? null : host.Adapter;
		if ( adapter is null || Connection.Local is null ) return null;
		return adapter.Body( Connection.Local );
	}

	public void Draw( Scene scene )
	{
		if ( _draft is null ) return;
		var camera = scene.Camera;
		_hit = false;
		_close = false;
		if ( !camera.IsValid() ) return;
		var start = camera.WorldPosition;
		// As the prop-zone builder: nothing while this player has no body (dead or not spawned)
		var body = LocalBody( scene );
		if ( body is null || !body.IsValid() ) return;
		var trace = scene.Trace.Ray( start, start + camera.WorldRotation.Forward * Reach ).IgnoreGameObjectHierarchy( body ).WithoutTags( "trigger" ).Run();
		_hit = trace.Hit && !trace.StartedSolid;
		_aim = trace.EndPosition;
		var n = _corners.Count;
		_close = n >= 3 && ((_hit && _aim.Distance( _corners[0] ) <= 12f) || OnFirst( camera ));
		UpdateHud( scene, camera );
		Outline( scene );
		if ( !_hit || _close || n == SuperuserAreaVolume.MaxPoints ) return;
		if ( n > 0 ) scene.DebugOverlay.Line( _corners[n - 1], _aim, Color.White, overlay: true );
		if ( n > 1 ) scene.DebugOverlay.Line( _corners[0], _aim, _colour.WithAlpha( 0.5f ), overlay: true );
	}

	// Whether the crosshair sits on point 1's pin. Judged on screen, as the player sees it: from far away or at a flat
	// angle the spot aimed at on the ground is rarely within a few units of the corner, though the crosshair is on its pin
	bool OnFirst( CameraComponent camera )
	{
		var first = _corners[0];
		if ( Vector3.Dot( camera.WorldRotation.Forward, first - camera.WorldPosition ) <= 0f ) return false;
		var at = camera.PointToScreenPixels( first );
		var dx = at.x - Screen.Width * 0.5f;
		var dy = at.y - Screen.Height * 0.5f;
		var reach = PinReach * Screen.Height / 1080f;
		return dx * dx + dy * dy <= reach * reach;
	}

	// The corners on the ground, the floor and ceiling outlines and an upright at each corner
	void Outline( Scene scene )
	{
		var draw = scene.DebugOverlay;
		var n = _corners.Count;
		var floor = _draft.Floor;
		var ceiling = _draft.Ceiling;
		for ( var i = 0; i < n; i++ )
		{
			var a = _corners[i];
			var b = _corners[(i + 1) % n];
			draw.Line( a.WithZ( floor ), a.WithZ( ceiling ), _colour.WithAlpha( 0.5f ), overlay: true );
			if ( i == n - 1 && n < 3 ) continue;
			draw.Line( a, b, _colour, overlay: true );
			draw.Line( a.WithZ( floor ), b.WithZ( floor ), _colour.WithAlpha( 0.45f ), overlay: true );
			draw.Line( a.WithZ( ceiling ), b.WithZ( ceiling ), _colour.WithAlpha( 0.7f ), overlay: true );
		}
	}
}
