/// <summary>All toolbar operations use the editor's remembered selection, including after a picker took focus.</summary>
public sealed class SBStyleInputTools : Sandbox.UI.Panel
{
	SBStyleInput _owner;
	SuperuserButton _solid;
	SuperuserButton _gradient;
	SuperuserButton _letters;
	SuperuserPopover _popup;
	string _color = "#ff0055";
	string[] _stops = new[] { "#ff4d4d", "#f9cb28" };
	string _direction = "right";

	public SBStyleInputTools( SBStyleInput owner )
	{
		_owner = owner;
		AddClass( "style-tools" );
		System.Action rank = () => _owner.InsertColor( "{rank_color}" );
		Tool( "Rank Color", "Use the rank color at the caret or on the selection.", rank );
		System.Action solid = ChooseColor;
		_solid = Tool( "Solid", "Pick a hex color or use the rank color.", solid );
		System.Action gradient = ChooseGradient;
		_gradient = Tool( "Gradient", "Choose two colors and a direction.", gradient );
		Effect( "Rainbow", "rainbow" );
		Effect( "Wave", "wave" );
		Effect( "Glow", "glow" );
		System.Action letters = ChooseLetter;
		_letters = Tool( "Letters", "Select a single letter to style.", letters );
	}

	SuperuserButton Tool( string title, string help, System.Action click )
	{
		var tool = AddChild( new SuperuserButton( SuperuserLocale.Text( title ), "secondary ui-compact", click ) );
		tool.Tooltip = SuperuserLocale.Text( help );
		return tool;
	}

	void Effect( string title, string name )
	{
		System.Action wrap = () => _owner.Insert( "[" + name + "][/]" );
		Tool( title, SBTextEffects.Description( name ), wrap );
	}

	public void Dismiss()
	{
		if ( _popup is null || !_popup.IsOpen ) return;
		_popup.Layer.Closed = null;
		_popup.Close();
	}

	SuperuserPopover OpenTool( SuperuserButton anchor, string kind )
	{
		_owner.HideHints();
		Dismiss();
		_popup = SuperuserPopover.Below( anchor );
		_popup.StyleSheet.Load( SBStyleInput.Sheet );
		_popup.AddClass( kind );
		_popup.Gap = 4f;
		return _popup;
	}

	void ChooseColor()
	{
		var popup = OpenTool( _solid, "colour-popover sb-style-color" );
		var picker = popup.AddChild( new SuperuserColourPanel( _color ) );
		var buttons = popup.AddChild<Sandbox.UI.Panel>( "ui-footer" );
		var rank = false;
		System.Action useRank = () => { rank = true; popup.Close(); };
		System.Action apply = () => popup.Close();
		buttons.AddChild( new SuperuserButton( SuperuserLocale.Text( "Rank Color" ), "secondary", useRank ) );
		buttons.AddChild( new SuperuserButton( SuperuserLocale.Text( "Insert" ), "primary", apply ) );
		System.Action cancel = () => { popup.Layer.Closed = null; };
		popup.Layer.Escaped = cancel;
		System.Action commit = () =>
		{
			if ( rank ) _owner.InsertColor( "{rank_color}" );
			else
			{
				picker.Commit();
				_color = picker.Hex;
				_owner.InsertColor( _color );
			}
		};
		popup.Layer.Closed = commit;
		picker.Focus();
	}

	void ChooseGradient()
	{
		var popup = OpenTool( _gradient, "sb-style-gradient" );
		Stop( popup, 0, "From" );
		Stop( popup, 1, "To" );
		var direction = popup.AddChild( new SuperuserSegmented() );
		direction.AddClass( "rubber" );
		direction.Add( "left", SuperuserLocale.Text( "Left" ), "", "" );
		direction.Add( "right", SuperuserLocale.Text( "Right" ), "", "" );
		direction.Add( "top", SuperuserLocale.Text( "Top" ), "", "" );
		direction.Add( "bottom", SuperuserLocale.Text( "Bottom" ), "", "" );
		direction.Set( _direction, false );
		System.Action apply = () =>
		{
			_direction = direction.Value;
			popup.Close();
			_owner.Insert( "[gradient:" + _stops[0] + ":" + _stops[1] + " dir=" + _direction + " speed=0][/]" );
		};
		popup.AddChild( new SuperuserButton( SuperuserLocale.Text( "Insert gradient" ), "primary", apply ) );
		direction.Focus();
	}

	void Stop( SuperuserPopover popup, int index, string caption )
	{
		var row = popup.AddChild<Sandbox.UI.Panel>( "style-stop" );
		row.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( caption ), "style-caption" ) );
		var swatch = row.AddChild( new SuperuserColourSwatch() );
		var rank = _stops[index] == "{rank_color}";
		swatch.Show( rank ? _owner.RankColor : _stops[index] );
		SuperuserButton inherit = null;
		System.Action<string> choose = hex =>
		{
			_stops[index] = hex;
			inherit.RemoveClass( "using-rank" );
			swatch.Show( hex );
		};
		System.Action pick = () => { SuperuserColourPanel.OpenBelow( swatch, swatch.Hex, null, choose ); };
		swatch.Clicked = pick;
		swatch.EditHex( choose, choose );
		System.Action useRank = () =>
		{
			_stops[index] = "{rank_color}";
			inherit.AddClass( "using-rank" );
			swatch.Show( _owner.RankColor );
		};
		inherit = row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Rank" ), "secondary", useRank ) );
		inherit.SetClass( "using-rank", rank );
	}

	void ChooseLetter()
	{
		var text = _owner.Value;
		var popup = OpenTool( _letters, "sb-style-letters" );
		var title = popup.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Choose a letter, then apply a style." ), "style-tip" ) );
		var strip = popup.AddChild<Sandbox.UI.Panel>( "style-strip superuser-scroll" );
		var line = new SBTextLine( text, _owner.RankColor );
		foreach ( var glyph in line.Glyphs )
		{
			if ( glyph.SourceLength == 0 || glyph.Original.Trim() == "" ) continue;
			Letter( strip, glyph.Original, glyph.SourceStart, glyph.SourceStart + glyph.SourceLength );
		}
		if ( strip.ChildrenCount == 0 ) title.Text = SuperuserLocale.Text( "Type some text first." );
	}

	void Letter( Sandbox.UI.Panel strip, string glyph, int start, int end )
	{
		System.Action select = () =>
		{
			_popup.Close();
			_owner.SelectText( start, end );
		};
		var button = strip.AddChild( new SuperuserButton( glyph, "secondary", select ) );
		foreach ( var child in button.Children ) if ( child is Sandbox.UI.Label label ) label.Tokenize = false;
	}
}
