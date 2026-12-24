/// <summary>Native document blocks. Never pass text to a rich label, a stylesheet or a browser.</summary>
public sealed class SBMarkdownView
{
	SBMarkdown _document;
	System.Action<string> _link;
	Sandbox.UI.Panel _scroll;
	Dictionary<string, Sandbox.UI.Panel> _targets = new Dictionary<string, Sandbox.UI.Panel>();
	List<string> _images;
	string _origin;
	int _pictures;
	int _left = 512;

	public void Draw( Sandbox.UI.Panel parent, string source, System.Action<string> link, List<string> images, string origin )
	{
		if ( string.IsNullOrWhiteSpace( source ) || source.Length > SBVm.MaximumText ) return;
		_document = SBMarkdown.Read( source );
		_link = link;
		_images = images;
		_origin = origin;
		parent.AddClass( "sb-content" );
		_scroll = parent.Parent;
		while ( _scroll is not null && !_scroll.HasClass( "superuser-scroll" ) ) _scroll = _scroll.Parent;
		var body = parent;
		Sandbox.UI.Panel table = null;
		foreach ( var block in _document.Blocks )
		{
			if ( --_left < 0 ) break;
			if ( block.Kind == "tr" )
			{
				if ( table is null || block.Header ) table = body.AddChild<Sandbox.UI.Panel>( "md-table" );
				TableRow( table, block );
				continue;
			}
			table = null;
			if ( block.Kind == "end" ) { if ( body != parent ) body = body.Parent; continue; }
			if ( block.Kind == "details" ) { body = Details( body, block ); continue; }
			if ( block.Kind == "hr" ) { body.AddChild<Sandbox.UI.Panel>( "sb-divider" ); continue; }
			if ( block.Kind == "html" )
			{
				SBHtmlRender.Render( body, block.Text, _link );
				continue;
			}
			if ( block.Kind == "code" )
			{
				var fence = body.AddChild<Sandbox.UI.Panel>( "md-fence" );
				if ( !string.IsNullOrEmpty( block.Info ) ) SBRegistryRow.Plain( fence, "md-language", block.Info );
				SBRegistryRow.Plain( fence, "sb-code", block.Text );
				continue;
			}
			var row = body.AddChild<Sandbox.UI.Panel>( "sb-paragraph" );
			if ( block.Kind == "h" ) row.AddClass( "sb-h" + block.Level );
			if ( block.Kind == "quote" || block.Kind == "alert" ) row.AddClass( "sb-note md-quote" );
			if ( block.Kind == "alert" )
			{
				var tone = block.Info == "WARNING" ? "warn" : block.Info == "CAUTION" ? "error" : block.Info == "TIP" ? "ok" : "info";
				SuperuserStatusBadge.Add( row, block.Info, tone );
			}
			if ( block.Kind == "footnote" )
			{
				_targets["#fn-" + block.Info] = row;
				SBRegistryRow.Plain( row, "sb-bold sb-copy", "[" + block.Info + "]" );
			}
			if ( block.Kind == "li" || block.Kind == "task" || block.Kind == "quote" )
			{
				row.Style.Set( "padding-left", (Math.Clamp( block.Level, 1, 8 ) * 12) + "px" );
				if ( block.Kind == "task" )
				{
					var box = row.AddChild<Sandbox.UI.Panel>( "md-task" );
					if ( block.Info == "checked" ) SuperuserIcons.Add( box, "check" );
				}
				if ( block.Kind == "li" ) SBRegistryRow.Plain( row, "sb-copy sb-bold", block.Info.Length > 1 ? block.Info : "•" );
			}
			Inline( row, block.Text, block.Kind == "h", block.Kind == "li" || block.Kind == "footnote" );
		}
		if ( _document.Limited || _left < 0 ) SBRegistryRow.Plain( parent, "sb-copy", "Formatting limit reached." );
	}

	Sandbox.UI.Panel Details( Sandbox.UI.Panel body, SBMarkdownBlock block )
	{
		var toggle = body.AddChild<Sandbox.UI.Panel>( "sb-paragraph md-summary" );
		var icon = SuperuserIcons.Add( toggle, "chevron-right" );
		Inline( toggle, block.Text, false );
		var inner = body.AddChild<Sandbox.UI.Panel>( "md-details" );
		var expanded = block.Info == "open";
		inner.SetClass( "hidden", !expanded );
		icon.SetClass( "expanded", expanded );
		System.Action flip = () =>
		{
			expanded = !expanded;
			inner.SetClass( "hidden", !expanded );
			icon.SetClass( "expanded", expanded );
		};
		toggle.AddEventListener( "onclick", flip );
		return inner;
	}

	void TableRow( Sandbox.UI.Panel table, SBMarkdownBlock block )
	{
		var row = table.AddChild<Sandbox.UI.Panel>( "md-row" );
		row.SetClass( "md-head", block.Header );
		for ( int i = 0; i < block.Cells.Count && --_left >= 0; i++ )
		{
			var cell = row.AddChild<Sandbox.UI.Panel>( "sb-paragraph md-cell" );
			var align = i < block.Align.Count ? block.Align[i] : "";
			cell.Style.Set( "justify-content", align == "right" ? "flex-end" : align == "center" ? "center" : "flex-start" );
			Inline( cell, block.Cells[i], false );
		}
	}

	void Inline( Sandbox.UI.Panel row, string text, bool heading, bool space = false )
	{
		if ( string.IsNullOrEmpty( text ) ) return;
		var spans = SBMarkdownInline.Read( text, _document.References );
		if ( heading ) Register( row, spans );
		foreach ( var span in spans )
		{
			if ( --_left < 0 ) return;
			if ( span.Break ) { row.AddChild<Sandbox.UI.Panel>( "md-break" ); space = false; continue; }
			var picture = !string.IsNullOrEmpty( span.Image );
			if ( !picture && !span.Code && string.IsNullOrWhiteSpace( span.Text ) ) { space = true; continue; }
			var label = SBHtmlRender.Inline( row, span.Code, picture && span.Text == "" ? "Image" : span.Text, space );
			space = span.Text.EndsWith( ' ' );
			if ( span.Bold ) label.AddClass( "sb-bold" );
			if ( span.Italic ) label.AddClass( "sb-italic" );
			if ( span.Strike ) label.AddClass( "md-strike" );
			if ( span.Sup || span.Sub ) label.AddClass( span.Sup ? "md-sup" : "md-sub" );
			if ( !string.IsNullOrEmpty( span.Link ) )
			{
				if ( span.Link[0] == '#' ) Jump( label, span.Link.ToLowerInvariant() );
				else SBHtmlRender.Anchor( label, span.Link, _link );
			}
			if ( span.Title != "" ) label.Tooltip = span.Link == "" ? span.Title : SBWebPolicy.Host( span.Link ) + "\n" + span.Title;
			if ( !picture || ++_pictures > SBPageBundle.MaximumImages || _images is null ) continue;
			// Remote Markdown can only reference the same already-approved origin. Local copy uses exact host-issued URLs.
			if ( !string.IsNullOrEmpty( _origin ) && _images.Count < SBPageBundle.MaximumImages && !_images.Contains( span.Image )
				&& SBWebPolicy.DocumentHost( span.Image ) == _origin ) _images.Add( span.Image );
			if ( _images.Contains( span.Image ) ) row.AddChild( new SBMarkdownPicture( span.Image, _images ) );
		}
	}

	void Register( Sandbox.UI.Panel row, List<SBMarkdownSpan> spans )
	{
		var name = new StringBuilder( "#" );
		foreach ( var span in spans )
			foreach ( var c in span.Text )
				if ( char.IsLetterOrDigit( c ) || c == '-' || c == '_' || c == ' ' ) name.Append( c == ' ' ? '-' : char.ToLowerInvariant( c ) );
		var root = name.ToString();
		var id = root;
		for ( var suffix = 1; _targets.ContainsKey( id ); suffix++ ) id = root + "-" + suffix;
		_targets[id] = row;
	}

	void Jump( Sandbox.UI.Label label, string id )
	{
		if ( _scroll is null ) return;
		label.AddClass( "sb-site-link sb-link-action" );
		System.Action jump = () =>
		{
			if ( !_targets.ContainsKey( id ) ) return;
			var dy = _targets[id].Box.Rect.Top - _scroll.Box.Rect.Top;
			_scroll.ScrollOffset = new Vector2( 0f, MathF.Max( 0f, _scroll.ScrollOffset.y + dy ) );
		};
		label.AddEventListener( "onclick", jump );
	}
}
