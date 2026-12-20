public static class SBStyleBookTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var store = new SuperuserMemoryStore();
		var files = new SuperuserModuleData();
		const string file = "sbreen-styles-v1";
		const string id = "76561198000000001";
		const string source = "[wave][color=rank]Guide[/][/]";
		Func<string, string> persist = text => files.Apply( store, "labels", file, text, files.NextGeneration( store, "labels", file, 1000 ), 1000 );
		var book = new SBStyleBook();
		if ( !book.Save( "rank", "guide", source, persist ) || !book.Save( "player", id, "[red]Host[/]", persist )
			|| !book.Save( "preset", "guide", "[green]Guide[/]", persist ) ) failures.Add( "Unable to store a scoped assignment." );
		var restored = new SBStyleBook();
		restored.Load( files.Read( store, "labels", file, 1000 ) );
		if ( restored.Get( "rank", "guide" ) != source || restored.Get( "preset", "guide" ) != "[green]Guide[/]"
			|| restored.Get( "player", id ) != "[red]Host[/]" || restored.Get( "player", "76561198000000002" ) != "" )
			failures.Add( "Reload lost the editable source or crossed assignment scopes." );
		if ( restored.Save( "rank", "guide", "Replacement", text => "read-only" ) || restored.Get( "rank", "guide" ) != source
			|| restored.Save( "player", id, "", text => "not saved" ) || restored.Get( "player", id ) != "[red]Host[/]" )
			failures.Add( "Refused writes or resets changed live assignments." );
		if ( restored.Save( "player", "guide", "bad", persist ) || restored.Save( "rank", "guide", "bad\nline", persist )
			|| restored.Save( "rank", "guide", new string( 'a', SBStyleBook.Limit + 1 ), persist ) ) failures.Add( "Accepted an invalid assignment." );
		if ( !restored.Save( "player", id, "", persist ) ) failures.Add( "Failed to remove an override." );
		book.Load( files.Read( store, "labels", file, 1000 ) );
		if ( book.Get( "player", id ) != "" || book.Keys( "player" ).Contains( id ) || book.Get( "rank", "guide" ) != source )
			failures.Add( "Reset did not remove only the selected override." );
		Contracts( failures );
		return failures;
	}

	static void Contracts( List<string> failures )
	{
		const string provider = "module \"labels\" { version:\"1.0.0\" } ";
		const string query = "on(\"label.resolve\")(p:player){let s=styles.get(\"player\",p.id); if s==\"\" {s=ranks.title(p.rank);} label.show(\"tag\",s);} ";
		const string save = "command \"save\"(scope:string,key:string,source:string){perm:\"labels.manage\"; if !styles.set(scope,key,source){command.reject(\"Not saved\");}} ";
		const string editor = "ui.page(\"Labels\");ui.assignments(\"save\",perm:\"labels.manage\");ui.end();";
		var examples = new StringBuilder();
		for ( int i = 0; i < SBStyleBook.MaxExamples; i++ ) examples.Append( "ui.stylePreset(\"Style " + i + "\",\"VIP\");" );
		var full = SBCompiler.Compile( provider + save + examples.ToString() + editor );
		if ( SBViewWire.Tree( full, new Dictionary<string,string>() )[0].Children[0].Command != "labels.save" )
			failures.Add( "The preset library displaced the assignment editor." );
		var over = SBCompiler.Project( new Dictionary<string,string> { { "main.sbreen", provider + examples.ToString() + "ui.stylePreset(\"Extra\",\"VIP\");" } } );
		if ( over.Program is not null ) failures.Add( "Accepted more built-in styles than the editor can receive." );
		var labels = SBCompiler.Compile( provider + save + query + "ui.playerTag(\"tag\");" + editor );
		var view = SBViewWire.Tree( labels, new Dictionary<string,string>() )[0].Children[0];
		if ( view.Command != "labels.save" || labels.PlayerTag != "tag" ) failures.Add( "Style editor or default player tag lost its local binding." );
		foreach ( var body in new[] { "on(\"join\")(p){print(hooks.player(\"labels@1.0.0/tag\",p));}", "ui.chatbox(label:\"labels@1.0.0/tag\");", "ui.scoreboard(\"Players\",label:\"labels@1.0.0/tag\");" } )
		{
			var consumer = SBCompiler.Compile( "module \"viewer\" {} " + body );
			if ( !consumer.Imports.ContainsKey( "labels" ) || SBHooks.Problem( consumer, "labels", labels ) != ""
				|| SBHooks.Problem( consumer, "labels", SBCompiler.Compile( provider + "on(\"join\")(p){hooks.emit(\"tag\",p.name);}" ) ) == ""
				|| SBHooks.Problem( consumer, "labels", SBCompiler.Compile( provider.Replace( "1.0.0", "1.0.1" ) + query ) ) == "" )
				failures.Add( "Player labels require a matching query export and exact provider version: " + body );
		}
		foreach ( var bad in new[] { "on(\"label.resolve\")(p){kv.set(\"x\",p.id);}", "on(\"join\")(p){label.show(\"tag\",p.name);}", "ui.playerTag(\"missing\");",
			"on(\"join\")(p){styles.set(\"player\",p.id,p.name);}", save + editor.Replace( "labels.manage", "labels.other" ), "ui.chatbox(label:\"other/tag\");" } )
		{
			var result = SBCompiler.Project( new Dictionary<string,string> { { "main.sbreen", provider + bad } } );
			if ( result.Program is not null ) failures.Add( "Unsafe style binding accepted: " + bad );
		}
	}
}
