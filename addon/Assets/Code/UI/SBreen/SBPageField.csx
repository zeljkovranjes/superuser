/// <summary>Bindings live only for this page (or this modal). Editing cannot execute a command.</summary>
public sealed class SBPageField : Sandbox.UI.Panel
{
	SBPage _owner;
	Dictionary<string, string> _values;
	SuperuserTextField _entry;
	string _name;
	string _last;

	public void Build( SBPage owner, SBViewWire node, Dictionary<string, string> values, bool preview )
	{
		_owner = owner;
		_values = values;
		AddClass( "sb-field" );
		var title = node.Arg( "label", 0, "" );
		var glide = node.Kind == "ui.glideSelect";
		var native = SBViewWire.Field( node.Kind );
		var choicesField = SBViewWire.Choices( node.Kind );
		_name = node.Arg( "bind", choicesField ? 3 : 2, native ? title.ToLowerInvariant() : node.Arg( "name", 5, node.Arg( "id", 6, title.ToLowerInvariant() ) ) );
		var initial = values.ContainsKey( _name ) ? values[_name] : node.Arg( "value", choicesField ? 2 : node.Kind == "ui.mentionDeck" ? -1 : 1, "" );
		var disabled = node.Arg( "disabled", -1, "" ) == "true";
		if ( title != "" && node.Kind != "ui.bellToggle" ) SuperuserText.Clip( AddChild( new Sandbox.UI.Label( title, "sb-field-label" ) ) );
		if ( node.Kind == "ui.toggle" || node.Kind == "ui.squishSwitch" )
		{
			AddClass( "sb-switch" );
			var toggle = AddChild( new SuperuserToggle() );
			if ( node.Kind == "ui.squishSwitch" ) toggle.Squish();
			toggle.SetClass( "disabled", disabled );
			toggle.AcceptsFocus = !disabled;
			var on = initial == "true" || initial == "1";
			initial = on ? "true" : "false";
			toggle.Set( on, false );
			System.Action<bool> change = flag => { Set( flag ? "true" : "false" ); };
			toggle.Changed = change;
		}
		else if ( node.Kind == "ui.bellToggle" || node.Kind == "ui.pulseHeart" )
		{
			AddClass( "sb-switch" );
			var shape = node.Kind == "ui.bellToggle" ? "bell" : node.Arg( "shape", -1, "" ) == "star" ? "star" : "heart";
			var button = AddChild( new SuperuserReaction() );
			button.Build( shape, initial == "true" || initial == "1", title, node.Arg( "onLabel", -1, "Subscribed" ), (int)node.Number( "count", -1, 0f, 0f, 9999999f ), disabled );
			initial = button.Value ? "true" : "false";
			System.Action<bool> change = flag => Set( flag ? "true" : "false" );
			button.Changed = change;
		}
		else if ( node.Kind == "ui.peekRating" )
		{
			var rating = AddChild( new SuperuserPeekRating() );
			var count = (int)node.Number( "count", -1, 5f, 1f, 10f );
			var start = SuperuserArgumentParser.IsNumber( initial ) ? (int)Math.Clamp( SuperuserArgumentParser.ReadNumber( initial ), 0.0, (double)count ) : 0;
			rating.Build( start, count, node.Arg( "shape", -1, "star" ), node.Arg( "labels", -1, "" ), node.Arg( "allowClear", -1, "true" ) == "true",
				node.Arg( "showTip", -1, "true" ) == "true", node.Arg( "readOnly", -1, "" ) == "true", disabled );
			initial = rating.Value.ToString();
			System.Action<int> change = value => Set( value.ToString() );
			rating.Changed = change;
		}
		else if ( node.Kind == "ui.codeSlots" )
		{
			var slots = AddChild( new SuperuserCodeSlots() );
			slots.Build( initial, (int)node.Number( "length", -1, 6f, 2f, 10f ), node.Arg( "mask", -1, "" ) == "true", disabled );
			initial = slots.Value;
			System.Action<string> change = Set;
			slots.Changed = change;
		}
		else if ( node.Kind == "ui.animatedList" )
		{
			var list = AddChild( new SuperuserAnimatedList() );
			list.Build( node.Arg( "items", 1, "" ), initial, node.Number( "maxHeight", -1, 240f, 80f, 440f ), node.Arg( "selectOnHover", -1, "true" ) == "true",
				node.Arg( "loop", -1, "" ) == "true", node.Arg( "animateOnce", -1, "" ) == "true", disabled );
			initial = list.Value;
			System.Action<string> change = Set;
			list.Changed = change;
		}
		else if ( node.Kind == "ui.jellyRadio" )
		{
			var radio = AddChild( new SuperuserJellyRadio() );
			radio.Build( node.Arg( "options", 1, "" ), initial, disabled );
			initial = radio.Value;
			System.Action<string> change = Set;
			radio.Changed = change;
		}
		else if ( node.Kind == "ui.rubberSegment" )
		{
			var segment = AddChild( new SuperuserSegmented() );
			segment.SetClass( "disabled", disabled );
			segment.AcceptsFocus = !disabled;
			var options = node.Arg( "options", 1, "" ).Split( ',' );
			var matched = false;
			foreach ( var option in options )
			{
				segment.Add( option, option, "", "" );
				if ( option == initial ) matched = true;
			}
			if ( !matched ) initial = options[0];
			segment.Set( initial, false );
			System.Action<string> change = Set;
			segment.Changed = change;
		}
		else if ( node.Kind == "ui.mentionDeck" )
		{
			var deck = AddChild( new SuperuserMentionDeck() );
			deck.Build( node.Arg( "items", 1, "" ), initial, node.Arg( "placeholder", -1, "Add context" ),
				(int)node.Number( "maxItems", -1, 5f, 1f, 16f ), node.Arg( "showType", -1, "true" ) == "true", disabled );
			System.Action<string> changed = Set;
			deck.Changed = changed;
			initial = deck.Value;
		}
		else if ( node.Kind == "ui.scrubField" || node.Kind == "ui.cometDial" )
		{
			var dial = node.Kind == "ui.cometDial";
			var min = node.Number( "min", 3, 0f, -100000f, 100000f );
			var max = MathF.Max( min, node.Number( "max", 4, 100f, -100000f, 100000f ) );
			var step = node.Number( "step", 5, 1f, 0.001f, 200000f );
			var start = SuperuserArgumentParser.IsNumber( initial ) ? (float)SuperuserArgumentParser.ReadNumber( initial ) : dial ? 62f : 24f;
			var unit = node.Arg( "unit", -1, "" );
			if ( unit.Length > 8 ) unit = "";
			System.Action<float> changed = value => Set( SuperuserArgumentParser.Format( Math.Round( (double)value, 3 ) ) );
			if ( dial )
			{
				var control = AddChild( new SuperuserCometDial() );
				control.Build( min, max, step, start, unit, disabled || max == min );
				control.Changed = changed;
				start = control.Value;
			}
			else
			{
				var control = AddChild( new SuperuserScrubField() );
				control.Build( min, max, step, start, unit, disabled || max == min );
				control.Changed = changed;
				start = control.Value;
			}
			initial = SuperuserArgumentParser.Format( Math.Round( (double)start, 3 ) );
		}
		else if ( node.Kind == "ui.wakeSlider" )
		{
			var slider = AddChild( new SuperuserSlider() );
			slider.Min = node.Number( "min", 3, 0f, -100000f, 100000f );
			slider.Max = MathF.Max( slider.Min, node.Number( "max", 4, 100f, -100000f, 100000f ) );
			slider.Step = node.Number( "step", 5, 1f, 0.001f, 200000f );
			slider.Default = SuperuserArgumentParser.IsNumber( initial ) ? (float)SuperuserArgumentParser.ReadNumber( initial ) : 50f;
			var unit = node.Arg( "unit", -1, "" );
			slider.Unit = unit.Length <= 8 ? unit : "";
			slider.SetClass( "disabled", disabled || slider.Min == slider.Max );
			slider.AcceptsFocus = !slider.HasClass( "disabled" );
			var wake = new SuperuserWake();
			wake.Height = node.Number( "height", -1, 56f, 24f, 96f );
			wake.Rest = node.Number( "restHeight", -1, 12f, 1f, wake.Height );
			wake.Reach = node.Number( "reach", -1, 6f, 2f, 16f );
			wake.Sensitivity = node.Number( "sensitivity", -1, 1f, 0.1f, 5f );
			wake.Skew = node.Number( "skew", -1, 0.6f, 0f, 1f );
			wake.Glide = node.Number( "glide", -1, 0.3f, 0.05f, 1f );
			wake.Smoothing = node.Number( "smoothing", -1, 100f, 10f, 500f );
			slider.Wake( wake, (int)node.Number( "bars", -1, 32f, 8f, 48f ), node.Number( "gap", -1, 4f, 0f, 8f ), node.Arg( "showValue", -1, "" ) == "true" );
			initial = slider.WakeText();
			System.Action<float> changed = value => Set( slider.WakeText() );
			slider.Changed = changed;
		}
		else if ( node.Kind == "ui.select" || glide )
		{
			var select = AddChild( new SuperuserDropdown() );
			select.Glide = glide;
			select.SetClass( "disabled", disabled );
			select.PreferAbove = node.Arg( "placement", -1, "" ) == "top";
			var choices = node.Arg( "options", glide ? 1 : 3, "" ).Split( ',' );
			for ( int i = 0; i < choices.Length && i < 64; i++ )
			{
				if ( choices[i] == "" ) continue;
				select.Add( choices[i], choices[i] );
				if ( initial == "" ) initial = choices[i];
			}
			select.Set( initial, false );
			System.Action<string> changed = Set;
			select.Changed = changed;
		}
		else if ( node.Kind == "ui.colorPicker" )
		{
			var colors = AddChild<Sandbox.UI.Panel>( "sb-row sb-colors" );
			var swatch = colors.AddChild( new SuperuserColourSwatch() );
			var palette = SuperuserUiSystem.Current();
			if ( initial == "" && palette is not null ) initial = SuperuserColours.Hex( palette.Aurora.Accent );
			initial = SBTint.Hex( initial );
			swatch.Show( initial );
			System.Action<string> choose = hex =>
			{
				var projected = SBTint.Hex( hex );
				swatch.Show( projected );
				Set( projected );
			};
			if ( !preview )
			{
				System.Action open = () => { SuperuserColourPanel.OpenBelow( swatch, swatch.Hex, choose, choose ); };
				swatch.Clicked = open;
				swatch.EditHex( choose, choose );
			}
			else colors.AddChild( new Sandbox.UI.Label( initial, "sb-field-label" ) );
			foreach ( var token in new[] { "accent", "ok", "info", "warn", "danger" } ) Token( colors, token, choose );
		}
		else
		{
			_entry = SuperuserSearchInput.Plain( this, node.Arg( "placeholder", 4, "" ), "", 512 );
			_entry.ReadOnly = preview;
			_entry.Text = initial;
		}
		_last = initial;
		_values[_name] = initial;
		if ( preview && !native || disabled ) AddClass( "sb-passive" );
	}

	// Read the rendered semantic swatches: the palette stays tied to _tokens.scss, never a second set of hex constants.
	static void Token( Sandbox.UI.Panel parent, string token, System.Action<string> choose )
	{
		SuperuserButton button = null;
		System.Action apply = () =>
		{
			if ( button.ComputedStyle is null ) return;
			Color? color = button.ComputedStyle.FontColor;
			if ( color.HasValue ) choose( SuperuserColours.Hex( color.Value ) );
		};
		button = parent.AddChild( new SuperuserButton( "", "sb-token sb-" + token, apply ) );
		button.Tooltip = token;
	}

	void Set( string value )
	{
		if ( _last == value ) return;
		_last = value;
		_values[_name] = value;
		SBContent.Refresh( _owner, _values );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _entry is not null && _entry.Text != _last ) Set( _entry.Text ?? "" );
	}
}
