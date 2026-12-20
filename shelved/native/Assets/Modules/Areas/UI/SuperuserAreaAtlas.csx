/// <summary>
/// A view of static world geometry with an independently editable prism. Both cameras share one target and
/// one draft. The desk owns changes: previews are local and a completed gesture sends at most one edit.
/// </summary>
public sealed class SuperuserAreaAtlas : Sandbox.UI.Panel
{
	const int Canvas = -1;
	const int Roof = -2;
	const int Ground = -3;
	const int WholeMap = 1;
	const int Selection = 2;
	public System.Action<Vector3> Picked { get; set; }
	public System.Action Closed { get; set; }
	public System.Action<int> Selected { get; set; }
	public System.Action<int, Vector3> Moved { get; set; }
	public System.Action<int> Raised { get; set; }
	public System.Action<int> Lowered { get; set; }
	public bool IsClosed { get; set; }

	SuperuserAreaAtlasView _view = new SuperuserAreaAtlasView();
	SuperuserAreaAtlasRelief _relief;
	SuperuserAreaAtlasInk _ink;
	SuperuserAreaVolume _area;
	Color _tint;
	float _floor, _ceiling;
	Scene _scene;
	string _map;
	float _checkAt;
	int _frame = WholeMap;
	bool _refresh;
	bool _draw;
	List<Sandbox.UI.Label> _pins = new List<Sandbox.UI.Label>();
	Sandbox.UI.Label _upper, _lower, _position;
	SuperuserStatusMark _scale, _message;
	int _selected = -1;
	int _hot = Canvas;
	int _handle = Canvas;
	int _pressed;
	bool _drag;
	Vector2 _start, _last;
	bool _moving;
	Vector3 _point;
	int _level;
	bool _probe;

	public SuperuserAreaAtlas()
	{
		AddClass( "area-atlas" );
		StyleSheet.Load( "/Modules/Areas/UI/SuperuserAreaAtlas.scss" );
		_relief = new SuperuserAreaAtlasRelief( AddChild<Sandbox.UI.Panel>( "atlas-map" ), _view );
		_ink = new SuperuserAreaAtlasInk( AddChild<Sandbox.UI.Panel>( "atlas-ink" ), _view );
		_upper = AddChild( new Sandbox.UI.Label( "", "atlas-level hidden" ) );
		_lower = AddChild( new Sandbox.UI.Label( "", "atlas-level hidden" ) );
		_scale = AddChild( new SuperuserStatusMark( "" ) );
		_scale.AddClass( "atlas-scale" );
		_position = AddChild( new Sandbox.UI.Label( "", "atlas-position hidden" ) );
		_message = AddChild( new SuperuserStatusMark( SuperuserLocale.Text( "Waiting for map geometry" ) ) );
		_message.AddClass( "atlas-message" );
		_message.Loading( true );
	}

	public void Show( SuperuserAreaVolume draft )
	{
		CancelGesture();
		_area = draft is not null && draft.IsBox ? draft.Editable() : draft;
		if ( draft is not null )
		{
			_tint = Color.Parse( draft.Colour ) ?? Color.White;
			_floor = draft.Floor;
			_ceiling = draft.Ceiling;
		}
		if ( _selected >= Count ) _selected = -1;
		for ( int i = 0; i < Count; i++ )
		{
			if ( i == _pins.Count ) _pins.Add( AddChild( new Sandbox.UI.Label( (i + 1).ToString(), "atlas-pin" ) ) );
			_pins[i].Style.BorderColor = _tint;
		}
		for ( int i = Count; i < _pins.Count; i++ ) _pins[i].SetClass( "hidden", true );
		// Fit the new floor and ceiling only if the user is still following the selection.
		if ( _frame == Selection && Count > 0 ) Refresh();
		_draw = true;
	}

	int Count => _area is null ? 0 : _area.Count;
	bool CanClose => !IsClosed && Closed is not null && Count >= 3;

	public void SelectPoint( int index )
	{
		_selected = index;
		_draw = true;
	}

	public void Orbit( bool on )
	{
		if ( on == _view.Orbiting ) return;
		CancelGesture();
		_view.Orient( on, Vector2.Zero );
		Refresh();
	}

	public void Fit()
	{
		_frame = WholeMap;
		Refresh();
	}

	public void FocusArea()
	{
		if ( Count == 0 ) return;
		_frame = Selection;
		Refresh();
	}

	void Refresh()
	{
		if ( !_view.Ready ) return;
		if ( _frame != 0 ) _view.Frame( _frame == Selection ? _area : null );
		_refresh = true;
		_draw = true;
		_probe = true;
	}

	bool MapReady()
	{
		var scene = Game.ActiveScene;
		if ( scene is null || !scene.IsValid() ) return false;
		if ( scene == _scene && RealTime.Now < _checkAt ) return _view.Ready;
		_checkAt = RealTime.Now + 2f;
		var name = SuperuserAreas.MapKey( scene );
		if ( _scene == scene && _map == name && _view.Ready ) return true;
		if ( _scene is not null && (_scene != scene || _map != name) )
		{
			_frame = WholeMap;
			CancelGesture();
			_relief.Release();
			_ink.Release();
			_upper.SetClass( "hidden", true );
			_lower.SetClass( "hidden", true );
			_position.SetClass( "hidden", true );
			_scale.Text = "";
			for ( int i = 0; i < Count; i++ ) _pins[i].SetClass( "hidden", true );
		}
		_scene = scene;
		_map = name;
		_view.Load( scene );
		_message.SetClass( "hidden", _view.Ready );
		if ( !_view.Ready ) _checkAt = RealTime.Now + 0.5f;
		Refresh();
		return _view.Ready;
	}

	public override void Tick()
	{
		base.Tick();
		if ( !IsVisible ) return;
		var size = Box.Rect.Size * ScaleFromScreen;
		if ( size.x < 80f || size.y < 80f ) return;
		var resized = _view.Size != size;
		_view.Size = size;
		if ( !MapReady() ) return;
		if ( resized ) Refresh();
		if ( _refresh )
		{
			_refresh = false;
			_relief.Request();
		}
		if ( _relief.Advance() ) _draw = true;
		_scale.Loading( _relief.Refining );
		if ( _draw ) DrawVolume();
		if ( _probe ) Probe();
	}

	public override void OnDeleted()
	{
		_relief.Release();
		_ink.Release();
		base.OnDeleted();
	}

	void DrawVolume()
	{
		_draw = false;
		_ink.Begin( _relief );
		_scale.Text = _ink.Scale.ToString( "0" ) + " u";
		var height = Count > 0 ? _area.Height : 0;
		var depth = Count > 0 ? _area.Depth : 0;
		if ( _drag && _handle == Roof ) height = _level;
		if ( _drag && _handle == Ground ) depth = _level;
		if ( Count > 0 )
		{
			var floor = _floor + _area.Depth - depth;
			var ceiling = _ceiling - _area.Height + height;
			_ink.Volume( _area, _tint, _moving ? _handle : -1, _point, floor, ceiling, IsClosed || Closed is null, _selected );
		}
		_ink.Finish();
		_upper.SetClass( "hidden", !_ink.Levels );
		_lower.SetClass( "hidden", !_ink.Levels );
		if ( _ink.Levels )
		{
			Place( _upper, _ink.Upper, 36f, 14f );
			Place( _lower, _ink.Lower, 36f, 14f );
			_upper.Text = Raised is null ? "Z " + _ceiling.ToString( "0" ) : "+" + height + " u";
			_lower.Text = Lowered is null ? "Z " + _floor.ToString( "0" ) : "-" + depth + " u";
		}
		for ( int i = 0; i < Count; i++ )
		{
			var at = _ink.Pins[i];
			var visible = Inside( at );
			_pins[i].SetClass( "hidden", !visible );
			if ( visible ) Place( _pins[i], at, 14f, 14f );
		}
		Hover( true );
	}

	static void Place( Sandbox.UI.Panel panel, Vector2 point, float x, float y )
	{
		panel.Style.Left = Sandbox.UI.Length.Pixels( point.x - x );
		panel.Style.Top = Sandbox.UI.Length.Pixels( point.y - y );
	}

	bool Inside( Vector2 at ) => at.x >= 0f && at.x < _view.Size.x && at.y >= 0f && at.y < _view.Size.y;
	Vector2 Pointer => MousePosition * ScaleFromScreen;

	static bool OverLevel( Vector2 delta ) => MathF.Abs( delta.x ) <= 36f && MathF.Abs( delta.y ) <= 15f;

	int Target( Vector2 at )
	{
		if ( _view.Orbiting )
		{
			if ( _ink.Levels && Raised is not null && OverLevel( at - _ink.Upper ) ) return Roof;
			if ( _ink.Levels && Lowered is not null && OverLevel( at - _ink.Lower ) ) return Ground;
			return Canvas;
		}
		// Nearby pins stay at their exact coordinates. The nearest one comes to the front.
		var distance = 16f;
		var closest = Canvas;
		for ( int i = 0; i < Count; i++ )
		{
			// A second click can arrive between the edit and the next draw.
			var pin = _draw ? _view.Project( new Vector3( _area.PointX( i ), _area.PointY( i ), _area.Ground( i ) ) ) : _ink.Pins[i];
			var d = (at - pin).Length;
			if ( d >= distance || !Inside( pin ) ) continue;
			distance = d;
			closest = i;
		}
		return closest;
	}

	void Hover( bool force )
	{
		var next = _pressed != 0 ? _handle : HasHovered ? Target( Pointer ) : Canvas;
		if ( !force && _hot == next ) return;
		_hot = next;
		var resize = next == Roof || next == Ground;
		Style.Cursor = resize ? "ns-resize" : next >= 0 ? "pointer" : _view.Orbiting || _pressed != 0 || Picked is null ? "move" : "crosshair";
		_upper.SetClass( "active", next == Roof );
		_lower.SetClass( "active", next == Ground );
		for ( int i = 0; i < Count; i++ )
		{
			var pin = _pins[i];
			pin.SetClass( "selected", i == _selected );
			pin.SetClass( "first", i == 0 && CanClose );
			pin.SetClass( "active", i == next );
			pin.Style.ZIndex = i == next ? 5 : i == _selected ? 4 : i == 0 ? 3 : 2;
		}
	}

	void Probe()
	{
		_probe = false;
		var at = Pointer;
		var show = !_view.Orbiting && HasHovered && Inside( at ) && (_pressed == 0 || _handle >= 0);
		if ( show )
		{
			var p = _point;
			var valid = _moving;
			if ( !_drag || Moved is null )
			{
				var hit = _view.Pick( at );
				valid = hit.Hit && !hit.StartedSolid;
				p = hit.EndPosition;
			}
			_position.Text = valid
				? "X " + p.x.ToString( "0" ) + "  Y " + p.y.ToString( "0" ) + "  Z " + p.z.ToString( "0" )
				: SuperuserLocale.Text( "No static surface" );
		}
		_position.SetClass( "hidden", !show );
	}

	public override bool WantsDrag => true;

	public override void OnMouseWheel( Vector2 value )
	{
		if ( !_view.Ready || _pressed != 0 || value.y == 0f ) return;
		_frame = 0;
		_view.Zoom( Pointer, -value.y );
		Refresh();
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( !_view.Ready || _pressed != 0 ) return;
		if ( e.MouseButton != MouseButtons.Left && e.MouseButton != MouseButtons.Right ) return;
		_pressed = e.MouseButton == MouseButtons.Left ? 1 : 2;
		_start = _last = Pointer;
		_handle = _pressed == 1 ? Target( _start ) : Canvas;
		Hover( true );
		e.StopPropagation();
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( !_view.Ready ) return;
		_probe = true;
		if ( _pressed != 0 ) DragTo( Pointer );
		else Hover( false );
	}

	protected override void OnMouseOut( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseOut( e );
		_probe = true;
		Hover( false );
	}

	void DragTo( Vector2 at )
	{
		if ( !_drag && (at - _start).Length < 4f ) return;
		_drag = true;
		var delta = at - _last;
		_last = at;
		if ( _handle == Roof || _handle == Ground )
		{
			var units = (_start.y - at.y) * _view.Units / _view.Up.z;
			var amount = _handle == Roof ? _area.Height + units : _area.Depth - units;
			_level = (int)Math.Clamp( MathF.Round( amount ), _handle == Roof ? 16f : 0f, (float)SuperuserAreaVolume.MaxHeight );
			_draw = true;
		}
		else if ( _handle >= 0 && Moved is not null )
		{
			var hit = _view.Pick( at );
			_moving = Inside( at ) && hit.Hit && !hit.StartedSolid;
			_point = hit.EndPosition;
			_draw = true;
		}
		else if ( delta != Vector2.Zero )
		{
			_frame = 0;
			if ( _view.Orbiting && _pressed == 1 ) _view.Orient( true, delta );
			else _view.Pan( delta );
			Refresh();
		}
	}

	void CancelGesture()
	{
		_pressed = 0;
		_drag = false;
		_moving = false;
		_handle = Canvas;
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( _pressed == 0 || e.MouseButton != (_pressed == 1 ? MouseButtons.Left : MouseButtons.Right) ) return;
		e.StopPropagation();
		var at = Pointer;
		DragTo( at );
		var handle = _handle;
		var moved = _moving;
		var drag = _drag;
		var left = _pressed == 1;
		CancelGesture();
		_draw = true;
		_probe = true;
		if ( !left ) return;
		if ( drag )
		{
			if ( handle == Roof ) Raised?.Invoke( _level );
			else if ( handle == Ground ) Lowered?.Invoke( _level );
			else if ( moved ) Moved?.Invoke( handle, _point );
			return;
		}
		if ( _view.Orbiting || !Inside( at ) ) return;
		if ( handle == 0 && CanClose ) Closed?.Invoke();
		else if ( handle >= 0 ) Selected?.Invoke( handle );
		else if ( Picked is not null )
		{
			var hit = _view.Pick( at );
			if ( hit.Hit && !hit.StartedSolid ) Picked( hit.EndPosition );
		}
	}
}
