/// <summary>One retained native control. Literal labels only, no user selectors, command strings or resource paths.</summary>
public sealed class SBGuiWidget : Sandbox.UI.Panel
{
	public SBGuiNode Node;
	public SuperuserTextField Entry;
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

	public SBGuiWidget( SBGuiView view, SBGuiNode node )
	{
		_view = view;
		Node = node;
		AddClass( "sgui-" + node.Kind.Substring( 4 ) );
		switch ( node.Kind )
		{
			case "gui.entry": InputField(); break;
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

	public void Apply()
	{
		ApplyStyle( Node.Animation( RealTime.NowDouble ) );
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
		if ( !_view.Interactive || e.MouseButton != MouseButtons.Left || Node.Drag == "" && Node.Kind != "gui.slider" ) return;
		e.StopPropagation();
		_pressed = true;
		SetMouseCapture( true );
		_origin = FindRootPanel().MousePosition;
		_bounds = _view.Box.Rect;
		MoveGrip();
	}

	void MoveGrip()
	{
		if ( !_pressed || !_view.Interactive ) return;
		if ( Node.Kind != "gui.slider" ) _view.Drag( _bounds, FindRootPanel().MousePosition - _origin, Node.Drag == "resize" );
		else
		{
			var ratio = Math.Clamp( MousePosition.x / MathF.Max( 1f, Box.Rect.Width ), 0f, 1f );
			_view.Mount.Event( "gui.change", Node.Id, SuperuserArgumentParser.Format( Node.Low + ratio * (Node.High - Node.Low) ) );
		}
	}

	protected override void OnMouseMove( Sandbox.UI.MousePanelEvent e ) { base.OnMouseMove( e ); MoveGrip(); }
	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e ) { base.OnMouseUp( e ); Release(); }
	public void Release()
	{
		if ( _pressed ) SetMouseCapture( false );
		_pressed = false;
	}
}
