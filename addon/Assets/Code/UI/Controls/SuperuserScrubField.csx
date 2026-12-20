// Adapted from React Bits ScrubField, David Haz (2026). License in SuperuserFields.scss.
/// <summary>Drag horizontally to scrub; click or press Enter to type. Shift speeds up and Alt slows the drag.</summary>
public sealed class SuperuserScrubField : Sandbox.UI.Panel
{
	SuperuserNumeric _grid = new SuperuserNumeric();
	Sandbox.UI.Panel _chip;
	Sandbox.UI.Panel _fill;
	Sandbox.UI.Panel _number;
	Sandbox.UI.Panel _ghost;
	Sandbox.UI.Label _figure;
	Sandbox.UI.Label _suffix;
	Sandbox.UI.Label _delta;
	SuperuserUserPickerField _entry;
	bool _held, _dragging, _returning;
	float _before, _origin, _raw, _anchor, _lastX, _multiplier;
	float _excess, _returnFrom, _releasedAt;
	float _shown = float.NaN;
	float _share = -1f;

	public float Value { get; private set; }
	/// <summary>One track width spans the range, independent of the number of discrete steps.</summary>
	public bool TrackDrag { get; set; }
	public System.Action<float> Changed { get; set; }

	public SuperuserScrubField()
	{
		AddClass( "superuser-scrub-field" );
		_chip = AddChild<Sandbox.UI.Panel>( "scrub-chip" );
		_fill = _chip.AddChild<Sandbox.UI.Panel>( "scrub-track" ).AddChild<Sandbox.UI.Panel>( "scrub-fill" );
		var grip = _chip.AddChild<Sandbox.UI.Panel>( "scrub-grip" );
		SuperuserIcons.Add( grip, "more" );
		SuperuserIcons.Add( grip, "more" );
		_number = _chip.AddChild<Sandbox.UI.Panel>( "scrub-number" );
		_figure = _number.AddChild( new Sandbox.UI.Label( "", "scrub-figure" ) );
		_suffix = _chip.AddChild( new Sandbox.UI.Label( "", "scrub-suffix" ) );
		_ghost = AddChild<Sandbox.UI.Panel>( "scrub-ghost" );
		_delta = _ghost.AddChild( new Sandbox.UI.Label( "", "scrub-delta" ) );
	}

	public void Build( float min, float max, float step, float value, string unit, bool disabled )
	{
		if ( _entry is not null ) CloseEntry( false );
		_held = false;
		_dragging = false;
		_returning = false;
		RemoveClass( "dragging" );
		_grid.Build( min, max, step );
		Value = _grid.Snap( value );
		AcceptsFocus = !disabled && _grid.Range > 0f;
		SetClass( "disabled", !AcceptsFocus );
		if ( !AcceptsFocus && HasFocus ) Blur();
		_suffix.Text = unit ?? "";
		_suffix.SetClass( "empty", _suffix.Text.Length == 0 );
		_shown = float.NaN;
		Show( 0f );
	}

	void Commit( float raw )
	{
		var next = _grid.Snap( raw );
		if ( next == Value ) return;
		Value = next;
		System.Action<float> changed = Changed;
		if ( changed is not null ) changed( next );
	}

	// Only the face of the chip leans. Moving the input surface itself would feed back into MousePosition.
	void Show( float excess )
	{
		var share = _grid.Share( Value );
		if ( share != _share )
		{
			_share = share;
			_fill.Style.Width = Sandbox.UI.Length.Percent( share * 100f );
		}
		if ( excess != _excess )
		{
			_excess = excess;
			SetClass( "over", excess != 0f );
			var pull = excess == 0f ? 0f : (excess / (_grid.Range * 0.08f)).Clamp( -1f, 1f );
			_chip.Style.Left = Sandbox.UI.Length.Pixels( pull * 4f );
		}
		var shown = Value + excess;
		if ( _shown == shown ) return;
		_shown = shown;
		_figure.Text = _grid.Format( shown );
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left || _held || _entry is not null || !AcceptsFocus || HasClass( "disabled" ) ) return;
		e.StopPropagation();
		Focus();
		_held = true;
		_returning = false;
		_before = Value;
		_origin = Value;
		if ( _excess != 0f )
		{
			var reach = _grid.Range * 0.08f;
			_origin += (_excess > 0f ? reach : -reach) * (MathF.Exp( MathF.Abs( _excess ) / reach ) - 1f);
		}
		_raw = _origin;
		_anchor = MousePosition.x * ScaleFromScreen;
		_lastX = _anchor;
		_multiplier = e.HasShift ? 10f : e.HasAlt ? 0.1f : 1f;
	}

	void Drag( float multiplier )
	{
		var x = MousePosition.x * ScaleFromScreen;
		if ( x == _lastX && multiplier == _multiplier ) return;
		if ( !_dragging )
		{
			if ( MathF.Abs( x - _anchor ) < 3f ) return;
			_dragging = true;
			AddClass( "dragging" );
			_anchor += x > _anchor ? 3f : -3f;
		}
		if ( multiplier != _multiplier )
		{
			_anchor = _lastX;
			_origin = _raw;
			_multiplier = multiplier;
		}
		_lastX = x;
		if ( TrackDrag )
		{
			var width = MathF.Max( 1f, _fill.Parent.Box.Rect.Width * ScaleFromScreen );
			_raw = _origin + (x - _anchor) * multiplier * _grid.Range / width;
			if ( _raw < _grid.Min || _raw > _grid.Max )
			{
				// Reverse immediately after hitting an edge, even after dragging outside the field.
				_raw = _raw.Clamp( _grid.Min, _grid.Max );
				_origin = _raw;
				_anchor = x;
			}
		}
		else
		{
			var steps = (x - _anchor) / 2f;
			steps = multiplier < 1f ? MathF.Round( steps * multiplier ) : MathF.Round( steps ) * multiplier;
			_raw = _grid.Scrub( _origin, steps );
		}
		Commit( _raw );
		var over = _raw - _raw.Clamp( _grid.Min, _grid.Max );
		var pull = 0f;
		if ( over != 0f && !SuperuserMotion.Calm( this ) )
		{
			var reach = _grid.Range * 0.08f;
			pull = (over < 0f ? -reach : reach) * MathF.Log( 1f + MathF.Abs( over ) / reach );
		}
		Show( pull );
		_ghost.Style.Left = Sandbox.UI.Length.Pixels( TrackDrag ? x.Clamp( 0f, Box.Rect.Width * ScaleFromScreen ) : x );
		var delta = _shown - _before;
		_delta.Text = (delta < 0f ? "−" : "+") + _grid.Format( MathF.Abs( delta ) );
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( !_held || e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		var active = HasFocus && AcceptsFocus && !HasClass( "disabled" );
		if ( active ) Drag( e.HasShift ? 10f : e.HasAlt ? 0.1f : 1f );
		var edit = active && !_dragging;
		Release( false );
		if ( edit ) OpenEntry();
	}

	void Release( bool cancel )
	{
		_held = false;
		_dragging = false;
		RemoveClass( "dragging" );
		if ( cancel ) Commit( _before );
		if ( !cancel && _excess != 0f && !SuperuserMotion.Calm( this ) )
		{
			_returning = true;
			_returnFrom = _excess;
			_releasedAt = RealTime.Now;
		}
		else Show( 0f );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _held )
		{
			if ( !HasFocus || !AcceptsFocus || HasClass( "disabled" ) ) Release( false );
			else Drag( Shift() ? 10f : Input.Keyboard.Down( "alt" ) || Input.Keyboard.Down( "ralt" ) || Input.Keyboard.Down( "lalt" ) ? 0.1f : 1f );
		}
		if ( !_returning ) return;
		var t = (RealTime.Now - _releasedAt) / 0.3f;
		if ( t >= 1f || SuperuserMotion.Calm( this ) )
		{
			_returning = false;
			Show( 0f );
			return;
		}
		Show( _returnFrom * (1f + 10f * t) * MathF.Exp( -10f * t ) );
	}

	bool Shift() => Input.Keyboard.Down( "shift" ) || Input.Keyboard.Down( "lshift" ) || Input.Keyboard.Down( "rshift" );

	protected override void OnEscape( Sandbox.UI.PanelEvent e )
	{
		if ( !_held ) { base.OnEscape( e ); return; }
		e.StopPropagation();
		SuperuserEscape.Take();
		Release( true );
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		if ( _held && key == "escape" )
		{
			e.StopPropagation = true;
			SuperuserEscape.Take();
			Release( true );
			return;
		}
		if ( !_held && _entry is null && AcceptsFocus && !HasClass( "disabled" ) )
		{
			if ( key == "enter" || key == "pad_enter" )
			{
				e.StopPropagation = true;
				OpenEntry();
				return;
			}
			if ( Nudge( key, e.HasShift, Value ) )
			{
				e.StopPropagation = true;
				return;
			}
		}
		base.OnButtonTyped( e );
	}

	bool Nudge( string key, bool shift, float from )
	{
		var next = _grid.Nudge( from, key, shift );
		if ( float.IsNaN( next ) ) return false;
		_returning = false;
		Commit( next );
		Show( 0f );
		return true;
	}

	void OpenEntry()
	{
		_returning = false;
		Show( 0f );
		AddClass( "typing" );
		_entry = _number.AddChild( new SuperuserUserPickerField() );
		_entry.AddClass( "scrub-entry" );
		_entry.MaxLength = 32;
		_entry.Text = _figure.Text;
		System.Func<string, bool> keys = EntryKey;
		_entry.Keys = keys;
		System.Action done = BlurEntry;
		_entry.AddEventListener( "onblur", done );
		_entry.Focus();
		for ( int i = 0; i < _entry.ChildrenCount; i++ )
		{
			var label = _entry.GetChild( i, false ) as Sandbox.UI.Label;
			if ( label is not null ) { label.SetSelection( 0, _entry.Text.Length ); break; }
		}
	}

	float Draft()
	{
		var text = (_entry.Text ?? "").Trim();
		var unit = _suffix.Text.Trim();
		if ( unit.Length > 0 && text.EndsWith( unit ) && !SuperuserArgumentParser.IsNumber( text ) )
			text = text.Substring( 0, text.Length - unit.Length ).Trim();
		text = text.Replace( ",", "." ).Replace( "−", "-" );
		return SuperuserArgumentParser.IsNumber( text ) ? (float)SuperuserArgumentParser.ReadNumber( text ) : Value;
	}

	bool EntryKey( string key )
	{
		if ( key == "left" || key == "right" ) return false;
		if ( key == "escape" || key == "enter" || key == "pad_enter" )
		{
			if ( key == "escape" ) SuperuserEscape.Take();
			CloseEntry( key != "escape" );
		}
		else
		{
			if ( !AcceptsFocus || HasClass( "disabled" ) || !Nudge( key, Shift(), Draft() ) ) return false;
			CloseEntry( false );
		}
		if ( IsValid && AcceptsFocus ) Focus();
		return true;
	}

	void BlurEntry() => CloseEntry( true );

	void CloseEntry( bool keep )
	{
		if ( _entry is null ) return;
		var next = keep && AcceptsFocus && !HasClass( "disabled" ) ? Draft() : Value;
		var input = _entry;
		_entry = null;
		RemoveClass( "typing" );
		input.Delete( true );
		Commit( next );
		Show( 0f );
	}
}
