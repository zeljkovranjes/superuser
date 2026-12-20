/// <summary>Local reader. Only the selected, visible page can ask the host for text. No browser surface or script input.</summary>
public sealed class SBDocumentScreen : PanelComponent
{
	const string Preference = "pages/external";
	SBHub _hub;
	SBDocumentInput _input;
	string _token;
	string _title;
	bool _refresh;
	List<SBDocumentTab> _tabs = new List<SBDocumentTab>();
	int _index;
	int _seconds;
	float _ready;
	bool _closed;
	bool _shown;
	bool _fits = true;
	bool _layoutPending;
	Sandbox.UI.Panel _frame;
	Sandbox.UI.Panel _scroll;
	Sandbox.UI.Panel _body;
	Sandbox.UI.Label _icon;
	Sandbox.UI.Label _source;
	Sandbox.UI.Label _path;
	Sandbox.UI.Label _status;
	SuperuserButton _close;
	SuperuserButton _accept;
	SuperuserToggle _allow;
	Sandbox.UI.Panel _linkPrompt;
	Sandbox.UI.Label _linkDomain;
	string _destination;

	public static SBDocumentScreen Open( SBHub hub, string token, string title, int delay, List<string> tabs,
		List<string> urls, List<string> contents, List<string> formats )
	{
		if ( Networking.IsDedicatedServer || hub is null || !hub.IsValid() || hub.GameObject.IsDestroyed || string.IsNullOrEmpty( token )
			|| tabs.Count < 1 || tabs.Count > 4 || urls.Count != tabs.Count || contents.Count != tabs.Count || formats.Count != tabs.Count ) return null;
		var input = hub.Scene.GetSystem<SBDocumentInput>();
		if ( input is not null && input.Reader is not null && input.Reader.IsValid() ) input.Reader.Close();
		var holder = hub.Scene.CreateObject( false );
		holder.Name = "Superuser document";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
		holder.NetworkMode = NetworkMode.Never;
		holder.Components.Create<ScreenPanel>().ZIndex = 400;
		var screen = holder.Components.Create<SBDocumentScreen>();
		screen._hub = hub;
		screen._token = token;
		screen._title = SBChatText.Clean( title, 80 ).Trim();
		screen._seconds = Math.Clamp( delay, 0, 5 );
		screen._input = input;
		if ( input is not null ) input.Reader = screen;
		for ( int i = 0; i < tabs.Count; i++ )
		{
			var label = SBChatText.Clean( tabs[i], 40 ).Trim();
			if ( label == "" ) label = (i + 1).ToString();
			screen._tabs.Add( new SBDocumentTab( label, urls[i], contents[i], formats[i] ) );
		}
		holder.Enabled = true;
		return screen;
	}

	static Sandbox.UI.Label Plain( Sandbox.UI.Panel parent, string style, string text )
	{
		var label = parent.AddChild<Sandbox.UI.Label>( style );
		label.IsRich = false;
		label.Tokenize = false;
		label.Text = text;
		return label;
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		SuperuserUiRoot.Prepare( Panel );
		SuperuserTooltip.Suppress( Panel );
		Panel.StyleSheet.Load( SBPage.Sheet );
		Panel.StyleSheet.Load( "/Code/UI/SBreen/SBDocumentScreen.scss" );
		Panel.AddClass( "sb-document" );
		Panel.Style.PointerEvents = Sandbox.UI.PointerEvents.None;
		SBHudScreen.Show( Panel, false );
		System.Action escape = Escape;
		Panel.AddEventListener( "onescape", escape );
		var scrim = Panel.AddChild<Sandbox.UI.Panel>( "document-scrim" );
		_frame = scrim.AddChild<Sandbox.UI.Panel>( "document-frame" );
		var chrome = _frame.AddChild<Sandbox.UI.Panel>( "document-chrome" );
		_icon = SuperuserIcons.Add( chrome, "superuser-mark" );
		var location = chrome.AddChild<Sandbox.UI.Panel>( "document-location" );
		_source = Plain( location, "document-source", "" );
		_path = Plain( location, "document-path superuser-clip", "" );
		Plain( chrome, "superuser-kbd", "Esc" );
		System.Action close = Close;
		_close = chrome.AddChild( new SuperuserButton( SuperuserLocale.Text( "Close" ), "secondary", close ) );
		var row = _frame.AddChild<Sandbox.UI.Panel>( "document-heading" );
		Plain( row, "document-title superuser-clip", _title == "" ? "Server message" : _title );
		_status = Plain( row, "document-status superuser-clip", "" );
		if ( _tabs.Count > 1 ) Navigation();
		_scroll = _frame.AddChild<Sandbox.UI.Panel>( "document-scroll superuser-scroll" );
		_scroll.CanDragScroll = false;
		_body = _scroll.AddChild<Sandbox.UI.Panel>( "sb-content" );
		_linkPrompt = _frame.AddChild<Sandbox.UI.Panel>( "document-footer" );
		_linkDomain = Plain( _linkPrompt, "document-title document-destination", "" );
		System.Action dismiss = DismissLink;
		System.Action visit = () =>
		{
			if ( !_shown || !Foreground() || string.IsNullOrEmpty( _destination ) ) return;
			var address = _destination;
			DismissLink();
			_hub.Web.Request( _hub, _body, address );
		};
		_linkPrompt.AddChild( new SuperuserButton( "Cancel", "ghost", dismiss ) );
		_linkPrompt.AddChild( new SuperuserButton( "Open link", "secondary", visit ) );
		DismissLink();
		var footer = _frame.AddChild<Sandbox.UI.Panel>( "document-footer" );
		_allow = footer.AddChild( new SuperuserToggle() );
		_allow.Set( SuperuserUiMemory.GetFlag( Preference, false ), false );
		System.Action<bool> change = Allow;
		_allow.Changed = change;
		var caption = Plain( footer, "document-option", "Allow External Web MOTDs" );
		System.Action flip = _allow.Flip;
		caption.AddEventListener( "onclick", flip );
		System.Action accept = () => { if ( _seconds == 0 ) Close(); };
		_accept = footer.AddChild( new SuperuserButton( "", "primary", accept ) );
		Countdown( _seconds );
		ShowPage();
	}

	void Navigation()
	{
		var row = _frame.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		var tabs = row.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		tabs.AddClass( "tabs" );
		for ( int i = 0; i < _tabs.Count; i++ )
		{
			var cell = tabs.Add( i.ToString(), "", "", "" );
			Plain( cell, "cell-label superuser-clip", _tabs[i].Label );
		}
		tabs.Set( "0", false );
		System.Action<string> pick = key => { _index = int.Parse( key ); ShowPage(); };
		tabs.Changed = pick;
	}

	void Countdown( int seconds )
	{
		_seconds = seconds;
		_accept.Text = "Accept & Close" + (seconds > 0 ? " (" + seconds + "s)" : "");
		_accept.SetEnabled( seconds == 0, "" );
	}

	void Allow( bool allow )
	{
		if ( !allow )
			foreach ( var tab in _tabs )
				if ( tab.Deadline != 0f ) { tab.Remote = ""; tab.RemoteFormat = ""; }
		SuperuserUiMemory.SetFlag( Preference, allow );
		SuperuserUiMemory.Flush( true );
		ShowPage();
	}

	void ShowPage()
	{
		DismissLink();
		var tab = _tabs[_index];
		_layoutPending = true;
		var trusted = tab.Host is not null;
		_scroll.ScrollOffset = Vector2.Zero;
		_body.DeleteChildren( true );
		_refresh = false;
		var remote = trusted && _allow.Value && _fits && Render( tab.Remote, tab.RemoteFormat );
		SuperuserIcons.Set( _icon, remote ? "lock" : "superuser-mark" );
		_icon.SetClass( "secure", remote );
		_source.Text = remote ? "Viewing: " + tab.Host : "Server message";
		_path.Text = remote ? tab.Path : trusted ? " · External site: " + tab.Host : "";
		_status.Text = remote ? "Via server" : "";
		if ( remote ) return;
		if ( trusted && _allow.Value && _fits )
		{
			_status.Text = tab.Remote is null ? "Local view · Loading via server" : "Local view · Page unavailable";
		}
		else if ( trusted ) _status.Text = _allow.Value ? "Local view · Window too small" : "Local view · External pages off";
		else if ( tab.Address != "" ) _status.Text = "Address not trusted";
		if ( Render( tab.Content, tab.Format ) ) return;
		Plain( _body, "document-empty", trusted && _allow.Value && _fits && tab.Remote is null ? "Waiting for server content."
			: trusted && !_allow.Value ? "No local copy is available. External pages are optional."
			: "There is no readable content on this page." );
	}

	bool Render( string text, string format )
	{
		if ( string.IsNullOrWhiteSpace( text ) || text.Length > SBVm.MaximumText ) return false;
		System.Action<string> link = Link;
		if ( format == "html" ) SBHtmlRender.Render( _body, text, link );
		else if ( format == "markdown" ) SBHtmlRender.Markdown( _body, text, link );
		else if ( format == "text" || format == "json" ) Plain( _body, "sb-copy", text );
		// Rules and empty Markdown headings alone are not a readable page.
		foreach ( var child in _body.Descendants )
			if ( child is Sandbox.UI.Label label && !string.IsNullOrWhiteSpace( label.Text ) ) return true;
		_body.DeleteChildren( true );
		return false;
	}

	void Link( string url )
	{
		if ( !_shown || !Foreground() ) return;
		if ( SBWebPolicy.Host( url ) == "" ) return;
		_destination = url;
		_linkDomain.Text = "Open " + SBWebPolicy.Host( url ) + " in your browser?";
		_linkDomain.Tooltip = url;
		_linkPrompt.Style.Display = Sandbox.UI.DisplayMode.Flex;
	}

	void DismissLink()
	{
		_destination = null;
		_linkPrompt.Style.Display = Sandbox.UI.DisplayMode.None;
	}

	bool Foreground() => !_closed && Scene == Game.ActiveScene && !Scene.IsLoading
		&& !Game.IsPaused && !Game.IsMainMenuVisible && !Game.IsOnMenu;

	protected override void OnUpdate()
	{
		if ( _closed ) return;
		if ( !_hub.IsValid() || _hub.GameObject.IsDestroyed ) { Close(); return; }
		if ( _frame is null ) return;
		var show = Foreground();
		if ( _shown != show )
		{
			_shown = show;
			_layoutPending = true;
			SBHudScreen.Show( Panel, show );
			if ( show ) _close.Focus();
			else SuperuserMenuSections.ReleaseKeys( Panel );
		}
		if ( !show ) return;
		if ( _refresh ) ShowPage();
		// A scene already running when the input system was added can lack it until a map change.
		if ( _input is null ) HandleInput();
		if ( _closed || !_frame.IsVisible || _frame.Box.Rect.Height <= 0f ) return;
		var size = Panel.Box.Rect.Size * Panel.ScaleFromScreen;
		_frame.SetClass( "compact", size.x < 512f || size.y < 392f );
		if ( _seconds > 0 )
		{
			if ( _ready == 0f ) _ready = RealTime.Now + _seconds;
			var next = Math.Max( 0, (int)MathF.Ceiling( _ready - RealTime.Now ) );
			if ( next != _seconds ) Countdown( next );
		}
		var tab = _tabs[_index];
		if ( !_allow.Value || tab.Host is null ) return;
		// A tab switch or a newly visible screen must first lay out its own trusted chrome.
		if ( _layoutPending ) { _layoutPending = false; return; }
		var rect = _frame.Box.Rect;
		var bounds = Panel.Box.Rect;
		var fits = rect.Width >= 480f && rect.Height >= 360f && rect.Left >= bounds.Left && rect.Right <= bounds.Right
			&& rect.Top >= bounds.Top && rect.Bottom <= bounds.Bottom
			&& rect.Width * Panel.ScaleFromScreen >= 480f && rect.Height * Panel.ScaleFromScreen >= 360f
			&& _source.IsVisible && _close.IsVisible && _body.IsVisible && _scroll.Box.Rect.Height > 0f;
		if ( fits != _fits ) { _fits = fits; ShowPage(); }
		if ( !_fits || tab.Remote is not null ) return;
		if ( tab.Deadline != 0f )
		{
			if ( RealTime.Now >= tab.Deadline ) Deliver( _token, _index, "", "" );
			return;
		}
		tab.Deadline = RealTime.Now + 15f;
		_hub.Pages.Request( _hub, _token, _index );
	}

	public void Deliver( string token, int index, string content, string format )
	{
		if ( _closed || token != _token || index < 0 || index >= _tabs.Count ) return;
		var tab = _tabs[index];
		if ( !_allow.Value || tab.Deadline == 0f || tab.Remote is not null ) return;
		tab.Remote = content is not null && content.Length <= SBVm.MaximumText && RealTime.Now < tab.Deadline ? content : "";
		tab.RemoteFormat = format;
		if ( _index == index ) _refresh = true;
	}

	public void HandleInput()
	{
		if ( !_shown || !Foreground() ) return;
		if ( Input.EscapePressed || Input.Keyboard.Pressed( "escape" ) ) { Escape(); return; }
		Input.AnalogLook = Angles.Zero;
		Input.MouseWheel = Vector2.Zero;
		Input.Clear( "attack1" );
		Input.Clear( "attack2" );
	}

	void Escape()
	{
		SuperuserEscape.Take();
		Input.EscapePressed = false;
		Close();
	}


	public void Close()
	{
		if ( _closed ) return;
		_closed = true;
		if ( _input is not null && _input.Reader == this ) _input.Reader = null;
		if ( _shown )
		{
			SBHudScreen.Show( Panel, false );
			SuperuserMenuSections.ReleaseKeys( Panel );
		}
		if ( !GameObject.IsDestroyed ) GameObject.Destroy();
	}
}
