public static class SBMarkdownInlineTests
{
	static string Text( List<SBMarkdownSpan> spans )
	{
		var text = new StringBuilder();
		foreach ( var span in spans ) text.Append( span.Break ? "\n" : span.Text );
		return text.ToString();
	}

	static void Inert( List<string> failures, string source )
	{
		foreach ( var span in SBMarkdownInline.Read( source, null ) )
		{
			if ( span.Link == "" && span.Image == "" ) continue;
			failures.Add( "Unexpected Markdown destination: " + span.Link + span.Image );
			return;
		}
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var spans = SBMarkdownInline.Read( "__a *b*__ and ***both*** ~~bad ~also~ yes~~ foo_bar_baz", null );
		if ( Text( spans ) != "a b and both bad also yes foo_bar_baz" || spans.Count != 7 || !spans[0].Bold || spans[0].Italic
			|| !spans[1].Bold || !spans[1].Italic || !spans[3].Bold || !spans[3].Italic || !spans[5].Strike )
			failures.Add( "Nested, shared and intraword delimiters were not distinguished." );
		spans = SBMarkdownInline.Read( "*a [b* and **c *d***", null );
		if ( Text( spans ) != "a [b and c d" || spans.Count != 4 || !spans[0].Italic || !spans[2].Bold || !spans[3].Bold || !spans[3].Italic )
			failures.Add( "Literal brackets or shared emphasis closers broke nesting." );
		spans = SBMarkdownInline.Read( "\\*x\\* \\&amp; &amp;lt; &#x2a; &lt;b&gt; ```` `a``b`\n&amp; ```` `   `", null );
		if ( Text( spans ) != "*x* &amp; &lt; * <b> `a``b` &amp;    " || spans.Count != 4 || spans[0].Italic || spans[0].Bold
			|| !spans[1].Code || !spans[3].Code || spans[3].Text != "   " ) failures.Add( "Escapes, entities or backtick runs were reinterpreted." );
		spans = SBMarkdownInline.Read( "one\r\n  two  \nthree\\\nfour<br/>five", null );
		if ( Text( spans ) != "one two\nthree\nfour\nfive" || spans.Count != 7 || !spans[1].Break || !spans[3].Break || !spans[5].Break )
			failures.Add( "Soft and hard line endings collapsed together." );

		spans = SBMarkdownInline.Read( "[**Rules** and `FAQ`](https://example.org/a_(b)\\)?a=1&amp;b=2 \"Go \\\"now\\\"\")", null );
		if ( spans.Count != 3 || !spans[0].Bold || !spans[2].Code || Text( spans ) != "Rules and FAQ"
			|| spans[0].Link != "https://example.org/a_(b))?a=1&b=2" || spans[2].Link != spans[0].Link || spans[1].Title != "Go \"now\"" )
			failures.Add( "Escaped, titled link with a balanced destination was not preserved across formatting." );
		var refs = new Dictionary<string, string>();
		refs["the site"] = "https://example.org";
		refs["pic"] = "https://example.org/icon.png";
		refs["^note"] = "#fn-note";
		spans = SBMarkdownInline.Read( "[![A **tiny** \\] &amp; icon][PIC]][ The  Site ]", refs );
		if ( spans.Count != 1 || spans[0].Text != "A tiny ] & icon" || spans[0].Image != refs["pic"] || spans[0].Link != refs["the site"] )
			failures.Add( "A linked reference image lost its alt, source or destination." );
		spans = SBMarkdownInline.Read( "[the site][] [The Site] [^note] [top](#rules) [missing]", refs );
		if ( spans.Count != 8 || spans[0].Link != refs["the site"] || spans[2].Link != refs["the site"] || spans[4].Link != "#fn-note"
			|| !spans[4].Sup || spans[4].Text != "note" || spans[6].Link != "#rules" || spans[7].Text != " [missing]" )
			failures.Add( "Collapsed, shortcut, footnote, fragment or unresolved references were misread." );
		spans = SBMarkdownInline.Read( "[![logo](<https://example.org/logo.png> 'Logo')](https://sbox.game (Visit))", null );
		if ( spans.Count != 1 || spans[0].Image != "https://example.org/logo.png" || spans[0].Text != "logo" || spans[0].Title != "Logo"
			|| spans[0].Link != "https://sbox.game" ) failures.Add( "A linked image lost its source, title or target." );
		spans = SBMarkdownInline.Read( "(<HTTPS://example.org/a>) www.example.org, (https://sbox.game/a_(b)).", null );
		if ( spans.Count != 7 || spans[1].Link != "HTTPS://example.org/a" || spans[3].Text != "www.example.org"
			|| spans[3].Link != "https://www.example.org" || spans[5].Link != "https://sbox.game/a_(b)" || spans[6].Text != ")." )
			failures.Add( "Autolinks swallowed punctuation or unbalanced parentheses." );

		spans = SBMarkdownInline.Read( "<A HREF='https://sbox.game' title='Browse >'><img alt='A &amp; B' src=\"https://example.org/p\" onerror='ignore'></A>"
			+ "<b><i><del>X</del></i></b><kbd>F1</kbd><sup>2</sup><sub>n</sub><code>**raw** &amp;</code>", null );
		if ( spans.Count != 6 || spans[0].Text != "A & B" || spans[0].Title != "Browse >" || spans[0].Link != "https://sbox.game"
			|| spans[0].Image != "https://example.org/p" || !spans[1].Bold || !spans[1].Italic || !spans[1].Strike || !spans[2].Code
			|| !spans[3].Sup || !spans[4].Sub || spans[5].Text != "**raw** &" || !spans[5].Code ) failures.Add( "Inline HTML did not produce native runs." );
		Inert( failures, "[JS](javascript:alert(1)) [mail](mailto:user@example.org) ![bad](data:text/plain,hello) ![anchor](#top) [bad](#foo&#10;bar)" );
		Inert( failures, "http://www.example.org <ftp://example.org> https://user@example.org https://localhost https://127.0.0.1 https://example.org/%0A" );
		Inert( failures, "[broken](https://example.org not a title) ![broken](https://example.org/unfinished" );
		Inert( failures, "<img data-src='https://example.org/p'><img src='https://example.org/p' SRC='https://example.org/q'>"
			+ "<a title='href=https://example.org'>A</a><a href='https://example.org' href='https://sbox.game'>B</a><img src='https://example.org&#10;/p'>" );
		Inert( failures, "<!-- ![bad](https://example.org/p) --><script>![bad](https://example.org/p)</script> `https://example.org` <code>www.example.org</code>" );
		spans = SBMarkdownInline.Read( "[plain](javascript:alert(1)) ![alt](file:///bad) &#x202E;end", null );
		if ( Text( spans ) != "plain alt end" ) failures.Add( "Blocked links and images must leave readable labels, not hidden controls." );
		var ticks = new string( '`', 2047 );
		spans = SBMarkdownInline.Read( ticks + "ok" + ticks, null );
		if ( spans.Count != 1 || !spans[0].Code || spans[0].Text != "ok" ) failures.Add( "A maximum-length code span was split." );
		Inert( failures, "[not active](https://example.org)" + new string( 'x', 4096 ) );
		return failures;
	}
}
