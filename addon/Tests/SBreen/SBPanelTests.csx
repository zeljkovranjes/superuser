public static class SBPanelTests
{
	const string Header = "module \"panelkit\" {} data server { score:int = 7 @sync(\"everyone\") secret:int = 0 } "
		+ "data player { wins:int = 1 @sync(\"owner\") } command \"review\"(ids:string) { perm:\"panelkit.run\"; print(ids) } ";

	public static List<string> Run()
	{
		var failures = new List<string>();
		var program = SBCompiler.Compile( Header + "ui.page(\"Overview\");"
			+ "ui.table([\"ID\",\"Wins\"],[[\"a\",\"8\"],[\"b\",\"10\"]],\"Scores\",search:true,sort:1,descending:true,bind:\"picked\",actions:\"Open:review\",bulk:\"Send:review\");"
			+ "ui.chart(\"Trend\",\"line\",[-1,2,3.5]); ui.chart(\"Scores\",\"bar\",[\"server.score\",\"player.wins\"],[\"Team\",\"Mine\"],\"warn\");"
			+ "ui.chart(\"Status\",\"donut\",[4,1]); ui.live(\"Score\",\"score\",bind:\"points\"); ui.progress(\"Progress\",7,10,\"success\",bind:\"points\");"
			+ "ui.accordion(\"Form\",true); ui.date(\"Date\",\"2028-02-29\",\"start\"); ui.duration(\"Time\",\"2h\",\"time\");"
			+ "ui.playerPicker(\"Player\",\"player\"); ui.rankPicker(\"Role\",\"rank\"); ui.keyBind(\"Hotkey\",\"k\",\"hotkey\"); ui.end();"
			+ "ui.breadcrumbs([\"Home\",\"Details\"],\"path\"); ui.tree(\"Topics\",[[\"red\",\"Red\"],[\"leaf\",\"Leaf\",\"red\"]],\"topic\");"
			+ "ui.when(\"path\",\"Details\");ui.emptyState(\"No events\");ui.end();ui.validation(\"points\",\"Need five\",\"min\",5);"
			+ "ui.confirm(\"Review\",\"review\",\"Open review?\");ui.toast(\"Help\",\"Pick a row\",\"info\");ui.end();" );
		var snapshot = SBViewWire.Tree( program, new Dictionary<string, string>() )[0];
		var wire = SuperuserJson.Parse( Pack( snapshot ).ToJsonString() );
		var decoded = SBViewWire.Read( wire, program.Id, 0 );
		if ( decoded is null ) { failures.Add( "Valid admin controls rejected on the wire." ); return failures; }
		var rows = decoded.Children;
		if ( rows[0].Arg( "rows", 1, "" ) != "a,8;b,10" || rows[0].Spec.Args["bulk"] != "Send:review" || rows[0].Spec.Args["actions"] != "Open:review"
			|| rows[0].Spec.Args["search"] != "true" || rows[0].Spec.Args["sort"] != "1" || rows[0].Spec.Args["descending"] != "true" || rows[0].Spec.Args["bind"] != "picked" ) failures.Add( "Table identity, sort, search or local actions lost." );
		if ( rows[1].Spec.Args["values"] != "-1,2,3.5" || rows[2].Spec.Args["values"] != "server.score,player.wins" || rows[2].Spec.Args["labels"] != "Team,Mine" || rows[3].Spec.Args["kind"] != "donut" ) failures.Add( "Chart point labels, sign, source or shape changed." );
		if ( rows[4].Spec.Args["field"] != "score" || rows[4].Spec.Args["bind"] != rows[5].Spec.Args["bind"] || rows[5].Spec.Args["maximum"] != "10" ) failures.Add( "Live progress lost its field or range." );
		var inputs = rows[6].Children;
		if ( rows[6].Spec.Args["open"] != "true" || inputs[0].Spec.Args["value"] != "2028-02-29" || inputs[1].Spec.Args["value"] != "2h" || inputs[2].Spec.Args["bind"] != "player"
			|| inputs[3].Spec.Args["bind"] != "rank" || inputs[4].Spec.Args["value"] != "k" ) failures.Add( "An accordion field lost its draft or binding." );
		if ( rows[7].Spec.Args["items"] != "Home,Details" || rows[8].Spec.Args["items"] != "red,Red;leaf,Leaf,red" || rows[9].Spec.Args["equals"] != "Details"
			|| rows[9].Children[0].Spec.Args["message"] != "No events" ) failures.Add( "Path, tree or conditional empty state changed." );
		if ( SBPanelRules.Valid( rows[10], "4" ) || SBPanelRules.Valid( rows[10], "NaN" ) || !SBPanelRules.Valid( rows[10], "5" ) ) failures.Add( "A numeric validation rule accepted an invalid draft or refused its boundary." );
		if ( rows[11].Command != "panelkit.review" || rows[11].Spec.Args["message"] != "Open review?" || rows[12].Command != "" || rows[12].Spec.Args["message"] != "Pick a row" ) failures.Add( "Inline confirmation or toast crossed the local command boundary." );
		var children = wire["children"] as JsonArray;
		var args = children[1]["args"] as JsonArray;
		args.Add( JsonValue.Create( "tone" ) ); args.Add( JsonValue.Create( "#ff0000" ) );
		if ( SBViewWire.Read( wire, program.Id, 0 ) is not null ) failures.Add( "A forged chart colour reached the renderer." );
		Actions( failures );
		LiveViews( failures );
		Limits( failures );
		return failures;
	}

	static void LiveViews( List<string> failures )
	{
		var live = "module \"livekit\" {} on(\"permissions\")() { permission.declare(\"livekit.view\",\"View\",\"Read live views.\",\"admin\"); } "
			+ "ui.profileTab(\"Detail\",perm:\"livekit.view\",order:2); "
			+ "ui.zoneMap(\"zones\",\"figure\",perm:\"livekit.view\",title:\"Map\",bind:\"picked\",empty:\"None\",emptyIcon:\"my_location\",emptyHint:\"Waiting\"); "
			+ "ui.table([\"Item\",\"Score\"],[],\"Breakdown\",perm:\"livekit.view\",query:\"rows\",filter:\"picked\",bind:\"picked\",sort:1,descending:true,badge:1,inspect:\"Detail\",empty:\"None\"); "
			+ "ui.end(); "
			+ "on(\"ui.query\")(viewer,key,start) { let f=ui.filter(); if key==\"zones\" { ui.zone(\"head\",\"Head\",0.5,\"50%\"); } else { ui.tableRow(\"a\",text.pack(text.pack(\"\",\"One\"),\"50%\"),\"warning\",1,\"tip\"); } } "
			+ "on(\"stop\")() { let x = text.length(\"done\"); }";
		var program = SBCompiler.Compile( live );
		if ( program.MinSuperuser != SBProgram.LiveViews ) failures.Add( "Live views did not require " + SBProgram.LiveViews + "." );
		var snapshot = SBViewWire.Tree( program, new Dictionary<string, string>() )[0];
		var decoded = SBViewWire.Read( SuperuserJson.Parse( Pack( snapshot ).ToJsonString() ), program.Id, 0 );
		if ( decoded is null || decoded.Children.Count != 2 || decoded.Children[0].Kind != "ui.zoneMap" || decoded.Children[1].Arg( "query", -1, "" ) != "rows" || decoded.Children[1].Arg( "inspect", -1, "" ) != "Detail" )
			failures.Add( "Live zone map or queried table lost wire attributes." );
		foreach ( var bad in new List<string> {
			"module \"bad\" {} ui.page(\"P\"); ui.zoneMap(\"z\",\"triangle\",perm:\"bad.v\"); ui.end();",
			"module \"bad\" {} ui.page(\"P\"); ui.table([\"A\"],[[\"1\"]],query:\"q\",perm:\"bad.v\"); ui.end();",
			"module \"bad\" {} ui.page(\"P\"); ui.table([\"A\"],[],perm:\"bad.v\"); ui.end();",
			"module \"bad\" {} on(\"start\")() { ui.zone(\"head\",\"Head\",0.5); }",
			"module \"bad\" {} on(\"start\")() { ui.tableRow(\"a\",text.pack(\"\",\"x\")); }",
			"module \"bad\" {} on(\"start\")() { let x=ui.filter(); }" } )
		{
			if ( SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", bad } } ).Program is not null )
				failures.Add( "Invalid live view compiled: " + bad );
		}
	}

	static void Actions( List<string> failures )
	{
		var moderator = "76561199000000003";
		var viewer = "76561199000000004";
		var ranks = SuperuserDefaultRanks.Create();
		ranks.AddUser( new SuperuserRankUser( moderator ).Join( "moderator" ) );
		var resolver = new SuperuserRankResolver( ranks, new SuperuserOwners(), SuperuserPermissions.All(), false );
		var dispatcher = new SuperuserDispatcher();
		dispatcher.Register( new SuperuserCommandDescriptor( "panelkit.show", SuperuserPermissions.Kick, "Show", SuperuserExecutionPolicy.ReadOnly ), "panelkit", true );
		dispatcher.Register( new SuperuserCommandDescriptor( "panelkit.remove", SuperuserPermissions.Kick, "Remove", SuperuserExecutionPolicy.ChangesState ), "panelkit", false );
		var actions = "Remove:remove,Show:show";
		if ( SBPanelRules.VisibleActions( dispatcher, resolver, viewer, "panelkit", actions ) != "Show:show"
			|| SBPanelRules.VisibleActions( dispatcher, resolver, viewer, "panelkit", "Remove:remove" ) != ""
			|| SBPanelRules.VisibleActions( dispatcher, resolver, moderator, "panelkit", actions ) != actions )
			failures.Add( "A table exposed a hidden action, left a viewer-only bulk toolbar or hid a moderator's action." );
	}

	static JsonObject Pack( SBViewWire view )
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( view.Id );
		json["index"] = JsonValue.Create( view.Index );
		json["kind"] = JsonValue.Create( view.Kind );
		var args = new JsonArray();
		foreach ( var key in view.Spec.Args.Keys )
		{
			args.Add( JsonValue.Create( key ) );
			args.Add( JsonValue.Create( view.Spec.Args[key] ) );
		}
		json["args"] = args;
		if ( view.Children is not null )
		{
			var children = new JsonArray();
			foreach ( var child in view.Children ) children.Add( Pack( child ) );
			json["children"] = children;
		}
		return json;
	}

	static void Limits( List<string> failures )
	{
		var longText = new string( 'x', 161 );
		var table = "ui.table([\"ID\"],[[\"a\"]],";
		foreach ( var invalid in new List<string> {
			table + "sort:1)", table + "actions:\"Open:other.review\")", table + "bulk:\"Ask:missing\")", table + "actions:settings.commands)",
			table + "bind:\"other.field\")", "ui.table([\"Id\"],\"" + new string( ';', 200 ) + "\",search:true)",
			"ui.table([\"ID\"],[[\"a\"],[\"a\"]],bind:\"id\")", table + "bulk:\"A:review,B:review,C:review,D:review,E:review\")",
			"ui.chart(\"Test\",\"line\",[1000000001])", "ui.chart(\"Test\",\"bar\",[1,2],[\"a\"])", "ui.chart(\"Test\",\"donut\",[1,-1])", "ui.chart(\"Test\",\"donut\",[0,0])",
			"ui.chart(\"Test\",\"line\",[\"NaN\"])", "ui.chart(\"Test\",\"line\",[\"server.secret\"])", "ui.progress(\"X\",1,0)", "ui.progress(\"X\",101)",
			"ui.live(\"Secret\",\"secret\")", "ui.live(\"Secret\",\"other.field\")", "ui.live(\"Secret\",\"score\",\"player\")",
			"ui.date(\"Date\",\"2027-02-29\")", "ui.duration(\"Time\",\"0s\")", "ui.keyBind(\"Key\",\"escape\")", "ui.keyBind(\"Key\",\"w\")",
			"ui.rankPicker(\"Rank\",\"other.field\")", "ui.playerPicker(\"Player\",\"\")", "ui.accordion(\"" + longText + "\")",
			"ui.tree(\"Topics\",[[\"a\",\"A\",\"a\"]])", "ui.breadcrumbs([\"1\",\"2\",\"3\",\"4\",\"5\",\"6\",\"7\",\"8\",\"9\"])",
			"ui.when(\"other.field\",true)", "ui.validation(\"x\",\"No\",\"eval\")", "ui.validation(\"x\",\"No\",\"min\",\"Infinity\")",
			"ui.emptyState(\"" + longText + "\")", "ui.confirm(\"Run\",\"other.review\",\"Run?\")", "ui.toast(\"Show\",\"Help\",\"#fff\")" } )
		{
			var source = Header + "settings { commands:string=\"Open:review\" } " + invalid + ";";
			if ( invalid.StartsWith( "ui.when(" ) || invalid.StartsWith( "ui.accordion(" ) ) source += "ui.end();";
			if ( SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", source } } ).Program is not null ) failures.Add( "Unsafe control compiled: " + invalid );
		}
	}
}
