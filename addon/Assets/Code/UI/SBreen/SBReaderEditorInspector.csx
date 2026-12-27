/// <summary>Inspector for the active reader tab. Inputs write only to the local draft.</summary>
public sealed class SBReaderEditorInspector : Sandbox.UI.Panel
{
	SBReaderEditor _owner;
	SBReaderEditorDraft _draft;
	List<System.Action> _inputs = new List<System.Action>();
	SuperuserButton _notify;
	Sandbox.UI.Label _revision;
	SuperuserCodeEntry _body;
	Sandbox.UI.Label _length;
	string _bodyKey;
	string _focusHint, _focusText;
	System.Action<bool> _history;

	public SBReaderEditorInspector( SBReaderEditor owner )
	{
		_owner = owner;
		_history = owner.HistoryStep;
		AddClass( "reader-properties superuser-scroll" );
		CanDragScroll = false;
	}

	public void Show( string tab, bool top )
	{
		SuperuserMenuSections.ReleaseKeys( this );
		_owner.ParkDomain();
		_inputs.Clear();
		_body = null;
		_notify = null;
		DeleteChildren( true );
		if ( top ) ScrollOffset = Vector2.Zero;
		_draft = _owner.Draft;
		if ( tab == "pages" ) Pages();
		else if ( tab == "design" ) Appearance();
		else Behavior();
	}

	public void RememberFocus( bool samePage )
	{
		_focusHint = null;
		if ( !samePage || !HasFocus ) return;
		foreach ( var panel in Descendants )
		{
			if ( panel is not SuperuserEntry field || !field.HasFocus || field.HistoryStep is null ) continue;
			_focusHint = field == _body ? _bodyKey : field.Placeholder;
			_focusText = field.Text ?? "";
			return;
		}
	}

	public void RestoreFocus()
	{
		if ( _focusHint is null ) return;
		foreach ( var panel in Descendants )
		{
			if ( panel is not SuperuserEntry field || field.HistoryStep is null ) continue;
			if ( (field == _body ? _bodyKey : field.Placeholder) != _focusHint ) continue;
			var text = field.Text ?? "";
			var at = text.Length - SuperuserCodeHistory.CommonSuffix( _focusText, text, Math.Min( _focusText.Length, text.Length ) );
			if ( field == _body ) { _body.FocusEditor(); _body.PutCaret( at ); }
			else { field.Focus(); field.CaretPosition = at; }
			break;
		}
		_focusHint = null;
		_focusText = null;
	}

	public void Pull()
	{
		foreach ( var input in _inputs ) input();
		if ( _body is null || _body.Source == _draft.Get( _bodyKey ) ) return;
		_draft.Set( _bodyKey, _body.Source );
		_length.Text = _body.Source.Length + " / " + SuperuserSettingDefinition.MaximumDocumentLength;
		_owner.Continuous( _body, false );
	}

	public void Status( bool busy, bool dirty )
	{
		if ( _notify is null ) return;
		var revision = _draft.Number( _draft.RevisionKey );
		_revision.Text = "Version " + revision;
		var reason = _owner.PreviewOnly ? "Preview only" : busy ? "Saving…" : dirty ? "Save the design first." : _draft.Get( "show_on_join" ) != "true" ? "Enable Show on Join first." : revision >= _draft.Fields[_draft.RevisionKey].Max ? "Revision limit reached." : "";
		_notify.SetEnabled( reason == "", reason );
	}

	Sandbox.UI.Panel Line( string title )
	{
		var row = AddChild<Sandbox.UI.Panel>( "reader-line" );
		if ( title != "" ) SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( title, "reader-key" ) ) ).Tooltip = title;
		return row;
	}

	void Help( string text )
	{
		AddChild( new Sandbox.UI.Label( text, "reader-help" ) );
	}

	void Text( string name, string value, string hint, int max, System.Action<string> change, bool design )
	{
		var row = name == "" ? this : Line( name );
		var field = SuperuserSearchInput.Plain( row, hint, hint, max );
		field.HistoryStep = _history;
		field.Text = value;
		System.Action read = () =>
		{
			var next = field.Text ?? "";
			if ( next == value ) return;
			value = next;
			change( next );
			_owner.Continuous( field, design );
		};
		_inputs.Add( read );
	}

	void Toggle( string title, bool value, System.Action<bool> set, bool design )
	{
		var toggle = Line( title ).AddChild( new SuperuserToggle() );
		toggle.Set( value, false );
		System.Action<bool> change = next => { set( next ); _owner.Edited( design ); };
		toggle.Changed = change;
	}

	void Number( string title, int value, int min, int max, string unit, System.Action<int> set )
	{
		var control = Line( title ).AddChild( new SuperuserScrubField { TrackDrag = true } );
		control.Build( min, max, 1, value, unit, false );
		System.Action<float> change = next => { set( (int)next ); _owner.Continuous( control, true ); };
		control.Changed = change;
	}

	void Tint( string title, string value, System.Action<string> set )
	{
		System.Action<string> change = next => { set( next ); _owner.Edited( true ); };
		SBRecordFieldEditor.ColorField( Line( title ), value, change );
	}

	void Choice( string title, string value, string options, System.Action<string> set, bool design )
	{
		var dropdown = Line( title ).AddChild( new SuperuserDropdown() );
		foreach ( var word in options.Split( ',' ) )
		{
			var pair = word.Split( ':' );
			dropdown.Add( pair[0], pair.Length == 1 ? pair[0] : pair[1] );
		}
		dropdown.Set( value, false );
		System.Action<string> change = next => { set( next ); _owner.Edited( design ); };
		dropdown.Changed = change;
	}

	void Pages()
	{
		var header = SuperuserSectionHeader.Add( this, "Pages" );
		SuperuserStatusBadge.Add( header, _draft.Count + " / " + _draft.Order.Length, "" );
		System.Action add = () => { Pull(); _draft.Add( false ); _owner.Rebuild( false ); };
		var room = _draft.Count < _draft.Order.Length;
		var button = header.AddChild( new SuperuserButton( "Add Page", "secondary", add ) );
		button.LeadingIcon( "add" );
		button.SetEnabled( room, "All page slots are in use." );
		if ( room ) button.Tooltip = "Show the next saved page: " + _draft.PageName( _draft.Count );
		var pages = AddChild<Sandbox.UI.Panel>( "reader-pages" );
		for ( int i = 0; i < _draft.Count; i++ ) PageRow( pages, i, room );
		var slot = _draft.Slot( _draft.Selected );
		var website = _draft.External( _draft.Selected );
		var format = _draft.Get( "format" + slot );
		var sources = AddChild( new SuperuserSegmented() );
		sources.AddClass( "reader-sources" );
		sources.Add( "markdown", "Markdown / Rich Text", "", "Format text with Markdown" ).AddClass( "reader-markdown" );
		sources.Add( "html", "Raw HTML/CSS", "", "Safe local markup" );
		sources.Add( "website", "HTML URL", "", "Load an HTML page from a trusted HTTPS address" );
		sources.Set( website ? "website" : format, false );
		System.Action<string> change = value => { Pull(); _draft.Source( value ); _owner.Rebuild( false ); };
		sources.Changed = change;
		if ( website )
		{
			System.Action<string> url = value => { _draft.Set( "url" + slot, value.Trim() ); };
			Text( "HTML page URL", _draft.Get( "url" + slot ), "https://example.com/motd.html", 256, url, false );
			_owner.Domain.Parent = this;
			Help( "Loads inside the MOTD, with its own styles, images and scripts." );
			System.Action<string> fallback = value => { Pull(); _draft.Set( "format" + slot, value ); _owner.Rebuild( false ); };
			Choice( "Local fallback", format, "markdown:Markdown,html:HTML/CSS", fallback, false );
		}
		if ( _draft.HasWebsite( _draft.Selected ) )
		{
			System.Action<string> site = value => { _draft.Set( "website" + slot, value.Trim() ); };
			Text( "Website URL", _draft.Get( "website" + slot ), "https://example.com", 256, site, false );
			_owner.Site.Parent = this;
			Help( "Optional. Adds a button that opens this site in the player's browser." );
		}
		_bodyKey = "body" + slot;
		var row = Line( "" );
		var html = format == "html";
		Tool( row, "Heading", html ? "<h1>" : "# ", html ? "</h1>" : "\n" );
		Tool( row, "Bold", html ? "<strong>" : "**", html ? "</strong>" : "**" );
		Tool( row, "Link", html ? "<a href=\"https://example.com/\">" : "[", html ? "</a>" : "](https://example.com/)" );
		if ( !html ) Tool( row, "Image", "![", "](https://example.com/image.png)" );
		_length = row.AddChild( new Sandbox.UI.Label( "", "reader-number" ) );
		_body = AddChild( new SuperuserCodeEntry() );
		_body.AddClass( "superuser-field reader-body" );
		_body.Multiline = true;
		_body.IsCode = false;
		_body.HistoryStep = _history;
		_body.MostLength = SuperuserSettingDefinition.MaximumDocumentLength;
		_body.LoadText( _draft.Get( _bodyKey ) );
		if ( !html )
			foreach ( var child in _body.Children )
				if ( child.HasClass( "content-label" ) ) child.Style.Set( "white-space", "pre-line" );
		System.Action<string> refused = text => { _owner.Warn( "Page too long. Paste up to " + _body.MostLength + " characters in total." ); };
		_body.Refused = refused;
		_length.Text = _body.Source.Length + " / " + _body.MostLength;
		if ( html ) Help( "Local HTML only. Put CSS in a <style> block. Scripts and remote assets are not supported." );
		else Help( "Markdown supports tables, tasks, code, links and images. Use trusted HTTPS domains. Up to 4 images, 2 MiB each. Preview shows alt text only." );
		if ( website ) Help( "Players see this fallback if the HTML page can't load." );
	}

	void Tool( Sandbox.UI.Panel row, string label, string before, string after )
	{
		System.Action insert = () =>
		{
			var start = _body.SelectionFrom;
			var end = _body.SelectionTo;
			var word = start == end ? label : _body.Source.Substring( start, end - start );
			if ( !_body.ReplaceRange( start, end, before + word + after ) ) { _owner.Warn( "Shorten the page before inserting more text." ); return; }
			_body.FocusEditor();
			_body.SelectRange( start + before.Length, start + before.Length + word.Length );
			Pull();
		};
		row.AddChild( new SuperuserButton( label, "ghost", insert ) );
	}

	void PageRow( Sandbox.UI.Panel pages, int index, bool room )
	{
		var active = index == _draft.Selected;
		var row = pages.AddChild<Sandbox.UI.Panel>( "reader-page-row" );
		row.SetClass( "selected", active );
		row.AddChild( new Sandbox.UI.Label( (index + 1).ToString(), "reader-index" ) );
		if ( active )
		{
			var key = "label" + _draft.Slot( index );
			var field = SuperuserSearchInput.Plain( row, "Page name", "Edit the selected page name", 28 );
			field.HistoryStep = _history;
			var old = _draft.Get( key );
			field.Text = old;
			System.Action read = () =>
			{
				var value = field.Text ?? "";
				if ( value == old ) return;
				old = value;
				_draft.Set( key, value.Trim() );
				_owner.Continuous( field, false );
			};
			_inputs.Add( read );
		}
		else
		{
			System.Action select = () => { _owner.Pick( index ); };
			var choose = row.AddChild( new SuperuserButton( "", "ghost reader-select", select ) );
			SBRegistryRow.SetPlain( choose.Caption, _draft.PageName( index ) );
			choose.Tooltip = _draft.PageName( index );
		}
		System.Action up = () => { Pull(); _draft.Move( index, index - 1 ); _owner.Rebuild( false ); };
		System.Action down = () => { Pull(); _draft.Move( index, index + 1 ); _owner.Rebuild( false ); };
		System.Action duplicate = () => { _owner.PageAction( index, true ); };
		System.Action remove = () => { _owner.PageAction( index, false ); };
		row.AddChild( new SuperuserIconButton( "chevron-up", "Move up", "", up ) ).SetEnabled( index > 0, "First page" );
		row.AddChild( new SuperuserIconButton( "chevron-down", "Move down", "", down ) ).SetEnabled( index + 1 < _draft.Count, "Last page" );
		row.AddChild( new SuperuserIconButton( "copy", "Duplicate page", "", duplicate ) ).SetEnabled( room, "All page slots are in use." );
		row.AddChild( new SuperuserIconButton( "delete", "Delete page", "", remove ) ).SetEnabled( _draft.Count > 1, "Keep at least one page." );
	}

	void Appearance()
	{
		var style = _draft.Design;
		var tools = Line( "" );
		var presets = tools.AddChild( new SuperuserDropdown() );
		presets.Add( "", "Choose a preset…" );
		foreach ( var preset in new string[] { "Superuser Dark", "Frosted Glass", "Minimalist", "Hero Banner" } ) presets.Add( preset, preset );
		presets.Set( "", false );
		System.Action<string> load = value => { if ( value != "" ) Preset( value ); };
		presets.Changed = load;
		System.Action reset = () => { _owner.StyleChanged( new SBReaderStyle() ); };
		System.Action import = () => { _owner.Transfer( false ); };
		System.Action export = () => { _owner.Transfer( true ); };
		tools.AddChild( new SuperuserIconButton( "reset", "Reset appearance", "", reset ) );
		tools.AddChild( new SuperuserIconButton( "upload", "Import layout", "", import ) );
		tools.AddChild( new SuperuserIconButton( "download", "Export layout", "", export ) );
		var layout = AddChild( new SuperuserSegmented() );
		layout.Add( "sidebar", "Sidebar", "", "" );
		layout.Add( "tabs", "Top Tabs", "", "" );
		layout.Add( "canvas", "Full-Bleed", "", "Only the first page is visible to readers" );
		layout.Set( style.Navigation, false );
		System.Action<string> navigate = value => { style.Navigation = value; _owner.Edited( true ); };
		layout.Changed = navigate;
		System.Action<string> title = value => { _draft.Set( "title", value.Trim() ); };
		Text( "Window title", _draft.Get( "title" ), "Server information", 64, title, false );
		System.Action<int> width = value => { style.Width = value; };
		System.Action<int> height = value => { style.Height = value; };
		System.Action<int> padding = value => { style.Padding = value; };
		System.Action<int> spacing = value => { style.Spacing = value; };
		System.Action<int> radius = value => { style.Radius = value; };
		System.Action<int> blur = value => { style.Blur = value; };
		System.Action<int> dim = value => { style.Dim = value; };
		System.Action<int> shadow = value => { style.Shadow = value; };
		Number( "Width", style.Width, 420, 1320, "px", width );
		Number( "Height", style.Height, 360, 950, "px", height );
		Number( "Backdrop blur", style.Blur, 0, 24, "px", blur );
		Number( "Backdrop dim", style.Dim, 0, 90, "%", dim );
		Number( "Corner radius", style.Radius, 0, 32, "px", radius );
		Number( "Shadow", style.Shadow, 0, 48, "px", shadow );
		Number( "Padding", style.Padding, 8, 52, "px", padding );
		Number( "Spacing", style.Spacing, 0, 24, "px", spacing );
		SuperuserSectionHeader.Add( this, "Palette" );
		System.Action<bool> theme = on => { style.MatchTheme = on; _owner.Rebuild( false ); };
		Toggle( "Match Superuser Theme", style.MatchTheme, theme, true );
		System.Action<string> accent = value => { style.Accent = value; };
		System.Action<string> bg = value => { style.Background = value; };
		System.Action<string> surface = value => { style.Surface = value; };
		System.Action<string> fg = value => { style.Foreground = value; };
		System.Action<string> heading = value => { style.Heading = value; };
		if ( !style.MatchTheme ) Tint( "Accent", style.Accent, accent );
		Tint( "Background", style.Background, bg );
		Tint( "Surface", style.Surface, surface );
		Tint( "Text", style.Foreground, fg );
		Tint( "Headings", style.Heading, heading );
		SuperuserSectionHeader.Add( this, "Typography" );
		System.Action<string> font = value => { style.Font = value; };
		System.Action<string> alignment = value => { style.Alignment = value; };
		System.Action<int> size = value => { style.FontSize = value; };
		System.Action<int> titleSize = value => { style.TitleSize = value; };
		Choice( "Typeface", style.Font, "Gothic A1,Inter,Roboto Mono", font, true );
		Choice( "Alignment", style.Alignment, "left:Left,center:Center,right:Right", alignment, true );
		Number( "Text size", style.FontSize, 12, 24, "px", size );
		Number( "Heading size", style.TitleSize, 18, 46, "px", titleSize );
		SuperuserSectionHeader.Add( this, "Header & banner" );
		System.Action<bool> show = on => { style.ShowTitle = on; };
		System.Action<bool> lines = on => { style.ShowDividers = on; };
		System.Action<string> banner = value => { style.Banner = value; };
		System.Action<string> sub = value => { style.Subtitle = value; };
		System.Action<string> image = value => { style.BannerImage = value; };
		Toggle( "Show title", style.ShowTitle, show, true );
		Toggle( "Show dividers", style.ShowDividers, lines, true );
		Text( "Banner", style.Banner, "Optional eyebrow", 48, banner, true );
		Text( "Subtitle", style.Subtitle, "Optional subtitle", 90, sub, true );
		Text( "Image", style.BannerImage, "ui/banner.png", 128, image, true );
		Help( "Use a packaged PNG, JPG or WebP asset path, not a URL." );
		System.Action<bool> gradient = on => { style.Gradient = on ? style.Accent : ""; _owner.Rebuild( false ); };
		Toggle( "Gradient", style.Gradient != "", gradient, true );
		System.Action<string> stop = value => { style.Gradient = value; };
		if ( style.Gradient != "" ) Tint( "Gradient start", style.Gradient, stop );
		SuperuserSectionHeader.Add( this, "Footer & actions" );
		System.Action<string> footer = value => { style.Footer = value; };
		System.Action<string> accept = value => { style.Accept = value; };
		System.Action<string> copy = value => { style.CopyLabel = value; };
		System.Action<string> payload = value => { style.CopyText = value; };
		Text( "Footer", style.Footer, "Optional message", 64, footer, true );
		Text( "Primary button", style.Accept, "Button text", 26, accept, true );
		Text( "Copy button", style.CopyLabel, "Copy invite link", 26, copy, true );
		Text( "Copy text", style.CopyText, "Text or URL to copy", 256, payload, true );
		Help( "Leave the copy text empty to hide the shortcut." );
	}

	void Preset( string name )
	{
		Pull();
		var old = _draft.Design;
		var style = new SBReaderStyle { Accept = old.Accept, CopyLabel = old.CopyLabel, CopyText = old.CopyText, HideToday = old.HideToday, Footer = old.Footer };
		if ( name == "Frosted Glass" )
		{
			style.Navigation = "tabs"; style.Radius = 24; style.Blur = 22; style.Dim = 40;
			style.MatchTheme = false; style.Accent = "#91c9ff"; style.Background = "#152133"; style.Surface = "#1d3046"; style.Gradient = "#364e72";
		}
		else if ( name == "Minimalist" )
		{
			style.Navigation = "tabs"; style.Width = 740; style.Height = 510; style.Padding = 24; style.Radius = 5;
			style.Blur = 0; style.Shadow = 0; style.Font = "Inter"; style.ShowDividers = false; style.TitleSize = 22;
			style.MatchTheme = false; style.Accent = "#f0f1f3"; style.Surface = "#121316";
		}
		else if ( name == "Hero Banner" )
		{
			style.Navigation = "canvas"; style.Width = 1040; style.Height = 680; style.Padding = 32; style.Spacing = 14;
			style.Alignment = "center"; style.TitleSize = 40; style.FontSize = 17; style.Banner = "WELCOME";
			style.MatchTheme = false; style.Accent = "#ffc483"; style.Background = "#1e1726"; style.Surface = "#241b30"; style.Gradient = "#794454";
			style.BannerImage = old.BannerImage;
		}
		_owner.StyleChanged( style );
	}

	void Behavior()
	{
		SuperuserSectionHeader.Add( this, "Automatic display" );
		System.Action<bool> join = on => { _draft.Set( "show_on_join", on ? "true" : "false" ); };
		Toggle( "Show on Join", _draft.Get( "show_on_join" ) == "true", join, false );
		System.Action<string> frequency = value => { _draft.Set( "frequency", value ); };
		Choice( "Frequency", _draft.Get( "frequency" ), "EveryJoin:Every Join,Session:Once per Session,Daily:Once per Day", frequency, false );
		var timer = Line( "Read Timer" ).AddChild( new SuperuserSlider { Min = 0, Max = 5, Step = 1, Decimals = 0, Unit = "s" } );
		timer.Set( _draft.Number( "delay" ), false );
		System.Action<float> delay = value => { _draft.Set( "delay", ((int)value).ToString() ); _owner.Continuous( timer, false ); };
		timer.Changed = delay;
		Help( "Delays the primary button only. Close and Esc are always available." );
		System.Action<bool> today = on => { _draft.Design.HideToday = on; };
		Toggle( "Offer ‘Don’t show again today’", _draft.Design.HideToday, today, true );
		if ( _draft.AliasKey is not null )
		{
			var command = "!" + _draft.AliasKey.Substring( 6 );
			SuperuserSectionHeader.Add( this, "Chat command" );
			System.Action<string> alias = value => { _draft.Set( _draft.AliasKey, value.Trim() ); };
			Text( "Extra alias", _draft.Get( _draft.AliasKey ), "Without ! or /", 24, alias, false );
			Help( command + " always works, even with automatic display off. Leave the alias blank to use only " + command + "." );
		}
		SuperuserSectionHeader.Add( this, "Updates" );
		var row = Line( "" );
		System.Action bump = () => { _owner.Save( true ); };
		_notify = row.AddChild( new SuperuserButton( "", "secondary", bump ) );
		SBRegistryRow.SetPlain( _notify.Caption, _owner.NotifyText );
		_revision = row.AddChild( new Sandbox.UI.Label( "", "reader-number" ) );
		Help( "Save first. Notifying increments the version so players see the update on their next join, even if they hid today’s notice." );
	}
}
