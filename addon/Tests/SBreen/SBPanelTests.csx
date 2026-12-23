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
		CombatPulls( failures );
		Limits( failures );
		return failures;
	}

	static void Check( List<string> failures, bool ok, string message ) { if ( !ok ) failures.Add( message ); }

	static void CombatPulls( List<string> failures )
	{
		Check( failures, SBCombatPulls.ResolveZone( "", new[] { "arm right upper" } ) == 5
			&& SBCombatPulls.ResolveZone( "", new[] { "arm left lower" } ) == 4
			&& SBCombatPulls.ResolveZone( "", new[] { "leg right upper" } ) == 7
			&& SBCombatPulls.ResolveZone( "", new[] { "leg left lower" } ) == 6
			&& SBCombatPulls.ResolveZone( "", new[] { "hand right" } ) == 5
			&& SBCombatPulls.ResolveZone( "", new[] { "foot left" } ) == 6
			&& SBCombatPulls.ResolveZone( "", new[] { "arm", "left", "upper" } ) == 4
			&& SBCombatPulls.ResolveZone( "", new[] { "neck", "head" } ) == 1
			&& SBCombatPulls.ResolveZone( "", new[] { "head", "neck" } ) == 1,
			"Client limb tags must map cleanly to left/right arm and leg." );
		Check( failures, SBCombatPulls.ResolveZone( "head", null ) == 0
			&& SBCombatPulls.ResolveZone( "neck_0", null ) == 1
			&& SBCombatPulls.ResolveZone( "spine_2", null ) == 2
			&& SBCombatPulls.ResolveZone( "pelvis", null ) == 3
			&& SBCombatPulls.ResolveZone( "bip01_r_upperarm", null ) == 5
			&& SBCombatPulls.ResolveZone( "unknown_bone", null ) == 8,
			"Bone fallbacks must resolve all standard zones." );

		var pulls = new SBCombatPulls();
		var batch = new List<SBCombatPull>();
		var a = "76561198000000001";
		var b = "76561198000000002";

		// 1. One-shot kill order: Damage -> Death -> Fired.
		pulls.RecordDamage( 5.0, a, "w_sniper", "Sniper", b, 150, "", new[] { "head" }, 800, false, false, false, 45.0, true );
		pulls.RecordDeath( 5.0, b, a, "w_sniper", "Sniper", "", new[] { "head" }, false );
		pulls.RecordShot( 5.0, a, "w_sniper", "Sniper", false, false, false, 45.0 );
		pulls.Step( 5.2 );
		Check( failures, pulls.TakeBatch( batch, 16 ) == 1
			&& batch[0].Shot && batch[0].Target == b && batch[0].Kill && batch[0].Opening
			&& batch[0].Zone == 0 && batch[0].ThroughWorld && batch[0].Ttk == 0.0,
			"Damage -> Death -> Fired must join into one opening shot kill with 0s TTK." );

		// 2. Two bullets in one frame: Fired1, Fired2, Damage1, Damage2.
		pulls.RecordShot( 10.0, a, "w_rifle", "Rifle", false, true, false, 5.0 );
		pulls.RecordShot( 10.0, a, "w_rifle", "Rifle", false, true, false, 5.0 );
		pulls.RecordDamage( 10.0, a, "w_rifle", "Rifle", b, 25, "", new[] { "chest" }, 300, false, true, false, 5.0, false );
		pulls.RecordDamage( 10.0, a, "w_rifle", "Rifle", b, 25, "", new[] { "stomach" }, 300, false, true, false, 5.0, false );
		pulls.Step( 10.2 );
		Check( failures, pulls.TakeBatch( batch, 16 ) == 2
			&& batch[0].Target == b && batch[0].Zone == 2 && batch[0].Opening
			&& batch[1].Target == b && batch[1].Zone == 3 && !batch[1].Opening,
			"Two bullets in one frame must match 1-to-1 with opening then follow-up." );

		// 3. Shotgun pellets merge by damage weight.
		pulls.RecordShot( 15.0, a, "w_shotgun", "Shotgun", false, false, true, 12.0 );
		for ( int i = 0; i < 7; i++ )
			pulls.RecordDamage( 15.0, a, "w_shotgun", "Shotgun", b, 10, "", new[] { "chest" }, 120, false, false, true, 12.0, false );
		pulls.RecordDamage( 15.0, a, "w_shotgun", "Shotgun", b, 20, "", new[] { "head" }, 120, false, false, true, 12.0, false );
		pulls.Step( 15.2 );
		Check( failures, pulls.TakeBatch( batch, 16 ) == 1
			&& batch[0].Zone == 2 && batch[0].Damage == 90.0 && batch[0].Airborne,
			"Shotgun pellets must merge and choose body zone by damage weight." );

		// 4. Multi-shot TTK + explosive non-shot damage + ForgetPlayer cleanup.
		pulls.RecordDamage( 35.0, a, "w_rpg", "RPG", b, 60, "", new[] { "blast" }, 250, false, false, false, 0.0, false );
		pulls.RecordDamage( 35.5, a, "w_rpg", "RPG", b, 60, "", new[] { "blast" }, 250, false, false, false, 0.0, false );
		pulls.RecordDeath( 35.5, b, a, "w_rpg", "RPG", "", new[] { "blast" }, false );
		pulls.Step( 35.7 );
		Check( failures, pulls.TakeBatch( batch, 16 ) == 2
			&& batch[0].Explosive && !batch[0].Shot
			&& batch[1].Kill && batch[1].Ttk == 0.5 && batch[1].Explosive,
			"Explosive hits without shots must stay non-shot/explosive and compute multi-shot TTK." );
		pulls.RecordShot( 40.0, a, "w_rifle", "Rifle", false, false, false, 0.0 );
		pulls.ForgetPlayer( a );
		Check( failures, pulls.PendingCount == 0, "ForgetPlayer must clear/finalize pending state." );

		// 5. Batch summaries: out-of-contact miss vs contact shots, hits, zones, kill turns, victims, FlushAll.
		pulls.Clear();
		pulls.RecordShot( 50.0, a, "w_rifle", "Rifle", false, false, false, 0.0 );
		pulls.RecordShot( 55.0, a, "w_rifle", "Rifle", false, true, false, 40.0 );
		pulls.RecordDamage( 55.0, a, "w_rifle", "Rifle", b, 100, "", new[] { "head" }, 400, false, true, false, 40.0, true );
		pulls.RecordDeath( 55.0, b, a, "w_rifle", "Rifle", "", new[] { "head" }, false );
		pulls.RecordShot( 55.5, a, "w_rifle", "Rifle", false, false, false, 5.0 );
		pulls.FlushAll();
		var groups = new List<SBCombatSummary>();
		Check( failures, pulls.TakeSummaries( groups, 8 ) == 1
			&& groups[0].Shots == 3 && groups[0].ContactShots == 2 && groups[0].Hits == 1
			&& groups[0].MovingHeadHits == 1 && groups[0].ThroughWorldHits == 1 && groups[0].Kills == 1
			&& groups[0].Zones[0] == 1 && groups[0].OpenZones[0] == 1
			&& groups[0].KillTurns.Count == 1 && groups[0].KillTurns[0] == 40.0
			&& groups[0].Victims.Count == 1 && groups[0].Victims[0] == b && groups[0].VictimHeads[0] == 1,
			"SBCombatSummary must aggregate shots, contact shots, zones, kill turns and victims." );
		var packedTotals = SBDatasets.Unpack( groups[0].Field( "totals" ), 64 );
		var packedZones = SBDatasets.Unpack( groups[0].Field( "zones" ), 64 );
		Check( failures, packedTotals.Count == 12 && packedTotals[0] == "2" && packedTotals[2] == "1"
			&& packedZones.Count == 27 && packedZones[0] == "1" && packedZones[9] == "1" && packedZones[18] == "0",
			"SBCombatSummary totals and 27-field zones packing must stay aligned." );
		var fromBatch = new List<SBCombatSummary>();
		SBCombatPulls.SummarizeBatch( new List<SBCombatPull>
		{
			new SBCombatPull { Shooter = a, WeaponId = "w1", WeaponName = "W1", Shot = true, Target = b, Zone = 2, Damage = 30, InContact = true },
			new SBCombatPull { Shooter = a, WeaponId = "w1", WeaponName = "W1", Shot = true, Target = b, Zone = 0, Damage = 90, Kill = true, Ttk = 0.4, Turn = 38.0, InContact = true }
		}, fromBatch );
		Check( failures, fromBatch.Count == 1 && fromBatch[0].Hits == 2 && fromBatch[0].Damage == 120.0 && fromBatch[0].Kills == 1,
			"SummarizeBatch must group pulls by shooter and weapon." );

		// 6. Compiler & budget contracts for combat.batch, combat.summary, stop, and UI empty lists.
		var okBatch = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "on(\"combat.batch\")(n) { let s = combat.pull(0, \"shooter\"); let f = combat.pullNum(0, \"flags\"); }"
			+ "on(\"combat.summary\")(n) { let s = combat.group(0, \"totals\"); let h = combat.groupNum(0, \"hits\"); }" } } );
		Check( failures, okBatch.Program is not null && okBatch.Program.MinSuperuser == SBProgram.LiveViews,
			"combat.batch and combat.summary must compile and require 0.1.21." );

		var badPull = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "on(\"start\")() { let s = combat.pull(0, \"shooter\"); }" } } );
		var badSummary = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "on(\"start\")() { let s = combat.group(0, \"totals\"); }" } } );
		Check( failures, badPull.Program is null && badSummary.Program is null,
			"combat.pull and combat.summary must be rejected outside their events." );

		var okStop = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "data server { saved:int = 0 } on(\"stop\")() { data.setServer(\"saved\", 1); }" } } );
		var badStop = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "on(\"stop\")() { chat.broadcast(\"bye\"); }" } } );
		Check( failures, okStop.Program is not null && badStop.Program is null && SBEventBudget.Begin( "stop" ) is not null,
			"stop must allow data calls, reject chat calls, and share one event budget." );

		var badAnim = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "ui.page(\"P\") { ui.animatedList(\"A\", []); }" } } );
		var badDeck = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "ui.page(\"P\") { ui.mentionDeck(\"M\", []); }" } } );
		Check( failures, badAnim.Program is null && badDeck.Program is null,
			"Empty lists must stay rejected on ui.animatedList and ui.mentionDeck." );

		// 7. Hidden filtering at record time, whole-word explosive & hitbox-only zones, and snapshot-round draining.
		var hidden = "76561198000000099";
		pulls.Clear();
		pulls.HiddenIds.Add( hidden );
		pulls.RecordShot( 60.0, hidden, "w_rifle", "Rifle", false, false, false, 0.0 );
		pulls.RecordDamageTagged( 60.0, a, "w_rpg", "RPG", b, 50, "", new[] { "chest" }, new[] { "blast" }, 300, true, false, false, 0.0, false );
		pulls.RecordDamageTagged( 60.0, a, "w_rpg", "RPG", hidden, 100, "", new[] { "head" }, new[] { "blast" }, 300, true, false, false, 0.0, false );
		pulls.RecordDeathTagged( 60.0, hidden, a, "w_rpg", "RPG", "", new[] { "head" }, new[] { "blast" }, true );
		pulls.RecordDamageTagged( 60.0, a, "class:sharpgun", "SharpGun", b, 25, "", new[] { "chest" }, new[] { "head", "headhunter", "fire" }, 250, false, false, false, 0.0, false );
		pulls.RecordDamageTagged( 60.2, a, "class:claim", "ClaimGun", b, 30, "", null, new[] { "bullet", "head" }, 250, false, false, false, 0.0, false );
		pulls.RecordDeathTagged( 60.5, b, a, "class:claimdeath", "ClaimDeath", "", null, new[] { "bullet", "head" }, false );
		pulls.HiddenIds.Clear();
		pulls.FlushAll();
		var roundCount = pulls.BeginSummaryRound();
		var roundGroups = new List<SBCombatSummary>();
		var took1 = pulls.TakeSummaryRound( roundGroups, 1 );
		pulls.RecordShot( 61.0, b, "class:ak", "AK", false, false, false, 0.0 );
		pulls.FlushAll();
		pulls.DrainToSummaries();
		var took2 = pulls.TakeSummaryRound( roundGroups, 4 );
		SBCombatSummary sharpGroup = null, claimGroup = null, claimDeathGroup = null;
		for ( int i = 0; i < roundGroups.Count; i++ )
		{
			if ( roundGroups[i].WeaponId == "class:sharpgun" ) sharpGroup = roundGroups[i];
			else if ( roundGroups[i].WeaponId == "class:claim" ) claimGroup = roundGroups[i];
			else if ( roundGroups[i].WeaponId == "class:claimdeath" ) claimDeathGroup = roundGroups[i];
		}
		Check( failures, roundCount == 4 && took1 == 1 && took2 == 3 && !pulls.InSummaryRound && pulls.SummaryCount == 1
			&& sharpGroup is not null && !sharpGroup.Explosive && sharpGroup.Zones[2] == 1 && sharpGroup.Zones[0] == 0
			&& claimGroup is not null && claimGroup.Zones[0] == 1 && claimGroup.Zones[8] == 0
			&& claimDeathGroup is not null && claimDeathGroup.Zones[0] == 1 && claimDeathGroup.Kills == 1
			&& !SBCombatPulls.IsExplosive( "class:mc4_carbine", "MC4 Carbine", new[] { "bullet", "burn" } )
			&& SBCombatPulls.IsExplosive( "object:scrap_frag", "Scrap Frag", null )
			&& SBCombatPulls.ResolveZone( "", new[] { "chest", "headhunter" } ) == 2,
			"Hidden filtering, whole-word explosive/hitbox checks, null-hitbox damage tag fallback, and snapshot summary rounds must hold." );
	}

	static void LiveViews( List<string> failures )
	{
		var live = "module \"livekit\" {} on(\"permissions\")() { permission.declare(\"livekit.view\",\"View\",\"Read live views.\",\"admin\"); } "
			+ "ui.profileTab(\"Detail\",perm:\"livekit.view\",order:2); "
			+ "ui.zoneMap(\"zones\",\"figure\",perm:\"livekit.view\",title:\"Map\",bind:\"picked\",empty:\"None\",emptyIcon:\"my_location\",emptyHint:\"Waiting\",emptyTab:\"Open Other:Other\"); "
			+ "ui.table([\"Item\",\"Score\"],[],\"Breakdown\",perm:\"livekit.view\",query:\"rows\",filter:\"picked\",bind:\"picked\",sort:1,descending:true,badge:1,inspect:\"Detail\",empty:\"None\"); "
			+ "ui.end(); "
			+ "on(\"ui.query\")(viewer,key,start) { let f=ui.filter(); if key==\"zones\" { ui.zone(\"head\",\"Head\",0.5,\"9 hits\",\"Half of all hits.\"); } else { ui.tableRow(\"a\",text.pack(text.pack(\"\",\"One\"),\"50%\"),\"warning\",1,\"tip\"); } } "
			+ "on(\"stop\")() { let x = text.length(\"done\"); }";
		var program = SBCompiler.Compile( live );
		if ( program.MinSuperuser != SBProgram.LiveViews ) failures.Add( "Live views did not require " + SBProgram.LiveViews + "." );
		var snapshot = SBViewWire.Tree( program, new Dictionary<string, string>() )[0];
		var decoded = SBViewWire.Read( SuperuserJson.Parse( Pack( snapshot ).ToJsonString() ), program.Id, 0 );
		if ( decoded is null || decoded.Children.Count != 2 || decoded.Children[0].Kind != "ui.zoneMap" || decoded.Children[1].Arg( "query", -1, "" ) != "rows" || decoded.Children[1].Arg( "inspect", -1, "" ) != "Detail" )
			failures.Add( "Live zone map or queried table lost wire attributes." );
		// Two live views share a viewer's budget of one request a second with their commands.
		var pace = new SBQueryPace();
		var asked = 0;
		for ( var now = 0.0; now < 300.0; now += 0.25 )
		{
			if ( !pace.Due( now ) ) continue;
			pace.Sent( now );
			pace.Answered( asked++ == 0 );
		}
		if ( asked > 25 ) failures.Add( "An unchanged live view asked " + asked + " times in five minutes." );
		pace.Hurry( 300.0 );
		if ( !pace.Due( 300.0 ) || pace.Due( 304.0 ) ) failures.Add( "A pick must ask at once, then return to the normal pace." );
		foreach ( var bad in new List<string> {
			"module \"bad\" {} ui.page(\"P\"); ui.zoneMap(\"z\",\"triangle\",perm:\"bad.v\"); ui.end();",
			"module \"bad\" {} ui.page(\"P\"); ui.table([\"A\"],[[\"1\"]],query:\"q\",perm:\"bad.v\"); ui.end();",
			"module \"bad\" {} ui.page(\"P\"); ui.table([\"A\"],[],perm:\"bad.v\"); ui.end();",
			"module \"bad\" {} on(\"ui.query\")(v,k,s) {} ui.page(\"P\",perm:\"bad.v\"); ui.zoneMap(\"z\",\"grid\",perm:\"bad.v\",emptyTab:\"Other\"); ui.end();",
			"module \"bad\" {} on(\"ui.query\")(v,k,s) {} ui.page(\"P\",perm:\"bad.v\"); ui.zoneMap(\"z\",\"grid\",perm:\"bad.v\",emptyHint:\"" + new string( 'x', 161 ) + "\"); ui.end();",
			"module \"bad\" {} on(\"combat.batch\")(n) { let s=combat.pull(0,\"shoter\"); }",
			"module \"bad\" {} on(\"start\")() { ui.zone(\"head\",\"Head\",0.5); }",
			"module \"bad\" {} on(\"start\")() { ui.tableRow(\"a\",text.pack(\"\",\"x\")); }",
			"module \"bad\" {} on(\"start\")() { let x=ui.filter(); }" } )
		{
			if ( SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", bad } } ).Program is not null )
				failures.Add( "Invalid live view compiled: " + bad );
		}
		var floors = new Dictionary<string, string> {
			{ "ui.table(\"A\",\"\");", SBProgram.Baseline },
			{ "ui.table(\"A\",\"\",search:true);", SBProgram.Platform },
			{ "data server { saved:int = 0 } on(\"ui.query\")(viewer,key,start) { let n=data.server(\"saved\"); }", SBProgram.LiveViews },
			{ "on(\"combat.batch\")(n) { let a=combat.pull(0,\"inContact\"); let f=\"any\"; let b=combat.pull(0,f); }", SBProgram.LiveViews } };
		foreach ( var source in floors.Keys )
		{
			var minimum = SBCompiler.Compile( "module \"floors\" {} " + source ).MinSuperuser;
			if ( minimum != floors[source] ) failures.Add( "Requires " + minimum + " instead of " + floors[source] + ": " + source );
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
