/// <summary>
/// The colour picker: a saturation/brightness square and a hue strip, old and new swatches side by side
/// (click the old one to go back to it), a hex field with its live swatch, the palette and your recent colours
/// (small swatches). Every move previews live through <see cref="Changed"/>.
/// - As a popover (<see cref="OpenBelow"/>): Escape reverts and closes; Enter in the hex field or a click outside
///   keeps the colour (<see cref="Committed"/>) and remembers it as recent.
/// - Docked in a page (a prefix editor): add it as a child; call <see cref="Commit"/> when the page is done with it.
/// Colours are "#RRGGBB" text.
/// </summary>
public sealed class SuperuserColourPanel : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _square;
	Sandbox.UI.Panel _squareMark;
	Sandbox.UI.Panel _hue;
	Sandbox.UI.Panel _hueMark;
	Sandbox.UI.TextEntry _hexField;
	List<SuperuserColourSwatch> _swatches = new List<SuperuserColourSwatch>();

	float _h;
	float _s;
	float _v;
	string _start;
	string _hex = "";
	string _typedShown = "";
	// 0: nothing held, 1: the square, 2: the hue strip
	int _dragging;

	/// <summary>The colour now.</summary>
	public string Hex => _hex;

	/// <summary>Told every change, live.</summary>
	public System.Action<string> Changed { get; set; }

	/// <summary>Told the colour kept when the picker is done.</summary>
	public System.Action<string> Committed { get; set; }

	/// <summary>Opens the picker in a popover beside <paramref name="anchor"/>, starting on <paramref name="hex"/>.</summary>
	public static SuperuserColourPanel OpenBelow( Sandbox.UI.Panel anchor, string hex, System.Action<string> changed, System.Action<string> committed )
	{
		var popover = SuperuserPopover.Below( anchor );
		popover.AddClass( "colour-popover" );
		popover.Gap = 6f;
		var panel = popover.AddChild( new SuperuserColourPanel( hex ) );
		panel.Changed = changed;
		panel.Committed = committed;
		var escaped = false;
		System.Action revert = () =>
		{
			escaped = true;
			panel.Revert();
		};
		popover.Layer.Escaped = revert;
		System.Action closed = () => { if ( !escaped ) panel.Commit(); };
		popover.Layer.Closed = closed;
		return panel;
	}

	public SuperuserColourPanel( string hex )
	{
		AddClass( "superuser-colour-panel" );
		AcceptsFocus = true;
		var start = SuperuserColours.Parse( hex ) ?? Color.White;
		_start = SuperuserColours.Hex( start );

		_square = AddChild<Sandbox.UI.Panel>( "colour-square" );
		_square.AddChild<Sandbox.UI.Panel>( "square-white" );
		_square.AddChild<Sandbox.UI.Panel>( "square-black" );
		_squareMark = _square.AddChild<Sandbox.UI.Panel>( "square-mark" );
		_hue = AddChild<Sandbox.UI.Panel>( "colour-hue" );
		_hueMark = _hue.AddChild<Sandbox.UI.Panel>( "hue-mark" );

		var fields = AddChild<Sandbox.UI.Panel>( "colour-fields" );
		var before = fields.AddChild<Sandbox.UI.Panel>( "colour-channel" );
		var old = before.AddChild( new SuperuserColourSwatch() );
		old.AddClass( "compare-old" );
		old.Show( _start );
		old.Tooltip = SuperuserLocale.Text( "Before: click to go back to it" );
		System.Action back = Revert;
		old.Clicked = back;
		before.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Before" ) ) ).AddClass( "colour-caption" );

		var now = fields.AddChild<Sandbox.UI.Panel>( "colour-channel" );
		var current = now.AddChild( new SuperuserColourSwatch() );
		current.AddClass( "compare-new" );
		now.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Now" ) ) ).AddClass( "colour-caption" );

		var field = fields.AddChild<Sandbox.UI.Panel>( "colour-hex-field" );
		_hexField = field.AddChild( new SuperuserEntry() );
		_hexField.AddClass( "colour-hex" );
		current.Watch( _hexField );
		field.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Hex" ) ) ).AddClass( "colour-caption" );
		System.Action edit = () =>
		{
			RemoveClass( "hue-focus" );
			AddClass( "with-hex" );
		};
		System.Action done = () =>
		{
			RemoveClass( "with-hex" );
			FinishTyping();
		};
		_hexField.AddEventListener( "onfocus", edit );
		_hexField.AddEventListener( "onblur", done );
		System.Action submit = () =>
		{
			// In a popover, closing it commits
			var holder = Parent;
			for ( int level = 0; holder is not null && !(holder is SuperuserPopover) && level < SuperuserUiLimits.MostDepth; level++ ) holder = holder.Parent;
			if ( holder is SuperuserPopover popover ) popover.Close();
			else Commit();
		};
		_hexField.AddEventListener( "onsubmit", submit );

		Swatches( SuperuserLocale.Text( "Palette" ), SuperuserColours.Palette() );
		Swatches( SuperuserLocale.Text( "Recent" ), SuperuserColours.Recent() );
		SetHex( _start, false );
	}

	void Swatches( string heading, List<string> colours )
	{
		var group = AddChild<Sandbox.UI.Panel>( "colour-group" );
		group.AddChild( new Sandbox.UI.Label( heading ) ).AddClass( "colour-heading" );
		var row = group.AddChild<Sandbox.UI.Panel>( "colour-swatches" );
		var start = _swatches.Count;
		foreach ( var hex in colours )
		{
			if ( row.ChildrenCount == 9 ) row = group.AddChild<Sandbox.UI.Panel>( "colour-swatches" );
			Swatch( row, hex );
			if ( row.ChildrenCount == 9 ) row.AddClass( "full" );
		}
		if ( _swatches.Count == start ) row.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Colours you pick show here" ) ) ).AddClass( "colour-empty" );
	}

	void Swatch( Sandbox.UI.Panel row, string hex )
	{
		var swatch = row.AddChild( new SuperuserColourSwatch() );
		swatch.Show( hex );
		if ( !swatch.IsValidColour )
		{
			swatch.Delete( true );
			return;
		}
		swatch.AddClass( "colour-swatch" );
		System.Action pick = () => SetHex( swatch.Hex, true );
		swatch.Clicked = pick;
		_swatches.Add( swatch );
	}

	/// <summary>Shows a colour; <paramref name="notify"/> also previews it.</summary>
	public void SetHex( string hex, bool notify )
	{
		var colour = SuperuserColours.Parse( hex );
		if ( !colour.HasValue ) return;

		SetColour( colour.Value, notify, true );
	}

	void SetColour( Color colour, bool notify, bool writeField )
	{
		var hsv = colour.ToHsv();
		// Grey has no hue of its own: keep the strip where it was
		if ( hsv.Saturation > 0.001f && hsv.Value > 0.001f ) _h = hsv.Hue;
		_s = hsv.Saturation;
		_v = hsv.Value;
		Apply( notify, writeField );
	}

	void Apply( bool notify, bool writeField )
	{
		var colour = new ColorHsv( _h, _s, _v, 1f ).ToColor();
		var previous = _hex;
		_hex = SuperuserColours.Hex( colour );
		if ( previous != _hex )
		{
			foreach ( var cell in _swatches )
				if ( cell.Hex == previous || cell.Hex == _hex ) cell.SetClass( "selected", cell.Hex == _hex );
		}

		var hue = new ColorHsv( _h, 1f, 1f, 1f ).ToColor();
		_square.Style.BackgroundColor = hue;
		_squareMark.Style.Left = Sandbox.UI.Length.Percent( _s * 100f );
		_squareMark.Style.Top = Sandbox.UI.Length.Percent( (1f - _v) * 100f );
		_squareMark.Style.BackgroundColor = colour;
		_hueMark.Style.Left = Sandbox.UI.Length.Percent( _h / 360f * 100f );
		_hueMark.Style.BackgroundColor = hue;

		if ( writeField ) WriteHex();

		var changed = Changed;
		if ( notify && changed is not null ) changed( _hex );
	}

	/// <summary>Back to the colour it opened with, previewed.</summary>
	public void Revert()
	{
		SetHex( _start, true );
	}

	/// <summary>Keeps the colour: tells <see cref="Committed"/> and remembers it.</summary>
	public void Commit()
	{
		FinishTyping();
		SuperuserColours.Remember( _hex );
		var committed = Committed;
		if ( committed is not null ) committed( _hex );
	}

	void WriteHex()
	{
		_typedShown = _hex;
		_hexField.Text = _hex;
		_hexField.RemoveClass( "invalid" );
	}

	void FinishTyping()
	{
		TakeTyped();
		if ( _typedShown != _hex ) WriteHex();
	}

	// The hex field's text, once it reads as a colour
	void TakeTyped()
	{
		var typed = _hexField.Text ?? "";
		if ( typed == _typedShown ) return;
		_typedShown = typed;
		var colour = SuperuserColours.Parse( typed );
		_hexField.SetClass( "invalid", !colour.HasValue );
		if ( colour.HasValue ) SetColour( colour.Value, true, false );
	}

	// Claims pointer drags so scrollable ancestors never drag-scroll while picking a colour
	public override bool WantsDrag => true;
	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;

		_dragging = _square.HasHovered ? 1 : _hue.HasHovered ? 2 : 0;
		if ( _dragging != 0 )
		{
			e.StopPropagation();
			Focus();
			SetClass( "hue-focus", _dragging == 2 );
			Drag();
		}
	}

	// Arrow keys fine-tune the last surface pressed. Hue increases to the right, brightness upward.
	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		var x = key == "left" ? -1 : key == "right" ? 1 : 0;
		var y = key == "up" ? -1 : key == "down" ? 1 : 0;
		var hue = HasClass( "hue-focus" );
		var endpoint = hue && (key == "home" || key == "end");
		if ( _hexField.HasFocus || (!endpoint && x == 0 && y == 0) )
		{
			base.OnButtonTyped( e );
			return;
		}
		e.StopPropagation = true;
		var step = e.HasShift ? 10f : 1f;
		if ( endpoint ) _h = key == "home" ? 0f : 359.9f;
		else if ( hue ) _h = (_h + (x - y) * step).Clamp( 0f, 359.9f );
		else
		{
			_s = (_s + x * step * 0.01f).Clamp( 0f, 1f );
			_v = (_v - y * step * 0.01f).Clamp( 0f, 1f );
		}
		Apply( true, true );
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseMove( e );
		if ( _dragging != 0 ) Drag();
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		_dragging = 0;
	}

	void Drag()
	{
		if ( _dragging == 1 )
		{
			var size = _square.Box.Rect.Size;
			if ( size.x <= 0f || size.y <= 0f ) return;
			var at = _square.MousePosition;
			_s = (at.x / size.x).Clamp( 0f, 1f );
			_v = 1f - (at.y / size.y).Clamp( 0f, 1f );
		}
		else
		{
			var width = _hue.Box.Rect.Width;
			if ( width <= 0f ) return;
			_h = (_hue.MousePosition.x / width).Clamp( 0f, 1f ) * 359.9f;
		}
		Apply( true, true );
	}

	public override void Tick()
	{
		base.Tick();
		TakeTyped();
	}
}
