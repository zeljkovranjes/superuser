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
		return failures;
	}
}
