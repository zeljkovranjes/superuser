public static class SBHtmlTests
{
	static void Check( List<string> failures, string name, string source, string expected, SBValue extra = null )
	{
		var args = new List<SBValue> { SBDataValue.Text( source ) };
		if ( extra is not null ) args.Add( extra );
		var actual = SBHtml.Call( name, args );
		var number = name == "html.heading_count" || name == "html.heading_level" || name == "html.link_count";
		if ( actual.Kind != (number ? "int" : "string") || actual.Text != expected ) failures.Add( name + " returned: " + actual.Text );
	}

	static void Reject( List<string> failures, string name, string source, string reason )
	{
		try { SBHtml.Call( name, new List<SBValue> { SBDataValue.Text( source ) } ); failures.Add( name + " accepted " + reason ); }
		catch ( Exception error ) { if ( !error.Message.Contains( reason ) ) failures.Add( error.Message ); }
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var html = "<!doctype html><head><title>R&amp;D</title><meta content='Loot &gt; gear' property='og:title'>"
			+ "<style>h2{color:red}</style></head><body><!-- hide -->"
			+ "<h2 style='color:red'>Round <strong>one</strong></h2><p>Bring\n   water&nbsp;and tools.</p>"
			+ "<script>ignore </scripture><a href='https://example.org'>fake</a></script>"
			+ "<form><form>secret</form><button>submit</button></form><iframe src='https://example.org'>hidden</iframe>"
			+ "<h5>Help</h5><p><a href='javascript:bad()'>No</a> <A title='2 > 1' HREF='https://sbox.game/games?a=1&amp;b=2'>Game <em>list</em></A></p></body>";
		Check( failures, "html.escape", "<\"&'>", "&lt;&quot;&amp;&#39;&gt;" );
		Check( failures, "html.from_text", "Ready\r\nA & B\nGo!", "Ready<br>A &amp; B<br>Go!" );
		Check( failures, "html.unescape", "&amp;lt; &#65; &#x41; &unknown; &#xD800; &#1114112;", "&lt; A A &unknown; &#xD800; &#1114112;" );
		Check( failures, "html.text", html, "Round one\nBring water and tools.\nHelp\nNo Game list" );
		Check( failures, "html.title", html, "R&D" );
		Check( failures, "html.meta", html, "Loot > gear", SBDataValue.Text( "OG:Title" ) );
		Check( failures, "html.heading_count", html, "2" );
		Check( failures, "html.heading_at", html, "Round one", SBDataValue.Int( 0 ) );
		Check( failures, "html.heading_level", html, "5", SBDataValue.Int( 1 ) );
		Check( failures, "html.link_count", html, "1" );
		Check( failures, "html.link_url", html, "https://sbox.game/games?a=1&b=2", SBDataValue.Int( 0 ) );
		Check( failures, "html.link_text", html, "Game list", SBDataValue.Int( 0 ) );
		Check( failures, "html.heading_level", html, "0", SBDataValue.Int( -1 ) );
		Check( failures, "html.link_url", html, "", SBDataValue.Int( 4294967296L ) );
		Check( failures, "html.text", "2 < 4<br> &lt;script&gt; **literal** [#ffffff] <img src='https://example.org'>", "2 < 4\n<script> **literal** [#ffffff]" );
		Check( failures, "html.text", "ok<script>never closed <h1>Hidden</h1>", "ok" );
		Check( failures, "html.link_count", "<a data-href='https://sbox.game'>A</a><a href='https://example.org' href='https://sbox.game'>B</a>"
			+ "<a href='https://127.0.0.1'>C</a><a href='/local'>D</a><a title='href=https://sbox.game'>E</a>"
			+ "<a href='https://sbox.game&#10;/x'>F</a><a href='https://sbox.game>G</a>", "0" );
		var pair = SBHtml.Call( "html.unescape", new List<SBValue> { SBDataValue.Text( "&#x1D11E;" ) } ).Text;
		if ( pair.Length != 2 || !char.IsSurrogatePair( pair[0], pair[1] ) ) failures.Add( "A supplementary reference did not produce a complete scalar." );
		var list = SBHtmlDocument.Read( "<ol><li>Alpha</li><li><b>Bravo</b></li></ol><blockquote><code>copy</code></blockquote>" );
		if ( list.Runs.Count != 3 || list.Runs[0].Number != 1 || list.Runs[1].Number != 2 || !list.Runs[1].Bold || list.Runs[2].Block != "blockquote" || !list.Runs[2].Code )
			failures.Add( "Native list, quote or code formatting was lost." );
		var max = new string( 'x', 4091 );
		Check( failures, "html.escape", max + "&", max + "&amp;" );
		Reject( failures, "html.escape", max + "&&", "4096" );
		Reject( failures, "html.text", new string( 'x', 4097 ), "4096" );
		var runs = "";
		for ( var i = 0; i < 32; i++ ) runs += "<p>row</p>";
		Check( failures, "html.heading_count", runs + "<h1></h1>", "0" );
		Reject( failures, "html.text", runs + "<p>overflow</p>", "32" );
		var tags = "";
		for ( var i = 0; i < 129; i++ ) tags += "<br>";
		Reject( failures, "html.text", tags, "128" );
		Reject( failures, "html.execute", "", "Unknown" );
		return failures;
	}
}
