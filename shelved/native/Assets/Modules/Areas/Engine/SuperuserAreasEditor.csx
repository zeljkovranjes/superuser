/// <summary>
/// The area builder on the editing player's machine: draws the draft's outline for them alone (debug lines, nothing
/// networked or kept), the help HUD, and sends their keys to the host. Map edits consume their own drafts quietly.
/// Entering the in-world builder puts the menu aside; saving or cancelling brings it back. The areas' own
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
	bool _top;
	int _height;
	SuperuserAreaTransfer _transfer;

	/// <summary>Only one local owner of the builder, including while awaiting the first host reply.</summary>
	public string BeginMap( SuperuserAreaTransfer transfer )
	{
		if ( _draft is not null || _transfer is not null ) return SuperuserLocale.Text( "Finish the current area edit first." );
		var problem = transfer.Begin();
		if ( problem is null ) _transfer = transfer;
		return problem;
	}

	/// <summary>The host sent this player's draft (JSON), or "" when they stopped editing.</summary>
	public void Show( string json )
	{
		var had = _draft is not null;
		_draft = null;
		_hit = false;
		_close = false;
		if ( !string.IsNullOrEmpty( json ) )
		{
			try
			{
				var view = SuperuserJson.Parse( json );
				_draft = SuperuserAreaVolume.ReadDraft( view );
				if ( !had ) _top = view["aimTop"] is not null;
				if ( _draft.Count < 3 ) _top = false;
			}
			catch ( Exception e ) { Log.Warning( "Areas: couldn't show the draft: " + e.Message ); }
		}
		if ( _transfer is not null )
		{
			if ( _transfer.Receive( _draft ) )
			{
				_draft = null;
				return;
			}
			_transfer = null;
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
		Present( !had );
	}

	void Present( bool begin )
	{
		if ( begin ) StepAside();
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
			_hud.Present( _draft, _colour, _top );
			_changed = false;
		}
		_hud.Aim( camera, _corners, _close, _hit, _height );
	}

	/// <summary>At the start of each tick, before the player's controller reads input: the builder's keys.</summary>
	public void Capture( SuperuserAreasNet net )
	{
		if ( _transfer is not null )
		{
			var transfer = _transfer;
			transfer.Step( net );
			if ( !transfer.Finished ) return;
			_transfer = null;
			if ( transfer.Handoff is not null )
			{
				_draft = transfer.Handoff;
				_top = false;
				_hit = false;
				_close = false;
				Present( true );
			}
			return;
		}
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
		else if ( save ) net.AreaAction( "save", Vector3.Zero );
		else if ( undo && _top )
		{
			_top = false;
			_changed = true;
		}
		else if ( place && _close )
		{
			if ( _draft.Problem() is null )
			{
				_top = true;
				_hit = false;
				_close = false;
				_changed = true;
			}
			else net.AreaAction( "save", Vector3.Zero );
		}
		else if ( undo ) net.AreaAction( "undo", Vector3.Zero );
		else if ( colour ) net.AreaAction( "color", Vector3.Zero );
		else if ( place && _hit ) net.AreaAction( _top ? "top" : "point", _aim );
	}

	// This machine's own body (the game adapter's), left out of the aim trace; null while not spawned
	public static GameObject LocalBody( Scene scene )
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
		// With no wall or ceiling, project the aim onto a vertical plane ahead of the player.
		if ( _top && !trace.Hit && !trace.StartedSolid )
		{
			var forward = camera.WorldRotation.Forward;
			var distance = MathF.Min( Reach, 512f / MathF.Max( 0.01f, forward.WithZ( 0f ).Length ) );
			_aim = start + forward * distance;
			_hit = true;
		}
		_height = _top && _hit ? _draft.AimedHeight( _aim.z ) : _draft.Height;
		_close = !_top && n >= 3 && ((_hit && _aim.Distance( _corners[0] ) <= 12f) || OnFirst( camera ));
		UpdateHud( scene, camera );
		var ceiling = _draft.Ceiling - _draft.Height + _height;
		Outline( scene, _draft, _colour, ceiling );
		if ( _top || !_hit || _close || n == SuperuserAreaVolume.MaxPoints ) return;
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
	public static void Outline( Scene scene, SuperuserAreaVolume area, Color colour, float ceiling )
	{
		var draw = scene.DebugOverlay;
		var n = area.Count;
		var floor = area.Floor;
		if ( n == 0 ) return;
		var a = new Vector3( area.PointX( 0 ), area.PointY( 0 ), area.Ground( 0 ) );
		for ( var i = 0; i < n; i++ )
		{
			draw.Line( a.WithZ( floor ), a.WithZ( ceiling ), colour.WithAlpha( 0.85f ), overlay: true );
			if ( i == n - 1 && n < 3 ) break;
			var next = (i + 1) % n;
			var b = new Vector3( area.PointX( next ), area.PointY( next ), area.Ground( next ) );
			draw.Line( a, b, colour, overlay: true );
			draw.Line( a.WithZ( floor ), b.WithZ( floor ), colour.WithAlpha( 0.7f ), overlay: true );
			draw.Line( a.WithZ( ceiling ), b.WithZ( ceiling ), colour, overlay: true );
			a = b;
		}
	}
}
