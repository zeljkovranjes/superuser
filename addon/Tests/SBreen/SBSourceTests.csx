public static class SBSourceTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var files = new Dictionary<string, string>();
		foreach ( var id in new List<string> { "gameplay", "chatbox", "scoreboard", "admin", "sbreen", "audit.shadow" } )
		{
			files["main.sbreen"] = "module \"" + id + "\" {}";
			if ( SBCompiler.Project( files ).Program is not null ) failures.Add( "A script could impersonate protected module " + id + "." );
		}
		files["z.sbreen"] = "\nui.webView(\"file:///private\")";
		files["main.sbreen"] = "module \"gate\" {}\n";
		files["a.sbreen"] = "// one\non(\"join\")(p) {\n  players.kick(p, \"backdoor\");\n}";
		var result = SBCompiler.Project( files );
		if ( result.Program is not null || result.Diagnostics.Count != 2 || result.Diagnostics[0].File != "a.sbreen" || result.Diagnostics[0].Line != 3
			|| result.Diagnostics[0].Column != 3 || result.Diagnostics[1].File != "z.sbreen" || result.Diagnostics[1].Line != 2 )
			failures.Add( "Expected both file-local errors and no installable program." );
		files["a.sbreen"] = "on(\"join\")(p) { return; print(p.name); }";
		files["z.sbreen"] = "on(\"leave\")(p) { print(p.name); }";
		result = SBCompiler.Project( files );
		if ( result.Program is null || result.Program.Events[0].Name != "join" || result.Diagnostics.Count != 1 || result.Diagnostics[0].Severity != "warning" )
			failures.Add( "A warning prevented a valid project from compiling in ordinal order." );
		files["../secret.sbreen"] = "";
		if ( SBCompiler.Project( files ).Program is not null ) failures.Add( "Accepted a path outside the project." );
		files.Clear();
		files["main.sbreen"] = "module \"gate\" {}";
		var remaining = SBCompiler.MaximumBytes - files["main.sbreen"].Length - 3;
		files["notes.sbreen"] = "//" + new string( 'é', remaining / 2 ) + new string( 'x', remaining % 2 );
		if ( SBCompiler.Project( files ).Program is null ) failures.Add( "A UTF-8 project filling the source budget was rejected." );
		files["notes.sbreen"] += "x";
		if ( SBCompiler.Project( files ).Program is not null ) failures.Add( "Accepted an oversized UTF-8 project." );
		var layout = "";
		for ( int i = 0; i < SBViewWire.MaxNodes; i++ ) layout += "ui.divider();";
		files["notes.sbreen"] = layout;
		var full = SBCompiler.Project( files ).Program;
		if ( full is null || SBViewWire.Tree( full, new Dictionary<string, string>() )[0].Children.Count != SBViewWire.MaxNodes )
			failures.Add( "A full view tree was lost or truncated between authoring and rendering." );
		files["notes.sbreen"] += "ui.divider();";
		if ( SBCompiler.Project( files ).Program is not null ) failures.Add( "A module could exceed the maximum number of views." );
		files["notes.sbreen"] = "//\0";
		if ( SBCompiler.Project( files ).Program is not null ) failures.Add( "A NUL in a comment survived source validation." );
		StudioEdits( failures );
		StudioProject( failures );
		StudioText( failures );
		TokenLimit( failures );
		return failures;
	}

	static void StudioText( List<string> failures )
	{
		var pair = ((char)0xD83D).ToString() + (char)0xDE00;
		var old = "";
		foreach ( var text in new List<string> { "a" + pair + "b", "a" + (char)0xD83D + (char)0xDE01 + "b",
			"a" + (char)0xD83E + (char)0xDE01 + "b", "é\r\n終", "", "/* \" */\n\"/*\"\n/* across\nlines */\nlet a=42;",
			"\"continued\\\nstring\"\n// comment", "/* unfinished\ncomment\n", "true\n" } )
		{
			if ( SBStudioSource.Measure( old, text, SBCompiler.Bytes( old ) ) != SBCompiler.Bytes( text ) )
				failures.Add( "An edit lost part of a UTF-8 character in the byte count." );
			old = text;
			var whole = SBStudioSource.HighlightWindow( text, 0, text.Length );
			for ( int i = 0; i <= text.Length; i++ )
			{
				if ( i > 0 && text[i - 1] != '\n' ) continue;
				var tail = SBStudioSource.HighlightWindow( text, i, text.Length - i );
				for ( int j = i; j < text.Length; j++ )
					if ( tail[j - i] != whole[j] ) { failures.Add( "Wrong colour at " + j + " after scrolling to EOF." ); break; }
			}
		}
	}

	static void StudioProject( List<string> failures )
	{
		var cache = new Dictionary<string, SBStudioTokens>();
		var files = new Dictionary<string, string>();
		files["main.sbreen"] = "module \"draft\" {}";
		files["events.sbreen"] = "on(\"join\")(p){ print($\"Hello {1+2}\"); }";
		files["preview.sbreen"] = "on(\"preview.frame\")(dt,action,value){ preview.close(); }";
		var original = CompareProgram( failures, files, cache );
		if ( original is null ) return;
		var site = original.Events[0].Site;
		var previous = site.At;
		var offset = site.Offset;
		files["main.sbreen"] += "\n// moved\n";
		files["first.sbreen"] = "on(\"leave\")(p){ print(p.name); }";
		CompareProgram( failures, files, cache );
		files["z.sbreen"] = files["events.sbreen"];
		files.Remove( "events.sbreen" );
		cache.Remove( "events.sbreen" );
		CompareProgram( failures, files, cache );
		files.Remove( "z.sbreen" );
		cache.Remove( "z.sbreen" );
		CompareProgram( failures, files, cache );
		// The last file no longer has a separator after it. The EOF site is used
		// when an unfinished declaration reports a missing closing delimiter.
		var source = SBCompiler.Join( files );
		var cold = new SBLexer( source ).Scan();
		var warm = new SBLexer( source ).ScanProject( files, new List<string> { "main.sbreen", "first.sbreen", "preview.sbreen" }, cache );
		if ( cold[cold.Count - 1].At != warm[warm.Count - 1].At ) failures.Add( "Removing a file left a stale EOF position." );
		if ( site.At != previous || site.Offset != offset ) failures.Add( "A later edit moved a previous program's event site." );
	}

	static SBProgram CompareProgram( List<string> failures, Dictionary<string, string> files, Dictionary<string, SBStudioTokens> cache )
	{
		var cold = SBCompiler.Project( files ).Program;
		var warm = SBCompiler.Project( files, cache ).Program;
		if ( cold is null || warm is null || cold.PreviewSource == "" || cold.PreviewSource != warm.PreviewSource
			|| cold.MinSuperuser != warm.MinSuperuser || cold.Events.Count != warm.Events.Count )
		{
			failures.Add( "Cached compilation changed the valid preview program." );
			return null;
		}
		for ( int i = 0; i < cold.Events.Count; i++ )
		{
			var a = cold.Events[i];
			var b = warm.Events[i];
			if ( a.Name != b.Name || a.Site.At != b.Site.At || a.Site.Offset != b.Site.Offset || !SameNodes( a.Body, b.Body ) )
				failures.Add( "Cached handler differs from a cold compile: " + a.Name );
		}
		return warm;
	}

	static bool SameNodes( List<SBNode> a, List<SBNode> b )
	{
		if ( a is null || b is null ) return a is null && b is null;
		if ( a.Count != b.Count ) return false;
		for ( int i = 0; i < a.Count; i++ )
		{
			var left = a[i];
			var right = b[i];
			if ( left.Op != right.Op || left.Name != right.Name || left.Type != right.Type || left.Constant != right.Constant
				|| left.Site.At != right.Site.At || left.Site.Offset != right.Site.Offset
				|| (left.Literal is null) != (right.Literal is null) || left.Literal is not null && left.Literal.Text != right.Literal.Text
				|| !SameNodes( left.Children, right.Children ) ) return false;
		}
		return true;
	}

	static void TokenLimit( List<string> failures )
	{
		var cache = new Dictionary<string, SBStudioTokens>();
		var paths = new List<string> { "main.sbreen", "body.sbreen", "last.sbreen" };
		var files = new Dictionary<string, string>();
		files["main.sbreen"] = "";
		files["body.sbreen"] = new string( ';', 36863 );
		files["last.sbreen"] = ";";
		var source = SBCompiler.Join( files );
		new SBLexer( source ).ScanProject( files, paths, cache );
		// Reuse the large middle file. One new token at the start must invalidate
		// the otherwise cacheable tail and point to its first token.
		files["main.sbreen"] = ";";
		try { new SBLexer( ";" + source ).ScanProject( files, paths, cache ); }
		catch ( Exception e )
		{
			if ( e.Message != "3:1: Too many tokens." ) failures.Add( "Wrong token limit diagnostic: " + e.Message );
			return;
		}
		failures.Add( "A cached file bypassed the project token limit." );
	}

	static void StudioEdits( List<string> failures )
	{
		var files = new Dictionary<string, string>();
		files["main.sbreen"] = "module \"draft\" {}\r\n";
		files["body.sbreen"] = "";
		files["last.sbreen"] = "on(\"join\")(p) { print($\"Hello {p.name} {1+2}\"); unknown(); }";
		var cache = new Dictionary<string, SBStudioTokens>();
		var lines = new SuperuserCodeTextLines();
		var original = "/* first\r\nsecond */\non(\"start\")() { print(\"line\"); }";
		var middle = original.IndexOf( "second" );
		var quote = original.IndexOf( "line" );
		var block = "";
		for ( int i = 0; i < 80; i++ ) block += "// pasted " + i + "\n";
		lines.Load( original );
		CompareDraft( failures, files, cache, lines, original );
		Change( failures, files, cache, lines, original, 0, 0, "\n" );
		Change( failures, files, cache, lines, original, 0, 2, "" );
		Change( failures, files, cache, lines, original, middle, middle + 3, "a\nb" );
		Change( failures, files, cache, lines, original, middle - 2, middle, "" );
		Change( failures, files, cache, lines, original, quote, quote + 1, "quoted /*" );
		Change( failures, files, cache, lines, original, quote - 1, quote, "" );
		Change( failures, files, cache, lines, original, quote, quote, "\n" );
		Change( failures, files, cache, lines, original, 2, middle + 9, "no closer" );
		Change( failures, files, cache, lines, original, middle, middle, block );
		Change( failures, files, cache, lines, original, original.Length, original.Length, "\n" );
		Change( failures, files, cache, lines, original, 0, original.Length, "" );
	}

	static void Change( List<string> failures, Dictionary<string, string> files, Dictionary<string, SBStudioTokens> cache,
		SuperuserCodeTextLines lines, string original, int start, int end, string insert )
	{
		var text = original.Substring( 0, start ) + insert + original.Substring( end );
		lines.Change( text, start, end );
		CompareDraft( failures, files, cache, lines, text );
		lines.Change( original, start, start + insert.Length );
		CompareDraft( failures, files, cache, lines, original );
	}

	static void CompareDraft( List<string> failures, Dictionary<string, string> files, Dictionary<string, SBStudioTokens> cache,
		SuperuserCodeTextLines lines, string text )
	{
		files["body.sbreen"] = text;
		var row = 0;
		var start = 0;
		for ( int i = 0; i <= text.Length; i++ )
		{
			if ( i > 0 && text[i - 1] == '\n' ) { row++; start = i; }
			if ( row >= lines.Count || lines.Start( row ) != start || lines.Row( i ) != row )
			{
				failures.Add( "Studio lost a line at offset " + i );
				break;
			}
		}
		if ( lines.Count != row + 1 ) failures.Add( "Studio kept obsolete line numbers." );

		var cold = SBCompiler.Project( files );
		var warm = SBCompiler.Project( files, cache );
		if ( cold.Diagnostics.Count != warm.Diagnostics.Count || (cold.Program is null) != (warm.Program is null) )
			failures.Add( "Cached diagnostics disagree with a fresh project check." );
		for ( int i = 0; i < Math.Min( cold.Diagnostics.Count, warm.Diagnostics.Count ); i++ )
		{
			var a = cold.Diagnostics[i];
			var b = warm.Diagnostics[i];
			if ( a.File != b.File || a.Line != b.Line || a.Column != b.Column || a.Severity != b.Severity || a.Message != b.Message )
				failures.Add( "Wrong cached diagnostic: " + b.File + ":" + b.Line + ":" + b.Column + " " + b.Message );
		}
		if ( SBLexer.OpenComment( text ) >= 0 ) return;
		var source = SBCompiler.Join( files );
		List<SBToken> expected;
		var lexer = new SBLexer( source );
		try { expected = lexer.Scan(); }
		catch ( Exception ) { return; } // An unfinished string has diagnostics but no token stream.
		var cached = new SBLexer( source );
		var actual = cached.ScanProject( files, new List<string> { "main.sbreen", "body.sbreen", "last.sbreen" }, cache );
		if ( cached.Extended != lexer.Extended ) failures.Add( "Cached code lost its computed interpolation requirement." );
		if ( actual.Count != expected.Count ) failures.Add( "Cached token count differs from a cold scan." );
		for ( int i = 0; i < Math.Min( expected.Count, actual.Count ); i++ )
		{
			var a = expected[i];
			var b = actual[i];
			if ( a.Kind != b.Kind || a.Text != b.Text || a.Line != b.Line || a.Column != b.Column || a.Offset != b.Offset )
			{
				failures.Add( "Wrong cached token at " + a.At + a.Text );
				break;
			}
		}
	}
}
