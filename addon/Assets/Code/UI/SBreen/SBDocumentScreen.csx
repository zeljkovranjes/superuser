/// <summary>Only a foreground, visibly identified page may ask the host for text. No browser surface or script input.</summary>
public sealed class SBDocumentScreen : PanelComponent
{
	SBHub _hub;
	SBDocumentInput _input;
	string _token;
	SBPageBundle _data;
	SBReaderView _view;
	bool _refresh;
	List<SBDocumentTab> _tabs = new List<SBDocumentTab>();
	int _index;
	int _seconds;
	float _ready;
	bool _closed;
	bool _shown;
	bool _fits;
	bool _layoutPending;
	Sandbox.UI.Label _linkDomain;
	string _destination;

	public static SBDocumentScreen Open( SBHub hub, string token, SBPageBundle data )
	{
		if ( !SuperuserHost.HasLocalPlayer() || hub is null || !hub.IsValid() || hub.GameObject.IsDestroyed || string.IsNullOrEmpty( token )
			|| data is null || !data.Ready() ) return null;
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
		screen._data = data;
		screen._seconds = data.Delay;
		screen._input = input;
		if ( input is not null ) input.Reader = screen;
		for ( int i = 0; i < data.Tabs.Count; i++ )
			screen._tabs.Add( new SBDocumentTab( data.Tabs[i], data.Urls[i], data.Contents[i], data.Formats[i] ) );
		holder.Enabled = true;
		return screen;
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		SuperuserUiRoot.Prepare( Panel );
		SuperuserTooltip.Suppress( Panel );
		Panel.Style.PointerEvents = Sandbox.UI.PointerEvents.None;
		SBHudScreen.Show( Panel, false );
		System.Action escape = Escape;
		Panel.AddEventListener( "onescape", escape );
		var external = false;
		foreach ( var tab in _tabs ) if ( tab.Address != "" ) external = true;
		_view = new SBReaderView { DismissKey = _data.DismissKey, Images = _data.Images };
		System.Action close = Close;
		System.Action<bool> change = Allow;
		System.Action<string> link = Link;
		System.Action<int> select = index =>
		{
			if ( _index == index ) return;
			_index = index;
			_view.Select( index );
			_fits = false;
			ShowPage();
		};
		_view.Closed = close;
		_view.Permission = change;
		_view.Link = link;
		_view.Selected = select;
		_view.Build( Panel, _data.Style, _data.Title, _data.Tabs, _index, _seconds, external );
		_linkDomain = SBRegistryRow.Plain( _view.Prompt, "document-destination", "" );
		System.Action dismiss = DismissLink;
		System.Action visit = () =>
		{
			if ( !_shown || !Foreground() || string.IsNullOrEmpty( _destination ) ) return;
			var address = _destination;
			DismissLink();
			_hub.Web.Request( _hub, _view.Content.Body, address );
		};
		_view.Prompt.AddChild( new SuperuserButton( "Cancel", "ghost", dismiss ) );
		_view.Prompt.AddChild( new SuperuserButton( "Open link", "secondary", visit ) );
		ShowPage();
	}

	void Allow( bool allow )
	{
		if ( !allow )
			foreach ( var tab in _tabs )
				if ( tab.Deadline != 0f ) { tab.Remote = ""; tab.RemoteFormat = ""; }
		SuperuserUiMemory.SetFlag( SBReaderView.ExternalPreference, allow );
		SuperuserUiMemory.Flush( true );
		ShowPage();
	}

	void ShowPage()
	{
		DismissLink();
		_layoutPending = true;
		_refresh = false;
		_view.ShowPage( _tabs[_index], _fits );
	}

	void Link( string url )
	{
		if ( !_shown || !Foreground() ) return;
		if ( SBWebPolicy.Host( url ) == "" ) return;
		_destination = url;
		_linkDomain.Text = "Open " + SBWebPolicy.Host( url ) + " in your browser?";
		_linkDomain.Tooltip = url;
		_view.Prompt.Style.Display = Sandbox.UI.DisplayMode.Flex;
	}

	void DismissLink()
	{
		_destination = null;
		_view.Prompt.Style.Display = Sandbox.UI.DisplayMode.None;
	}

	bool Foreground() => !_closed && Scene == Game.ActiveScene && !Scene.IsLoading
		&& !Game.IsPaused && !Game.IsMainMenuVisible && !Game.IsOnMenu;

	bool Fits()
	{
		var rect = _view.Frame.Box.Rect;
		var bounds = Panel.Box.Rect;
		var source = _view.Source.Box.Rect;
		var pill = _view.Source.Parent.Box.Rect;
		var close = _view.Frame.CloseButton;
		// The optional path can elide; the HTTPS hostname and the exit must both be shown in full.
		return rect.Width >= 480f && rect.Height >= 360f && rect.Left >= bounds.Left && rect.Right <= bounds.Right
			&& rect.Top >= bounds.Top && rect.Bottom <= bounds.Bottom
			&& rect.Width * Panel.ScaleFromScreen >= 480f && rect.Height * Panel.ScaleFromScreen >= 360f
			&& _view.Source.IsVisible && source.Width > 0f && source.Left >= pill.Left && source.Right <= pill.Right
			&& pill.Left >= rect.Left && pill.Right <= close.Box.Rect.Left && close.IsVisible && close.Box.Rect.Right <= rect.Right
			&& _view.Content.Body.IsVisible && _view.Content.Scroll.Box.Rect.Height > 0f;
	}

	protected override void OnUpdate()
	{
		if ( _closed ) return;
		if ( !_hub.IsValid() || _hub.GameObject.IsDestroyed ) { Close(); return; }
		if ( _view is null ) return;
		var show = Foreground();
		if ( _shown != show )
		{
			_shown = show;
			_layoutPending = true;
			SBHudScreen.Show( Panel, show );
			Panel.SetClass( "reader-open", show );
			if ( show ) _view.Frame.CloseButton.Focus();
			else SuperuserMenuSections.ReleaseKeys( Panel );
		}
		if ( !show ) return;
		if ( _refresh ) ShowPage();
		// A scene already running when the input system was added can lack it until a map change.
		if ( _input is null ) HandleInput();
		if ( _closed || !_view.Frame.IsVisible || _view.Frame.Box.Rect.Height <= 0f ) return;
		var size = _view.Frame.Box.Rect.Size * Panel.ScaleFromScreen;
		_view.Frame.SetClass( "compact", size.x < 620f || size.y < 460f );
		if ( _seconds > 0 )
		{
			if ( _ready == 0f ) _ready = RealTime.Now + _seconds;
			_seconds = Math.Max( 0, (int)MathF.Ceiling( _ready - RealTime.Now ) );
			_view.Countdown( _seconds );
		}
		var tab = _tabs[_index];
		if ( !_view.Allowed || tab.Host is null ) return;
		// A tab switch or a newly visible screen must first lay out its own trusted chrome.
		if ( _layoutPending ) { _layoutPending = false; return; }
		var fits = Fits();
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
		if ( tab.Deadline == 0f || tab.Remote is not null || !_view.Allowed ) return;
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
