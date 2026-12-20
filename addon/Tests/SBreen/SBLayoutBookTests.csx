public static class SBLayoutBookTests
{
	const string Module = "module \"roster\" {} ";
	const string Board = "ui.scoreboard(\"{server}\",theme:\"native\",prefixes:\"auto\");";
	const string Page = "ui.page(\"Scoreboard\",\"grid\",perm:\"roster.manage\");ui.layoutEditor(perm:\"roster.manage\");ui.end();";

	public static List<string> Run()
	{
		var failures = new List<string>();
		Bindings( failures );
		FirstEdit( failures );
		Transfer( failures );
		Persist( failures );
		return failures;
	}

	static void Bindings( List<string> failures )
	{
		var source = Module + "settings { particles:bool=true } on(\"label.resolve\")(p:player){label.show(\"visits\",text.string(people.sessions(p)));}"
			+ "ui.scoreboard(\"{server}\",theme:\"native\",prefixes:\"auto\",custom:\"visits\",allowEffects:settings.particles);"
			+ "ui.layoutPreset(\"Standings\",columns:[\"name\",\"custom:Visits\"],sort:\"custom\",preset:\"Visitors\");" + Page;
		var program = SBCompiler.Compile( source );
		var tree = SBViewWire.Tree( program, new Dictionary<string, string>() );
		if ( program.Imports.Count != 0 || program.Requires != "" || program.PlayerTag != "" || program.LayoutPermission != "roster.manage" )
			failures.Add( "Auto tags or a local data column added a provider requirement or lost the editor permission." );
		if ( tree.Count != 1 || tree[0].Children.Count != 1 || tree[0].Children[0].Kind != "ui.layoutEditor" || tree[0].Children[0].Arg( "perm", -1, "" ) != "roster.manage" )
			failures.Add( "A preset became a public menu node or the editor was not projected as a protected page child." );
		var layout = SBScoreboardLayout.Build( program.Ui[1] );
		if ( !layout.Uses( "custom" ) || layout.Uses( "playtime" ) ) failures.Add( "The requested custom column was dropped or unrequested player data was published." );
		foreach ( var bad in new[] { Page, Board + Page + Page, Board + Page.Replace( "ui.layoutEditor(perm:\"roster.manage\")", "ui.layoutEditor(perm:\"roster.other\")" ),
			Board + Page.Replace( "roster.manage", "another.manage" ), Board + "ui.layoutEditor(perm:\"roster.manage\");",
			"ui.scoreboard(\"A\",custom:\"missing\");", "ui.scoreboard(\"A\",columns:\"name,name:Alias\");", "ui.scoreboard(\"A\",cursor:\"locked\");",
			Board + "ui.layoutPreset(\"X\",preset:\"One\");ui.layoutPreset(\"Y\",preset:\"one\");",
			Board + "ui.layoutPreset(\"X\",preset:\"Test\",html:\"<main><script>run</script></main>\");" } )
		{
			var result = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", Module + bad } } );
			if ( result.Program is not null ) failures.Add( "Unsafe or ambiguous layout declaration accepted: " + bad );
		}
	}

	static void FirstEdit( List<string> failures )
	{
		var draft = SBScoreboardLayout.Build( SBCompiler.Compile( Module + Board ).Ui[0] );
		foreach ( int padding in new[] { 8, 40 } )
		{
			draft.Padding = padding;
			draft.Spacing = 5;
			draft.RowHeight = 47;
			var before = draft.Encode();
			var html = draft.Source( true );
			var css = draft.Source( false );
			if ( draft.Encode() != before || draft.Markup is not null ) failures.Add( "Reading source detached the gamemode scoreboard." );
			var first = draft.Copy();
			first.Html = html;
			first.Css = css.Replace( "gap: 5px", "gap: 7px" );
			var live = SBScoreboardLayout.Parse( first.Encode() );
			if ( live.Markup.Root.Children[1].Children[2].Style["gap"] != "7px" || live.Markup.Row.Style["min-height"] != "47px"
				|| live.Markup.Row.Children[0].Slot != "columns" || live.Source( false ) != first.Css || live.Source( true ) != html )
				failures.Add( "First CSS edit lost the current rows, styles or visual column bindings." );
			first.Css = "";
			if ( first.Source( false ) != "" ) failures.Add( "An intentionally empty custom stylesheet was replaced." );
		}
	}

	static void Transfer( List<string> failures )
	{
		var original = SBScoreboardLayout.Build( SBCompiler.Compile( Module + Board ).Ui[0] );
		var draft = original.Copy();
		draft.Theme = "custom";
		draft.Columns.Add( "custom:Visits" );
		draft.Prefixes = "plain";
		draft.Html = "<main><slot name='columns'/><rows><div><slot name='columns'/><span>{{playtime}}</span></div></rows></main>";
		draft.Css = "main { gap: 12px; }";
		var wire = draft.Encode();
		var copy = SBScoreboardLayout.Parse( wire );
		if ( original.Uses( "custom" ) || original.Uses( "playtime" ) || !copy.Uses( "custom" ) || !copy.Uses( "playtime" ) || copy.Prefixes != "plain"
			|| copy.Markup.Root.Style["gap"] != "12px" || copy.Markup.Row.Children[0].Slot != "columns" || copy.Columns[copy.Columns.Count - 1] != "custom:Visits" )
			failures.Add( "Cloning or export/import leaked changes or lost a column alias, text binding, style or plain display mode." );
		var bad = SuperuserJson.Parse( wire );
		bad["perm"] = JsonValue.Create( "roster.manage" );
		if ( SBScoreboardLayout.Read( bad.ToJsonString() ) is not null ) failures.Add( "An import was allowed to inject a permission." );
		foreach ( var pair in new[] { "columns=name,name:Alias", "width=2147484299", "right=kick", "gradient=url(example)", "html=<script></script>", "css=main { position: absolute; }" } )
		{
			var input = SuperuserJson.Parse( wire );
			var parts = pair.Split( '=' );
			input[parts[0]] = JsonValue.Create( parts[1] );
			if ( SBScoreboardLayout.Read( input.ToJsonString() ) is not null ) failures.Add( "Invalid client layout accepted: " + pair );
		}
	}

	static void Persist( List<string> failures )
	{
		var files = new SuperuserModuleData();
		var store = new SuperuserMemoryStore();
		const string file = "local-sbreen-layouts-v1";
		Func<string, string> save = text => files.Apply( store, "roster", file, text, files.NextGeneration( store, "roster", file, 100 ), 100 );
		var book = new SBLayoutBook();
		var original = SBScoreboardLayout.Build( SBCompiler.Compile( Module + Board ).Ui[0] );
		var saved = original.Copy();
		saved.Title = "Evening league";
		saved.Mode = "tap";
		book.Commit( book.Revision, "save", "League", saved, save );
		if ( book.Active is not null ) failures.Add( "Saving a preset changed the public roster." );
		var before = book.Revision;
		book.Commit( before, "apply", "", original, save );
		try { book.Commit( before, "apply", "", saved, save ); failures.Add( "A stale editor overwrote a newer layout." ); }
		catch ( Exception e ) { if ( e.Message != SBRecordBook.Conflict ) failures.Add( e.Message ); }
		try { book.Commit( book.Revision, "delete", "League", null, text => "read only" ); failures.Add( "A failed journal write reported success." ); }
		catch ( Exception e ) { if ( e.Message != "read only" ) failures.Add( e.Message ); }
		var reload = new SBLayoutBook();
		reload.Load( files.Read( store, "roster", file, 100 ) );
		if ( !book.Saved.ContainsKey( "League" ) || reload.Revision != book.Revision || reload.Saved["League"].Mode != "tap" || reload.Active.Title != original.Title )
			failures.Add( "A refused mutation changed the public layout or private presets across reload." );
		reload.Commit( reload.Revision, "apply", "", reload.Saved["League"], save );
		reload.Commit( reload.Revision, "delete", "League", null, save );
		book.Load( files.Read( store, "roster", file, 100 ) );
		if ( book.Active.Title != "Evening league" || book.Saved.Count != 0 ) failures.Add( "Deleting a preset also deleted the applied layout." );
	}
}
