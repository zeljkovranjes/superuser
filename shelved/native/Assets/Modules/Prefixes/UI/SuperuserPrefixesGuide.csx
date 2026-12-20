/// <summary>Quick start and the effect language's own symbol tables, opened only on request.</summary>
public sealed class SuperuserPrefixesGuide : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _page;
	Sandbox.UI.TextEntry _example;
	bool _resetScroll;
	float _measuredHeight;

	public SuperuserPrefixesGuide()
	{
		StyleSheet.Load( SuperuserPrefixesSection.StyleSheetPath );
		AddClass( "prefixes-guide" );
		var tabs = AddChild( new SuperuserSegmented() );
		tabs.Add( "guide", "Quick start", "", "" );
		tabs.Add( "variables", "Variables", "", "" );
		tabs.Add( "functions", "Functions", "", "" );
		System.Action<string> show = ShowPage;
		tabs.Changed = show;
		_page = AddChild<Sandbox.UI.Panel>( "guide-page superuser-scroll" );
		tabs.Set( "guide", true );
	}

	public override void Tick()
	{
		if ( !_resetScroll ) return;
		// Wrapped text changes the scroll range after first layout. Reset once it settles, not before.
		if ( _page.Box.Rect.Height <= 0f ) return;
		var height = _page.ScrollSize.y;
		if ( _measuredHeight != height )
		{
			_measuredHeight = height;
			return;
		}
		_page.ScrollTo( Vector2.Zero );
		_resetScroll = false;
	}

	void ShowPage( string page )
	{
		_example = null;
		_page.DeleteChildren( true );
		_measuredHeight = -1f;
		_resetScroll = true;
		if ( page == "guide" )
		{
			QuickStart();
			return;
		}

		var symbols = SuperuserPrefixEffectSymbols.All();
		if ( page == "functions" )
		{
			Prose( "Use these expressions after = or inside another function. Match the result to the output: color takes a color, alpha takes a number." );
			Entries( symbols, "function" );
			return;
		}

		Heading( "Inputs (read only)" );
		Entries( symbols, "input" );
		Heading( "Placeholders (read only)" );
		Entries( symbols, "placeholder" );
		Heading( "Outputs (set any of these)" );
		Prose( "Each letter starts unchanged, visible and upright, without bold or extra spacing." );
		Entries( symbols, "output" );
	}

	void QuickStart()
	{
		Prose( "Write one effect for the tag and another for the player name. Your script runs separately for each letter. Read t to animate it." );
		var row = _page.AddChild<Sandbox.UI.Panel>( "guide-copy" );
		row.AddChild( new Sandbox.UI.Label( "Try Aurora" ) ).AddClass( "guide-heading" );
		row.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Press Ctrl+C to copy" ) ) ).AddClass( "guide-prose" );
		System.Action select = SelectExample;
		row.AddChild( new SuperuserIconButton( "copy", "Select the example for copying", "", select ) );
		_example = _page.AddChild( new Sandbox.UI.TextEntry() );
		_example.AddClass( "superuser-field" );
		_example.AddClass( "guide-example" );
		_example.Multiline = true;
		_example.ReadOnly = true;
		_example.Text = SuperuserPrefixEffectPresets.Aurora;
		Prose( "Paste all three lines, or pick Aurora from the editor's list. Violet turns mint and back every 1600 ms. Each letter follows 120 ms later. Lower 0.85 to keep it bold longer." );
		Prose( "Pause to preview. Ctrl+S saves the whole prefix, including the other effect. Give a new prefix an ID first." );
		Heading( "Writing a script" );
		Prose( "One statement per line, or separate them with ;. Names are case-sensitive. Assign a variable before using it. Its value resets for each letter. Use // for comments or wrap them in /* and */." );
		CodeLine( "if i == 0 { bold = true } else { italic = true }\ncolor = ch == \"!\" ? red : palette[i]" );
		Prose( "Use if, else if and else for blocks. For one value, write condition ? yes : no. Use true or false for switches. Put text in double quotes. + also joins text." );
		CodeLine( "+  -  *  /  %     ==  !=  <  <=  >  >=     and  or  not" );
		Prose( "Division by zero gives 0. % gives a nonnegative remainder. List and text indexes start at 0, round down and wrap. Use a nonempty list, for example [red, blue][i]." );
		Heading( "Colors" );
		Prose( "A color alone sets color. Use #rgb, #rrggbb or #rrggbbaa, or one of these names:" );
		var names = new List<string>();
		for ( var index = 0; index < SuperuserPrefixEffectSymbols.ColorCount; index++ ) names.Add( SuperuserPrefixEffectSymbols.ColorName( index ) );
		CodeLine( string.Join( ", ", names ) );
		Prose( $"Set up to {SuperuserPrefixPalette.MaximumColors} comma-separated hex colors in Palette. Leave it blank for red, green, yellow, blue and cyan." );
		Heading( "Limits" );
		Prose( $"Up to {SuperuserPrefixEffectProgram.MaximumSourceLength} characters per script, {SuperuserPrefix.MaximumTagLength} per tag and {SuperuserPrefixEffectChecker.MaximumListItems} items per list. No loops. Keep expressions short: costly effects are refused. If an effect fails while drawing, that part appears plain." );
	}

	void Entries( List<SuperuserPrefixEffectSymbol> symbols, string kind )
	{
		foreach ( var symbol in symbols )
		{
			if ( symbol.Kind != kind ) continue;
			var item = _page.AddChild<Sandbox.UI.Panel>( "guide-item" );
			var sample = kind == "function" || kind == "output" ? symbol.Example : symbol.Name + "    " + symbol.Example;
			item.AddChild( new Sandbox.UI.Label( sample ) ).AddClass( "guide-code" );
			item.AddChild( new Sandbox.UI.Label( symbol.Help ) ).AddClass( "guide-prose" );
		}
	}

	// Scripts can't write the clipboard. Select the complete script for the engine's native Ctrl+C.
	void SelectExample()
	{
		_example.Focus();
		var label = _example.Children.OfType<Sandbox.UI.Label>().FirstOrDefault();
		if ( label is not null ) label.SetSelection( 0, _example.Text.Length );
	}

	void Heading( string text )
	{
		_page.AddChild( new Sandbox.UI.Label( text ) ).AddClass( "guide-heading" );
	}

	void Prose( string text )
	{
		_page.AddChild( new Sandbox.UI.Label( text ) ).AddClass( "guide-prose" );
	}

	void CodeLine( string text )
	{
		_page.AddChild( new Sandbox.UI.Label( text ) ).AddClass( "guide-code" );
	}
}
