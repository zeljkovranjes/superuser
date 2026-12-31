/// <summary>A private world overlay. Hit tests use the same camera and corners as the wire, not collision with synthetic props.</summary>
public sealed class SBShapeWorld
{
	const float Reach = 65536f;
	SBShapeTools _tools;
	SBShapeDraft Draft => _tools.Draft;
	Scene _scene;
	CameraComponent _camera;
	SBShapeSurface _surface;
	SBWorldPen _pen = new SBWorldPen();
	Vector3 _eye, _dir, _aim, _grab, _plane, _hitPoint;
	bool _hit, _close, _down, _right;
	int _hot = SBShapeDraft.None;
	int _point = SBShapeDraft.None;
	CameraComponent _filteredCamera;
	bool _wasExcluded;
	GameObject _hiddenWeapon;
	PlayerController _controller;
	string _duckButton;
	public string Secondary => _point >= 0 && !_tools.Dragging ? "Remove" : "Undo";
	float _distance, _heightAt = -1f;
	List<Sandbox.UI.Label> _labels = new List<Sandbox.UI.Label>();
	Sandbox.UI.Panel _hud;
	int _used;
	Rect _topBar, _bottomBar, _details;
	public bool AdjustingHeight => _hot == SBShapeDraft.Lower || _hot == SBShapeDraft.Upper || _tools.Handle == SBShapeDraft.Lower || _tools.Handle == SBShapeDraft.Upper || RealTime.Now < _heightAt;
	public string Mode => !Draft.Closed ? "Placing Points" : AdjustingHeight ? "Adjusting Height" : "Editing Bounds";
	public string Action => _close ? "Close" : !Draft.Closed ? "Place" : _tools.Dragging ? "Release" : _hot == SBShapeDraft.Move ? "Move" : "Grab";

	public SBShapeWorld( Sandbox.UI.Panel hud, SBShapeTools tools, Scene scene )
	{
		_hud = hud;
		_tools = tools;
		_scene = scene;
		_surface = hud.AddChild( new SBShapeSurface() );
	}

	public void Capture( bool paused )
	{
		var down = Input.Down( "attack1" );
		var right = Input.Down( "attack2" );
		var wheel = Input.MouseWheel.y;
		var place = !_down && (down || Input.Pressed( "attack1" ));
		var undo = !_right && (right || Input.Pressed( "attack2" ));
		_down = down;
		_right = right;
		Input.Clear( "attack1" );
		Input.Clear( "attack2" );
		if ( paused || Mouse.Visible ) return;
		Input.MouseWheel = Vector2.Zero;
		if ( undo )
		{
			if ( _point >= 0 && !_tools.Dragging ) _tools.RemovePoint( _point );
			else _tools.Undo();
			return;
		}
		if ( _tools.Dragging )
		{
			if ( !down ) _tools.Release();
			return;
		}
		if ( wheel != 0f && Draft.Closed )
		{
			_tools.Wheel( wheel );
			_heightAt = RealTime.Now + 0.65f;
		}
		if ( !place ) return;
		if ( !Draft.Closed )
		{
			if ( _hit || _close ) _tools.Place( _aim, _close );
			else _tools.Warn( "Aim at a surface to place a corner." );
			return;
		}
		if ( _hot == SBShapeDraft.None ) return;
		_plane = Vector3.Up;
		if ( _hot == SBShapeDraft.Upper || _hot == SBShapeDraft.Lower ) _plane = _dir.WithZ( 0f ).Normal;
		else if ( MathF.Abs( _dir.z ) < 0.1f ) _plane = _dir;
		if ( MathF.Abs( Vector3.Dot( _dir, _plane ) ) < 0.02f ) { _tools.Warn( "Look from the side to drag height, or use the wheel." ); return; }
		_grab = _hitPoint;
		_tools.Grab( _hot );
	}

	void UpdateGrab()
	{
		var dot = Vector3.Dot( _dir, _plane );
		if ( MathF.Abs( dot ) < 0.02f ) return;
		var t = Vector3.Dot( _grab - _eye, _plane ) / dot;
		if ( t <= 0f || t > Reach ) return;
		_tools.Drag( _eye + _dir * t - _grab );
	}

	// View models are camera-local. The third-person held model is also created separately on each peer.
	// Leave inventory, equip state and other players' weapons alone.
	void HideWeapons()
	{
		if ( _camera != _filteredCamera )
		{
			RestoreWeapons();
			_filteredCamera = _camera;
			_wasExcluded = _camera.RenderExcludeTags.Has( "viewmodel" );
		}
		_camera.RenderExcludeTags.Add( "viewmodel" );

		var host = _scene.Get<SuperuserHost>();
		var body = host is null || host.Adapter is null ? null : host.Adapter.Body( Connection.Local );
		// The fixed-step controller can see Duck before the editor's next update. Unbind only the local
		// controller for this session; never force a posture or overwrite a remap made during editing.
		var controller = body is null ? null : body.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants );
		if ( controller != _controller )
		{
			RestoreDuck();
			if ( controller is not null && controller.IsValid() )
			{
				_controller = controller;
				_duckButton = controller.DuckButton;
				controller.DuckButton = "";
			}
		}
		var inventory = body is null ? null : body.GetComponent<BaseInventoryComponent>();
		var item = inventory is null ? null : inventory.ActiveItem as BaseCombatWeapon;
		var held = item is null || !item.IsValid() ? null : item.WorldModel;
		if ( held == _hiddenWeapon ) return;
		RestoreHeld();
		if ( held is null || !held.IsValid() || held.NetworkMode != NetworkMode.Never || held.Tags.Has( "viewmodel" ) ) return;
		held.Tags.Add( "viewmodel" );
		_hiddenWeapon = held;
	}

	void RestoreHeld()
	{
		if ( _hiddenWeapon is not null && _hiddenWeapon.IsValid() ) _hiddenWeapon.Tags.Remove( "viewmodel" );
		_hiddenWeapon = null;
	}

	void RestoreDuck()
	{
		if ( _controller is not null && _controller.IsValid() && _controller.DuckButton == "" ) _controller.DuckButton = _duckButton;
		_controller = null;
	}

	public void RestoreWeapons()
	{
		RestoreDuck();
		RestoreHeld();
		if ( _filteredCamera is not null && _filteredCamera.IsValid() && !_wasExcluded ) _filteredCamera.RenderExcludeTags.Remove( "viewmodel" );
		_filteredCamera = null;
	}

	public void Draw( bool passive, bool paused )
	{
		_camera = _scene.Camera;
		_used = 0;
		_hit = false;
		_close = false;
		_hot = SBShapeDraft.None;
		_point = SBShapeDraft.None;
		if ( _camera is not null && _camera.IsValid() )
		{
			if ( !passive ) HideWeapons();
			_eye = _camera.WorldPosition;
			_dir = _camera.WorldRotation.Forward;
			_pen.Begin( _scene, _camera );
			if ( !passive && !paused )
			{
				if ( _tools.Dragging ) { _hot = _tools.Handle; UpdateGrab(); }
				else if ( Draft.Closed ) Pick();
				else Aim();
			}
			_surface.Paint( _camera, _tools, _hot );
			if ( !passive && _tools.Grid > 0 && (Draft.Count > 0 || _hit) ) Grid();
			if ( passive ) Draft.Outline( _pen );
			else
			{
				// A script may supply its own key strips. Use the visible bounds, including wrapped hints.
				_topBar = _bottomBar = _details = default;
				foreach ( var panel in _hud.Children )
				{
					if ( !panel.IsVisible ) continue;
					if ( panel.HasClass( "shape-quick" ) ) _details = panel.Box.Rect;
					else if ( panel.HasClass( "editor-strip" ) )
					{
						if ( panel.HasClass( "top" ) ) _topBar = panel.Box.Rect;
						else _bottomBar = panel.Box.Rect;
					}
				}
				Wire();
			}
		}
		else _surface.SetClass( "hidden", true );
		for ( int i = _used; i < _labels.Count; i++ ) _labels[i].SetClass( "hidden", true );
	}

	void Aim()
	{
		var trace = _scene.Trace.Ray( _eye, _eye + _dir * Reach ).WithoutTags( "trigger", "player", "playercontroller", "weapon", "skybox" );
		var host = SuperuserHost.Find( _scene );
		var body = host is null || host.Adapter is null || Connection.Local is null ? null : host.Adapter.Body( Connection.Local );
		if ( body is not null && body.IsValid() ) trace = trace.IgnoreGameObjectHierarchy( body );
		var hit = trace.Run();
		_hit = hit.Hit && !hit.StartedSolid;
		_aim = SBShapeDraft.SnapXY( hit.EndPosition, _tools.Grid );
		if ( Draft.Manual ) _aim = _aim.WithZ( Draft.Floor );
		_distance = Reach;
		if ( Draft.CanClose && Near( Corner( 0 ), 16f ) )
		{
			_point = 0;
			_close = true;
			_aim = Corner( 0 );
			return;
		}
		for ( int i = 0; i < Draft.Count; i++ )
			if ( Near( Corner( i ), 12f ) ) Consider( Corner( i ), i );
		_point = _hot;
	}

	Vector3 Corner( int i ) => Draft.Closed || Draft.Manual ? Draft.Points[i].WithZ( Draft.Floor ) : Draft.Points[i];
	Vector3 Top( int i ) => Draft.Points[i].WithZ( Draft.Ceiling );
	bool Near( Vector3 p, float pixels )
	{
		if ( Vector3.Dot( p - _eye, _dir ) <= 0f ) return false;
		var delta = _camera.PointToScreenPixels( p ) - new Vector2( Screen.Width * 0.5f, Screen.Height * 0.5f );
		return delta.Length * _hud.ScaleFromScreen <= pixels;
	}

	void Consider( Vector3 point, int handle )
	{
		var t = Vector3.Dot( point - _eye, _dir );
		if ( t <= 0f || t >= _distance ) return;
		_distance = t;
		_hot = handle;
		_hitPoint = _eye + _dir * t;
	}

	// Closest point on the segment to the sight line. Test in pixels so distant, tiny handles stay selectable.
	void Segment( Vector3 a, Vector3 b, int handle )
	{
		var v = b - a;
		var projected = v - _dir * Vector3.Dot( v, _dir );
		var along = Math.Clamp( Vector3.Dot( _eye - a, projected ) / MathF.Max( 0.00001f, Vector3.Dot( projected, projected ) ), 0f, 1f );
		var p = a + v * along;
		if ( Near( p, 7f ) ) Consider( p, handle );
	}

	void Pick()
	{
		_distance = Reach;
		var n = Draft.Count;
		if ( Draft.Kind == "sphere" )
		{
			var t = Vector3.Dot( Draft.Center - _eye, _dir );
			if ( (Draft.Center - _eye - _dir * t).Length <= (Draft.Ceiling - Draft.Floor) * 0.5f ) Consider( Draft.Center, SBShapeDraft.Move );
			return;
		}
		var baseCenter = Draft.Center.WithZ( Draft.Floor );
		var topCenter = Draft.Center.WithZ( Draft.Ceiling );
		if ( Near( baseCenter, 13f ) ) Consider( baseCenter, SBShapeDraft.Lower );
		if ( Near( topCenter, 13f ) ) Consider( topCenter, SBShapeDraft.Upper );
		if ( Near( Draft.Center, 12f ) ) Consider( Draft.Center, SBShapeDraft.Move );
		if ( _hot != SBShapeDraft.None ) return;
		for ( int i = 0; i < n; i++ )
		{
			if ( Near( Corner( i ), 12f ) ) Consider( Corner( i ), i );
			if ( Near( Top( i ), 12f ) ) Consider( Top( i ), i );
		}
		_point = _hot;
		if ( _hot != SBShapeDraft.None ) return;
		for ( int i = 0; i < n; i++ )
		{
			var j = (i + 1) % n;
			Segment( Corner( i ), Top( i ), i );
			Segment( Corner( i ), Corner( j ), SBShapeDraft.Edge + i );
			Segment( Top( i ), Top( j ), SBShapeDraft.Edge + i );
		}
		if ( _hot != SBShapeDraft.None ) return;
		if ( MathF.Abs( _dir.z ) > 0.0001f )
		{
			var low = _eye + _dir * ((Draft.Floor - _eye.z) / _dir.z);
			var high = _eye + _dir * ((Draft.Ceiling - _eye.z) / _dir.z);
			if ( Draft.Inside( low ) ) Consider( low, SBShapeDraft.Lower );
			if ( Draft.Inside( high ) ) Consider( high, SBShapeDraft.Upper );
		}
		for ( int i = 0; i < n; i++ )
		{
			var a = Corner( i );
			var v = Corner( (i + 1) % n ) - a;
			var normal = new Vector3( -v.y, v.x, 0f );
			var dot = Vector3.Dot( _dir, normal );
			if ( MathF.Abs( dot ) < 0.0001f ) continue;
			var hit = _eye + _dir * (Vector3.Dot( a - _eye, normal ) / dot);
			var t = Vector3.Dot( hit - a, v );
			if ( t >= 0f && t <= Vector3.Dot( v, v ) && hit.z >= Draft.Floor && hit.z <= Draft.Ceiling ) Consider( hit, SBShapeDraft.Face + i );
		}
	}

	void Line( Vector3 a, Vector3 b, Color color ) => _pen.Line( a, b, color );

	void Grid()
	{
		var center = _hit ? _aim : Draft.Center.WithZ( Draft.Floor );
		var step = _tools.Grid;
		center = SBShapeDraft.SnapXY( center, step );
		var x = new Vector3( step, 0, 0 );
		var y = new Vector3( 0, step, 0 );
		for ( int i = -8; i <= 8; i++ )
		{
			var color = Color.White.WithAlpha( i % 4 == 0 ? 0.2f : 0.09f );
			Line( center + x * i - y * 8, center + x * i + y * 8, color );
			Line( center + y * i - x * 8, center + y * i + x * 8, color );
		}
	}

	void Pin( Vector3 p, bool active )
	{
		var radius = Math.Clamp( (p - _eye).Length * 0.006f, 1f, 48f );
		_pen.Sphere( p, active ? radius * 1.6f : radius, active ? Color.White : Draft.Tint );
	}

	void Length( Vector3 a, Vector3 b )
	{
		var p = (a + b) * 0.5f;
		if ( Vector3.Dot( p - _eye, _dir ) < 1f ) return;
		var at = _camera.PointToScreenPixels( p );
		var half = 48f * _hud.ScaleToScreen;
		var height = 28f * _hud.ScaleToScreen;
		if ( at.x < half || at.x > Screen.Width - half || at.y < height || at.y > Screen.Height ) return;
		if ( at.x + half > _details.Left && at.x - half < _details.Right && at.y > _details.Top && at.y - height < _details.Bottom ) return;
		if ( at.x + half > _bottomBar.Left && at.x - half < _bottomBar.Right ) at.y = MathF.Min( at.y, _bottomBar.Top - 4f * _hud.ScaleToScreen );
		if ( at.x + half > _topBar.Left && at.x - half < _topBar.Right ) at.y = MathF.Max( at.y, _topBar.Bottom + height + 4f * _hud.ScaleToScreen );
		at *= _hud.ScaleFromScreen;
		if ( _used == _labels.Count ) _labels.Add( _hud.AddChild( new Sandbox.UI.Label( "", "superuser-hud-card shape-length" ) ) );
		var label = _labels[_used++];
		label.SetClass( "hidden", false );
		label.Text = (a - b).Length.ToString( "0.#" ) + " u";
		label.Style.Left = Sandbox.UI.Length.Pixels( at.x - 48f );
		label.Style.Top = Sandbox.UI.Length.Pixels( at.y - 28f );
	}

	void Dash( Vector3 a, Vector3 b )
	{
		var distance = (b - a).Length;
		if ( distance < 0.01f ) return;
		var count = (int)Math.Clamp( distance / 12f, 2f, 32f );
		var step = (b - a) / count;
		for ( int i = 0; i < count; i++ ) Line( a + step * i, a + step * (i + 0.56f), Color.White );
		Length( a, b );
	}

	void Wire()
	{
		var n = Draft.Count;
		if ( Draft.Kind == "sphere" )
		{
			_pen.Sphere( Draft.Center, (Draft.Ceiling - Draft.Floor) * 0.5f, _hot == SBShapeDraft.Move ? Color.White : Draft.Tint );
			return;
		}
		for ( int i = 0; i < n; i++ )
		{
			var a = Corner( i );
			var b = Corner( (i + 1) % n );
			var hot = _hot == i || (_close && i == 0);
			Pin( a, hot );
			if ( !Draft.Closed && i == n - 1 ) break;
			var edge = _hot == SBShapeDraft.Edge + i || _hot == SBShapeDraft.Face + i || _hot == SBShapeDraft.Move;
			Line( a, b, edge || _hot == SBShapeDraft.Lower ? Color.White : Draft.Tint );
			Length( a, b );
			if ( !Draft.Closed ) continue;
			Line( Top( i ), Top( (i + 1) % n ), edge || _hot == SBShapeDraft.Upper ? Color.White : Draft.Tint );
			Line( a, Top( i ), hot || edge ? Color.White : Draft.Tint.WithAlpha( 0.85f ) );
			Pin( Top( i ), hot );
		}
		if ( Draft.Closed )
		{
			Pin( Draft.Center, _hot == SBShapeDraft.Move );
			Pin( Draft.Center.WithZ( Draft.Floor ), _hot == SBShapeDraft.Lower );
			Pin( Draft.Center.WithZ( Draft.Ceiling ), _hot == SBShapeDraft.Upper );
			Length( Corner( 0 ), Top( 0 ) );
			return;
		}
		if ( !_hit && !_close ) return;
		Pin( _aim, true );
		if ( n == 0 ) return;
		var last = Corner( n - 1 );
		if ( Draft.Kind == "box" )
		{
			var b = new Vector3( _aim.x, last.y, last.z );
			var c = new Vector3( last.x, _aim.y, last.z );
			Dash( last, b ); Dash( b, _aim ); Dash( _aim, c ); Dash( c, last );
		}
		else
		{
			Dash( last, _aim );
			if ( n > 1 && !_close ) Dash( _aim, Corner( 0 ) );
		}
	}
}
