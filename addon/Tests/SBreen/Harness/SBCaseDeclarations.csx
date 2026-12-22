public static class SBCaseDeclarations
{
	public static List<string> Bindings()
	{
		var errors = new List<string>();
		var program = SBCompiler.Compile( "module \"massprobe\" {} "
			+ "on(\"label.resolve\")(p) { label.show(\"role\",p.rank); } ui.playerTag(\"role\"); "
			+ "ui.stylePreset(\"Guide\",\"[wave]VIP[/]\"); chat.channel(\"staff\",\"@\",\"massprobe.staff\"); "
			+ "ui.scoreboard(\"{server}\",theme:\"native\");ui.layoutPreset(\"Example\",preset:\"Compact\",theme:\"native\"); "
			+ "ui.page(\"Stats\");ui.slot(\"charts\");ui.end();"
			+ "ui.collection(\"items\",\"Item\",\"Details\",perm:\"massprobe.manage\");"
			+ "ui.variant(\"weight\",\"Weight\",\"Physics\",\"Active\",\"box\",\"Mass\",quick:true);"
			+ "ui.attribute(\"weight\",\"scale\",\"Scale\",\"number\",\"1\",min:-2,max:5);ui.end();" );
		if ( program.PlayerTag != "role" || !program.Labels.Contains( "role" ) ) errors.Add( "Missing label export" );
		var weight = program.Collection.Variant( "weight" );
		if ( weight is null || !weight.Quick || weight.Fields.Count != 1 || weight.Fields[0].Id != "scale" ) errors.Add( "Broken variant schema" );
		var found = new HashSet<string>();
		foreach ( var view in program.Ui )
		{
			if ( view.Kind == "ui.layoutPreset" && SBScoreboardLayout.Build( view ).Title == "Example" && view.Args["preset"] == "Compact" ) found.Add( view.Kind );
			if ( view.Kind == "chat.channel" && view.Args["1"] == "@" && view.Args["2"] == "massprobe.staff" ) found.Add( view.Kind );
			if ( view.Kind == "ui.stylePreset" && view.Args["0"] == "Guide" && view.Args["1"] == "[wave]VIP[/]" ) found.Add( view.Kind );
		}
		if ( found.Count != 3 ) errors.Add( "Lost or damaged presets or channel" );
		var pages = SBViewWire.Tree( program, new Dictionary<string, string>(), true );
		if ( pages[0].Children[0].Slot != "massprobe@1.0.0/charts" ) errors.Add( "Slot lost its version pin" );
		return errors;
	}

	public static List<string> Appearance()
	{
		var errors = new List<string>();
		var program = SBCompiler.Compile( "module \"massprobe\" {required_addons:[{ident:\"studio.models\",name:\"Models\"}]}"
			+ "on(\"appearance.ready\")(){print(\"ready\");} on(\"appearance.changed\")(p){print(p.name);}" );
		var host = new SBLanguageHost();
		var locals = new Dictionary<string, SBValue> { { "p", new SBValue( "player", "42" ) } };
		foreach ( var handler in program.Events ) SBVm.Run( handler, locals, host );
		if ( string.Join( ",", host.Lines ) != "ready,Lee" ) errors.Add( "Missing callback or incorrect appearance subject" );
		return errors;
	}
}
