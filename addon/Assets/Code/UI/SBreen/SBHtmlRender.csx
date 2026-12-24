/// <summary>Only native, non-tokenized labels. Local documents can style their own text, never the surrounding controls.</summary>
public static class SBHtmlRender
{
	public static void Render( Sandbox.UI.Panel parent, string html, System.Action<string> link )
	{
		var document = SBHtmlDocument.Read( html );
		if ( document.Error == "" ) Draw( parent, document, null, link );
	}

	public static void Local( Sandbox.UI.Panel parent, string html, System.Action<string> link )
	{
		var markup = new SBReaderMarkup();
		var document = SBHtmlDocument.Local( html, markup );
		if ( document.Error != "" ) { SuperuserEmptyState.Add( parent, document.Error ); return; }
		Draw( parent, document, markup, link );
	}

	static void Apply( Sandbox.UI.Panel panel, SBReaderMarkup markup, string selector )
	{
		if ( !markup.Styles.ContainsKey( selector ) ) return;
		foreach ( var pair in markup.Styles[selector] ) panel.Style.Set( pair.Key, pair.Value );
	}

	// Native labels discard edge spaces. Keep a word boundary outside the glyphs
	// so it also survives a font change without becoming part of a clickable link.
	public static Sandbox.UI.Label Inline( Sandbox.UI.Panel row, bool code, string text, bool space )
	{
		var gap = row.ChildrenCount > 0 && (space || text.StartsWith( ' ' ));
		var label = SBRegistryRow.Plain( row, code ? "sb-code" : "sb-copy", code ? text : text.Trim( ' ' ) );
		if ( gap ) label.AddClass( "sb-word-gap" );
		return label;
	}

	static void Draw( Sandbox.UI.Panel parent, SBHtmlDocument document, SBReaderMarkup markup, System.Action<string> link )
	{
		parent.AddClass( "sb-content" );
		Sandbox.UI.Panel row = null;
		var block = "";
		foreach ( var run in document.Runs )
		{
			if ( run.Block == "hr" ) { parent.AddChild<Sandbox.UI.Panel>( "sb-divider" ); continue; }
			if ( run.Block != "" )
			{
				row = parent.AddChild<Sandbox.UI.Panel>( "sb-paragraph" );
				block = run.Block;
				if ( run.Heading > 0 ) row.AddClass( run.Heading == 1 ? "sb-h1" : run.Heading == 2 ? "sb-h2" : "sb-h3" );
				if ( run.Block == "blockquote" ) row.AddClass( "sb-note" );
				if ( run.Block == "li" )
				{
					row.AddClass( "sb-ordered" );
					SBRegistryRow.Plain( row, "sb-copy sb-bold", run.Number > 0 ? run.Number + "." : "•" );
				}
			}
			var label = Inline( row, run.Code, run.Text, run.Block == "li" );
			if ( run.Bold ) label.AddClass( "sb-bold" );
			if ( run.Italic ) label.AddClass( "sb-italic" );
			if ( run.Link >= 0 ) Anchor( label, document.Links[run.Link], link );
			if ( markup?.Styles is not null )
			{
				Apply( label, markup, "body" );
				Apply( label, markup, block );
				if ( run.Code ) Apply( label, markup, "code" );
				if ( run.Link >= 0 ) Apply( label, markup, "a" );
			}
		}
	}

	public static void Anchor( Sandbox.UI.Label label, string url, System.Action<string> link )
	{
		var host = SBWebPolicy.Host( url );
		if ( host == "" ) return;
		label.AddClass( "sb-site-link" );
		if ( link is null ) return;
		label.AddClass( "sb-link-action" );
		label.Tooltip = host;
		System.Action press = () => { link( url ); };
		label.AddEventListener( "onclick", press );
	}
}
