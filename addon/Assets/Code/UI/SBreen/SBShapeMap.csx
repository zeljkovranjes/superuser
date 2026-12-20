/// <summary>Pointer coordinates, hit tests and the independent relief and wire layers use local UI pixels.</summary>
public sealed class SBShapeMap : Sandbox.UI.Panel
{
	SBShapeTools _tools;
	SBShapeView _view;
	SBShapeDraft Draft => _tools.Draft;
	SBShapeRelief _relief;
	SBShapeInk _ink;
	List<Sandbox.UI.Label> _pins = new List<Sandbox.UI.Label>();
	Sandbox.UI.Label _upper, _lower, _position;
	SuperuserStatusMark _scale;
	int _seen = -1;
	int _hot = SBShapeDraft.None;
	int _held = SBShapeDraft.None;
	int _button;
	bool _moved, _project, _draw, _probe, _hit;
	Vector2 _start, _last;
	Vector3 _aim;
	float _clickAt = -1f;
	Vector2 _click;
	public System.Action<string> Failed;

	public SBShapeMap( SBShapeTools tools )
	{
		_tools = tools;
		_view = tools.View;
		AddClass( "sb-shape-map" );
		_relief = new SBShapeRelief( AddChild<Sandbox.UI.Panel>( "atlas-map" ), _view );
		_ink = new SBShapeInk( AddChild<Sandbox.UI.Panel>( "atlas-ink" ), _view );
		_upper = AddChild( new Sandbox.UI.Label( "", "atlas-level hidden" ) );
		_lower = AddChild( new Sandbox.UI.Label( "", "atlas-level hidden" ) );
		_scale = AddChild( new SuperuserStatusMark( "" ) );
		_scale.AddClass( "atlas-scale" );
		_position = AddChild( new Sandbox.UI.Label( "", "atlas-position" ) );
	}

	public void Orbit( bool on )
	{
		// A skybox can put the map's midpoint thousands of units above the visible floor.
		if ( on && _view.Ready && Draft.Count == 0 )
		{
			var hit = _view.Pick( _view.Size * 0.5f );
			if ( hit.Hit && !hit.StartedSolid ) _view.Centre = hit.EndPosition;
		}
		_view.Orient( on, Vector2.Zero );
		if ( _view.Ready && Draft.Count > 0 ) _view.Frame( Draft );
		Refresh();
	}

	public void Fit( bool selection )
	{
		if ( !_view.Ready ) return;
		_view.Frame( selection ? Draft : null );
		Refresh();
	}

	void Refresh()
	{
		_project = true;
		_draw = true;
		_probe = true;
	}

	public override void Tick()
	{
		base.Tick();
		if ( !IsVisible ) return;
		try { UpdateView(); }
		catch ( System.Exception e ) { Failed( e.Message ); }
	}

	void UpdateView()
	{
		var size = Box.Rect.Size * ScaleFromScreen;
		if ( size.x < 100f || size.y < 100f ) return;
		if ( !_view.Ready ) { _position.Text = "Waiting for static map geometry"; return; }
		if ( _view.Size != size )
		{
			_view.Size = size;
			Fit( Draft.Count > 0 );
		}
		if ( _project ) { _project = false; _relief.Request(); }
		if ( _relief.Advance() ) _draw = true;
		_scale.Loading( _relief.Refining );
		if ( _seen != _tools.Revision ) { _seen = _tools.Revision; _probe = true; _draw = true; }
		if ( _probe ) Probe();
		if ( _draw ) Draw();
	}

	public override void OnDeleted()
	{
		_relief.Release();
		_ink.Release();
		base.OnDeleted();
	}

	void Draw()
	{
		_draw = false;
		_ink.Begin( _relief, _tools.Grid );
		_scale.Text = _tools.Grid == 0 ? "Grid off" : _ink.Scale.ToString( "0" ) + " u";
		if ( _tools.ShowOthers ) foreach ( var d in _tools.Others ) _ink.Other( d );
		if ( Draft.Count > 0 )
		{
			_ink.Volume( Draft, _hot >= SBShapeDraft.Edge ? _hot - SBShapeDraft.Edge : -1 );
			if ( _hit && !_view.Orbiting && !_moved ) _ink.Preview( Draft, _aim );
		}
		_ink.Finish();
		_upper.SetClass( "hidden", !_ink.Levels );
		_lower.SetClass( "hidden", !_ink.Levels );
		if ( _ink.Levels )
		{
			Place( _upper, _ink.Upper, 36f, 14f );
			Place( _lower, _ink.Lower, 36f, 14f );
			_upper.Text = "Z " + Draft.Ceiling.ToString( "0" );
			_lower.Text = "Z " + Draft.Floor.ToString( "0" );
		}
		var count = Draft.Kind == "sphere" ? 0 : Draft.Count;
		for ( int i = 0; i < count; i++ )
		{
			if ( i == _pins.Count ) _pins.Add( AddChild( new Sandbox.UI.Label( (i + 1).ToString(), "atlas-pin" ) ) );
			var pin = _pins[i];
			var at = _ink.Pins[i];
			pin.SetClass( "hidden", !Inside( at ) );
			pin.SetClass( "first", i == 0 && Draft.CanClose );
			pin.Style.BorderColor = Draft.Tint;
			if ( Inside( at ) ) Place( pin, at, 14f, 14f );
		}
		for ( int i = count; i < _pins.Count; i++ ) _pins[i].SetClass( "hidden", true );
		Hover();
	}

	static void Place( Sandbox.UI.Panel panel, Vector2 point, float x, float y )
	{
		panel.Style.Left = Sandbox.UI.Length.Pixels( point.x - x );
		panel.Style.Top = Sandbox.UI.Length.Pixels( point.y - y );
	}

	bool Inside( Vector2 at ) => at.x >= 0f && at.x < _view.Size.x && at.y >= 0f && at.y < _view.Size.y;
	Vector2 Pointer => MousePosition * ScaleFromScreen;
	static bool Over( Vector2 d ) => MathF.Abs( d.x ) <= 36f && MathF.Abs( d.y ) <= 15f;

	int Target( Vector2 at )
	{
		if ( _view.Orbiting )
		{
			if ( _ink.Levels && Over( at - _ink.Upper ) ) return SBShapeDraft.Upper;
			if ( _ink.Levels && Over( at - _ink.Lower ) ) return SBShapeDraft.Lower;
			return SBShapeDraft.None;
		}
		var distance = 16f;
		var closest = SBShapeDraft.None;
		if ( Draft.Kind != "sphere" ) for ( int i = 0; i < Draft.Count; i++ )
		{
			var d = (at - _view.Project( Draft.Points[i] )).Length;
			if ( d >= distance ) continue;
			distance = d;
			closest = i;
		}
		if ( closest >= 0 || !Draft.Closed ) return closest;
		var p = _view.Origin( at ).WithZ( 0f );
		if ( Draft.Kind != "sphere" ) for ( int i = 0; i < Draft.Count; i++ )
		{
			var a = Draft.Points[i].WithZ( 0f );
			var v = Draft.Points[(i + 1) % Draft.Count].WithZ( 0f ) - a;
			var t = Math.Clamp( Vector3.Dot( p - a, v ) / MathF.Max( 0.00001f, Vector3.Dot( v, v ) ), 0f, 1f );
			if ( (p - a - v * t).Length < _view.Units * 6f ) return SBShapeDraft.Edge + i;
		}
		return Draft.Inside( p ) ? SBShapeDraft.Move : SBShapeDraft.None;
	}

	void Hover()
	{
		var next = _button != 0 ? _held : HasHovered ? Target( Pointer ) : SBShapeDraft.None;
		if ( next != _hot && (next >= SBShapeDraft.Edge || _hot >= SBShapeDraft.Edge) ) _draw = true;
		_hot = next;
		var level = next == SBShapeDraft.Upper || next == SBShapeDraft.Lower;
		Style.Cursor = level ? "ns-resize" : next >= 0 ? "pointer" : _view.Orbiting || Draft.Closed || _button == 2 ? "move" : "crosshair";
		_upper.SetClass( "active", next == SBShapeDraft.Upper );
		_lower.SetClass( "active", next == SBShapeDraft.Lower );
		for ( int i = 0; i < _pins.Count; i++ )
		{
			_pins[i].SetClass( "active", i == next );
			_pins[i].Style.ZIndex = i == next ? 5 : i == 0 ? 3 : 2;
		}
	}

	void Probe()
	{
		_probe = false;
		_hit = false;
		Hover();
		if ( !Draft.Closed && Draft.Count > 0 ) _draw = true;
		if ( _view.Orbiting || !HasHovered || _moved ) { _position.Text = ""; return; }
		var hit = _view.Pick( Pointer );
		_hit = hit.Hit && !hit.StartedSolid;
		_aim = SBShapeDraft.SnapXY( hit.EndPosition, _tools.Grid );
		if ( _hot == 0 && Draft.CanClose ) { _aim = Draft.Points[0]; _position.Text = "Click to close polygon"; return; }
		_position.Text = _hit ? "X " + _aim.x.ToString( "0" ) + "   Y " + _aim.y.ToString( "0" ) + "   Z " + _aim.z.ToString( "0" ) : "No static surface";
	}

	public override bool WantsDrag => true;

	public override void OnMouseWheel( Vector2 value )
	{
		if ( !_view.Ready || _button != 0 || value.y == 0f ) return;
		_view.Zoom( Pointer, -value.y );
		Refresh();
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( !_view.Ready || _button != 0 ) return;
		if ( e.MouseButton != MouseButtons.Left && e.MouseButton != MouseButtons.Right ) return;
		_button = e.MouseButton == MouseButtons.Left ? 1 : 2;
		_start = _last = Pointer;
		_held = _button == 1 ? Target( _start ) : SBShapeDraft.None;
		e.StopPropagation();
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseMove( e );
		_probe = true;
		if ( _button != 0 ) Drag( Pointer );
	}

	protected override void OnMouseOut( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseOut( e );
		_probe = true;
	}

	void Drag( Vector2 at )
	{
		if ( !_moved && (at - _start).Length < 4f ) return;
		if ( !_moved && _held != SBShapeDraft.None ) _tools.Grab( _held );
		_moved = true;
		var delta = at - _last;
		_last = at;
		if ( _held == SBShapeDraft.Upper || _held == SBShapeDraft.Lower ) _tools.Drag( Vector3.Up * ((_start.y - at.y) * _view.Units / _view.Up.z) );
		else if ( _held != SBShapeDraft.None ) _tools.Drag( _view.Origin( at ) - _view.Origin( _start ) );
		else
		{
			if ( _view.Orbiting && _button == 1 ) _view.Orient( true, delta );
			else _view.Pan( delta );
			Refresh();
		}
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( _button == 0 || e.MouseButton != (_button == 1 ? MouseButtons.Left : MouseButtons.Right) ) return;
		e.StopPropagation();
		var at = Pointer;
		Drag( at );
		var click = !_moved && !_view.Orbiting && Inside( at );
		var place = _button == 1 && click && !Draft.Closed;
		var remove = _button == 2 && click ? Target( _start ) : SBShapeDraft.None;
		_button = 0;
		_moved = false;
		_tools.Release();
		_probe = true;
		if ( remove >= 0 && remove < Draft.Count )
		{
			_clickAt = -1f;
			_tools.RemovePoint( remove );
			return;
		}
		if ( !place ) return;
		var twice = RealTime.Now - _clickAt < 0.36f && (at - _click).Length < 6f;
		_click = at;
		_clickAt = RealTime.Now;
		if ( Draft.CanClose && (_held == 0 || twice) ) { _tools.Close(); return; }
		var hit = _view.Pick( at );
		if ( hit.Hit && !hit.StartedSolid ) _tools.Place( hit.EndPosition, false );
		else _tools.Warn( "Choose a static surface on the map." );
	}
}
