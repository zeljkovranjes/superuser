public static class SBHtmlCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 7, "html.escape", "text:string", "string", "Escape &, <, > and both quotes for HTML text or quoted attributes. Errors above 4096 output characters." );
		SBCatalog.Pure( 7, "html.from_text", "text:string", "string", "Escape plain text as an HTML fragment with a br for each line break. Errors above 4096 output characters." );
		SBCatalog.Pure( 7, "html.unescape", "text:string", "string", "Decode common named and numeric HTML references once. Unknown references stay literal; this does not strip tags." );
		SBCatalog.Pure( 7, "html.text", "content:string", "string", "Extract plain display text with block line breaks. Ignores scripts, styles and forms. Limit: 128 tags and 32 formatted runs." );
		SBCatalog.Pure( 7, "html.title", "content:string", "string", "Read the first document title as text, or empty if missing. Uses the bounded html.text reader." );
		SBCatalog.Pure( 7, "html.meta", "content:string name:string", "string", "Read the first matching meta name or property, e.g. description or og:title, ignoring case. Missing content returns empty." );
		SBCatalog.Pure( 7, "html.heading_count", "content:string", "int", "Count nonempty h1 to h6 headings in the bounded display text." );
		SBCatalog.Pure( 7, "html.heading_at", "content:string index:int", "string", "Read a zero-based heading, including inline text. Missing headings return empty." );
		SBCatalog.Pure( 7, "html.heading_level", "content:string index:int", "int", "Read a zero-based heading's level (1 to 6), or zero if absent." );
		SBCatalog.Pure( 7, "html.link_count", "content:string", "int", "Count anchors with absolute public HTTPS addresses, including duplicates. Does not resolve or open links." );
		SBCatalog.Pure( 7, "html.link_url", "content:string index:int", "string", "Read a zero-based HTTPS link as text. Relative or rejected addresses are skipped; missing links return empty." );
		SBCatalog.Pure( 7, "html.link_text", "content:string index:int", "string", "Read the visible caption for a zero-based HTTPS link. Missing or unlabeled links return empty." );
	}
}
