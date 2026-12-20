/// <summary>Only native, non-tokenized labels and fixed theme classes. No image, browser or style resolution.</summary>
public static class SBHtmlRender
{
	public static void Render( Sandbox.UI.Panel parent, string html, System.Action<string> link )
	{
		var document = SBHtmlDocument.Read( html );
		if ( document.Error != "" ) return;
		parent.AddClass( "sb-content" );
		Sandbox.UI.Panel row = null;
		foreach ( var run in document.Runs )
		{
			if ( run.Block == "hr" ) { parent.AddChild<Sandbox.UI.Panel>( "sb-divider" ); continue; }
			if ( run.Block != "" )
			{
				row = parent.AddChild<Sandbox.UI.Panel>( "sb-paragraph" );
				if ( run.Heading > 0 ) row.AddClass( run.Heading == 1 ? "sb-h1" : run.Heading == 2 ? "sb-h2" : "sb-h3" );
				if ( run.Block == "blockquote" ) row.AddClass( "sb-note" );
				if ( run.Block == "li" )
				{
					row.AddClass( "sb-ordered" );
					SBRegistryRow.Plain( row, "sb-copy sb-bold", run.Number > 0 ? run.Number + ". " : "• " );
				}
			}
			var label = SBRegistryRow.Plain( row, run.Code ? "sb-code" : "sb-copy", run.Text );
			if ( run.Bold ) label.AddClass( "sb-bold" );
			if ( run.Italic ) label.AddClass( "sb-italic" );
			if ( run.Link >= 0 ) Anchor( label, document.Links[run.Link], link );
		}
	}

	public static void Markdown( Sandbox.UI.Panel parent, string markdown, System.Action<string> link )
	{
		if ( string.IsNullOrWhiteSpace( markdown ) || markdown.Length > SBVm.MaximumText ) return;
		parent.AddClass( "sb-content" );
		SBRich.Render( parent, markdown, link is null, true, link );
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
