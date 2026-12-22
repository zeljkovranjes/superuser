/// <summary>One retained native control. Literal labels only, no user selectors, command strings or resource paths.</summary>
public sealed class SBGuiWidget : Sandbox.UI.Panel
{
	public SBGuiNode Node;
	public SuperuserTextField Entry;
	public SBWorkbenchControl Studio;
	SBStyledText _styled;
	SBGuiGrip _grip;
	Dictionary<string, string> _paint;
	SBGuiView _view;
	Sandbox.UI.Label _label;
	Sandbox.UI.Panel _fill;
	SBMarkdownPicture _picture;
	string _style, _text;
	int _columns, _follow;
	bool _pressed, _restore, _submitted;
	Vector2 _origin;
	Rect _bounds;
	double _value = -1;
	double _tint = -1;
	bool _hidden, _missing;
	Sandbox.UI.Label _fallback;

	public SBGuiWidget( SBGuiView view, SBGuiNode node )
	{
		_view = view;
		Node = node;
		AddClass( "sgui-" + node.Kind.Substring( 4 ) );
		switch ( node.Kind )
		{
			case "gui.entry": InputField(); break;
			case "gui.styled":
				_styled = AddChild( new SBStyledText() );
				_styled.Style.Set( "padding", "0px" );
				_styled.Style.Set( "overflow", "visible" );
				break;
			case "gui.portrait":
				Style.Set( "background-position", "center" );
				break;
			case "gui.segments": Style.Set( "gap", "2px" ); break;
			case "gui.icon": case "gui.button": case "gui.toggle": case "gui.select": case "gui.text":
				_label = AddChild( new Sandbox.UI.Label() );
				_label.Tokenize = false;
				_label.IsRich = false;
				_label.Style.PointerEvents = PointerEvents.None;
				if ( node.Kind == "gui.icon" ) _label.Style.FontFamily = "Superuser Icons";
				break;
			case "gui.progress": case "gui.slider": _fill = AddChild<Sandbox.UI.Panel>( "sgui-fill" ); break;
			case "gui.scroll": CanDragScroll = false; _follow = node.Bottom ? 2 : 0; break;
			case "gui.ring":
				for ( int i = 0; i < 24; i++ )
				{
					var mark = AddChild<Sandbox.UI.Panel>( "sgui-dot" );
					mark.Style.Left = Length.Percent( 45f + MathF.Sin( i * 0.2617994f ) * 44f );
					mark.Style.Top = Length.Percent( 45f - MathF.Cos( i * 0.2617994f ) * 44f );
				}
				break;
		}
		Pointer();
	}

	void InputField()
	{
		Entry = AddChild( new SuperuserTextField() );
		Entry.Multiline = false;
		Entry.AllowEmojiReplace = false;
		Entry.MaxLength = 1024;
		Entry.Style.FlexGrow = 1;
		foreach ( var child in Entry.Children ) if ( child is Sandbox.UI.Label label ) { label.Tokenize = false; label.IsRich = false; }
		System.Func<string, bool> keys = EntryKey;
		Entry.Keys = keys;
		Entry.RouteLineBreaks = true;
		System.Action submit = Submit;
		System.Action focus = OnEntryFocus;
		System.Action blur = OnEntryBlur;
		Entry.AddEventListener( "onsubmit", submit );
		Entry.AddEventListener( "onfocus", focus );
		Entry.AddEventListener( "onblur", blur );
	}

	void OnEntryFocus()
	{
		if ( !_view.MayType( this ) ) { Entry.Blur(); return; }
		Node.Focused = true;
		_view.Focused( this );
	}

	void OnEntryBlur() { Node.Focused = false; _submitted = false; }

	void Edit()
	{
		if ( !Entry.HasFocus || _submitted || !_view.Interactive ) return;
		if ( !_view.MayType( this ) ) { Entry.Blur(); return; }
		Node.Caret = Entry.CaretPosition;
		if ( Entry.Text == Node.Draft ) return;
		Node.Draft = Entry.Text;
		_view.Mount.Event( "gui.change", Node.Id, Node.Draft );
	}

	bool EntryKey( string key )
	{
		if ( key != "enter" && key != "pad_enter" && key != "shift+enter" ) return false;
		Submit();
		return true;
	}

	void Submit()
	{
		if ( !Entry.HasFocus || _submitted || !_view.Interactive ) return;
		Edit();
		if ( !Entry.HasFocus || !Node.Focused || !_view.MayType( this ) ) return;
		if ( SBGuiPreferences.TryCommand( Entry.Text ) )
		{
			Entry.Text = "";
			Node.Draft = "";
			Entry.Blur();
			_view.Mount.App.Escape();
			return;
		}
		_submitted = _view.Mount.Event( "gui.submit", Node.Id, Entry.Text );
	}

	public void Pointer()
	{
		var kind = Node.Kind;
		var on = _view.Interactive && (Entry is not null || Node.Drag != "" || kind == "gui.button" || kind == "gui.toggle"
			|| kind == "gui.select" || kind == "gui.scroll" || kind == "gui.slider");
		if ( _view.Mount.App.Workbench && (Node.Grip != "" || kind == "gui.field" || kind == "gui.region") ) on = _view.Interactive;
		Style.PointerEvents = on ? PointerEvents.All : PointerEvents.None;
		if ( Entry is null ) return;
		Entry.AcceptsFocus = on;
		Entry.ReadOnly = !on;
		Entry.Style.PointerEvents = on ? PointerEvents.All : PointerEvents.None;
	}

	public void Remember()
	{
		if ( Entry is not null && Entry.HasFocus ) Node.Caret = Entry.CaretPosition;
		if ( Node.Kind != "gui.scroll" ) return;
		Node.Scroll = ScrollOffset.y;
		_restore = true;
		_follow = Node.Bottom && ScrollSize.y - Node.Scroll <= 4f * ScaleToScreen ? 2 : 0;
	}

	void ApplyStyle( string id )
	{
		if ( _style == id ) return;
		if ( !string.IsNullOrEmpty( _style ) ) RemoveClass( "sgui-s-" + _style );
		_style = id;
		if ( id != "" ) AddClass( "sgui-s-" + id );
		if ( _fill is null && Node.Kind != "gui.ring" ) return;
		var css = id == "" ? null : _view.Mount.App.Program.Gui.Styles[id];
		var color = css is not null && css.ContainsKey( "color" ) ? css["color"] : "#ffffff";
		foreach ( var part in Children ) part.Style.Set( "background-color", color );
	}

	public void RestorePaint()
	{
		_paint = null;
		Paint();
	}

	void Paint()
	{
		var next = Node.Inline;
		if ( _paint == next ) return;
		if ( _paint is not null ) foreach ( var key in _paint.Keys )
			if ( next is null || !next.ContainsKey( key ) ) InlineStyle( key, null );
		if ( next is not null ) foreach ( var key in next.Keys )
		{
			if ( _paint is not null && _paint.ContainsKey( key ) && _paint[key] == next[key] ) continue;
			InlineStyle( key, next[key] );
		}
		_paint = next;
		if ( next is not null && next.ContainsKey( "color" ) && (Node.Kind == "gui.progress" || Node.Kind == "gui.ring" || Node.Kind == "gui.segments") )
		{
			var parts = Node.Kind == "gui.progress" ? 1 : Node.Kind == "gui.ring" ? 24 : _columns;
			for ( int i = 0; i < parts; i++ ) GetChild( i, false ).Style.Set( "background-color", next["color"] );
		}
	}

	void InlineStyle( string key, string value )
	{
		// Letters inherit an ellipsis and each run would shorten itself. Styled text is cut at its box instead.
		if ( key == "text-overflow" && _styled is not null ) return;
		SBInlineStyle.Set( Style, key, value );
		var text = key == "text-stroke" || key == "text-shadow" || key == "line-height" || key == "letter-spacing" || key == "text-overflow" || key == "white-space" || key == "overflow";
		// A label that sizes itself to an already shortened text never grows back. Give it the whole box and align inside it.
		if ( key == "text-overflow" && _label is not null ) SBInlineStyle.Set( _label.Style, "width", value is null ? null : "100%" );
		if ( key == "justify-content" && _label is not null && Node.Inline?.ContainsKey( "text-align" ) != true )
			SBInlineStyle.Set( _label.Style, "text-align", value is null ? null : value == "center" ? "center" : value == "flex-end" ? "right" : "left" );
		if ( _label is not null && text ) SBInlineStyle.Set( _label.Style, key, value );
		if ( _styled is not null && (text || key == "font-family" || key == "font-weight" || key == "font-size") ) SBInlineStyle.Set( _styled.Style, key, value );
	}

	void Bind()
	{
		if ( _hidden != Node.Hidden )
		{
			_hidden = Node.Hidden;
			if ( _hidden ) Style.Display = DisplayMode.None;
			else Style.Display = null;
		}
		if ( _tint != Node.Tint )
		{
			_tint = Node.Tint;
			if ( _tint >= 0 )
			{
				var color = new Color( (float)SuperuserPrefixColor.Red( _tint ), (float)SuperuserPrefixColor.Green( _tint ),
					(float)SuperuserPrefixColor.Blue( _tint ), (float)SuperuserPrefixColor.Alpha( _tint ) );
				if ( _fill is not null ) _fill.Style.BackgroundColor = color;
				else if ( Node.Kind == "gui.ring" || Node.Kind == "gui.segments" )
				{
					var total = Node.Kind == "gui.ring" ? 24 : _columns;
					for ( int i = 0; i < total; i++ ) GetChild( i, false ).Style.BackgroundColor = color;
				}
				else Style.FontColor = color;
			}
		}
		if ( _missing != Node.Missing )
		{
			_missing = Node.Missing;
			var count = Node.Kind == "gui.ring" ? 24 : Node.Kind == "gui.segments" ? _columns : 1;
			for ( int i = 0; i < count; i++ ) GetChild( i, false ).Style.Display = _missing ? DisplayMode.None : DisplayMode.Flex;
			if ( _missing && _fallback is null )
			{
				_fallback = AddChild<Sandbox.UI.Label>();
				_fallback.Tokenize = _fallback.IsRich = false;
				_fallback.Style.PointerEvents = PointerEvents.None;
			}
			if ( _fallback is not null ) _fallback.Style.Display = _missing ? DisplayMode.Flex : DisplayMode.None;
		}
		if ( _missing && _fallback.Text != Node.Text ) _fallback.Text = Node.Text;
	}

	public void Apply()
	{
		if ( Node.Kind == "gui.region" || Node.Kind == "gui.field" )
		{
			SBWorkbenchControl.Apply( this, _view );
			return;
		}
		if ( Node.Kind == "gui.chatPreview" && _view.Mount.App.Workbench && _view.Mount.Run.Designs is not null )
			SBChatPreview.Apply( this, _view, _view.Mount.Run.Designs.Draft, Node.Text == "true", Node.Hint );
		if ( Node.Kind == "gui.segments" && _columns != Node.Columns )
		{
			DeleteChildren( true );
			_fallback = null;
			_missing = false;
			_columns = Node.Columns;
			_value = -1;
			_paint = null;
			for ( var i = 0; i < _columns; i++ )
			{
				var cell = AddChild<Sandbox.UI.Panel>();
				cell.Style.FlexGrow = 1;
				cell.Style.Height = Length.Percent( 100 );
				cell.Style.BackgroundColor = Color.White;
				cell.Style.PointerEvents = PointerEvents.None;
			}
		}
		if ( Node.Kind == "gui.segments" && _value != Node.Value )
		{
			_value = Node.Value;
			for ( int i = 0; i < _columns; i++ ) GetChild( i, false ).Style.Opacity = i < Math.Round( _value * _columns ) ? 1f : 0.16f;
		}
		if ( _styled is not null )
		{
			var ink = Node.Hint;
			if ( string.IsNullOrEmpty( ink ) && Node.Inline is not null && Node.Inline.ContainsKey( "color" ) ) ink = Node.Inline["color"];
			_styled.Show( Node.Text, string.IsNullOrEmpty( Node.RankInk ) ? ink : Node.RankInk, ink, Node.Combined );
		}
		ApplyStyle( Node.Animation( RealTime.NowDouble ) );
		if ( _paint != Node.Inline ) _tint = -1;
		Paint();
		Bind();
		if ( _view.Mount.App.Workbench )
		{
			if ( Node.Grip != "" ) _grip ??= new SBGuiGrip( this, _view );
			_grip?.Configure();
			Pointer();
		}
		if ( _label is not null )
		{
			var text = Node.Kind == "gui.icon" ? SuperuserIcons.Glyph( Node.Text ) : Node.Kind == "gui.select" ? Node.Choices[Node.Index]
				: Node.Kind == "gui.toggle" ? Node.Text == "true" ? "On" : "Off" : Node.Text;
			if ( _label.Text != text ) _label.Text = text;
		}
		if ( Entry is not null )
		{
			if ( Entry.Placeholder != Node.Hint )
			{
				Entry.Placeholder = Node.Hint;
				foreach ( var child in Entry.Children )
					if ( child.HasClass( "placeholder" ) ) child.Style.Opacity = 0.75f;
			}
			// Never assign the Text property, even to its current value, during an edit.
			if ( Entry.Text != Node.Text && (!Entry.HasFocus || _submitted) ) Entry.Text = Node.Text;
			_submitted = false;
		}
		if ( Node.Kind == "gui.grid" && _columns != Node.Columns )
		{
			_columns = Node.Columns;
			Style.Set( "grid-template-columns", "repeat(" + _columns + ", 1fr)" );
		}
		if ( _fill is not null )
		{
			var amount = Node.Kind == "gui.progress" ? Node.Value : (Node.Value - Node.Low) / (Node.High - Node.Low);
			if ( _value != amount ) _fill.Style.Width = Length.Percent( (float)amount * 100f );
			_value = amount;
		}
		if ( Node.Kind == "gui.ring" && _value != Node.Value )
		{
			_value = Node.Value;
			for ( int i = 0; i < 24; i++ ) GetChild( i, false ).Style.Opacity = i < Math.Round( _value * 24 ) ? 1f : 0.16f;
		}
		if ( Node.Text != _text ) Media();
	}

	void Media()
	{
		_text = Node.Text;
		if ( Node.Kind == "gui.avatar" ) Style.SetBackgroundImage( "avatar:" + _text );
		else if ( Node.Kind == "gui.portrait" )
		{
			var id = _view.Mount.App.Workbench ? SuperuserHostState.PlayerId( Connection.Local ) : _text;
			if ( SuperuserSteamId.IsValid( id ) ) Style.SetBackgroundImage( "avatar:" + id );
			else Style.Set( "background-image", "none" );
		}
		else if ( Node.Kind == "gui.image" && (_view.Mount.App.Mask & SBGuiGrant.Images) != 0 )
		{
			if ( _picture is not null ) _picture.Delete( true );
			var approved = _view.Mount.App.Program.Gui.Images;
			if ( approved.Contains( _text ) ) _picture = AddChild( new SBMarkdownPicture( _text, approved ) );
		}
		else if ( Node.Kind == "gui.shape" )
		{
			SetClass( "sgui-circle", _text == "circle" );
			SetClass( "sgui-line", _text == "line" );
		}
	}

	public override void Tick()
	{
		base.Tick();
		if ( IsDeleting || _view.Mount.Run.Closed ) return;
		if ( Entry is not null && Entry.HasFocus ) Edit();
		_grip?.Fit();
		if ( Node.Frames is not null ) ApplyStyle( Node.Animation( RealTime.NowDouble ) );
		if ( _follow > 0 ) { TryScrollToBottom(); _follow--; }
		else if ( _restore && ScrollOffset.y != Node.Scroll ) ScrollOffset = new Vector2( ScrollOffset.x, Node.Scroll );
		_restore = false;
	}

	protected override void OnClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnClick( e );
		if ( !_view.Interactive ) return;
		if ( Node.Kind == "gui.button" ) _view.Mount.Event( "gui.click", Node.Id, "" );
		else if ( Node.Kind == "gui.toggle" ) _view.Mount.Event( "gui.change", Node.Id, Node.Text == "true" ? "false" : "true" );
		else if ( Node.Kind == "gui.select" ) _view.Mount.Event( "gui.change", Node.Id, "" + ((Node.Index + 1) % Node.Choices.Length) );
		else return;
		e.StopPropagation();
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( _view.Mount.App.Workbench ) _view.Mount.Run.Settle();
		if ( !_view.Interactive || e.MouseButton != MouseButtons.Left || Node.Drag == "" && Node.Grip == "" && Node.Kind != "gui.slider" ) return;
		e.StopPropagation();
		_pressed = true;
		SetMouseCapture( true );
		if ( Node.Grip != "" ) { _grip.Start(); return; }
		_origin = FindRootPanel().MousePosition;
		_bounds = _view.Box.Rect;
		MoveGrip();
	}

	void MoveGrip()
	{
		if ( !_pressed || !_view.Interactive ) return;
		if ( _grip is not null && _grip.Moving ) { _grip.Move(); return; }
		if ( Node.Kind != "gui.slider" ) _view.Drag( _bounds, FindRootPanel().MousePosition - _origin, Node.Drag == "resize" );
		else
		{
			var ratio = Math.Clamp( MousePosition.x / MathF.Max( 1f, Box.Rect.Width ), 0f, 1f );
			_view.Mount.Event( "gui.change", Node.Id, SuperuserArgumentParser.Format( Node.Low + ratio * (Node.High - Node.Low) ) );
		}
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e ) { base.OnMouseMove( e ); MoveGrip(); }
	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e ) { base.OnMouseUp( e ); MoveGrip(); _grip?.Finish( true ); Release(); }
	public void Release()
	{
		_grip?.Finish( false );
		if ( _pressed ) SetMouseCapture( false );
		_pressed = false;
	}
}
