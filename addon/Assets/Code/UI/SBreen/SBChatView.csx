/// <summary>Don't start another wheel impulse when history is already at its lower edge.</summary>
public sealed class SBChatHistory : Sandbox.UI.Panel
{
	public override void OnMouseWheel( Vector2 value )
	{
		if ( value.y > 0f && ScrollOffset.y >= ScrollSize.y ) return;
		base.OnMouseWheel( value );
	}
}

/// <summary>Shared declaration renderer. Only a live, selected provider can accept input or send chat.</summary>
public sealed class SBChatView : Sandbox.UI.Panel
{
	int MaxRows => Layout.Surface.Enabled ? 100 : 50;
	int MaxElements => Layout.Surface.Enabled ? 10240 : 1024;
	int _elements;
	Sandbox.UI.Panel _frame;
	Sandbox.UI.Panel _messages;
	Sandbox.UI.Panel _header;
	Sandbox.UI.Panel _bar;
	Sandbox.UI.Panel _quoteBar;
	Sandbox.UI.Label _excerpt;
	SBChatRow _quote;
	SuperuserSegmented _tabs;
	SuperuserButton _switch;
	SuperuserButton _jump;
	SuperuserIconButton _mutedList;
	Sandbox.UI.Label _lock;
	Sandbox.UI.Label _hint;
	Sandbox.UI.Label _count;
	Sandbox.UI.Label _content;
	float _entryHeight;
	bool _trayFocused;
	SBChatCompletion _completion;
	SBChatTray _tray;
	List<SBChatRow> _rows = new List<SBChatRow>();
	Dictionary<string, string> _ignored = new Dictionary<string, string>();
	Dictionary<string, string> _prefixes;
	List<string> _options;
	string _channel = "";
	string _copy = "";
	string _reason = "";
	int _limit;
	int _length = -1;
	int _unread;
	// Column rows measure before arranging. Follow through the additional layout pass.
	int FollowFrames => Layout.Surface.Columns ? 3 : 2;
	int _jumpFrames;
	float _focusUntil;
	bool _openingEnter;
	float _cancelledAt = -1f;
	float _nextFade;
	float _width;
	float _height;
	bool _tabsVisible;
	Sandbox.UI.Panel _outside;
	public SBChatScreen ScreenOwner;
	public bool Dragging;
	public bool Typing { get; private set; }
	float _closedAt = -1f;
	public bool JustClosed => _closedAt == RealTime.Now;
	public bool Previewing { get; private set; }
	public bool Expanded => Typing || Previewing && !HasClass( "idle" );
	Dictionary<int, SBChatColumns> _tracks;
	public int VisibleParts { get; private set; }
	float _soundAt;
	Sandbox.UI.Panel _anchor;
	float _anchorTop;
	int _anchorFrames;
	SBView _spec;
	bool HasTheme => !Previewing && Layout.Surface.Enabled;
	public bool PlainLook { get; private set; }
	string _sending = "";
	string _missingChannel = "";
	string _missingPrefix = "";

	public SBChatColumns Tracks( int width, bool reverse, int mask )
	{
		_tracks ??= new Dictionary<int, SBChatColumns>();
		var key = reverse ? mask + 64 : mask;
		if ( !_tracks.ContainsKey( key ) || _tracks[key].Available != width )
			_tracks[key] = new SBChatColumns( Layout, width, reverse, mask );
		return _tracks[key];
	}
	public bool Muted { get; private set; }
	public SBChatLayout Layout { get; private set; }
	public SuperuserTextField Entry { get; private set; }
	public bool Configured => Layout is not null;
	public SuperuserHost Host { get; private set; }

	public SBChatView()
	{
		StyleSheet.Load( "/Code/UI/SBreen/SBChat.scss" );
		AddClass( "sb-chat" );
		Style.PointerEvents = Sandbox.UI.PointerEvents.None;
	}

	public static void Preview( Sandbox.UI.Panel parent, SBView spec )
	{
		var view = parent.AddChild( new SBChatView() );
		var routes = new Dictionary<string, string>();
		var tabs = new SBChatLayout( spec ).Tabs;
		foreach ( var token in tabs.Split( ',' ) )
		{
			var name = token.Trim();
			if ( SBChatText.Channel( name ) && name != "true" && name != "false" && routes.Count < 4 ) routes[name] = "";
		}
		view.Configure( spec, routes, true );
		view.Line( "", "", "", "", SBChatText.Plain( SuperuserLocale.Text( "A player joined the game." ) ) );
		var line = SBChatText.Plain( SuperuserLocale.Text( "Welcome to the server!" ) );
		var colors = new Dictionary<string, SBValue>();
		colors["color"] = new SBValue( "string", SBChatLayout.Color( view.Layout.Border ) ? view.Layout.Border : "accent" );
		line.Items.Insert( 0, SBChatText.Segment( "badge", "Admin", colors ) );
		line.Items.Insert( 0, SBChatText.Segment( "timestamp", "09:41", null ) );
		view.Line( SuperuserHostState.PlayerId( Connection.Local ) ?? "", "Alex", "", "", line );
	}

	string RouteDraft( Dictionary<string, string> routes, bool designed )
	{
		var draft = Entry is null ? "" : Entry.Text;
		if ( !designed ) _missingChannel = "";
		if ( _channel != "" && (!routes.ContainsKey( _channel ) || _prefixes[_channel] != routes[_channel]) )
		{
			// Keep an open private draft addressable, never as unqualified public text.
			if ( designed && draft != "" )
			{
				_missingChannel = _channel;
				_missingPrefix = _prefixes[_channel];
				draft = _missingPrefix + " " + draft;
			}
			_channel = "";
			Entry.ClearHistory();
			Quote( null );
			if ( !designed ) { draft = ""; Dismiss(); }
		}
		if ( _missingChannel != "" && routes.ContainsKey( _missingChannel ) && routes[_missingChannel] == _missingPrefix )
		{
			if ( draft.StartsWith( _missingPrefix + " " ) )
			{
				_channel = _missingChannel;
				draft = draft.Substring( 2 );
			}
			_missingChannel = "";
		}
		_prefixes = routes;
		return draft;
	}

	// Access changes only affect tabs, the input switch and filtering. Keep the native rows and their media.
	public void Routes( Dictionary<string, string> routes )
	{
		if ( !Layout.Surface.Enabled ) { Configure( _spec, routes, Previewing ); return; }
		var draft = RouteDraft( routes, true );
		_header.Delete( true );
		_switch.Delete( true );
		BuildTabs();
		SBChatPaint.Apply( _header, Layout.Surface, SBChatSurface.Header );
		_frame.SetChildIndex( _header, 1 );
		BuildSwitch();
		_bar.SetChildIndex( _switch, 0 );
		Pick( _channel );
		if ( Entry.Text != draft ) Entry.Text = draft;
		if ( _missingChannel != "" ) Hint( SuperuserLocale.Text( "That channel is unavailable. Your message has not been sent." ) );
	}

	public void Configure( SBView spec, Dictionary<string, string> routes, bool preview, bool expanded = true )
	{
		var caret = Entry is null ? 0 : Entry.CaretPosition;
		var designed = spec.Args.ContainsKey( "surface" );
		var draft = RouteDraft( routes, designed );
		CloseTools();
		if ( Typing )
		{
			ReleasePointer();
			BindOutside();
		}
		DeleteChildren( true );
		_copy = "";
		Dragging = false;
		Previewing = preview;
		_spec = spec;
		PlainLook = !preview && designed && SuperuserUiMemory.GetFlag( "chat/default-look", false );
		Layout = new SBChatLayout( PlainLook ? SBChatLayout.DefaultLook( spec ) : spec );
		VisibleParts = 0;
		_tracks?.Clear();
		_anchor = null;
		var design = Layout.Surface;
		var tint = Layout.Background;
		if ( preview && !design.Enabled )
		{
			if ( Layout.Border.StartsWith( "#" ) ) Layout.Border = SBTint.Hex( Layout.Border );
			if ( tint != "glass" && tint != "transparent" && tint != "matte" ) Layout.Background = "matte";
		}
		else if ( !preview ) Host = SuperuserHost.Find( ScreenOwner.Scene );
		SetClass( "preview", preview );
		SetClass( "hud", !preview );
		SetClass( "open", preview ? expanded : Typing );
		SetClass( "idle", preview ? !expanded : !Typing );
		SetClass( "platform", Layout.PlatformAnchor );
		SetClass( "docked", Layout.PlatformAnchor && (!design.Enabled ? !preview : design.Get( "position" ) == "Platform") );
		SetClass( "from-top", design.NewestFirst );
		SetClass( "designed", design.Enabled );
		Style.Width = Sandbox.UI.Length.Pixels( Layout.Width );
		Style.MaxWidth = Sandbox.UI.Length.Percent( preview || Layout.PlatformAnchor ? 100 : SBChatLayout.ScreenPercent );
		Style.Height = Sandbox.UI.Length.Pixels( Layout.Height );
		Style.MaxHeight = preview ? Sandbox.UI.Length.Pixels( SBChatLayout.MaxPanelHeight ) : Sandbox.UI.Length.Percent( SBChatLayout.ScreenPercent );
		if ( !preview ) SBChatGrip.Restore( this, false );
		_frame = AddChild<Sandbox.UI.Panel>( "sb-chat-frame" );
		_frame.Style.Set( "border-radius", Layout.Radius + "px" );
		var backdrop = _frame.AddChild<Sandbox.UI.Panel>( "sb-chat-backdrop" );
		backdrop.Style.Set( "border-radius", Layout.Radius + "px" );
		if ( Layout.Border == "none" ) backdrop.Style.BorderWidth = Sandbox.UI.Length.Pixels( 0f );
		else if ( Layout.Border.StartsWith( "#" ) ) backdrop.Style.BorderColor = SuperuserColours.Parse( Layout.Border );
		else if ( Layout.Border != "" ) backdrop.AddClass( "chat-border-" + Layout.Border );
		backdrop.Style.Opacity = Layout.Opacity;
		var surface = Layout.Background;
		if ( surface == "glass" || surface == "transparent" ) backdrop.AddClass( surface );
		else if ( surface.StartsWith( "rgba(" ) ) backdrop.Style.BackgroundColor = SuperuserColours.Parse( surface );
		else if ( surface != "matte" ) SBChatRow.Tint( backdrop, surface, true );
		if ( preview && !design.Enabled && (tint.StartsWith( "#" ) || tint.StartsWith( "rgba(" )) ) backdrop.Style.BackgroundColor = SBTint.Ink( tint ).WithAlpha( 0.12f );
		SBChatPaint.Apply( backdrop, design, SBChatSurface.Panel );
		if ( design.Enabled )
		{
			var key = SBChatSurface.Key( SBChatSurface.Panel );
			var padding = design.Number( key + "padding", -1, -1, 20 );
			var space = design.Number( key + "space", -1, -1, 20 );
			if ( padding >= 0 ) _frame.Style.Set( "padding", padding + "px" );
			if ( space >= 0 ) _frame.Style.Set( "gap", space + "px" );
		}
		BuildTabs();
		_messages = _frame.AddChild<SBChatHistory>( "sb-chat-messages superuser-scroll" );
		_messages.CanDragScroll = false;
		_messages.Style.RowGap = Sandbox.UI.Length.Pixels( Layout.Spacing );
		SBChatPaint.Apply( _header, design, SBChatSurface.Header );
		SBChatPaint.Apply( _messages, design, SBChatSurface.List );
		SBChatPaint.Apply( _messages, design, SBChatSurface.Scroll );
		if ( !design.NewestFirst && !HasClass( "docked" ) ) _messages.AddChild<Sandbox.UI.Panel>( "sb-chat-space" );
		BuildInput( draft );
		if ( design.Get( "inputSide" ) == "Above" ) _frame.SetChildIndex( _messages, _frame.ChildrenCount - 1 );
		if ( Typing ) Entry.CaretPosition = Math.Min( caret, draft.Length );
		if ( Layout.Movable && !preview ) _frame.AddChild( new SBChatGrip( this, true ) );
		_elements = 0;
		if ( !designed ) for ( int i = _rows.Count - 1; i >= 0; i-- )
		{
			var channel = _rows[i].Channel;
			if ( channel != "" && channel != "private" && !routes.ContainsKey( channel ) ) _rows.RemoveAt( i );
		}
		foreach ( var row in _rows )
		{
			row.Draw( this, _messages, Layout );
			_elements += row.Cost;
		}
		TrimRows( false );
		Pick( _channel );
		ApplyLock();
		if ( _missingChannel != "" ) Hint( SuperuserLocale.Text( "That channel is unavailable. Your message has not been sent." ) );
	}

	void BuildTabs()
	{
		_header = _frame.AddChild<Sandbox.UI.Panel>( "sb-chat-header" );
		var nav = _header.AddChild<Sandbox.UI.Panel>( "ui-nav sb-chat-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Add( "", SuperuserLocale.Text( "All" ), "", "" );
		_options = new List<string> { "" };
		_tabsVisible = false;
		var visible = Layout.Tabs.Replace( " ", "" ).Split( ',' ).ToList();
		foreach ( var channel in _prefixes.Keys )
		{
			_options.Add( channel );
			if ( Layout.Tabs == "true" || visible.Contains( channel ) )
			{
				_tabs.Add( channel, TitleOf( channel ), "", "" );
				_tabsVisible = true;
			}
		}
		nav.SetClass( "hidden", !_tabsVisible );
		if ( !Previewing )
		{
			System.Action<string> pick = Pick;
			_tabs.Changed = pick;
		}
		else _tabs.AcceptsFocus = false;
		if ( Layout.Movable ) _header.AddChild( new SBChatGrip( this, false ) );
		System.Action list = IgnoredList;
		_mutedList = _header.AddChild( new SuperuserIconButton( "mic-off", SuperuserLocale.Text( "Muted players" ), "", list ) );
		UpdateHeader();
	}

	void UpdateHeader()
	{
		_mutedList.SetClass( "hidden", _ignored.Count == 0 );
		_mutedList.AcceptsFocus = false;
		_header.SetClass( "hidden", !Layout.Movable && !_tabsVisible && _ignored.Count == 0 );
	}

	void BuildSwitch()
	{
		System.Action cycle = Cycle;
		var canCycle = !Previewing && _options.Count > 1;
		_switch = SuperuserTagPill.Add( _bar, "", "config", canCycle ? cycle : null );
		_switch.AcceptsFocus = canCycle;
		_switch.SetClass( "single", _options.Count == 1 );
		_switch.SetClass( "hidden", !Layout.Switcher || !Layout.PlatformAnchor && _options.Count < 2 );
	}

	void BuildInput( string draft )
	{
		System.Action jump = JumpToLatest;
		_jump = _frame.AddChild( new SuperuserButton( "", "", jump ) );
		_jump.AddClass( "sb-chat-jump hidden" );
		_jump.AcceptsFocus = false;
		_hint = _frame.AddChild( new Sandbox.UI.Label( "", "sb-chat-hint hidden" ) );
		_hint.IsRich = false;
		_hint.Tokenize = false;
		_lock = _frame.AddChild( new Sandbox.UI.Label( "", "sb-chat-lock hidden" ) );
		_lock.IsRich = false;
		_lock.Tokenize = false;
		_quoteBar = _frame.AddChild<Sandbox.UI.Panel>( "sb-chat-quote sb-chat-quote-preview" );
		SuperuserIcons.Add( _quoteBar, "reply" );
		_excerpt = SuperuserText.Clip( _quoteBar.AddChild( new Sandbox.UI.Label( "", "quote-excerpt" ) ) );
		_excerpt.Tokenize = false;
		_excerpt.IsRich = false;
		System.Action remove = () => { Quote( null ); FocusInput(); };
		_quoteBar.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Remove quote" ), "", remove ) ).AcceptsFocus = false;
		_bar = _frame.AddChild<Sandbox.UI.Panel>( Layout.PlatformAnchor ? "sb-chat-input" : "sb-chat-input superuser-search-field" );
		BuildSwitch();
		var field = Layout.PlatformAnchor ? _bar.AddChild<Sandbox.UI.Panel>( "sb-chat-field superuser-search-field" ) : _bar;
		Entry = field.AddChild( new SuperuserTextField() );
		Entry.HistoryMaxItems = MaxRows;
		Entry.AddClass( "superuser-search sb-chat-entry" );
		Entry.AllowEmojiReplace = false;
		Entry.Multiline = true;
		Entry.RouteLineBreaks = true;
		_entryHeight = 0f;
		_content = null;
		foreach ( var child in Entry.Children )
		{
			if ( child is Sandbox.UI.Label label && label.HasClass( "content-label" ) )
			{
				label.IsRich = false;
				label.Tokenize = false;
				_content = label;
				break;
			}
		}
		Entry.Placeholder = Layout.Placeholder;
		Entry.MaxLength = Sandbox.Platform.Chat.MaxMessageLength;
		Entry.Text = draft;
		_count = field.AddChild( new Sandbox.UI.Label( "", "sb-chat-counter" ) );
		_count.SetClass( "hidden", !Layout.Counter );
		Quote( Layout.Rich ? _quote : null );
		_tray = new SBChatTray( this, field );
		var design = Layout.Surface;
		SBChatPaint.Apply( field, design, SBChatSurface.Input );
		SBChatPaint.Apply( _jump, design, SBChatSurface.Unread );
		if ( design.Show( SBChatSurface.Send, true, false, false, false, false ) )
		{
			System.Action send = Submit;
			var button = _bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Send" ), "sb-chat-send", send ) );
			button.AcceptsFocus = !Previewing;
			SBChatPaint.Apply( button, design, SBChatSurface.Send );
		}
		if ( Previewing ) return;
		_completion = new SBChatCompletion( this );
		System.Func<string, bool> key = Key;
		Entry.Keys = key;
		System.Action submit = Submit;
		System.Action cancel = CancelInput;
		Entry.AddEventListener( "onsubmit", submit );
		Entry.AddEventListener( "oncancel", cancel );
	}

	static string TitleOf( string name ) => name == "" ? SuperuserLocale.Text( "All" ) : name.Substring( 0, 1 ).ToUpperInvariant() + name.Substring( 1 );

	public void Quote( SBChatRow source )
	{
		if ( source is not null && (Muted || !Typing || !Layout.Rich || _channel != "" || string.IsNullOrEmpty( source.QuoteId )) ) return;
		_quote = source;
		_excerpt.Text = source is null ? "" : SBChatText.QuoteExcerpt( source.Name, SBChatText.Body( source.Segments ) );
		_quoteBar.SetClass( "hidden", source is null );
		_length = -1;
		if ( source is not null ) FocusInput();
		else if ( _copy == "" ) Hint( "" );
		Counter();
	}

	void Pick( string channel )
	{
		if ( channel != _channel )
		{
			Quote( null );
			Entry.ClearHistory();
		}
		_channel = channel;
		_tabs.Set( channel, false );
		_switch.Text = Layout.PlatformAnchor && channel == "" ? SuperuserLocale.Text( "Say" ) : TitleOf( channel );
		_limit = Sandbox.Platform.Chat.MaxMessageLength - (channel == "" ? 0 : 2);
		Entry.MaxLength = _limit;
		_length = -1;
		Counter();
		RefreshRows();
		JumpToLatest();
		FocusInput();
	}

	void ToggleLook()
	{
		if ( !HasTheme ) return;
		SuperuserUiMemory.SetFlag( "chat/default-look", !PlainLook );
		SuperuserUiMemory.Flush( true );
		Configure( _spec, _prefixes, false );
		FocusInput();
	}

	public void LookAction( SuperuserContextMenu menu )
	{
		if ( !HasTheme ) return;
		System.Action toggle = ToggleLook;
		menu.Add( "reset", PlainLook ? SuperuserLocale.Text( "Use server chat look" ) : SuperuserLocale.Text( "Use default chat look" ), "F8", true, "", toggle );
	}

	protected override void OnRightClick( Sandbox.UI.MousePanelEvent e )
	{
		base.OnRightClick( e );
		if ( !Typing || !HasTheme ) return;
		e.StopPropagation();
		LookAction( SuperuserContextMenu.OpenAt( this, Mouse.Position ) );
	}

	void Cycle()
	{
		Pick( _options[(_options.IndexOf( _channel ) + 1) % _options.Count] );
	}

	bool Key( string key )
	{
		if ( key == "escape" ) { CancelInput(); return true; }
		if ( key == "f8" && HasTheme && Typing && ScreenOwner is not null && !ScreenOwner.Busy() ) { ToggleLook(); return true; }
		if ( !Typing || Muted ) return true;
		if ( !_tray.ContainsFocus() && _completion.Key( key ) ) return true;
		if ( key == "shift+enter" )
		{
			if ( FitsLines( Entry.Text ?? "", 4 ) ) Insert( "\n" );
			else Hint( SuperuserLocale.Text( "Use up to six lines per message." ) );
			return true;
		}
		if ( key == "tab" && _options.Count > 1 ) { Cycle(); return true; }
		if ( key != "enter" && key != "pad_enter" ) return false;
		Submit();
		return true;
	}

	// The same Escape may arrive through the stage, TextEntry key and cancel callback.
	public void CancelInput()
	{
		if ( !Typing || _cancelledAt == RealTime.Now ) return;
		_cancelledAt = RealTime.Now;
		SuperuserEscape.Take();
		Input.EscapePressed = false;
		if ( SuperuserLayer.CloseTop( Parent ) || !_tray.ContainsFocus() && _completion.Key( "escape" ) || _tray.Cancel() ) { FocusInput(); return; }
		Dismiss();
	}

	void Submit()
	{
		if ( !Typing || Muted ) return;
		var text = (Entry.Text ?? "").Trim();
		if ( _openingEnter || text == "" && RealTime.Now < _focusUntil ) return;
		if ( text != "" )
		{
			if ( !SendLine( text ) ) return;
			if ( SBChatText.CanQuote( text ) ) Entry.AddToHistory( text );
		}
		Dismiss();
	}

	static bool FitsLines( string text, int remaining )
	{
		foreach ( var c in text ) if ( c == '\n' && --remaining < 0 ) return false;
		return true;
	}

	public void Rejected( string text )
	{
		if ( text == "" || Muted ) return;
		if ( !Typing ) Begin();
		var immediate = _sending == text;
		if ( immediate ) _sending = "";
		if ( immediate || Entry.Text == "" )
		{
			Pick( "" );
			Entry.Text = text;
			Entry.CaretPosition = Entry.Text.Length;
		}
		else Entry.AddToHistory( text );
		Hint( SuperuserLocale.Text( "That channel is unavailable. Check the shortcut before sending." ) );
	}

	bool SendLine( string text )
	{
		if ( Muted || Previewing || ScreenOwner is null || ScreenOwner.Busy() ) return false;
		if ( _missingChannel != "" && text.StartsWith( _missingPrefix ) )
		{
			Hint( SuperuserLocale.Text( "That channel is unavailable. Remove its shortcut to send elsewhere." ) );
			return false;
		}
		if ( _quote is not null )
		{
			if ( !SBChatText.CanQuote( text ) )
			{
				Hint( SuperuserLocale.Text( "Remove the quote before using a command or channel prefix." ) );
				return false;
			}
			text = SBChatQuotes.Marker + _quote.QuoteId + " " + text;
		}
		if ( !FitsLines( text, 5 ) ) { Hint( SuperuserLocale.Text( "Use up to six lines per message." ) ); return false; }
		if ( text.Length > SBChatText.MaxText ) { Hint( SuperuserLocale.Text( "Shorten your message before sending." ) ); return false; }
		text = SBChatText.Message( text, SBChatText.MaxText );
		if ( text == "" ) return false;
		if ( _channel != "" && !SBChatText.Command( text ) ) text = _prefixes[_channel] + " " + text;
		var wire = Layout.Rich ? SBChatText.ForRelay( text ) : text.Replace( '\n', ' ' );
		if ( wire.Length > Sandbox.Platform.Chat.MaxMessageLength ) { Hint( SuperuserLocale.Text( "Shorten your message before sending." ) ); return false; }
		// A listen host can reject synchronously before Submit dismisses the entry.
		_sending = text;
		Sandbox.Platform.Chat.Say( wire );
		var accepted = _sending != "";
		_sending = "";
		return accepted;
	}

	public void Reaction( string text )
	{
		if ( !string.IsNullOrWhiteSpace( text ) ) SendLine( text.Trim() );
	}

	public void Insert( string text )
	{
		if ( !Typing || Muted || string.IsNullOrEmpty( text ) ) return;
		FocusInput();
		Entry.InsertText( text );
	}

	public bool CanOpen() => !Typing && !Previewing && ScreenOwner is not null && !ScreenOwner.Busy();

	public void FocusInput()
	{
		if ( !Typing ) return;
		_focusUntil = RealTime.Now + 0.15f;
		if ( Muted ) Focus();
		else Entry.Focus();
	}

	void BindOutside()
	{
		// Only a press outside the composer closes chat. Focus changes when opening a
		// menu, dragging a scrollbar or moving to the emoji search are not dismissals.
		_outside = Parent.AddChild<Sandbox.UI.Panel>( "sb-chat-outside" );
		_outside.Style.Position = Sandbox.UI.PositionMode.Absolute;
		_outside.Style.Width = Sandbox.UI.Length.Percent( 100f );
		_outside.Style.Height = Sandbox.UI.Length.Percent( 100f );
		_outside.Style.PointerEvents = Sandbox.UI.PointerEvents.All;
		Parent.SetChildIndex( _outside, 0 );
		System.Action dismiss = Dismiss;
		_outside.AddEventListener( "onmousedown", dismiss );
	}

	public void Begin()
	{
		if ( !CanOpen() ) return;
		_tray.Close();
		BindOutside();
		Typing = true;
		_openingEnter = Input.Keyboard.Down( "enter" ) || Input.Keyboard.Down( "pad_enter" );
		AcceptsFocus = true;
		Style.PointerEvents = Sandbox.UI.PointerEvents.All;
		RemoveClass( "idle" );
		AddClass( "open" );
		RefreshRows();
		JumpToLatest();
		FocusInput();
	}

	void CloseTools()
	{
		if ( _completion is not null ) _completion.Close();
		if ( _tray is not null ) _tray.Close();
		if ( Typing && Parent is not null ) SuperuserLayer.CloseTop( Parent );
	}

	void ReleasePointer()
	{
		if ( _outside is not null && _outside.IsValid() ) _outside.Delete( true );
		_outside = null;
		if ( Dragging )
		{
			foreach ( var child in Descendants )
				if ( child is SBChatGrip grip ) grip.CancelDrag();
		}
		Dragging = false;
	}

	public void Dismiss()
	{
		if ( !Typing ) return;
		ReleasePointer();
		CloseTools();
		Typing = false;
		_closedAt = RealTime.Now;
		_missingChannel = "";
		Input.ReleaseAction( "chat" );
		Entry.Blur();
		Entry.Text = "";
		Entry.ClearUndoHistory();
		Quote( null );
		_copy = "";
		Hint( "" );
		if ( HasFocus ) Blur();
		AcceptsFocus = false;
		Style.PointerEvents = Sandbox.UI.PointerEvents.None;
		RemoveClass( "open" );
		AddClass( "idle" );
		RefreshRows();
		JumpToLatest();
	}

	public void SetMuted( bool muted, string reason )
	{
		if ( Muted == muted && _reason == reason ) return;
		Muted = muted;
		_reason = reason;
		if ( Entry is not null ) ApplyLock();
	}

	void ApplyLock()
	{
		if ( Muted )
		{
			CloseTools();
			Entry.Blur();
			Entry.Text = "";
			Quote( null );
			_copy = "";
			Hint( "" );
			_lock.Text = SBChatText.Muted( _reason );
		}
		Entry.AcceptsFocus = !Previewing && !Muted;
		Entry.ReadOnly = Muted || Previewing;
		_bar.SetClass( "hidden", Muted );
		_lock.SetClass( "hidden", !Muted );
		FocusInput();
	}

	public void Hint( string text )
	{
		if ( _copy != "" ) return;
		_hint.Text = text;
		_hint.SetClass( "hidden", text == "" );
	}

	// Breen exposes the focused panel's Copy event, not a direct write to the OS clipboard.
	public void SelectCopy( string text )
	{
		if ( !Typing ) return;
		_copy = text;
		_focusUntil = RealTime.Now + 0.15f;
		_hint.Text = "Ctrl+C: " + text;
		_hint.RemoveClass( "hidden" );
		Focus();
	}

	public override string GetClipboardValue( bool cut ) => Typing && HasFocus ? _copy : "";

	public Connection Mention( string text, int start ) => _completion is null ? null : _completion.Mention( text, start );
	public int MentionLength( string text, int start ) => _completion.MentionLength( text, start );

	public void PlayerMenu( string sender, string name )
	{
		if ( !Typing || !SuperuserSteamId.IsValid( sender ) ) return;
		var menu = SuperuserContextMenu.OpenAt( this, Mouse.Position );
		var heading = menu.AddChild<Sandbox.UI.Panel>( "context-player" );
		heading.AddChild( new SuperuserAvatar() ).Show( sender );
		var title = heading.AddChild( new Sandbox.UI.Label( "", "player-name" ) );
		title.IsRich = false;
		title.Tokenize = false;
		title.Text = name;
		var mention = "@" + name;
		if ( SuperuserHostState.PlayerId( Mention( mention, 0 ) ) != sender || MentionLength( mention, 0 ) != mention.Length ) mention = "@" + sender;
		System.Action insert = () => { Insert( mention + " " ); };
		System.Action copy = () => { SelectCopy( sender ); };
		System.Action profile = () => { Game.Overlay.OpenUrl( "https://steamcommunity.com/profiles/" + sender ); };
		menu.Add( "reply", SuperuserLocale.Text( "Mention" ), "", !Muted, "", insert );
		menu.Add( "copy", SuperuserLocale.Text( "Copy SteamID" ), "Ctrl+C", true, "", copy );
		if ( sender != SuperuserHostState.PlayerId( Connection.Local ) )
		{
			System.Action toggle = () => { ToggleIgnore( sender, name ); };
			menu.Add( "mic-off", SuperuserLocale.Text( _ignored.ContainsKey( sender ) ? "Unmute chat" : "Mute chat for me" ), "", true, "", toggle );
		}
		menu.Add( "pop-out", SuperuserLocale.Text( "Steam profile" ), "", true, "", profile );
		LookAction( menu );
	}

	void ToggleIgnore( string id, string name )
	{
		if ( !_ignored.Remove( id ) ) _ignored[id] = name;
		UpdateHeader();
		FocusInput();
	}

	void IgnoredList()
	{
		var menu = SuperuserContextMenu.OpenAt( this, Mouse.Position );
		menu.AddHeading( SuperuserLocale.Text( "Unmute chat" ) );
		foreach ( var id in _ignored.Keys )
		{
			var sender = id;
			System.Action unmute = () => { ToggleIgnore( sender, "" ); };
			var item = menu.Add( "message", "", "", true, "", unmute );
			foreach ( var child in item.Children )
			{
				if ( child is Sandbox.UI.Label label && label.HasClass( "item-label" ) )
				{
					label.IsRich = false;
					label.Tokenize = false;
					label.Text = _ignored[id];
				}
			}
		}
	}

	public void LinkMenu( string url )
	{
		if ( !Typing ) return;
		var host = SBWebPolicy.Host( url );
		if ( host == "" ) return;
		var menu = SuperuserContextMenu.OpenAt( this, Mouse.Position );
		menu.AddHeading( SuperuserLocale.Text( "Open external link?" ) );
		var target = menu.AddChild( new Sandbox.UI.Label( "" ) );
		target.IsRich = false;
		target.Tokenize = false;
		target.Style.Set( "word-break", "break-all" );
		target.Text = url;
		SuperuserText.Clamp( target, 4, 18f );
		System.Action open = () => { Game.Overlay.OpenUrl( url ); };
		System.Action copy = () => { SelectCopy( url ); };
		menu.Add( "pop-out", SuperuserLocale.Text( "Open" ) + " " + host, "", true, "", open );
		menu.Add( "copy", SuperuserLocale.Text( "Copy link" ), "Ctrl+C", true, "", copy );
		menu.Add( "close", SuperuserLocale.Text( "Cancel" ), "", true, "", null );
	}

	// Use the native label's wrapped height, not character counts. It stays scrollable above four lines.
	void FitEntry()
	{
		if ( _content is null || Muted ) return;
		// Emoji fallback fonts change the native line box by a few pixels. Keep one
		// fixed composer height until a real wrap or explicit newline needs more room.
		var available = Layout.PlatformAnchor ? Layout.Height : Box.Rect.Height * ScaleFromScreen;
		var cap = Math.Clamp( available * 0.4f, 38f, 92f );
		var measured = _content.Box.Rect.Height * ScaleFromScreen;
		var single = Layout.PlatformAnchor ? 32f : 38f;
		var height = measured < 32f ? single : MathF.Min( measured + 10f, cap );
		if ( MathF.Abs( height - _entryHeight ) < 0.5f ) return;
		var follow = AtBottom();
		_entryHeight = height;
		if ( !Layout.PlatformAnchor ) Entry.SetClass( "wrapped", height > single );
		Entry.Style.Height = Sandbox.UI.Length.Pixels( height );
		_jump.Style.Bottom = Sandbox.UI.Length.Pixels( height + 20f );
		if ( follow ) _jumpFrames = FollowFrames;
	}

	void Counter()
	{
		if ( !Layout.Counter ) return;
		var length = (Entry.Text ?? "").Length;
		if ( _length == length ) return;
		_length = length;
		var used = length + (_quote is null ? 0 : SBChatQuotes.HeaderLength);
		_count.Text = used + "/" + _limit;
		_count.SetClass( "limit", used >= _limit );
	}

	// A new row's box is empty before the first layout. Use the scroll range, not that box.
	bool AtBottom() => (Layout.Surface.NewestFirst ? _messages.ScrollOffset.y : _messages.ScrollSize.y - _messages.ScrollOffset.y) <= 4f * ScaleToScreen;

	public void MediaResized()
	{
		if ( !Typing || AtBottom() ) _jumpFrames = FollowFrames;
		else if ( Layout.Surface.Enabled ) HoldHistory();
	}

	void HoldHistory()
	{
		if ( _anchor is not null ) { _anchorFrames = 4; return; }
		var viewport = _messages.Box.Rect;
		foreach ( var row in _rows )
		{
			var box = row.Panel.Box.Rect;
			if ( box.Height <= 0 || row.Panel.HasClass( "hidden" ) || box.Bottom <= viewport.Top || box.Top >= viewport.Bottom ) continue;
			_anchor = row.Panel;
			_anchorTop = box.Top - viewport.Top;
			_anchorFrames = 4;
			return;
		}
	}

	// Recent GIFs belong to this chat session. Never persist a private link automatically.
	public List<string> RecentGifs()
	{
		var urls = new List<string>();
		for ( int i = _rows.Count - 1; i >= 0; i-- )
		{
			var row = _rows[i];
			if ( row.Attachment is null || row.Channel != _channel ) continue;
			var gif = row.Attachment.GifUrl;
			if ( gif != "" && !urls.Contains( gif ) ) urls.Add( gif );
		}
		return urls;
	}

	void JumpToLatest()
	{
		_unread = 0;
		_jump.AddClass( "hidden" );
		_jumpFrames = FollowFrames;
		_messages.ScrollVelocity = Vector2.Zero;
		_anchor = null;
		ScrollToLatest();
	}

	void ScrollToLatest()
	{
		if ( Layout.Surface.NewestFirst ) _messages.ScrollOffset = Vector2.Zero;
		else _messages.TryScrollToBottom();
	}

	bool Matches( SBChatRow row )
	{
		if ( !Previewing && row.Channel != "" && row.Channel != "private" && !_prefixes.ContainsKey( row.Channel ) ) return false;
		if ( Layout.Surface.Enabled && !Expanded && Layout.Surface.Style( SBChatSurface.Body ).Condition == "Open" ) return false;
		return _channel == "" || row.Channel == _channel || row.Channel == "" && row.Sender == "";
	}

	// The timer advances only at row boundaries. CSS interpolates the opacity between them.
	void RefreshRows()
	{
		var active = Expanded;
		var design = Layout.Surface;
		var now = RealTime.Now;
		var remaining = Layout.VisibleRows;
		VisibleParts = 0;
		var filter = design.Enabled && design.Get( "part.6.when" ) != "Default";
		_nextFade = 0f;
		SBChatRow next = null;
		var groupTime = 0f;
		for ( int i = _rows.Count - 1; i >= 0; i-- )
		{
			var row = _rows[i];
			if ( !Matches( row ) || !active && remaining <= 0 || filter && !design.Show( SBChatSurface.Row, active, row.Mine( this ), row.Sender == "", row.Channel == "private", true ) )
			{
				row.Panel.AddClass( "hidden" );
				continue;
			}

			// The identity and all its lines fade together, timed from the last message.
			// Don't bring back a group that was already fading when a new message arrived.
			var grouped = next is not null && next.Name == row.Name && next.Tag == row.Tag && next.Ink == row.Ink
				&& Layout.Group( next.Sender, row.Sender, next.Channel, row.Channel, next.Arrived - row.Arrived, active );
			if ( !grouped ) groupTime = row.Arrived;
			var age = Previewing ? 0f : now - groupTime;
			var show = active || !Layout.Expired( age );
			row.Panel.SetClass( "hidden", !show );
			if ( !show ) { remaining = 0; continue; }
			if ( row.Tracks is not null ) VisibleParts |= row.Tracks.Occupied();
			if ( design.NewestFirst ) row.Panel.SetClass( "grouped", grouped );
			else if ( next is not null ) next.Panel.SetClass( "grouped", grouped );
			next = row;
			remaining--;
			var fade = !active && Layout.Fade > 0f && age >= Layout.Fade;
			if ( fade != row.Panel.HasClass( "fading" ) )
			{
				var duration = fade ? (int)((Layout.Fade + Layout.FadeTime - age) * 1000f) : 0;
				if ( design.Enabled && design.Get( "exit" ) == "None" ) duration = 0;
				row.Panel.Style.Set( "transition", "opacity " + duration + "ms linear, transform " + duration + "ms ease-out" );
				row.Panel.SetClass( "slide-away", fade && design.Get( "exit" ) == "Slide" && !SuperuserMotion.Calm( this ) );
				row.Panel.SetClass( "fading", fade );
			}
			if ( !active && Layout.Fade > 0f )
			{
				var change = groupTime + Layout.Fade + (fade ? Layout.FadeTime : 0f);
				if ( _nextFade == 0f || change < _nextFade ) _nextFade = change;
			}
		}
		if ( next is not null && !design.NewestFirst ) next.Panel.RemoveClass( "grouped" );
		_messages.SetClass( "hidden", next is null && Layout.PlatformAnchor && !Previewing );
	}

	void TrimRows( bool preserve )
	{
		var removed = 0f;
		while ( _rows.Count > MaxRows || _elements > MaxElements )
		{
			var row = _rows[0];
			_elements -= row.Cost;
			if ( preserve && !Layout.Surface.NewestFirst && Matches( row ) ) removed += row.Panel.Box.Rect.Height + Layout.Spacing * ScaleToScreen;
			row.Panel.Delete( true );
			_rows.RemoveAt( 0 );
		}
		if ( removed > 0f ) _messages.ScrollOffset = new Vector2( 0f, MathF.Max( 0f, _messages.ScrollOffset.y - removed ) );
	}

	public void Line( string sender, string name, string channel, string color, SBValue segments, string tag = "", string ink = "", string quoteId = "", string reply = "", SBChatSenderStyle person = null, string sample = "", bool restricted = false )
	{
		if ( _ignored.ContainsKey( sender ) ) return;
		var reading = Typing && _jumpFrames == 0 && !AtBottom();
		var row = new SBChatRow { Sender = sender, Name = name, Channel = channel, ColorKey = color, Segments = segments, Tag = tag, Ink = ink, Arrived = RealTime.Now, QuoteId = quoteId, Reply = reply };
		row.Person = person;
		row.Restricted = restricted;
		row.Sample = sample;
		if ( Previewing ) row.Clock = "09:4" + _rows.Count % 10 + ":00 UTC";
		row.Draw( this, _messages, Layout );
		_rows.Add( row );
		var design = Layout.Surface;
		var previousParts = VisibleParts;
		_elements += row.Cost;
		TrimRows( reading );
		RefreshRows();
		if ( reading && (design.NewestFirst || VisibleParts != previousParts) ) HoldHistory();
		if ( !Matches( row ) ) return;
		if ( !Previewing && design.Enabled )
		{
			var cue = design.Get( row.Pinged || channel == "private" ? "pingSound" : "sound" );
			if ( RealTime.Now >= _soundAt && (cue == "Click" || cue == "Hover") )
			{
				_soundAt = RealTime.Now + 0.25f;
				Sound.Play( cue == "Click" ? "ui.select" : "ui.hover" );
			}
			var effect = design.Get( "enter" );
			if ( (effect == "Fade" || effect == "Slide") && !SuperuserMotion.Calm( this ) )
				row.Panel.Style.Set( "animation", (effect == "Slide" ? "sb-chat-slide " : "sb-chat-fade ") + design.Number( "duration", 160, 0, 1000 ) + "ms ease-out" );
		}
		if ( !reading )
		{
			if ( row.Attachment is not null ) row.Attachment.Request();
			JumpToLatest();
			return;
		}
		_unread++;
		_jump.Text = _unread == 1 ? SuperuserLocale.Text( "1 new message" ) : _unread + " " + SuperuserLocale.Text( "new messages" );
		_jump.RemoveClass( "hidden" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( Layout is null ) return;
		if ( _jumpFrames > 0 ) { _jumpFrames--; ScrollToLatest(); }
		if ( _anchor is not null )
		{
			if ( !_anchor.IsValid() || _anchor.IsDeleting || _anchor.HasClass( "hidden" ) || _messages.ScrollVelocity.y != 0 ) _anchor = null;
			else
			{
				var delta = _anchor.Box.Rect.Top - _messages.Box.Rect.Top - _anchorTop;
				if ( MathF.Abs( delta ) > 0.5f ) _messages.ScrollOffset = new Vector2( 0, Math.Clamp( _messages.ScrollOffset.y + delta, 0f, _messages.ScrollSize.y ) );
				if ( --_anchorFrames <= 0 ) _anchor = null;
			}
		}
		if ( Previewing ) return;
		// Stop residual momentum from the last in-range wheel event without fighting upward input.
		if ( _messages.ScrollVelocity.y > 0f && _messages.ScrollOffset.y >= _messages.ScrollSize.y )
			_messages.ScrollVelocity = Vector2.Zero;
		var width = Parent.Box.Rect.Width * ScaleFromScreen;
		var height = Parent.Box.Rect.Height * ScaleFromScreen;
		if ( width != _width || height != _height )
		{
			_width = width;
			_height = height;
			SBChatGrip.Restore( this, false );
		}
		_tray.Tick();
		if ( _openingEnter && !Input.Keyboard.Down( "enter" ) && !Input.Keyboard.Down( "pad_enter" ) ) _openingEnter = false;
		if ( !Typing )
		{
			if ( _nextFade > 0f && RealTime.Now >= _nextFade ) RefreshRows();
			return;
		}
		if ( _unread > 0 && AtBottom() ) JumpToLatest();
		Counter();
		FitEntry();
		if ( Entry.HasFocus && _copy != "" && RealTime.Now >= _focusUntil ) { _copy = ""; Hint( "" ); }
		var trayFocused = _tray.ContainsFocus();
		if ( !Muted && !trayFocused ) _completion.Tick();
		else if ( trayFocused && !_trayFocused ) _completion.Close();
		_trayFocused = trayFocused;
		if ( Entry.HasFocus || Dragging || trayFocused || _completion.ContainsFocus() || SuperuserLayer.AnyOpen( Parent ) ) return;
		// Pressing a row or the scrollbar gives focus to the view rather than the entry.
		// Don't lose a draft or close the view between pointer down and click.
		if ( _copy == "" && (!Muted || !HasFocus) && RealTime.Now > _focusUntil ) FocusInput();
	}

	public override void OnDeleted()
	{
		ReleasePointer();
		CloseTools();
		base.OnDeleted();
	}
}
