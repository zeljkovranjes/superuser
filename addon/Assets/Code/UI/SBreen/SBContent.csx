/// <summary>Page-local editor bindings. Only the clicked web card can allocate a browser.</summary>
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
	Sandbox.UI.WebPanel _web;
	string _url;
	string _domain;
	string _location;
	SuperuserButton _open;
	Sandbox.UI.Panel _fallback;
	float _timeout;

	public static void Add( Sandbox.UI.Panel parent, SBView view, Dictionary<string, string> values, bool preview )
	{
		var part = parent.AddChild( new SBContent() );
		part.AddClass( "sb-content" );
		part._node = new SBViewWire();
		part._node.Spec = view;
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
			if ( child is SBContent part && part._values == values && part._node.Kind == "ui.richText" ) part._due = RealTime.Now + 0.055f;
	}

	void Draw()
	{
		var value = _bind != "" && _values.ContainsKey( _bind ) ? _values[_bind] : _node.Arg( "content", 0, "" );
		if ( _last == value ) return;
		_last = value;
		DeleteChildren( true );
		SBRich.Render( this, value, _preview );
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
		FilterChip.Add( _bar, caption, "", apply );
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
		_url = _node.Arg( "url", 0, "" );
		_domain = SBWebPolicy.Host( _url );
		var header = SectionHeader.Add( this, _node.Arg( "fallbackTitle", 1, "Website" ) );
		if ( _domain == "" ) { StatusBadge.Add( header, "Requires a public HTTPS address", "warn" ); return; }
		StatusBadge.Add( header, _domain, "info" );
		System.Action step = () => { if ( _web is not null ) CloseWeb(); else LoadWeb(); };
		_open = header.AddChild( new SuperuserButton( "Load page", "ghost", step ) );
		_open.SetClass( "hidden", _preview );
		_fallback = AddChild<Sandbox.UI.Panel>( "sb-site" );
		StatusBadge.Add( _fallback, _preview ? "Preview only" : "External content", "warn" );
		SBRegistryRow.Plain( _fallback, "sb-copy", _node.Arg( "fallbackText", 2, "Copy the address to open this page in a browser." ) );
		SBRegistryRow.Plain( _fallback, "sb-code", _url );
		SBRich.Copy( _fallback, "Copy URL", _url, _preview );
	}

	void LoadWeb()
	{
		if ( _preview || _domain == "" || _web is not null ) return;
		try
		{
			// WebPanel exposes no pre-navigation veto. Keep the external surface non-interactive,
			// load on explicit request and discard redirects. Input and close chrome always stay native.
			_web = AddChild<Sandbox.UI.WebPanel>( "sb-site-body" );
			_web.Style.PointerEvents = Sandbox.UI.PointerEvents.None;
			_web.AcceptsFocus = false;
			_web.Url = _url;
			_location = _url;
			_timeout = RealTime.Now + 8f;
			_open.Text = "× Close";
			_fallback.AddClass( "hidden" );
		}
		catch ( Exception ) { CloseWeb(); }
	}

	void CloseWeb()
	{
		if ( _web is not null ) _web.Delete( true );
		_web = null;
		_open.Text = "Load page";
		_fallback.RemoveClass( "hidden" );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _web is not null )
		{
			try
			{
				var url = _web.Url;
				if ( url != _location && !string.IsNullOrEmpty( url ) )
				{
					if ( SBWebPolicy.Host( url ) != _domain ) { CloseWeb(); return; }
					_location = url;
				}
				if ( _web.Style.BackgroundImage is null && RealTime.Now > _timeout ) CloseWeb();
			}
			catch ( Exception ) { CloseWeb(); }
		}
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
