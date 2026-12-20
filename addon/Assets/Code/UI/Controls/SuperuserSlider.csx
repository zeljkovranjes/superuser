/// <summary>
/// A slider: a graduated track with a capsule handle, a taller mark at
/// the default, and the value in tabular numbers on the right (a <see cref="SuperuserLiveNumber"/>: it follows a
/// drag as it is and counts to a jump: a key, a reset, a typed value).
/// - Dragging changes the value live; a press beside the handle moves it there first; Shift drags ten times finer.
/// - Double-click resets it to <see cref="Default"/>.
/// - Drag the number to scrub by steps or click to type a value (Enter keeps it, Escape cancels).
/// - With the keyboard (it takes focus when pressed): Left and Right step by <see cref="Step"/>, Shift ten steps.
/// - <see cref="MakeVertical"/> stands it upright (the top the most), for a colour strip.
/// </summary>
public sealed class SuperuserSlider : Sandbox.UI.Panel
{
	const float FineScale = 0.1f;
	const int Divisions = 10;

	Sandbox.UI.Panel _track;
	Sandbox.UI.Panel _fill;
	Sandbox.UI.Panel _knob;
	Sandbox.UI.Panel _tick;
	Sandbox.UI.Panel[] _ruler = new Sandbox.UI.Panel[Divisions - 1];
	int _filledTicks;
	SuperuserLiveNumber _number;
	SuperuserUserPickerField _typing;
	bool _dragging;
	bool _scrubbing;
	float _remainder;
	float _stretch;
	float _grabOffset;
	float _last;
	bool _vertical;
	SuperuserWake _wake;
	SuperuserNumeric _grid;
	bool _hideValue;
	int _shownUnits = int.MinValue;
	// How the number was last shown: decimals, unit and scale set after it was made show at once (a slider made at 0
	// with Decimals 0 read "0.00" until its value changed)
	int _shownDecimals = -1;
	string _shownUnit = "";
	float _shownScale = 1f;
	float _shownDefaultShare = float.NaN;

	public float Min { get; set; } = 0f;
	public float Max { get; set; } = 1f;

	/// <summary>Where a double-click puts it back; a tick on the track marks it.</summary>
	public float Default { get; set; } = 0f;

	/// <summary>One arrow key's step; 0 for a hundredth of the range.</summary>
	public float Step { get; set; } = 0f;

	/// <summary>The number shown is the value × this (100 for a percentage).</summary>
	public float DisplayScale { get; set; } = 1f;

	/// <summary>Decimals shown (0 to 3).</summary>
	public int Decimals { get; set; } = 2;

	/// <summary>Shown after the number: "%", "°", " cm".</summary>
	public string Unit { get; set; } = "";

	public float Value { get; private set; }
	/// <summary>Whether the user is dragging the handle right now.</summary>
	public bool IsDragging => _dragging;

	/// <summary>Called with the new value on every change you make.</summary>
	public System.Action<float> Changed { get; set; }

	/// <summary>The bar the value runs along, and the handle: for an owner that paints them (a colour strip).</summary>
	public Sandbox.UI.Panel Bar { get; private set; }
	public Sandbox.UI.Panel Knob => _knob;

	public SuperuserSlider()
	{
		AddClass( "superuser-slider" );
		AcceptsFocus = true;
		// Pointer input and fill use the entire track. The handle travels within it, even after a resize.
		_track = AddChild<Sandbox.UI.Panel>( "track" );
		Bar = _track.AddChild<Sandbox.UI.Panel>( "bar" );
		_fill = Bar.AddChild<Sandbox.UI.Panel>( "fill" );
		for ( int i = 0; i < _ruler.Length; i++ )
		{
			var mark = _track.AddChild<Sandbox.UI.Panel>( "ruler-tick" );
			mark.Style.Left = Sandbox.UI.Length.Percent( (i + 1) * 100f / Divisions );
			_ruler[i] = mark;
		}
		_tick = _track.AddChild<Sandbox.UI.Panel>( "default-tick" );
		_knob = _track.AddChild<Sandbox.UI.Panel>( "thumb-travel" ).AddChild<Sandbox.UI.Panel>( "knob" );
		_number = AddChild( new SuperuserLiveNumber( 0f ) );
		_number.AddClass( "number" );
		_number.Tooltip = SuperuserLocale.Text( "Drag to adjust, click to type a value" );
		_number.TooltipClass = "superuser-tooltip";
		Set( Default, false );
	}

	public void Wake( SuperuserWake wake, int bars, float gap, bool showValue )
	{
		_wake = wake;
		_hideValue = !showValue;
		AddClass( "wake" );
		SetClass( "no-value", _hideValue );
		Style.Height = Sandbox.UI.Length.Pixels( wake.Height );
		_track.DeleteChildren( true );
		wake.Build( _track, bars, gap );
		_grid = new SuperuserNumeric();
		_grid.Build( Min, Max, Step );
		Decimals = 0;
		while ( Decimals < 3 && Power() < _grid.Scale ) Decimals++;
		Set( Default, false );
	}

	public string WakeText() => SuperuserArgumentParser.Format( Math.Round( (double)Value, Decimals ) );

	/// <summary>Stands it upright, the top the most; the stylesheet lays it out by the "vertical" class.</summary>
	public void MakeVertical()
	{
		_vertical = true;
		AddClass( "vertical" );
		// Drop the horizontal placing set while it was built; the vertical one replaces it
		_knob.Style.Left = null;
		_fill.Style.Width = null;
		_tick.Style.Left = null;
		_shownDefaultShare = float.NaN;
		Set( Value, false );
	}

	/// <summary>Moves it to a value, kept in range; <paramref name="notify"/> also tells <see cref="Changed"/>.</summary>
	public void Set( float value, bool notify )
	{
		if ( _wake is not null )
		{
			value = _grid.Snap( value );
			if ( notify && value == Value ) return;
		}
		Value = value.Clamp( Min, Max );

		var share = Share( Value );
		if ( _wake is not null )
		{
			_wake.Move( share, notify );
			ShowNumber( false );
			var changedWake = Changed;
			if ( notify && changedWake is not null ) changedWake( Value );
			return;
		}
		if ( _vertical )
		{
			_fill.Style.Height = Sandbox.UI.Length.Percent( share * 100f );
			_knob.Style.Top = Sandbox.UI.Length.Percent( (1f - share) * 100f );
		}
		else
		{
			_fill.Style.Width = Sandbox.UI.Length.Percent( share * 100f );
			_knob.Style.Left = Sandbox.UI.Length.Percent( share * 100f );

			// Only marks crossed since the last value need a style change.
			var filled = Math.Clamp( (int)(share * Divisions), 0, _ruler.Length );
			while ( _filledTicks < filled ) _ruler[_filledTicks++].AddClass( "filled" );
			while ( _filledTicks > filled ) _ruler[--_filledTicks].RemoveClass( "filled" );
		}

		var defaultShare = Share( Default );
		if ( defaultShare != _shownDefaultShare )
		{
			_shownDefaultShare = defaultShare;
			var at = defaultShare * 100f;
			if ( _vertical ) _tick.Style.Top = Sandbox.UI.Length.Percent( 100f - at );
			else _tick.Style.Left = Sandbox.UI.Length.Percent( at );
		}

		// Only a new number (or a new way of showing it) makes a new string
		ShowNumber( false );
		SetClass( "changed", MathF.Abs( Value - Default ) > (Max - Min) * 0.0005f );

		var changed = Changed;
		if ( notify && changed is not null ) changed( Value );
	}

	float Share( float value ) => Max > Min ? ((value - Min) / (Max - Min)).Clamp( 0f, 1f ) : 0f;

	float Power()
	{
		var decimals = Math.Clamp( Decimals, 0, 3 );
		return decimals == 0 ? 1f : decimals == 1 ? 10f : decimals == 2 ? 100f : 1000f;
	}

	string Format( float shown )
	{
		var decimals = Math.Clamp( Decimals, 0, 3 );
		return decimals == 0 ? shown.ToString( "0" ) : decimals == 1 ? shown.ToString( "0.0" ) : decimals == 2 ? shown.ToString( "0.00" ) : shown.ToString( "0.000" );
	}

	// The number as it should read now: redrawn only when the value's shown digits, the decimals, the unit or the
	// scale changed
	void ShowNumber( bool force )
	{
		var decimals = Math.Clamp( Decimals, 0, 3 );
		var unit = Unit ?? "";
		var units = (int)MathF.Round( Value * DisplayScale * Power() );
		if ( !force && units == _shownUnits && decimals == _shownDecimals && unit == _shownUnit && DisplayScale == _shownScale ) return;
		var jump = _dragging || decimals != _shownDecimals || unit != _shownUnit || DisplayScale != _shownScale;
		_shownUnits = units;
		_shownDecimals = decimals;
		_shownUnit = unit;
		_shownScale = DisplayScale;
		_number.Decimals = decimals;
		_number.Suffix = unit;
		if ( jump ) _number.JumpTo( Value * DisplayScale );
		else _number.GlideTo( Value * DisplayScale );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _wake is not null ) _wake.Tick();
		if ( _dragging || _scrubbing )
		{
			if ( !HasFocus || HasClass( "disabled" ) ) EndDrag();
			else DragToPointer( Input.Keyboard.Down( "shift" ) || Input.Keyboard.Down( "lshift" ) || Input.Keyboard.Down( "rshift" ) );
		}
		// Decimals, Unit or DisplayScale set after the last Set (cheap compares; nothing made unless they changed)
		if ( Math.Clamp( Decimals, 0, 3 ) != _shownDecimals || DisplayScale != _shownScale || (Unit ?? "") != _shownUnit ) ShowNumber( true );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		if ( _typing is not null || HasClass( "disabled" ) ) return;
		e.StopPropagation();
		Focus();
		if ( _number.HasHovered && !_vertical )
		{
			_scrubbing = true;
			_last = MousePosition.x;
			_remainder = 0f;
			return;
		}

		_dragging = true;
		AddClass( "dragging" );
		SetClass( "fine", e.HasShift );
		_last = PointerShare();
		var length = _vertical ? _track.Box.Rect.Height : _track.Box.Rect.Width;
		// Keep the original 12px grab target even when the painted capsule is narrow.
		var onKnob = _wake is null && MathF.Abs( Share( Value ) - _last ) * length * ScaleFromScreen <= 6f;
		_grabOffset = onKnob ? Share( Value ) - _last : 0f;
		if ( !onKnob ) Set( Min + _last * (Max - Min), true );
	}

	// A press isn't a drag-and-drop operation. Sample the track even when the pointer has left
	// the row and hover moves have stopped. Both the press and every move use the same surface.
	float PointerShare()
	{
		var rect = _track.Box.Rect;
		var length = _vertical ? rect.Height : rect.Width;
		if ( length <= 0f ) return Share( Value );
		var at = _track.MousePosition;
		return _vertical ? 1f - at.y / length : at.x / length;
	}

	void DragToPointer( bool fine )
	{
		if ( _scrubbing )
		{
			Scrub( fine );
			return;
		}
		var at = PointerShare();
		if ( at == _last ) return;
		if ( fine ) _grabOffset += (_last - at) * (1f - FineScale);
		_last = at;
		SetClass( "fine", fine );
		var raw = at + _grabOffset;
		var bounded = raw.Clamp( 0f, 1f );
		Stretch( raw - bounded );
		var value = Min + bounded * (Max - Min);
		if ( value != Value ) Set( value, true );
	}

	// Pull only the painted bar and handle past an endpoint, never the hit surface or the value. Resistance
	// approaches four UI pixels, so even a large overshoot stays clear of the number and adjacent controls.
	void Stretch( float excess )
	{
		if ( _wake is not null || excess == 0f && _stretch == 0f ) return;
		var length = _vertical ? _track.Box.Rect.Height : _track.Box.Rect.Width;
		var pull = excess * length * ScaleFromScreen;
		var offset = pull == 0f || SuperuserMotion.Calm( this ) ? 0f : 4f * pull / (8f + MathF.Abs( pull ));
		if ( offset == _stretch ) return;
		_stretch = offset;
		if ( _vertical )
		{
			Bar.Style.Top = Sandbox.UI.Length.Pixels( MathF.Min( 0f, -offset ) );
			Bar.Style.Bottom = Sandbox.UI.Length.Pixels( MathF.Min( 0f, offset ) );
			_knob.Style.MarginTop = Sandbox.UI.Length.Pixels( -6f - offset );
		}
		else
		{
			Bar.Style.Left = Sandbox.UI.Length.Pixels( MathF.Min( 0f, offset ) );
			Bar.Style.Right = Sandbox.UI.Length.Pixels( MathF.Min( 0f, -offset ) );
			_knob.Style.MarginLeft = Sandbox.UI.Length.Pixels( offset );
		}
	}

	// Accumulate fractions of a step as the pointer moves, retaining precision at non-integer UI scales.
	void Scrub( bool fine )
	{
		var x = MousePosition.x;
		var dx = (x - _last) * ScaleFromScreen;
		if ( dx == 0f || (!_dragging && MathF.Abs( dx ) < 4f) ) return;
		_last = x;
		if ( !_dragging )
		{
			_dragging = true;
			AddClass( "dragging" );
		}
		SetClass( "fine", fine );
		_remainder += dx * (fine ? FineScale : 1f) / 2f;
		var steps = (int)_remainder;
		if ( steps == 0 ) return;
		_remainder -= steps;
		var step = Step > 0f ? Step : (Max - Min) * 0.01f;
		var next = _grid is null ? (Value + step * steps).Clamp( Min, Max ) : _grid.Scrub( Value, steps );
		if ( next != Value ) Set( next, true );
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( (!_dragging && !_scrubbing) || e.MouseButton != MouseButtons.Left ) return;
		if ( !HasClass( "disabled" ) ) DragToPointer( e.HasShift );
		var edit = _scrubbing && !_dragging && _number.HasHovered && !HasClass( "disabled" );
		EndDrag();
		if ( edit ) StartTyping();
	}

	void EndDrag()
	{
		Stretch( 0f );
		_scrubbing = false;
		_dragging = false;
		RemoveClass( "dragging" );
		RemoveClass( "fine" );
	}

	protected override void OnDoubleClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnDoubleClick( e );
		if ( e.MouseButton == MouseButtons.Left && !_number.HasHovered && _typing is null && !HasClass( "disabled" ) ) Set( Default, true );
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var step = Step > 0f ? Step : (Max - Min) * 0.01f;
		if ( e.HasShift ) step *= 10f;
		var key = e.Button.ToLowerInvariant();
		var direction = key == "right" || key == "up" ? 1f : key == "left" || key == "down" ? -1f : 0f;
		if ( _typing is not null || HasClass( "disabled" ) || _dragging || _scrubbing )
		{
			base.OnButtonTyped( e );
			return;
		}
		if ( !_vertical && !_hideValue && (key == "enter" || key == "pad_enter") )
		{
			e.StopPropagation = true;
			StartTyping();
			return;
		}
		if ( key == "home" || key == "end" )
		{
			e.StopPropagation = true;
			Set( key == "home" ? Min : Max, true );
			return;
		}
		if ( direction == 0f )
		{
			base.OnButtonTyped( e );
			return;
		}

		e.StopPropagation = true;
		Set( _grid is null ? Value + direction * step : _grid.Nudge( Value, key, e.HasShift ), true );
	}

	void StartTyping()
	{
		_typing = AddChild( new SuperuserUserPickerField() );
		System.Func<string, bool> keys = TypeKey;
		_typing.Keys = keys;
		_typing.AddClass( "number-entry" );
		_typing.Text = Format( Value * DisplayScale );
		AddClass( "typing" );
		System.Action done = FinishTyping;
		_typing.AddEventListener( "onblur", done );
		_typing.Focus();
		var label = _typing.Children.OfType<Sandbox.UI.Label>().FirstOrDefault();
		if ( label is not null ) label.SetSelection( 0, _typing.Text.Length );
	}

	bool TypeKey( string key )
	{
		if ( key != "escape" && key != "enter" && key != "pad_enter" ) return false;
		if ( key == "escape" ) SuperuserEscape.Take();
		StopTyping( key != "escape" );
		if ( IsValid ) Focus();
		return true;
	}

	void FinishTyping() => StopTyping( true );

	void StopTyping( bool commit )
	{
		if ( _typing is null ) return;
		var typed = commit ? Parse( _typing.Text ?? "" ) : float.NaN;
		var entry = _typing;
		_typing = null;
		RemoveClass( "typing" );
		entry.Delete( true );
		if ( !float.IsNaN( typed ) && DisplayScale != 0f && !HasClass( "disabled" ) ) Set( typed / DisplayScale, true );
	}

	// A number in any culture's writing: digits, one point or comma, a minus; NaN when it isn't one
	static float Parse( string text )
	{
		var whole = 0.0;
		var fraction = 0.0;
		var place = 0.1;
		var afterPoint = false;
		var negative = false;
		var digits = 0;
		foreach ( var c in text.Trim() )
		{
			if ( c == '-' && digits == 0 && !negative ) negative = true;
			else if ( (c == '.' || c == ',') && !afterPoint ) afterPoint = true;
			else if ( c >= '0' && c <= '9' )
			{
				digits++;
				if ( afterPoint )
				{
					fraction += (c - '0') * place;
					place *= 0.1;
				}
				else whole = whole * 10.0 + (c - '0');
			}
			else if ( c == '%' || c == '°' || c == ' ' ) continue;
			else return float.NaN;
		}
		if ( digits == 0 ) return float.NaN;
		var value = (float)(whole + fraction);
		return negative ? -value : value;
	}
}
