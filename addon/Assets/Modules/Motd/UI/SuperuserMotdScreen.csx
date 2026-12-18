/// <summary>
/// The message of the day on a player's screen: a client-only object with its own <c>ScreenPanel</c>, made the first
/// time the message shows. Open, a backdrop over the whole screen dims it and takes the mouse (the cursor shows and
/// mouse look stops, <see cref="SuperuserMotdSteer"/>); the window sits in the middle (smaller screens shrink it to
/// fit). Only its close button puts it away, and only once the wait is over: Escape doesn't.
/// </summary>
public sealed class SuperuserMotdScreen : PanelComponent
{
	const string ObjectName = "Superuser MOTD Screen";
	const float Margin = 40f;

	Sandbox.UI.Panel _backdrop;
	SuperuserMotdView _view;
	SuperuserMotdDocument _document;
	string _pendingUrl;
	bool _pendingHttps;
	bool _open;
	float _scale = -1f;

	public static void OpenUrl( Scene scene, string url )
	{
		var screen = Ensure( scene );
		if ( screen is not null && SuperuserMotdMarkup.IsAddress( url, true ) ) screen.OpenPage( url, true );
	}

	public static void OpenHtml( Scene scene, string html )
	{
		var screen = Ensure( scene );
		if ( screen is not null && !string.IsNullOrWhiteSpace( html ) && SuperuserMotdMarkup.PageProblem( html ) is null )
			screen.OpenPage( html, false );
	}

	public static void OpenIn( Scene scene, SuperuserMotdDocument document )
	{
		var screen = Ensure( scene );
		if ( screen is not null ) screen.Open( document );
	}

	public static void CloseIn( Scene scene )
	{
		if ( scene is null ) return;
		foreach ( var screen in scene.GetAllComponents<SuperuserMotdScreen>() )
			if ( screen.IsValid() ) screen.Close();
	}

	static SuperuserMotdScreen Ensure( Scene scene )
	{
		if ( scene is null || (scene.IsEditor && !Game.IsPlaying) ) return null;
		foreach ( var existing in scene.GetAllComponents<SuperuserMotdScreen>() )
			if ( existing.IsValid() ) return existing;
		var holder = scene.CreateObject( true );
		holder.Name = ObjectName;
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		holder.NetworkMode = NetworkMode.Never;
		var panel = holder.Components.Create<ScreenPanel>();
		panel.ZIndex = 400;
		return holder.Components.Create<SuperuserMotdScreen>();
	}

	void OpenPage( string url, bool requireHttps )
	{
		_document = null;
		_pendingUrl = url;
		_pendingHttps = requireHttps;
		if ( Panel is null ) return;
		ShowPage();
	}

	void ShowPage()
	{
		if ( Panel is null || string.IsNullOrEmpty( _pendingUrl ) ) return;
		if ( _backdrop is not null && _backdrop.IsValid() ) _backdrop.Delete( true );
		_view = null;
		_open = true;
		_backdrop = Panel.AddChild<Sandbox.UI.Panel>();
		_backdrop.Style.Position = Sandbox.UI.PositionMode.Absolute;
		_backdrop.Style.Left = Sandbox.UI.Length.Pixels( 0f );
		_backdrop.Style.Top = Sandbox.UI.Length.Pixels( 0f );
		_backdrop.Style.Width = Sandbox.UI.Length.Percent( 100f );
		_backdrop.Style.Height = Sandbox.UI.Length.Percent( 100f );
		_backdrop.Style.Set( "background-color", "#000000b8" );
		_backdrop.Style.PointerEvents = Sandbox.UI.PointerEvents.All;
		_backdrop.Style.FlexDirection = Sandbox.UI.FlexDirection.Column;
		_backdrop.Style.JustifyContent = Sandbox.UI.Justify.Center;
		_backdrop.Style.AlignItems = Sandbox.UI.Align.Center;
		var frame = _backdrop.AddChild<Sandbox.UI.Panel>();
		frame.Style.Width = Sandbox.UI.Length.Pixels( 960f );
		frame.Style.Height = Sandbox.UI.Length.Pixels( 680f );
		frame.Style.MaxWidth = Sandbox.UI.Length.Percent( 96f );
		frame.Style.MaxHeight = Sandbox.UI.Length.Percent( 94f );
		frame.Style.FlexDirection = Sandbox.UI.FlexDirection.Column;
		frame.Style.Set( "background-color", "#121316" );
		frame.Style.Set( "border", "1px solid #3a3c44" );
		var bar = frame.AddChild<Sandbox.UI.Panel>();
		bar.Style.FlexDirection = Sandbox.UI.FlexDirection.Row;
		bar.Style.AlignItems = Sandbox.UI.Align.Center;
		bar.Style.Height = Sandbox.UI.Length.Pixels( 40f );
		bar.Style.FlexShrink = 0;
		bar.Style.Padding = Sandbox.UI.Length.Pixels( 8f );
		bar.Style.Set( "background-color", "#191a1e" );
		var title = bar.AddChild( new Sandbox.UI.Label( "Message of the day" ) );
		title.Style.FontSize = Sandbox.UI.Length.Pixels( 13f );
		title.Style.FontColor = new Color( 0.925f, 0.925f, 0.933f );
		var gap = bar.AddChild<Sandbox.UI.Panel>();
		gap.Style.FlexGrow = 1;
		bar.Style.Set( "gap", "8px" );
		System.Action shut = Close;
		PageButton( bar, "Close", shut );
		ShowContent( frame, bar );
	}

	static void PageButton( Sandbox.UI.Panel bar, string text, System.Action action )
	{
		var button = bar.AddChild<Sandbox.UI.Panel>();
		button.Style.Height = Sandbox.UI.Length.Pixels( 28f );
		button.Style.Padding = Sandbox.UI.Length.Pixels( 8f );
		button.Style.AlignItems = Sandbox.UI.Align.Center;
		button.Style.Set( "background-color", "#ececee" );
		button.Style.Cursor = "pointer";
		button.Style.PointerEvents = Sandbox.UI.PointerEvents.All;
		var word = button.AddChild( new Sandbox.UI.Label( text ) );
		word.Style.FontSize = Sandbox.UI.Length.Pixels( 13f );
		word.Style.FontColor = new Color( 0.07f, 0.075f, 0.086f );
		word.Style.PointerEvents = Sandbox.UI.PointerEvents.None;
		button.AddEventListener( "onclick", action );
	}

	void ShowContent( Sandbox.UI.Panel frame, Sandbox.UI.Panel bar )
	{
		var local = Connection.Local;
		var player = local is null ? "" : local.DisplayName ?? "";
		var players = Connection.All.Count.ToString();
		var host = Networking.ServerName ?? "";
		var map = SuperuserPlayerCommandsServer.MapTitle() ?? "";
		if ( _pendingHttps )
		{
			var address = SuperuserMotdMarkup.Page( _pendingUrl, player, players, host, map, true );
			if ( !SuperuserMotdMarkup.IsAddress( address, true ) )
			{
				frame.AddChild( new Sandbox.UI.Label( "Invalid web address." ) );
				return;
			}
			var preview = frame.AddChild( new SuperuserMotdWebPreview( address ) );
			System.Action open = preview.OpenBrowser;
			PageButton( bar, "Open in browser", open );
			return;
		}

		var scroll = frame.AddChild<Sandbox.UI.Panel>();
		scroll.Style.FlexDirection = Sandbox.UI.FlexDirection.Column;
		scroll.Style.FlexGrow = 1;
		scroll.Style.MinHeight = Sandbox.UI.Length.Pixels( 0f );
		scroll.Style.Padding = Sandbox.UI.Length.Pixels( 16f );
		scroll.Style.Set( "overflow-y", "scroll" );
		foreach ( var part in SuperuserMotdHtml.Render( _pendingUrl, player, players, host, map ) )
		{
			var body = scroll.AddChild<Sandbox.UI.Label>( "motd-html" );
			body.IsRich = true;
			body.Tokenize = false;
			body.Text = part;
			body.Style.PointerEvents = Sandbox.UI.PointerEvents.All;
			body.Style.FlexShrink = 0;
			body.Style.Width = Sandbox.UI.Length.Percent( 100f );
			body.Style.FontSize = Sandbox.UI.Length.Pixels( 15f );
			body.Style.FontColor = new Color( 0.925f, 0.925f, 0.933f );
			body.Style.WhiteSpace = Sandbox.UI.WhiteSpace.PreWrap;
			body.Style.WordBreak = Sandbox.UI.WordBreak.BreakAll;
		}
	}

	public void Open( SuperuserMotdDocument document )
	{
		_document = document;
		_pendingUrl = null;
		if ( Panel is null ) return;
		if ( _backdrop is not null && _backdrop.IsValid() ) _backdrop.Delete( true );
		_backdrop = null;
		_view = null;
		_open = true;
		// The backdrop takes the mouse (as the menu's root does): set in code, so the cursor never waits on a stylesheet
		_backdrop = Panel.AddChild<Sandbox.UI.Panel>();
		_backdrop.Style.Position = Sandbox.UI.PositionMode.Absolute;
		_backdrop.Style.Left = Sandbox.UI.Length.Pixels( 0f );
		_backdrop.Style.Top = Sandbox.UI.Length.Pixels( 0f );
		_backdrop.Style.Width = Sandbox.UI.Length.Percent( 100f );
		_backdrop.Style.Height = Sandbox.UI.Length.Percent( 100f );
		_backdrop.Style.Set( "background-color", document.Background );
		_backdrop.Style.PointerEvents = Sandbox.UI.PointerEvents.All;
		_backdrop.Style.JustifyContent = Sandbox.UI.Justify.Center;
		_backdrop.Style.AlignItems = Sandbox.UI.Align.Center;
		_view = _backdrop.AddChild( new SuperuserMotdView() );
		_scale = -1f;
		System.Action closed = Close;
		_view.Closed = closed;
		var local = Connection.Local;
		_view.Show( document, local is null ? "" : local.DisplayName, Connection.All.Count.ToString() );
		Fit();
	}

	/// <summary>Whether the message is on screen (the cursor is its own then).</summary>
	public bool IsOpen => _open;

	public void Close()
	{
		_open = false;
		_pendingUrl = null;
		if ( _backdrop is not null && _backdrop.IsValid() ) _backdrop.Delete( true );
		_backdrop = null;
		_view = null;
	}

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		if ( Panel is not null ) Panel.Style.PointerEvents = Sandbox.UI.PointerEvents.None;
		if ( !string.IsNullOrEmpty( _pendingUrl ) && !_open ) ShowPage();
		else if ( _document is not null && !_open ) Open( _document );
	}

	protected override void OnUpdate()
	{
		if ( !_open || _view is null ) return;
		Fit();
	}

	// Smaller screens shrink the window to fit, keeping its shape
	void Fit()
	{
		var size = Panel.Box.Rect.Size * Panel.ScaleFromScreen;
		if ( size.x <= 0f || size.y <= 0f ) return;
		var scale = Math.Min( 1f, Math.Min( (size.x - Margin) / _document.Width, (size.y - Margin) / _document.Height ) );
		scale = MathF.Round( scale * 100f ) / 100f;
		if ( scale == _scale ) return;
		_scale = scale;
		_view.Style.Set( "transform", scale < 1f ? $"scale( {scale:0.00} )" : "none" );
	}
}
