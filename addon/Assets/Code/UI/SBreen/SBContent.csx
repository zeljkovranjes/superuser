/// <summary>Page-local editor bindings. External addresses go through host trust and native consent on click only.</summary>
public sealed class SBContent : Sandbox.UI.Panel
{
	SBViewWire _node;
	bool _preview;
	Dictionary<string, string> _values;
	string _bind;
	string _last;
	string _toolbar;
	float _due;
	SuperuserCodeEntry _editor;
	Sandbox.UI.Panel _bar;
	Sandbox.UI.Panel _output;
	string _lastFormat;
	SuperuserMenuSettingRow _body;
	SuperuserMenuSettingRow _format;

	public static void Add( Sandbox.UI.Panel parent, SBViewWire view, Dictionary<string, string> values, bool preview )
	{
		var part = parent.AddChild( new SBContent() );
		part.AddClass( "sb-content" );
		part._node = view;
		part._values = values;
		part._preview = preview;
		if ( view.Kind == "ui.webView" ) { part.Web(); return; }
		part._bind = part._node.Arg( "bind", 1, "" );
		if ( view.Kind == "ui.richTextEditor" ) part.Editor();
		else part.Draw();
	}

	public static void Refresh( Sandbox.UI.Panel root, Dictionary<string, string> values )
	{
		// Do not modify the panel tree while enumerating its descendants.
		foreach ( var child in root.Descendants )
			if ( child is SBContent part && part._values == values && (part._node.Kind == "ui.richText" || part._node.Kind == "ui.html") ) part.Schedule();
	}

	public void Schedule() => _due = RealTime.Now + 0.055f;

	// Never copy setting drafts into the command argument dictionary or another module's controls.
	public bool Watch( List<SuperuserMenuSettingRow> rows )
	{
		if ( _node.Kind != "ui.html" ) return false;
		if ( _body is not null && (!_body.IsValid() || _body.IsDeleting) ) { _body = null; Schedule(); }
		if ( _format is not null && (!_format.IsValid() || _format.IsDeleting) ) { _format = null; Schedule(); }
		var body = _node.Module + "." + _node.Arg( "draftContent", -1, "" );
		var format = _node.Module + "." + _node.Arg( "draftFormat", -1, "" );
		foreach ( var row in rows )
		{
			if ( row.DraftKey == body ) _body = row;
			if ( row.DraftKey == format ) _format = row;
		}
		return _body is not null || _format is not null;
	}

	void Draw()
	{
		var value = _bind != "" && _values.ContainsKey( _bind ) ? _values[_bind] : _body is not null ? _body.DraftText : _node.Arg( "content", 0, "" );
		var format = _format is not null ? _format.DraftText : _node.Arg( "format", -1, "html" );
		if ( _last == value && _lastFormat == format ) return;
		_last = value;
		_lastFormat = format;
		DeleteChildren( true );
		if ( _node.Kind == "ui.richText" ) { SBRich.Render( this, value, _preview ); return; }
		System.Action<string> open = null;
		if ( !_preview ) open = url => { SBWebAccess.Prompt( this, url ); };
		if ( format == "html" ) SBHtmlRender.Render( this, value, open );
		else if ( format == "markdown" ) new SBMarkdownView().Draw( this, value, open, null, "" );
		else SBRegistryRow.Plain( this, "sb-copy", value );
		if ( ChildrenCount == 0 && !string.IsNullOrWhiteSpace( value ) )
			SBRegistryRow.Plain( this, "sb-copy", "No displayable content. Use up to 4096 characters." );
	}

	void Editor()
	{
		AddClass( "sb-composer" );
		_bar = AddChild<Sandbox.UI.Panel>( "sb-tools" );
		_toolbar = "," + _node.Arg( "toolbar", 2, "" ).Replace( " ", "" ).ToLowerInvariant() + ",";
		Tool( "h1", "H1", "# ", "", "Heading" );
		Tool( "h2", "H2", "## ", "", "Heading" );
		Tool( "h3", "H3", "### ", "", "Heading" );
		Tool( "bold", "B", "**", "**", "text" );
		Tool( "italic", "I", "*", "*", "text" );
		Tool( "code", "Code", "`", "`", "code" );
		if ( HasTool( "color" ) )
		{
			var swatch = _bar.AddChild( new SuperuserColourSwatch() );
			swatch.Show( SBTint.Hex( "#79d9cc" ) );
			System.Action<string> sample = hex => swatch.Show( SBTint.Hex( hex ) );
			System.Action<string> change = hex => Wrap( "[" + SBTint.Hex( hex ) + "]", "[/]", "text" );
			if ( !_preview ) swatch.EditHex( sample, change );
		}
		Tool( "list", "List", "- ", "", "Item" );
		Tool( "numbered", "1.", "1. ", "", "Item" );
		Tool( "callout", "Note", "> ", "", "Note" );
		Tool( "divider", "Rule", "\n---\n", "", "" );
		Tool( "link", "Copy link", "[", "](https://sbox.game)", "Link" );
		_editor = AddChild( new SuperuserCodeEntry() );
		_editor.AddClass( "sb-writing superuser-field" );
		_editor.Multiline = true;
		_editor.MostLength = SBViewWire.MaxText;
		_editor.ReadOnly = _preview;
		_editor.LoadText( _bind != "" && _values.ContainsKey( _bind ) ? _values[_bind] : _node.Arg( "value", 0, "" ) );
		_last = _editor.Source;
		if ( _bind != "" ) _values[_bind] = _last;
		else
		{
			_output = AddChild<Sandbox.UI.Panel>( "sb-content sb-inline-preview superuser-scroll" );
			SBRich.Render( _output, _last, _preview );
		}
	}

	bool HasTool( string key ) => _toolbar == ",," || _toolbar.Contains( "," + key + "," );

	void Tool( string key, string caption, string left, string right, string hint )
	{
		if ( !HasTool( key ) ) return;
		System.Action apply = () => Wrap( left, right, hint );
		SuperuserFilterChip.Add( _bar, caption, "", apply );
	}

	void Wrap( string left, string right, string hint )
	{
		if ( _preview ) return;
		var from = _editor.SelectionFrom;
		var to = _editor.SelectionTo;
		var value = from == to ? hint : _editor.Source.Substring( from, to - from );
		if ( !_editor.ReplaceRange( from, to, left + value + right ) ) return;
		_editor.Focus();
		_editor.SelectRange( from + left.Length, from + left.Length + value.Length );
	}

	void Web()
	{
		var url = _node.Arg( "url", 0, "" );
		var domain = SBWebPolicy.Host( url );
		var card = AddChild<Sandbox.UI.Panel>( "sb-site" );
		SBRegistryRow.Plain( card, "sb-copy sb-bold", _node.Arg( "fallbackTitle", 1, "Website" ) );
		if ( domain == "" ) { SuperuserStatusBadge.Add( card, "Requires a public HTTPS address", "warn" ); return; }
		SuperuserStatusBadge.Add( card, _preview ? "Preview only" : "External content", "warn" );
		SBRegistryRow.Plain( card, "sb-copy", _node.Arg( "fallbackText", 2, "Open this site only if you trust its address." ) );
		SBRegistryRow.Plain( card, "sb-code", url );
		var actions = card.AddChild<Sandbox.UI.Panel>( "sb-site-actions" );
		SBRegistryRow.Plain( actions, "sb-copy sb-bold", domain );
		if ( _preview ) return;
		// WebPanel has no redirect veto. A post-navigation URL check is already too late.
		if ( _node.Arg( "trusted", -1, "false" ) == "true" )
		{
			System.Action open = () => { SBWebAccess.Prompt( this, url ); };
			actions.AddChild( new SuperuserButton( "Open site", "ghost", open ) );
		}
		else SuperuserStatusBadge.Add( actions, "Not trusted", "warn" );
		SBRich.Copy( actions, "Copy URL", url, false );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _editor is not null && _last != _editor.Source )
		{
			_last = _editor.Source;
			if ( _bind != "" ) _values[_bind] = _last;
			_due = RealTime.Now + 0.065f;
		}
		if ( _due == 0f || RealTime.Now < _due ) return;
		_due = 0f;
		if ( _editor is null ) { Draw(); return; }
		if ( _output is not null ) { _output.DeleteChildren( true ); SBRich.Render( _output, _last, _preview ); return; }
		var at = Parent;
		while ( at is not null && at is not SBPage ) at = at.Parent;
		if ( at is not null ) Refresh( at, _values );
	}
}
