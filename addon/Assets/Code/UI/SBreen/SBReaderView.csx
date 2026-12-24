/// <summary>Shared document shell. Only a live owner supplies network, preference, browser and dismissal callbacks.</summary>
public sealed class SBReaderView
{
	public const string ExternalPreference = "pages/external";
	public SuperuserModalShell Frame;
	public SBReaderContent Content = new SBReaderContent();
	public System.Action Closed;
	public System.Action<int> Selected;
	public System.Action<bool> Permission;
	public System.Action<string> Link;
	public List<string> Images;
	public string DismissKey = "";
	public bool Preview;
	public bool Allowed => _allow is not null && _allow.Value;
	public Sandbox.UI.Panel Prompt;
	public Sandbox.UI.Label Source;
	Sandbox.UI.Panel _location;
	Sandbox.UI.Label _path;
	Sandbox.UI.Label _lock;
	SuperuserChip _status;
	SuperuserButton _website;
	SuperuserButton _accept;
	SuperuserToggle _allow;
	SuperuserStatusMark _timer;
	List<SuperuserButton> _side;
	string _url;
	int _duration;
	int _seconds = -1;
	bool _dismiss;
	bool _customAccent;

	public void Build( Sandbox.UI.Panel parent, SBReaderStyle style, string title, List<string> labels, int selected, int delay, bool external )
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
		if ( legacy || external || Images is not null && Images.Count > 0 ) Consent();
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

	void Consent()
	{
		var row = Frame.Footer.AddChild<Sandbox.UI.Panel>( "document-consent" );
		_allow = row.AddChild( new SuperuserToggle() );
		_allow.Set( !Preview && SuperuserUiMemory.GetFlag( ExternalPreference, false ), false );
		_allow.Changed = Permission;
		var label = SBRegistryRow.Plain( row, "document-option", "Allow external pages" );
		System.Action flip = _allow.Flip;
		label.AddEventListener( "onclick", flip );
		_status = SuperuserStatusBadge.Add( row, "", "muted" );
		System.Action copy = () => { if ( !Preview && _url != "" ) SuperuserPlayerMenu.CopyBeside( _website, "Website URL", _url ); };
		_website = SuperuserTagPill.Add( row, "Copy Website URL", "config", copy );
		SuperuserIcons.Add( _website, "copy" );
	}

	void Actions( SBReaderStyle style, int delay )
	{
		if ( style is not null && style.Footer != "" ) SBRegistryRow.Plain( Frame.Footer, "document-footnote superuser-clip", style.Footer );
		var row = Frame.Footer.AddChild<Sandbox.UI.Panel>( "document-actions" );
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

	public void ShowPage( SBDocumentTab tab, bool fits )
	{
		Content.Reset();
		var trusted = tab.Host is not null;
		Content.Images = !Preview && Allowed ? Images : null;
		Content.Origin = trusted ? tab.Host : "";
		var remote = !Preview && trusted && Allowed && fits && Content.Render( tab.Remote, tab.RemoteFormat, Link, false );
		_url = trusted ? tab.Address : "";
		_location.Style.Display = trusted ? Sandbox.UI.DisplayMode.Flex : Sandbox.UI.DisplayMode.None;
		SuperuserIcons.Set( _lock, remote ? "lock" : "globe" );
		Source.Text = trusted ? tab.Host : "";
		_path.Text = trusted ? tab.Path : "";
		if ( _status is not null )
		{
			var status = tab.Address == "" ? "Local page" : !trusted ? "Not on whitelist" : remote ? "HTTPS · Via server"
				: Preview ? "Local preview" : !Allowed ? "Local view" : !fits ? "Local view · Small window"
				: tab.Remote is null ? "Local view · Loading" : "Local fallback";
			_status.Set( status, remote ? "ok" : "muted" );
			_website.Style.Display = trusted ? Sandbox.UI.DisplayMode.Flex : Sandbox.UI.DisplayMode.None;
		}
		if ( remote || Content.Render( tab.Content, tab.Format, Link, true ) ) return;
		SuperuserEmptyState.Add( Content.Body, trusted ? "No local copy available. You can copy the website URL below." : "There is no readable content on this page." );
	}
}
