/// <summary>Shared document shell. Only a live owner supplies network, preference, browser and dismissal callbacks.</summary>
public sealed class SBReaderView
{
	public SuperuserModalShell Frame;
	public SBReaderContent Content = new SBReaderContent();
	public System.Action Closed;
	public System.Action<int> Selected;
	public System.Action<string> Link;

	/// <summary>The page's website button was pressed.</summary>
	public System.Action<string> Visit;
	public List<string> Images;
	public string DismissKey = "";
	public bool Preview;

	/// <summary>The website showing now, or null.</summary>
	public SBWebPage Web { get; private set; }

	/// <summary>The website failed, so the page must be shown again. Comes from inside its own Tick: do it next frame.</summary>
	public System.Action Refresh;
	public Sandbox.UI.Panel Prompt;
	public Sandbox.UI.Label Source;
	Sandbox.UI.Panel _location;
	Sandbox.UI.Label _path;
	Sandbox.UI.Label _lock;
	SuperuserButton _visit;
	SuperuserButton _accept;
	SuperuserStatusMark _timer;
	List<SuperuserButton> _side;
	string _site = "";
	int _duration;
	int _seconds = -1;
	bool _dismiss;
	bool _customAccent;

	public void Build( Sandbox.UI.Panel parent, SBReaderStyle style, string title, List<string> labels, int selected, int delay )
	{
		if ( !parent.HasClass( "sb-document" ) )
		{
			parent.StyleSheet.Load( SBPage.Sheet );
			parent.StyleSheet.Load( "/Code/UI/SBreen/SBDocumentScreen.scss" );
			parent.AddClass( "sb-document" );
		}
		var scrim = parent.AddChild<Sandbox.UI.Panel>( "document-scrim" );
		Frame = scrim.AddChild( new SuperuserModalShell() );
		Frame.BuildShell( "l", "", "", Closed );
		Frame.AddClass( "document-frame" );
		Frame.Body.RemoveClass( "superuser-scroll" );
		var legacy = style is null;
		Frame.SetClass( "legacy", legacy );
		if ( !legacy )
		{
			scrim.Style.BackgroundColor = new Color( 10f / 255f, 12f / 255f, 16f / 255f, style.Dim / 100f );
			scrim.Style.Set( "backdrop-filter", "blur(" + style.Blur + "px)" );
			Frame.Style.Width = Sandbox.UI.Length.Pixels( style.Width );
			Frame.Style.Height = Sandbox.UI.Length.Pixels( style.Height );
			Frame.Style.Set( "border-radius", style.Radius + "px" );
			Frame.Style.Set( "box-shadow", style.Shadow == 0 ? "none" : "0px " + style.Shadow / 3 + "px " + style.Shadow + "px 0px rgba(0,0,0,0.48)" );
			var system = style.MatchTheme ? SuperuserUiSystem.Current() : null;
			Content.Accent = system is not null ? system.Aurora.Accent : SuperuserColours.Parse( style.MatchTheme ? "#79d9cc" : style.Accent ) ?? Color.White;
			_customAccent = !style.MatchTheme;
			Frame.SetClass( "no-dividers", !style.ShowDividers );
		}
		Header( legacy );
		if ( legacy ) SBRegistryRow.Plain( Frame.Body, "document-heading superuser-clip", title );
		var layout = legacy ? "tabs" : style.Navigation;
		Sandbox.UI.Panel pane = Frame.Body;
		if ( labels.Count > 1 && layout == "tabs" ) Tabs( labels, selected, style );
		if ( labels.Count > 1 && layout == "sidebar" )
		{
			pane = Frame.Body.AddChild<Sandbox.UI.Panel>( "document-split" );
			Sidebar( pane, labels, selected, style );
		}
		Content.Build( pane, style, title );
		Prompt = Frame.Footer.AddChild<Sandbox.UI.Panel>( "document-prompt" );
		Prompt.Style.Display = Sandbox.UI.DisplayMode.None;
		Actions( style, delay );
	}

	void Header( bool legacy )
	{
		var titles = Frame.Tools.Parent.GetChild( 0, false );
		titles.DeleteChildren( true );
		var mark = titles.AddChild<Sandbox.UI.Panel>( "document-avatar" );
		var icon = SuperuserIcons.Add( mark, "superuser-mark" );
		if ( !legacy ) icon.Style.FontColor = Content.Accent;
		var identity = titles.AddChild<Sandbox.UI.Panel>( "document-identity" );
		var name = SBChatText.Clean( Networking.ServerName, 96 ).Trim();
		SBRegistryRow.Plain( identity, "modal-title superuser-clip", legacy ? "Server message" : name == "" ? "Server" : name );
		if ( !legacy )
		{
			var game = SBChatText.Clean( Game.Ident, 48 );
			var map = SBChatText.Clean( Networking.MapName, 48 );
			var players = Connection.All.Count + (Networking.MaxPlayers > 0 ? "/" + Networking.MaxPlayers : "")
				+ (Connection.All.Count == 1 && Networking.MaxPlayers <= 0 ? " player" : " players");
			SBRegistryRow.Plain( identity, "document-meta superuser-clip", (game == "" ? "Game" : game) + " · " + (map == "" ? "Map" : map) + " · " + players );
		}
		_location = Frame.Tools.AddChild<Sandbox.UI.Panel>( "document-location" );
		_lock = SuperuserIcons.Add( _location, "lock" );
		Source = SBRegistryRow.Plain( _location, "document-source", "" );
		_path = SBRegistryRow.Plain( _location, "document-path superuser-clip", "" );
		SBRegistryRow.Plain( Frame.CloseButton, "document-close button-label", SuperuserLocale.Text( "Close" ) );
		SBRegistryRow.Plain( Frame.CloseButton, "superuser-kbd", "Esc" );
	}

	static float Channel( float value ) => value <= 0.04045f ? value / 12.92f : MathF.Pow( (value + 0.055f) / 1.055f, 2.4f );

	static Color Contrast( Color color )
	{
		var light = 0.2126f * Channel( color.r ) + 0.7152f * Channel( color.g ) + 0.0722f * Channel( color.b );
		return light > 0.179f ? Color.Black : Color.White;
	}

	Color Surface( Sandbox.UI.Panel panel, SBReaderStyle style )
	{
		var color = SuperuserColours.Parse( style.Surface ) ?? Color.Black;
		panel.Style.BackgroundColor = color;
		return Contrast( color );
	}

	void Tabs( List<string> labels, int selected, SBReaderStyle style )
	{
		var row = Frame.Body.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		var tabs = row.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		tabs.AddClass( "tabs" );
		var ink = style is null ? Color.White : Surface( row, style );
		if ( style is not null ) tabs.GetChild( 0, false ).Style.BackgroundColor = Content.Accent;
		for ( var i = 0; i < labels.Count; i++ )
		{
			var cell = tabs.Add( i.ToString(), "", "", "" );
			var label = SBRegistryRow.Plain( cell, "button-label cell-label superuser-clip", labels[i] );
			if ( style is not null ) label.Style.FontColor = ink;
		}
		tabs.Set( selected.ToString(), false );
		System.Action<string> pick = key => { if ( Selected is not null ) Selected( int.Parse( key ) ); };
		tabs.Changed = pick;
	}

	void Sidebar( Sandbox.UI.Panel pane, List<string> labels, int selected, SBReaderStyle style )
	{
		var rail = pane.AddChild<Sandbox.UI.Panel>( "document-rail" );
		var ink = Surface( rail, style );
		_side = new List<SuperuserButton>();
		for ( var i = 0; i < labels.Count; i++ )
		{
			var index = i;
			System.Action pick = () => { if ( Selected is not null ) Selected( index ); };
			var button = rail.AddChild( new SuperuserButton( "", "ghost", pick ) );
			SBRegistryRow.SetPlain( button.Caption, labels[i] );
			button.Caption.Style.FontColor = ink;
			button.LeadingIcon( i == 0 ? "home" : i == 1 ? "moderation" : i == 2 ? "code" : i == 3 ? "message" : "star" ).Style.FontColor = ink;
			_side.Add( button );
		}
		Select( selected );
	}

	public void Select( int index )
	{
		if ( _side is null ) return;
		for ( var i = 0; i < _side.Count; i++ )
		{
			_side[i].SetClass( "current", i == index );
			if ( i == index ) _side[i].Style.BackgroundColor = Content.Accent.WithAlpha( 0.20f );
			else _side[i].Style.BackgroundColor = null;
		}
	}

	void Actions( SBReaderStyle style, int delay )
	{
		if ( style is not null && style.Footer != "" ) SBRegistryRow.Plain( Frame.Footer, "document-footnote superuser-clip", style.Footer );
		var row = Frame.Footer.AddChild<Sandbox.UI.Panel>( "document-actions" );
		System.Action visit = () => { if ( Visit is not null ) Visit( _site ); };
		_visit = row.AddChild( new SuperuserButton( "", "secondary document-visit", visit ) );
		_visit.LeadingIcon( "pop-out" );
		_visit.Caption.AddClass( "superuser-clip" );
		if ( style is not null && style.HideToday && (Preview || DismissKey != "") )
		{
			_dismiss = !Preview && SBReaderDismiss.Skips( DismissKey );
			SuperuserButton check = null;
			System.Action toggle = () =>
			{
				_dismiss = !_dismiss;
				check.SetClass( "checked", _dismiss );
				if ( !Preview ) SBReaderDismiss.Set( DismissKey, _dismiss );
			};
			check = SuperuserButton.Checkbox( row, "Don't show again today", _dismiss, toggle );
		}
		if ( style is not null && !string.IsNullOrWhiteSpace( style.CopyText ) )
		{
			SuperuserButton chip = null;
			System.Action copy = () => { if ( !Preview ) SuperuserPlayerMenu.CopyBeside( chip, "Copy text", style.CopyText ); };
			chip = SuperuserTagPill.Add( row, "", "config", copy );
			SBRegistryRow.SetPlain( chip.Caption, string.IsNullOrWhiteSpace( style.CopyLabel ) ? "Copy" : style.CopyLabel );
			SuperuserIcons.Add( chip, "copy" );
		}
		_duration = Math.Clamp( delay, 0, 5 );
		var end = row.AddChild<Sandbox.UI.Panel>( "document-end" );
		if ( _duration > 0 ) _timer = end.AddChild( new SuperuserStatusMark( "" ) );
		_accept = end.AddChild( new SuperuserButton( "", "primary", Closed ) );
		SBRegistryRow.SetPlain( _accept.Caption, style is null ? "Accept & Close" : style.Accept );
		Countdown( _duration );
	}

	public void Countdown( int seconds )
	{
		if ( _seconds == seconds ) return;
		_seconds = seconds;
		_accept.SetEnabled( seconds == 0, "" );
		if ( seconds == 0 && _customAccent )
		{
			_accept.Style.BackgroundColor = Content.Accent;
			_accept.Caption.Style.FontColor = Contrast( Content.Accent );
		}
		if ( _timer is null ) return;
		if ( seconds == 0 ) { _timer.Style.Display = Sandbox.UI.DisplayMode.None; return; }
		_timer.Text = seconds + "s";
		_timer.Show( "running", (float)seconds / _duration, false );
	}

	/// <summary>Hands over the open website, so a rebuilt view can go on showing it instead of loading it again.</summary>
	public SBWebPage TakeWeb()
	{
		var web = Web;
		Web = null;
		if ( web is not null ) web.Parent = null;
		return web;
	}

	public void KeepWeb( SBWebPage web ) => Web = web;

	/// <summary>A hidden website would go on playing its sound. True when there was one, to show again later.</summary>
	public bool CloseWeb()
	{
		if ( Web is null ) return false;
		Web.Delete( true );
		Web = null;
		return true;
	}

	void ShowWeb( SBDocumentTab tab )
	{
		if ( tab is null || Web is not null && Web.Address != tab.Address ) CloseWeb();
		Content.Scroll.Style.Display = tab is null ? Sandbox.UI.DisplayMode.Flex : Sandbox.UI.DisplayMode.None;
		if ( tab is null ) return;
		// While its author still types the address, wait for them to finish
		Web ??= new SBWebPage( tab.Address, tab.Host, Preview ? 0.6f : 0f );
		if ( Web.Parent is null ) Content.Scroll.Parent.AddChild( Web );
		System.Action failed = () =>
		{
			tab.Failed = true;
			if ( Refresh is not null ) Refresh();
		};
		Web.Failed = failed;
		Web.Left = Link;
	}

	public void ShowPage( SBDocumentTab tab, bool fits )
	{
		Content.Reset();
		var trusted = tab.Host is not null;
		var web = trusted && fits && tab.Website && !tab.Failed;
		ShowWeb( web ? tab : null );
		Content.Images = Preview ? null : Images;
		Content.Origin = trusted ? tab.Host : "";
		var remote = !Preview && trusted && fits && Content.Render( tab.Remote, tab.RemoteFormat, Link, false );
		_site = tab.Site;
		_visit.Style.Display = _site == "" ? Sandbox.UI.DisplayMode.None : Sandbox.UI.DisplayMode.Flex;
		SBRegistryRow.SetPlain( _visit.Caption, "Visit " + SBWebPolicy.Host( _site ) );
		_visit.Tooltip = _site;
		_location.Style.Display = trusted ? Sandbox.UI.DisplayMode.Flex : Sandbox.UI.DisplayMode.None;
		SuperuserIcons.Set( _lock, remote || web ? "lock" : "globe" );
		Source.Text = trusted ? tab.Host : "";
		_path.Text = !trusted ? "" : tab.Failed || tab.Remote == "" ? " · didn't load" : tab.Path;
		if ( web || remote || Content.Render( tab.Content, tab.Format, Link, true ) ) return;
		SuperuserEmptyState.Add( Content.Body, trusted ? "This page can't be shown right now." : "There is no readable content on this page." );
	}
}
