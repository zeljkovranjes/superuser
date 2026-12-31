/// <summary>A stable slot in a dock group or header. Rebind only changed presentation data.</summary>
public sealed class SBPreviewControl : Sandbox.UI.Panel
{
	SBPreview _owner;
	SBPreviewDraw _bound;
	SuperuserButton _button;
	SuperuserToggle _toggle;
	SuperuserIconButton _icon;
	Sandbox.UI.IconPanel _symbol;
	SuperuserSegmented _segments;
	Sandbox.UI.Label _label, _secondary;
	SuperuserAvatar _avatar;
	Sandbox.UI.Panel _dot;
	SuperuserChip _tag;
	int _options;
	bool _changed;

	public SBPreviewControl( SBPreview owner )
	{
		_owner = owner;
		AddClass( "preview-control" );
	}

	public static Sandbox.UI.Label Literal( Sandbox.UI.Panel parent, string classes )
	{
		var label = SuperuserText.Clip( parent.AddChild( new Sandbox.UI.Label( "", classes ) ) );
		label.Tokenize = false;
		label.IsRich = false;
		return label;
	}

	void Click()
	{
		if ( _bound.Name == "preview.exit" ) { _owner.Exit(); return; }
		var toggle = _bound.Name == "preview.icon" && _bound.Text( 3 ) == "false";
		var fold = _bound.Name == "preview.card" && _bound.Text( 7 ) == "false";
		_owner.Action( _bound.Text( 0 ), toggle || fold ? 1 : 0 );
	}

	void Toggle( bool value )
	{
		_changed = true;
		_owner.Action( _bound.Text( 0 ), value ? 1 : 0 );
	}

	void Pick( string value )
	{
		_changed = true;
		_owner.Action( _bound.Text( 0 ), SuperuserArgumentParser.ReadInteger( value ) );
	}

	// The slot takes keyboard focus, not its icon. Space is reserved for preview.pressed;
	// Enter activates the focused control without also firing the surface shortcut.
	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		var key = e.Button.ToLowerInvariant();
		if ( key != "enter" && key != "pad_enter" ) { base.OnButtonTyped( e ); return; }
		e.StopPropagation = true;
		if ( _bound.Name == "preview.switch" ) _toggle.Flip();
		else if ( _bound.Name == "preview.segments" ) _segments.Set( (((int)_bound.Number( 1 ) + 1) % _options).ToString(), true );
		else Click();
	}

	SuperuserIconButton IconButton( string name, string hint, string shortcut )
	{
		System.Action press = Click;
		var button = AddChild( new SuperuserIconButton( name, hint, shortcut, press ) );
		button.AcceptsFocus = false;
		_owner.HintFor( button );
		return button;
	}

	void Build( SBPreviewDraw draw )
	{
		if ( _bound is not null )
		{
			DeleteChildren( true );
			_button = null;
			_toggle = null;
			_icon = null;
			_symbol = null;
			_segments = null;
			_label = null;
			_secondary = null;
			_avatar = null;
			_dot = null;
			_tag = null;
		}
		AcceptsFocus = draw.Name != "preview.readout";
		SetClass( "preview-readout", draw.Name == "preview.readout" );
		SetClass( "preview-card", draw.Name == "preview.card" );
		SetClass( "superuser-hud-card", draw.Name == "preview.card" );
		switch ( draw.Name )
		{
			case "preview.card":
				_avatar = AddChild( new SuperuserAvatar() );
				var body = AddChild<Sandbox.UI.Panel>( "preview-details" );
				var line = body.AddChild<Sandbox.UI.Panel>( "preview-title" );
				_label = Literal( line, "preview-name" );
				_owner.HintFor( _label );
				_dot = line.AddChild<Sandbox.UI.Panel>( "preview-dot" );
				_tag = SuperuserStatusBadge.Add( line, "", "muted" );
				_secondary = Literal( body, "preview-meta" );
				_icon = IconButton( "chevron-up", "", "" );
				break;
			case "preview.icon":
				_icon = IconButton( "", "", "" );
				break;
			case "preview.exit":
				SuperuserText.Separator( this );
				_icon = IconButton( "close", "", "Esc" );
				_icon.AddClass( "ui-close" );
				break;
			case "preview.button":
				System.Action click = Click;
				_button = AddChild( new SuperuserButton( "", "secondary", click ) );
				_button.AcceptsFocus = false;
				break;
			case "preview.switch":
				_toggle = AddChild( new SuperuserToggle() );
				System.Action<bool> change = Toggle;
				_toggle.Changed = change;
				_label = Literal( this, "preview-caption" );
				break;
			case "preview.readout":
				_label = Literal( this, "preview-value" );
				_secondary = Literal( this, "preview-secondary" );
				break;
			case "preview.segments":
				_segments = AddChild( new SuperuserSegmented() );
				var labels = SBChatText.Clean( draw.Text( 2 ), 256 ).Split( ',' );
				var hints = SBChatText.Clean( draw.Text( 3 ), 768 ).Split( ',' );
				_options = Math.Min( 8, labels.Length );
				for ( int i = 0; i < _options; i++ )
				{
					var label = SBChatText.Clean( labels[i].Trim(), 32 );
					var hint = i < hints.Length ? SBChatText.Clean( hints[i].Trim(), 96 ) : "";
					var cell = _segments.Add( i.ToString(), label, "", hint );
					if ( hint != "" ) _owner.HintFor( cell );
				}
				System.Action<string> pick = Pick;
				_segments.Changed = pick;
				// A repeat click does not raise Changed. Don't leave the segment owning
				// Left/Right as well as delivering those presses to the script.
				System.Action release = _owner.FocusCanvas;
				_segments.AddEventListener( "onclick", release );
				break;
		}
	}

	void Card( SBPreviewDraw draw )
	{
		var collapsed = draw.Text( 7 ) == "true";
		var title = draw.Label( 1 );
		var avatar = draw.Text( 2 );
		var dot = draw.Text( 3 );
		var tag = draw.Label( 4 );
		var detail = draw.Label( 6 );
		_label.Text = title;
		_label.Tooltip = title;
		_label.TooltipClass = "superuser-tooltip";
		_avatar.Show( avatar );
		_avatar.SetClass( "hidden", avatar == "" );
		_dot.SetClass( "hidden", SuperuserPrefixColor.ParseHex( dot ) < 0 );
		_dot.Style.BackgroundColor = SBPreviewInk.Ink( dot );
		_tag.Set( tag, SBPageActions.Tone( draw.Text( 5 ) ) );
		_tag.SetClass( "hidden", collapsed || tag == "" );
		_secondary.Text = detail;
		_secondary.SetClass( "hidden", collapsed || detail == "" );
		_icon.SetIcon( collapsed ? "chevron-down" : "chevron-up" );
		_icon.Rename( SuperuserLocale.Text( collapsed ? "Expand" : "Collapse" ) );
		_icon.SetClass( "hidden", draw.Text( 0 ) == "" );
		AcceptsFocus = draw.Text( 0 ) != "";
		SetClass( "collapsed", collapsed );
	}

	void Icon( SBPreviewDraw draw )
	{
		var name = draw.Text( 1 );
		var symbol = name == "play" ? "play_arrow" : name == "pause" ? "pause" : name == "skip-previous" ? "skip_previous" : name == "skip-next" ? "skip_next" : "";
		if ( symbol != "" )
		{
			_symbol ??= _icon.AddChild( new Sandbox.UI.IconPanel( symbol ) );
			_symbol.AddClass( "preview-symbol" );
			_symbol.Text = symbol;
		}
		else _icon.SetIcon( SuperuserIcons.Glyph( name ) == "" ? "help" : name );
		_icon.SetClass( "symbol", symbol != "" );
		_icon.Rename( draw.Label( 2 ) );
		_icon.Active = draw.Text( 3 ) == "true";
		_icon.SetClass( "preview-primary", draw.Text( 4 ) == "primary" );
		_icon.SetClass( "ui-close", draw.Text( 4 ) == "danger" );
	}

	public void Bind( SBPreviewDraw draw )
	{
		if ( !_changed && draw.Same( _bound ) ) return;
		_changed = false;
		if ( _bound is null || _bound.Name != draw.Name || draw.Name == "preview.segments" && (_bound.Text( 2 ) != draw.Text( 2 ) || _bound.Text( 3 ) != draw.Text( 3 )) ) Build( draw );
		_bound = draw;
		switch ( draw.Name )
		{
			case "preview.card": Card( draw ); break;
			case "preview.icon": Icon( draw ); break;
			case "preview.exit": _icon.Rename( draw.Label( 0 ) ); break;
			case "preview.button": _button.Text = draw.Label( 1 ); break;
			case "preview.switch":
				_label.Text = draw.Label( 1 );
				_toggle.Set( draw.Text( 2 ) == "true", false );
				break;
			case "preview.segments": _segments.Set( draw.Text( 1 ), false ); break;
			case "preview.readout":
				_label.Text = draw.Label( 0 );
				_secondary.Text = draw.Label( 1 );
				_secondary.SetClass( "hidden", _secondary.Text == "" );
				break;
		}
	}
}

/// <summary>Simultaneous samples share a hit target and tooltip, not overlapping mouse handlers.</summary>
public sealed class SBPreviewTick : Sandbox.UI.Panel
{
	List<string> _labels = new List<string>();

	public SBPreviewTick()
	{
		AddClass( "preview-mark" );
		TooltipClass = "superuser-tooltip";
	}

	public void Place( float share )
	{
		_labels.Clear();
		RemoveClass( "hidden" );
		Style.Left = Sandbox.UI.Length.Percent( share * 100f );
	}

	public bool Include( SBPreviewDraw draw )
	{
		var label = draw.Label( 2 );
		if ( _labels.Contains( label ) ) return false;
		var index = _labels.Count;
		_labels.Add( label );
		var color = draw.Text( 1 );
		var band = index == ChildrenCount ? AddChild<Sandbox.UI.Panel>( "preview-band" ) : GetChild( index, false );
		band.SetClass( "ok", color == "success" );
		band.SetClass( "warn", color == "warning" );
		band.SetClass( "error", color == "danger" );
		band.SetClass( "info", color == "info" );
		band.SetClass( "cyan", color == "cyan" );
		band.RemoveClass( "hidden" );
		if ( SuperuserPrefixColor.ParseHex( color ) >= 0 ) band.Style.BackgroundColor = SBPreviewInk.Ink( color );
		else band.Style.BackgroundColor = null;
		return true;
	}

	public void Finish()
	{
		for ( int i = _labels.Count; i < ChildrenCount; i++ ) GetChild( i, false ).AddClass( "hidden" );
		Tooltip = _labels.Count == 1 ? _labels[0] : string.Join( "\n", _labels );
	}
}
