/// <summary>
/// Equal or content-sized segments. One selection surface stretches between the actual cell edges, so translations,
/// pop-outs and resizing don't require hard-coded slots. Drag the selection or use arrows and Home/End to pick.
/// </summary>
public sealed class SuperuserSegmented : Sandbox.UI.Panel
{
	List<string> _values = new List<string>();
	List<Sandbox.UI.Panel> _cells = new List<Sandbox.UI.Panel>();
	Sandbox.UI.Panel _plate;
	int _index = -1;
	float _left = -1f;
	float _right = -1f;
	bool _held;
	bool _dragged;
	float _press;
	float _center;
	float _startLeft;
	float _startRight;
	float _paintLeft = -1f;
	float _paintRight;
	float _started;
	float _stretch;
	bool _moving;
	float _sampleAt;
	float _sampleX;
	float _velocity;
	float _movedAt;

	public string Value { get; private set; } = "";
	public System.Action<string> Changed { get; set; }

	public SuperuserSegmented()
	{
		AddClass( "superuser-segmented rubber" );
		_plate = AddChild<Sandbox.UI.Panel>( "selection" );
		AcceptsFocus = true;
		System.Action cancel = Cancel;
		AddEventListener( "onblur", cancel );
	}

	/// <summary>Adds an option; <paramref name="icon"/> ("" for none) goes before its label, <paramref name="hint"/> in its tooltip.</summary>
	public Sandbox.UI.Panel Add( string value, string label, string icon, string hint )
	{
		var index = _cells.Count;
		System.Action pick = () => { if ( !_dragged ) Pick( index ); };
		var cell = AddChild( new SuperuserButton( label, "cell", pick ) );
		if ( icon != "" ) cell.LeadingIcon( icon );
		if ( hint != "" ) cell.Tooltip = hint;
		_values.Add( value );
		_cells.Add( cell );
		if ( value == Value && _index < 0 ) Show( index, false );
		return cell;
	}

	public void Set( string value, bool notify )
	{
		if ( value == Value ) return;
		Value = value;
		Show( _values.IndexOf( value ), notify );
		var told = Changed;
		if ( notify && told is not null ) told( value );
	}

	void Show( int index, bool animate )
	{
		if ( _index >= 0 ) _cells[_index].RemoveClass( "active" );
		_index = index;
		if ( _index < 0 )
		{
			_left = -1f;
			_paintLeft = -1f;
			_moving = false;
			_plate.RemoveClass( "placed" );
			return;
		}
		_cells[_index].AddClass( "active" );
		Align( animate );
	}

	// Keep the target separate from the painted thumb. A second click starts at the
	// current edges, while resizes, programmatic changes and reduced motion snap.
	void Paint( float left, float right )
	{
		if ( left != _paintLeft ) _plate.Style.Left = Sandbox.UI.Length.Pixels( left );
		if ( right != _paintRight ) _plate.Style.Right = Sandbox.UI.Length.Pixels( right );
		_paintLeft = left;
		_paintRight = right;
	}

	void Place( float left, float right, bool animate )
	{
		if ( MathF.Abs( left - _left ) < 0.05f && MathF.Abs( right - _right ) < 0.05f ) return;
		_left = left;
		_right = right;
		_moving = animate && _paintLeft >= 0f && !SuperuserMotion.Calm( this );
		if ( !_moving )
		{
			Paint( left, right );
			_plate.AddClass( "placed" );
			return;
		}
		_startLeft = _paintLeft;
		_startRight = _paintRight;
		_started = RealTime.Now;
		var distance = MathF.Max( left - _startLeft, right - _startRight );
		var width = _cells[_index].Box.Rect.Width * ScaleFromScreen;
		_stretch = _dragged || distance <= 0f ? 0f : MathF.Sqrt( MathF.Min( 1f, width / distance ) );
	}

	static float Ease( float time )
	{
		var remaining = 1f - time.Clamp( 0f, 1f );
		return remaining * remaining * remaining * remaining;
	}

	void Travel()
	{
		var t = RealTime.Now - _started;
		var follow = t - (_stretch > 0f ? 0.105f : 0f);
		if ( follow >= 0.46f || SuperuserMotion.Calm( this ) )
		{
			_moving = false;
			Paint( _left, _right );
			return;
		}

		// A pick dilates the leading edge first. The trailing edge catches up,
		// briefly compresses the thumb by 3px, then releases it.
		var lead = Ease( t / 0.19f );
		var settle = Ease( follow / 0.30f );
		var trail = lead + (1f - lead) * _stretch * settle;
		var squash = 3f * (1f - settle) * Ease( (follow - 0.30f) / 0.16f );
		var forward = _left - _right > _startLeft - _startRight;
		var left = _left + (_startLeft - _left) * (forward ? trail : lead);
		var right = _right + (_startRight - _right) * (forward ? lead : trail);
		Paint( left + (forward ? squash : 0f), right + (forward ? 0f : squash) );
	}

	void Align( bool animate )
	{
		var rect = _cells[_index].Box.Rect;
		if ( rect.Width <= 0f ) return;
		var frame = Box.Rect;
		Place( (rect.Left - frame.Left) * ScaleFromScreen, (frame.Right - rect.Right) * ScaleFromScreen, animate );
	}

	public override void Tick()
	{
		base.Tick();
		// Read only the selected slot; never rewrite styles at rest or animate layout corrections.
		if ( _index < 0 ) return;
		if ( _held )
		{
			if ( Locked() || !HasFocus ) Cancel();
			else Drag();
			return;
		}
		Align( false );
		if ( _moving ) Travel();
	}

	bool Locked() => HasClass( "disabled" ) || HasClass( "locked" );

	void Pick( int index )
	{
		if ( Locked() || _cells[index].HasClass( "disabled" ) ) return;
		Focus();
		Set( _values[index], true );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		_dragged = false;
		if ( Locked() || _index < 0 || !_cells[_index].HasHovered || _cells[_index].HasClass( "disabled" ) ) return;
		e.StopPropagation();
		Focus();
		_held = true;
		_press = MousePosition.x;
		_velocity = 0f;
		_movedAt = _sampleAt = RealTime.Now;
		_sampleX = _press;
	}

	void Drag()
	{
		var dx = MousePosition.x - _press;
		if ( !_dragged && MathF.Abs( dx ) * ScaleFromScreen < 4f ) return;
		var now = RealTime.Now;
		var elapsed = now - _sampleAt;
		if ( elapsed >= 0.008f && MousePosition.x != _sampleX )
		{
			_velocity = elapsed > 0.1f ? 0f : ((MousePosition.x - _sampleX) * ScaleFromScreen / elapsed).Clamp( -2000f, 2000f );
			_movedAt = _sampleAt = now;
			_sampleX = MousePosition.x;
		}
		_dragged = true;
		var cell = _cells[_index].Box.Rect;
		var first = 0;
		var last = _cells.Count - 1;
		while ( first < _index && _cells[first].Box.Rect.Width <= 0f ) first++;
		while ( last > _index && _cells[last].Box.Rect.Width <= 0f ) last--;
		var min = _cells[first].Box.Rect.Left;
		var max = _cells[last].Box.Rect.Right;
		var left = (cell.Left + dx).Clamp( min, MathF.Max( min, max - cell.Width ) );
		var right = left + cell.Width;
		_center = (left + right) * 0.5f;
		// The pulled edge stays pinned; the other yields with progressively more resistance.
		var over = cell.Left + dx - left;
		if ( over != 0f && !SuperuserMotion.Calm( this ) )
		{
			var give = MathF.Abs( over ) * 0.55f;
			var squash = give * cell.Width / (cell.Width + give);
			if ( over < 0f ) right -= squash;
			else left += squash;
		}
		var frame = Box.Rect;
		Place( (left - frame.Left) * ScaleFromScreen, (frame.Right - right) * ScaleFromScreen, false );
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( _held && _index >= 0 ) Drag();
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( !_held || e.MouseButton != MouseButtons.Left ) return;
		_held = false;
		if ( _index < 0 ) return;
		Drag();
		if ( !_dragged ) return;
		var flick = RealTime.Now - _movedAt <= 0.1f && MathF.Abs( _velocity ) > 110f && !SuperuserMotion.Calm( this );
		if ( flick ) _center += _velocity * 0.093f / ScaleFromScreen;
		var nearest = _index;
		var distance = float.MaxValue;
		for ( int i = 0; i < _cells.Count; i++ )
		{
			if ( _cells[i].HasClass( "disabled" ) || _cells[i].HasClass( "hidden" ) ) continue;
			var rect = _cells[i].Box.Rect;
			if ( rect.Width <= 0f ) continue;
			var diff = MathF.Abs( (rect.Left + rect.Right) * 0.5f - _center );
			if ( diff >= distance ) continue;
			nearest = i;
			distance = diff;
		}
		if ( flick && nearest == _index )
		{
			var step = _velocity > 0f ? 1 : -1;
			for ( int i = _index + step; i >= 0 && i < _cells.Count; i += step )
			{
				if ( _cells[i].HasClass( "disabled" ) || _cells[i].HasClass( "hidden" ) || _cells[i].Box.Rect.Width <= 0f ) continue;
				nearest = i;
				break;
			}
		}
		if ( Locked() || nearest == _index ) Align( true );
		else Pick( nearest );
	}

	void Cancel()
	{
		if ( !_held ) return;
		_held = false;
		_dragged = true;
		if ( _index >= 0 ) Align( true );
	}

	protected override void OnEscape( Sandbox.UI.PanelEvent e )
	{
		if ( !_held ) return;
		Cancel();
		e.StopPropagation();
		SuperuserEscape.Take();
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		var step = key == "right" || key == "down" || key == "home" ? 1 : key == "left" || key == "up" || key == "end" ? -1 : 0;
		if ( step == 0 || Locked() || _held || _cells.Count == 0 )
		{
			base.OnButtonTyped( e );
			return;
		}
		e.StopPropagation = true;
		_dragged = false;
		var index = key == "home" ? -1 : key == "end" || _index < 0 && step < 0 ? _cells.Count : _index;
		for ( int i = 0; i < _cells.Count; i++ )
		{
			index = (index + step + _cells.Count) % _cells.Count;
			if ( _cells[index].HasClass( "disabled" ) || _cells[index].HasClass( "hidden" ) ) continue;
			Pick( index );
			break;
		}
	}
}
