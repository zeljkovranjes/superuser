public sealed class SBVersionTests
{
	public const string Cases = """[["0.0.0",true],["0.1.9",true],["1.0.10",true],["2.10.100",true],["999999.999999.999999",true],["",false],["1",false],["1.2",false],["1.2.3.4",false],[".2.3",false],["1..3",false],["1.2.",false],[".1.2.3",false],["1.2.3.",false],["01.0.0",false],["0.00.1",false],["0.1.01",false],["-1.0.0",false],["+1.0.0",false],["1.-1.0",false],["1.0.+1",false],["1.0.0+",false],[" 1.2.3",false],["1.2.3 ",false],["1. 2.3",false],["1.2.3\n",false],["1.\t2.3",false],["1.0.0-alpha",false],["1000000.0.0",false],["0.1000000.0",false],["0.0.1000000",false],["９.0.0",false],["١.٠.٠",false],["1．0.0",false],["1.0.0\u0000",false]]""";

	// 2,048 independent small resolution problems, each with several transitions.
	public const int Budget = 500000000;

	public static List<string> Run()
	{
		var failures = new List<string>();
		Versions( failures );
		Reviews( failures );
		Deep( failures );
		Storage( failures );
		IndexRoundTrip( failures );
		Recover( failures );
		Choices( failures );
		Fanout( failures );
		Examples( failures );
		Groups( failures );
		Drafts( failures );
		Retry( failures );
		Pins( failures );
		Settings( failures );
		Crash( failures );
		Staging( failures );
		new SBVersionTests().Generate( failures );
		return failures;
	}

	const string A = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
	const string B = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";

	static void Pins( List<string> failures )
	{
		var p = Module( "bank", "1.1.0", "" );
		for ( int i = 0; i < 6; i++ )
		{
			var before = p.Version;
			try
			{
				SBUpdates.Pin( p, i == 0 ? "other" : p.Id, i == 1 || i == 5 ? "1.2.0" : p.Version, A, i == 2 ? B : A,
					i == 3 ? "0.1.18" : "0.1.17", "0.1.17", i == 5 );
				if ( i < 4 || i == 5 && p.Version != "1.2.0" ) failures.Add( "Wrong release accepted: " + i );
			}
			catch ( Exception error )
			{
				if ( i > 3 || before != p.Version || i == 3 && !error.Message.Contains( "0.1.18" ) ) failures.Add( "Incorrect release failure: " + error.Message );
			}
		}
		var old = "1.0.9";
		var failed = "1.0.10";
		foreach ( var version in new List<string> { "1.0.8", old, failed, "" } )
			if ( SBReleasePlan.Automatic( true, true, old, failed, version ) ) failures.Add( "Retried " + version );
		if ( !SBReleasePlan.Automatic( true, true, old, failed, "1.0.11" ) || SBReleasePlan.Automatic( false, true, old, "", failed )
			|| SBReleasePlan.Automatic( true, false, old, "", failed ) ) failures.Add( "Ignored subscription, local edit or retry policy." );
		var names = new List<string> { "sbreen-kv-1_0_9", "sbreen-kv-1_0_10", "sbreen-kv-1_0_11", "local-sbreen-kv-1_0_8", "local-sbreen-ledger-1_0_9-2" };
		if ( SBUpdates.LegacyFile( names, "sbreen-kv-", "", "1.0.10" ) != names[1] || SBUpdates.LegacyFile( names, "local-sbreen-kv-", "", "1.0.10" ) != names[3]
			|| SBUpdates.LegacyFile( names, "local-sbreen-ledger-", "-2", "1.0.10" ) != names[4] ) failures.Add( "Wrong storage release or trust domain adopted." );
	}

	static void Settings( List<string> failures )
	{
		var files = new SuperuserSettingsFiles();
		var saved = files.Module( "bank" );
		saved.Set( "bank.amount", "", "25" );
		saved.Set( "bank.amount", "moderator", "4" );
		var registry = new SuperuserSettingRegistry();
		var item = new SBSetting { Name = "amount", Type = "int", Default = "3", Max = 10 };
		registry.Declare( item.Definition( "bank" ), files );
		if ( registry.Value( "bank.amount" ) != "3" || registry.ValueFor( "bank.amount", new List<string> { "moderator" } ) != "4" ) failures.Add( "Invalid bounded setting." );
		registry.Unregister( "bank" );
		item.Type = "bool";
		item.Default = "false";
		registry.Declare( item.Definition( "bank" ), files );
		if ( registry.Value( "bank.amount" ) != "false" ) failures.Add( "Retyped setting ignored default." );
		registry.Unregister( "bank" );
		item.Name = "amounts";
		item.Type = "int";
		item.Default = "5";
		item.Max = 100;
		registry.Declare( item.Definition( "bank" ), files );
		if ( registry.Value( "bank.amounts" ) != "5" || registry.Definition( "bank.amount" ) is not null ) failures.Add( "Rename reused a saved setting." );
		registry.Unregister( "bank" );
		item.Name = "amount";
		registry.Declare( item.Definition( "bank" ), files );
		if ( registry.Value( "bank.amount" ) != "25" ) failures.Add( "Removing or retyping a setting destroyed its value." );
	}

	static SuperuserDocumentFile Index( SuperuserStore store )
	{
		var index = new SuperuserDocumentFile( "sbreen", 1, SBReleasePlan.Folder + "installed" );
		index.Open( store, 1 );
		return index;
	}

	static void Pair( SuperuserMemoryStore disk, string hash, int fault )
	{
		var index = Index( disk );
		var rows = new JsonArray();
		var i = 0;
		foreach ( var id in new List<string> { "bank", "reader" } )
		{
			var row = new JsonObject();
			row["id"] = JsonValue.Create( id );
			row["hash"] = JsonValue.Create( hash );
			rows.Add( row );
			disk.CutWrites = fault == ++i;
			SBReleasePlan.Write( disk, SBReleasePlan.Path( id, hash ), id + hash );
		}
		disk.CutWrites = fault == 3;
		SBReleasePlan.Save( disk, index, rows, new JsonObject(), new List<string>() );
	}

	static void Crash( List<string> failures )
	{
		for ( int fault = 1; fault <= 4; fault++ )
		{
			var store = new SuperuserMemoryStore();
			Pair( store, A, 0 );
			var failed = false;
			try { Pair( store, B, fault ); }
			catch ( Exception ) { failed = true; }
			store.CutWrites = false;
			if ( failed != (fault < 4) ) failures.Add( "Incorrect commit result: " + fault );
			var expected = failed ? A : B;
			var rows = (JsonArray)Index( store ).Document.Data["installed"];
			if ( rows.Count != 2 ) failures.Add( "Incomplete install manifest." );
			for ( int i = 0; i < rows.Count; i++ )
			{
				var id = rows[i]["id"].GetValue<string>();
				if ( rows[i]["hash"].GetValue<string>() != expected || store.Read( SBReleasePlan.Path( id, expected ) ) != id + expected ) failures.Add( "Restart saw a mixed set." );
			}
		}
	}

	static void Staging( List<string> failures )
	{
		var disk = new SuperuserMemoryStore();
		disk.Write( "old.stream", "backup" );
		var overlay = new SBStartupStore( disk, new List<string> { "bank" } );
		overlay.Write( "new.stream", "data" );
		overlay.Write( "index", "new" );
		overlay.Delete( "old.stream" );
		overlay.Put( "bank", "key", null, 1 );
		if ( overlay.Read( "old.stream" ) is not null || overlay.Read( "new.stream" ) != "data" || !overlay.Has( "bank", "key" ) || overlay.Value( "bank", "key" ) is not null ) failures.Add( "Broken staged view." );
		if ( disk.Read( "old.stream" ) != "backup" || disk.Read( "new.stream" ) is not null || disk.Read( "index" ) is not null ) failures.Add( "A staged effect escaped." );
		disk.RefusePrefix = "new";
		if ( overlay.Publish() is null || disk.Read( "old.stream" ) != "backup" || disk.Read( "index" ) is not null ) failures.Add( "Removed an archive before its replacement was saved." );
		disk.RefusePrefix = "";
		if ( overlay.Publish() is not null || disk.Read( "new.stream" ) != "data" || disk.Read( "index" ) != "new" || disk.Read( "old.stream" ) is not null ) failures.Add( "Could not finish the staged archive." );
	}
	static void Retry( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var data = new SuperuserModuleData();
		data.Attach( store, 1 );
		var staging = new SBStartupStore( store, new List<string> { "bank" } );
		var first = data.NextGeneration( store, "bank", "balance", 1 );
		var error = staging.Put( "bank", "balance", "{\"coins\":12}", first );
		if ( error is not null ) throw new Exception( error );
		store.RefusePrefix = "superuser/";
		var blocked = data.Apply( store, "bank", "balance", staging.Value( "bank", "balance" ), first, 1 );
		if ( blocked is null || !staging.Current( "bank", "balance", data.NextGeneration( store, "bank", "balance", 1 ) ) ) failures.Add( "Lost a refused startup save." );
		store.RefusePrefix = "";
		if ( data.Apply( store, "bank", "balance", "{\"coins\":42}", first, 1 ) is not null ) throw new Exception( "Later save failed." );
		var next = data.NextGeneration( store, "bank", "balance", 1 );
		if ( staging.Current( "bank", "balance", next ) ) data.Apply( store, "bank", "balance", staging.Value( "bank", "balance" ), next, 1 );
		var saved = SuperuserJson.Parse( data.Read( store, "bank", "balance", 1 ) );
		if ( saved["coins"].GetValue<int>() != 42 ) failures.Add( "The startup retry overwrote a later save." );
	}
	public static string Shipped( List<string> bundles )
	{
		var plan = new SBReleasePlan();
		foreach ( var source in bundles )
		{
			var module = SBCompiler.Compile( source );
			plan.Installed.Add( module.Id, module );
		}
		var report = new List<string>();
		foreach ( var p in plan.Installed.Values )
		{
			if ( !plan.Resolve( p ) ) throw new Exception( plan.Reason );
			var consumers = SBReleasePlan.Needs( plan.Installed, p.Id );
			if ( consumers == "" ) continue;
			var parts = p.Version.Split( '.' );
			var original = p.Version;
			foreach ( var version in new List<string> {
				parts[0] + "." + parts[1] + "." + (SuperuserArgumentParser.ReadInteger( parts[2] ) + 1),
				parts[0] + "." + (SuperuserArgumentParser.ReadInteger( parts[1] ) + 1) + ".0" } )
			{
				p.Version = version;
				if ( !plan.Resolve( p ) ) throw new Exception( plan.Reason );
				report.Add( p.Id + " " + version + ": " + consumers );
			}
			p.Version = original;
		}
		return string.Join( " ", report );
	}

	static void Deny( List<string> failures, string source, string from, string to )
	{
		var before = SBCompiler.Compile( "module \"aa\" {} " + source );
		var after = SBCompiler.Compile( "module \"aa\" {version:\"1.0.1\"} " + source.Replace( from, to ) );
		if ( SBUpdates.Review( before, after ) == "" ) failures.Add( "Silent replacement of " + from + " with " + to );
	}

	static void Reviews( List<string> failures )
	{
		Deny( failures, "command \"check\"(t:player){perm:\"aa.staff\",immunity:true fn ok(r:string):bool { return r == \"player\"; } if ok(t.rank) { players.kick(t,\"x\"); }}", "r == \"player\"", "true" );
		Deny( failures, "gui.surface(\"m\",layer:\"hud\",perm:\"aa.staff\");", ",perm:\"aa.staff\"", "" );
		Deny( failures, "command \"a\"(){perm:\"aa.a\"; print(\"a\")} command \"b\"(){perm:\"aa.b\"; print(\"b\")} menu.bar(\"Menu\",\"Heal\",\"a\");", "\"Heal\",\"a\"", "\"Heal\",\"b\"" );
		Deny( failures, "data player { coins:int=0 @sync(\"owner\") }", "owner", "everyone" );
		Deny( failures, "table \"homes\" { price:int @index }", " @index", "" );
		Deny( failures, "data server { round:int=1 }", "int=1", "string=\"one\"" );
		Deny( failures, "data server { round:int=1 }", "int=1", "int=2" );
		Deny( failures, "settings { count:int=1 }", "count:int=1", "" );
		Deny( failures, "on(\"join\")(p){print(hooks.read(\"bank@1.0.0+/x\"))}", "1.0.0+", "1.1.0+" );
		var a = new SBProgram { Id = "aa" };
		var b = new SBProgram { Id = "aa", Version = "1.0.1", MinSuperuser = "0.1.17" };
		if ( SBUpdates.Review( a, b ) == "" ) failures.Add( "Increased minimum runtime accepted." );
		foreach ( var promise in new List<string> { "emit:join", "answer:total", "answerFor:score", "slot:extra", "records:lot:map:true" } )
		{
			a.Promises.Clear();
			a.Promises.Add( promise );
			if ( !SBHooks.Contract( a, b ).Contains( promise ) ) failures.Add( "Broken contract: " + promise );
		}
	}

	static SBProgram Module( string id, string version, string pin )
	{
		var p = new SBProgram { Id = id, Version = version };
		if ( pin == "" ) return p;
		var parts = pin.Split( '@' );
		p.Requires = parts[0];
		p.Imports[p.Requires] = parts[1];
		return p;
	}

	static void Drafts( List<string> failures )
	{
		var before = SBCompiler.Compile( "module \"bank\" {} on(\"start\")(){hooks.emit(\"total\",\"12\");}" );
		var draft = Module( "bank", "1.0.0", "" );
		var plan = new SBReleasePlan();
		plan.Installed[before.Id] = before;
		if ( plan.Resolve( draft ) ) failures.Add( "Registry release dropped a same-major promise." );
		plan.Draft = draft;
		if ( !plan.Resolve( draft ) ) failures.Add( "Unreferenced local promise prevented a save." );
		plan.Installed["unrelated"] = Module( "unrelated", "1.0.0", "bank@1.0.0" );
		if ( !plan.Resolve( draft ) ) failures.Add( "Unconsumed topic prevented a save." );
		plan.Installed["reader"] = SBCompiler.Compile( "module \"reader\" {} on(\"hook:bank@1.0.0+/total\")(v){print(v)}" );
		var used = plan.DraftProblem();
		if ( plan.Resolve( draft ) || !used.Contains( "Used by reader" ) || used.Contains( "unrelated" ) ) failures.Add( "Studio did not identify the actual topic consumer." );
	}
	static void Groups( List<string> failures )
	{
		var text = new SuperuserRemoteText();
		var request = SuperuserJson.Parse( "{\"ids\":[\"bank\"]}" );
		request["installed"] = SuperuserJson.TextArray( new List<string> { "bank@" + A, "bank@" + B } );
		var wire = new SBRegistryWire( "registry.resolve", request, text, "" );
		var query = wire.Next().Query;
		if ( !query.Contains( "installed=" + text.Text64( "bank@" + A + ",bank@" + B ) ) ) failures.Add( "Resolution lost installed or historical pin." );
		var excess = SuperuserJson.Parse( "{\"status\":413,\"error\":\"Too large.\"}" );
		if ( !SBReleasePlan.Incomplete( wire.Refusal( excess ) ) ) failures.Add( "Lost oversize signal before splitting." );
		var older = SuperuserJson.Parse( "{\"ok\":false,\"error\":\"Unknown or repeated request parameter.\"}" );
		var notice = wire.Refusal( older )["error"].ToString();
		if ( !notice.Contains( "registry" ) || !notice.Contains( "dependency checks" ) || !notice.Contains( "keep running" ) )
			failures.Add( "An older registry gave no useful update guidance." );
		var history = new SBRegistryWire( "registry.history", SuperuserJson.Parse( "{\"id\":\"bank\",\"page\":0}" ), text, "" );
		if ( history.Refusal( older )["error"].ToString() != "Unknown or repeated request parameter." || wire.Refusal( excess )["error"].ToString() != "Too large." )
			failures.Add( "A different registry error was mistaken for an older resolver." );
		var meta = SuperuserJson.Parse( "{\"id\":\"bank\",\"version\":\"1.1.0\",\"minSuperuser\":\"0.1.0\",\"legacy\":false,\"removed\":false,\"subscribed\":true,\"pins\":[],\"needs\":{},\"promises\":[\"exports:total\",\"emit:total\"]}" );
		meta["hash"] = JsonValue.Create( A );
		var current = new SBRegistryEntry( meta, "0.1.17" );
		var consumer = SBCompiler.Compile( "module \"reader\" {} on(\"hook:bank@1.0.0+/total\")(v){print(v)}" );
		if ( SBHooks.Problem( consumer, "bank", current.Links ) != "" ) failures.Add( "Resolver dropped an available hook." );
		meta["minSuperuser"] = JsonValue.Create( "0.1.18" );
		var newer = new SBRegistryEntry( meta, "0.1.17" );
		if ( newer.Links is not null ) failures.Add( "A too-new release entered resolution." );
		var plan = new SBReleasePlan();
		plan.Installed["bank"] = Module( "bank", "1.0.0", "" );
		plan.Installed["reader"] = Module( "reader", "1.0.0", "bank@1.0.0" );
		plan.Installed["board"] = Module( "board", "1.0.0", "reader@1.0.0+" );
		plan.Installed["large"] = Module( "large", "1.0.0", "" );
		if ( string.Join( ",", plan.Group( "bank", null ) ) != "bank,board,reader" || string.Join( ",", plan.Group( "large", null ) ) != "large" ) failures.Add( "Oversized closure stalled another dependency group." );
		if ( !SBReleasePlan.Incomplete( SuperuserJson.Parse( "{\"status\":413}" ) ) || !SBReleasePlan.Incomplete( SuperuserJson.Parse( "{\"incomplete\":[\"large\"]}" ) )
			|| SBReleasePlan.Incomplete( SuperuserJson.Parse( "{\"incomplete\":[]}" ) ) ) failures.Add( "Partial resolver response accepted or healthy groups rejected." );
	}
	static void Deep( List<string> failures )
	{
		var source = "module \"aa\" { version:\"1.0.0\" } on(\"start\")(){";
		for ( int i = 0; i < 8; i++ )
		{
			var inner = i == 0 ? "7" : "f" + (i - 1) + "()";
			for ( int n = 0; n < 10; n++ ) inner = "(1+" + inner + ")";
			source += "fn f" + i + "():int { if true { if true { return " + inner + "; } } return 0; }";
		}
		source += "print(\"\" + f7());}";
		var program = SBCompiler.Compile( source );
		source = source.Replace( "1.0.0", "1.0.1" );
		if ( SBUpdates.Review( program, SBCompiler.Compile( source ) ) != "" || SBUpdates.Review( program, SBCompiler.Compile( source.Replace( "+7)", "+8)" ) ) ) == "" )
			failures.Add( "Deep local functions were not compared through the last body." );
	}

	static void IndexRoundTrip( List<string> failures )
	{
		var project = Module( "bank", "1.0.0", "" );
		var file = SuperuserJson.Parse( "{\"id\":\"bank\",\"version\":\"1.0.1\",\"releaseBuild\":\"0.1.17\",\"registry\":true,\"legacy\":true}" );
		file["hash"] = JsonValue.Create( A );
		for ( int i = 0; i < 7; i++ )
		{
			var row = SuperuserJson.Parse( file.ToJsonString() );
			row.Remove( "legacy" );
			if ( i == 1 ) { row["version"] = JsonValue.Create( "" ); row["releaseBuild"] = JsonValue.Create( "" ); }
			if ( i == 2 ) row["legacy"] = JsonValue.Create( false );
			if ( i == 3 ) row["version"] = JsonValue.Create( "1.0.2" );
			if ( i == 4 ) row["releaseBuild"] = JsonValue.Create( "0.1.16" );
			if ( i == 5 ) row["hash"] = JsonValue.Create( B );
			if ( i == 6 ) row["id"] = JsonValue.Create( "other" );
			try
			{
				SBUpdates.Restore( row, file, project, A );
				if ( i > 1 || !row["legacy"].GetValue<bool>() || row["version"].ToString() != "1.0.1" || row["releaseBuild"].ToString() != "0.1.17" )
					failures.Add( "Recovered the wrong release metadata: " + i );
			}
			catch ( Exception e ) { if ( i < 2 ) failures.Add( "Older manifest did not round-trip: " + e.Message ); }
		}
		// A local 1.0.0 row survives its file becoming the same-source release, numbered 1.0.0 or 1.0.1 there.
		// A release row never trusts a local file.
		for ( int i = 0; i < 3; i++ )
		{
			var local = Module( "bank", "1.0.0", "" );
			var row = SuperuserJson.Parse( file.ToJsonString() );
			var text = SuperuserJson.Parse( file.ToJsonString() );
			row["version"] = JsonValue.Create( "1.0.0" );
			row["registry"] = JsonValue.Create( i == 2 );
			text["registry"] = JsonValue.Create( i != 2 );
			if ( i != 1 ) text["version"] = JsonValue.Create( "1.0.0" );
			var problem = "";
			try
			{
				SBUpdates.Restore( row, text, local, A );
				SBUpdates.Pin( local, "bank", row["version"].ToString(), A, A, local.MinSuperuser, "0.1.32", false );
			}
			catch ( Exception e ) { problem = e.Message; }
			if ( i < 2 && (problem != "" || local.Version != "1.0.0") ) failures.Add( "A failed switch lost the local copy " + i + ": " + problem );
			if ( i == 2 && problem != "Unexpected installed release." ) failures.Add( "A release loaded from a local file: " + problem );
		}
	}

	static void Storage( List<string> failures )
	{
		var original = new SBFields( "{\"coins\":\"12\"}", "1.0.0" );
		if ( original.Snapshot is not null || SBFields.Field( original.Values, "coins" ) != "12" ) failures.Add( "Legacy read lost data." );
		original.Values["coins"] = JsonValue.Create( "42" );
		var saved = original.Pack( "1.0.0" );
		var next = new SBFields( saved, "1.0.1" );
		var later = new SBFields( saved, "1.2.0" );
		var staged = new SBStartupStore( new SuperuserMemoryStore(), new List<string> { "bank" } );
		staged.Put( "bank", SBFields.File( later.Previous ), later.Snapshot, 1 );
		later.Snapshot = null;
		var key = SBFields.File( later.WriterAt( "1.1.0" ) );
		if ( !staged.Has( "bank", key ) || SBFields.Field( SBFields.Load( staged.Value( "bank", key ) ), "coins" ) != "42" || later.WriterAt( "0.9.0" ) != "0.9.0" )
			failures.Add( "Read-only intermediate release did not inherit the staged writer's data." );
		next.Values["coins"] = JsonValue.Create( "60" );
		if ( SBFields.File( next.Previous ) != "sbreen-kv-1_0_0" || SBFields.Field( SBFields.Load( next.Snapshot ), "coins" ) != "42" ) failures.Add( "kv.previous returned stale data." );
		var rollback = new SBFields( next.Pack( "1.0.1" ), "1.0.0" );
		if ( rollback.Previous != "1.0.1" || SBFields.Field( rollback.Values, "coins" ) != "60" || new SBFields( saved, "1.0.0" ).Snapshot is not null ) failures.Add( "Writer lost on a release switch." );
	}

	static void Recover( List<string> failures )
	{
		var plan = new SBReleasePlan();
		var old = Module( "bank", "1.0.0", "" );
		var current = Module( "bank", "1.1.0", "" );
		current.Promises.Add( "answer:sum" );
		current.Slots.Add( "balance" );
		plan.Installed["bank"] = current;
		if ( !plan.Resolve( old ) ) failures.Add( "Unused new promise blocked rollback." );
		var reader = Module( "reader", "1.0.0", "bank@1.0.0+" );
		plan.Installed["reader"] = reader;
		reader.Needs.Add( "bank", new List<string> { "answer:sum" } );
		if ( plan.Resolve( old ) || !plan.Reason.Contains( "reader" ) ) failures.Add( "Rollback removed a used promise." );
		reader.Needs.Clear();
		reader.SlotImports.Add( "bank@1.0.0+/balance" );
		if ( plan.Resolve( old ) ) failures.Add( "Rollback removed a used slot." );
		plan.Disabled.Add( "bank" );
		var fresh = Module( "fresh", "1.0.0", "" );
		if ( !plan.Resolve( fresh ) ) failures.Add( "A previously disabled provider blocked an unrelated install." );
		plan.Disabled.Clear();
		plan.Installed.Remove( "bank" );
		plan.Installed["other"] = Module( "other", "1.0.0", "shop@1.0.0" );
		if ( !plan.Resolve( fresh ) || !plan.Resolve( current ) || plan.Resolve( old ) ) failures.Add( "Missing providers blocked repair, or a new invalid link was allowed." );
		plan.Installed["bank"] = old;
		plan.Changing.Add( "bank" );
		if ( plan.Resolve( fresh ) ) failures.Add( "The final catalog check skipped a changed companion." );
		plan = new SBReleasePlan();
		plan.Installed["reader"] = Module( "reader", "1.0.3", "bank@1.0.0+" );
		plan.Installed["bank"] = current;
		if ( plan.Resolve( Module( "reader", "1.0.2", "bank@1.0.0" ) ) || !plan.Reason.Contains( "Roll back bank to 1.0.0" ) || !plan.Reason.Contains( "remove reader" ) )
			failures.Add( "Owner was not told which half to roll back first." );
	}

	static void Choices( List<string> failures )
	{
		var plan = new SBReleasePlan();
		var newReader = Module( "view", "1.0.0", "bank@1.0.0+" );
		var first = Module( "bank", "1.0.0", "" );
		var patch = Module( "bank", "1.0.1", "" );
		var good = Module( "bank", "1.1.0", "" );
		plan.Offer( first );
		plan.Offer( good );
		plan.Offer( patch );
		plan.Offer( Module( "bank", "1.2.0", "missing@1.0.0" ) );
		if ( !plan.Resolve( newReader ) || plan.Result.Count != 2 || plan.Result[0] != good ) failures.Add( "Did not backtrack to the newest usable dependency." );
		plan = new SBReleasePlan();
		plan.Installed["bank"] = good;
		plan.Offer( first );
		if ( plan.Resolve( Module( "view", "1.0.0", "bank@1.0.0" ) ) ) failures.Add( "Unrequested downgrade." );
		plan = new SBReleasePlan();
		plan.Installed["bank"] = first;
		plan.Installed["view"] = newReader;
		plan.Offer( patch );
		plan.Offer( Module( "bank", "2.0.0", "" ) );
		if ( plan.Newest( "bank" ) != patch || !plan.Result.Contains( newReader ) ) failures.Add( "Blocked major hid a patch." );
		if ( !plan.Resolve( Module( "read", "1.0.0", "bank@1.0.0+" ) ) || !plan.Result.Contains( first ) ) failures.Add( "Updated a provider without need." );
		plan.Offer( Module( "view", "2.0.0", "bank@2.0.0+" ) );
		if ( plan.Newest( "bank" )?.Version != "2.0.0" || plan.Result[1].Version != "2.0.0" ) failures.Add( "A compatible companion was ignored." );
	}

	static void Fanout( List<string> failures )
	{
		var plan = new SBReleasePlan();
		plan.Installed["bank"] = Module( "bank", "1.0.0", "" );
		for ( int i = 0; i < 22; i++ )
		{
			var id = "a" + i;
			plan.Installed[id] = Module( id, "1.0.0", "bank@1.0.0+" );
			for ( int r = 1; r <= 3; r++ ) plan.Offer( Module( id, "1." + r + ".0", "bank@1.0.0+" ) );
		}
		plan.Installed["z"] = Module( "z", "1.0.0", "bank@1.0.0" );
		plan.Offer( Module( "z", "1.1.0", "bank@1.1.0+" ) );
		if ( !plan.Resolve( Module( "bank", "1.1.0", "" ) ) || plan.Result.Count != 24 ) failures.Add( "A late conflict exhausted the search budget: " + plan.Reason );
		foreach ( var p in plan.Result ) if ( p.Id.StartsWith( "a" ) && plan.Installed[p.Id] != p ) failures.Add( "Needlessly updated " + p.Id );
		if ( plan.Resolve( Module( "extra", "1.0.0", "" ) ) ) failures.Add( "Installed a 25th module." );
		plan = new SBReleasePlan();
		for ( int i = 0; i < 12; i++ )
		{
			var id = "peer" + i;
			plan.Installed[id] = Module( id, "1.0.0", "" );
			plan.Offer( Module( id, "1.0.1", "" ) );
		}
		plan.Offer( Module( "b", "1.0.0", "a@1.0.0" ) );
		if ( plan.Resolve( Module( "a", "1.0.0", "b@1.0.0" ) ) || !plan.Reason.Contains( "loop" ) ) failures.Add( "Unrelated releases exhausted the search instead of reporting the cycle." );
	}

	static void Examples( List<string> failures )
	{
		var plan = new SBReleasePlan();
		var old = Module( "bank", "1.0.0", "" );
		var next = Module( "bank", "1.1.0", "" );
		var exact = Module( "reader", "1.0.0", "bank@1.0.0" );
		var compatible = Module( "reader", "1.0.1", "bank@1.1.0+" );
		if ( plan.Resolve( exact ) || plan.Result.Count != 0 ) failures.Add( "Missing provider accepted." );
		plan.Offer( old );
		plan.Offer( next );
		if ( !plan.Resolve( exact ) || plan.Result[0] != old || plan.Result[1] != exact ) failures.Add( "Did not select exact dependency first." );
		plan = new SBReleasePlan();
		plan.Installed["reader"] = exact;
		plan.Installed["bank"] = old;
		if ( plan.Resolve( next ) || !plan.Reason.Contains( "reader" ) || plan.Result.Count != 0 ) failures.Add( "Provider broke a pinned consumer." );
		plan.Offer( compatible );
		if ( !plan.Resolve( next ) || plan.Result[0] != next || plan.Result[1] != compatible ) failures.Add( "Pinned pair did not update together." );
		plan.Disabled.Add( "bank" );
		if ( plan.Resolve( next ) ) failures.Add( "Disabled provider accepted." );
		plan.Disabled.Clear();
		plan.Installed["other"] = Module( "other", "1.0.0", "bank@1.0.0" );
		if ( plan.Resolve( next ) ) failures.Add( "Conflicting exact pins accepted." );
		if ( !SBReleasePlan.Needs( plan.Installed, "bank" ).StartsWith( "Required by other, reader. Remove" ) ) failures.Add( "Incomplete removal warning." );
		if ( plan.Resolve( Module( "bank", "1.0.0", "reader@1.0.0" ) ) ) failures.Add( "Dependency cycle accepted." );
		if ( plan.Resolve( Module( "bank", "1.0.0", "bank@1.0.0" ) ) ) failures.Add( "Self dependency accepted." );
	}

	int _seed = 9103;
	int Pick( int count )
	{
		_seed = (_seed * 25173 + 13849) % 65536;
		return (_seed / 16) % count;
	}

	static string Graph( Dictionary<string, SBProgram> modules )
	{
		var text = "";
		foreach ( var id in SBReleasePlan.Ids( modules ) )
		{
			var module = modules[id];
			text += id + module.Version;
			foreach ( var dep in module.Imports.Keys ) text += dep + module.Imports[dep];
		}
		return text;
	}

	SBProgram Generated( string id, string version, string pin, bool installed )
	{
		var p = Module( id, version, pin );
		if ( installed || Pick( 3 ) != 0 ) p.Promises.Add( "answer:sum" );
		if ( installed || Pick( 3 ) != 0 ) p.Slots.Add( "line" );
		if ( pin != "" && Pick( 2 ) != 0 ) p.Needs.Add( p.Requires, new List<string> { "answer:sum" } );
		if ( pin != "" && Pick( 2 ) != 0 ) p.SlotImports.Add( pin + "/line" );
		return p;
	}

	// Independent exhaustive oracle: installed or absent, or either listed release, for
	// every non-target id. Keep only complete acyclic graphs with the fewest changes.
	static int Minimum( Dictionary<string, SBProgram> live, List<SBProgram> offers, Dictionary<string, SBProgram> set, int i, int cost, int best )
	{
		if ( cost >= best ) return best;
		if ( i == offers.Count ) return Fits( set ) ? cost : best;
		var id = offers[i].Id;
		if ( set.ContainsKey( id ) ) return Minimum( live, offers, set, i + 2, cost, best );
		if ( live.ContainsKey( id ) ) set[id] = live[id];
		best = Minimum( live, offers, set, i + 2, cost, best );
		for ( int j = i; j < i + 2 && cost + 1 < best; j++ )
		{
			var option = offers[j];
			if ( live.ContainsKey( id ) && (!SBRegistryWire.Newer( option.Version, live[id].Version ) || !Keeps( live[id], option )) ) continue;
			set[id] = option;
			best = Minimum( live, offers, set, i + 2, cost + 1, best );
		}
		set.Remove( id );
		return best;
	}

	static bool Keeps( SBProgram old, SBProgram next ) => SBRegistryWire.Newer( old.Version, next.Version )
		|| !old.Promises.Contains( "answer:sum" ) || next.Promises.Contains( "answer:sum" );

	static bool Fits( Dictionary<string, SBProgram> set )
	{
		foreach ( var item in set.Values )
		{
			if ( item.Requires == "" ) continue;
			if ( !set.ContainsKey( item.Requires ) ) return false;
			var provider = set[item.Requires];
			var pin = item.Imports[item.Requires];
			// Generated versions are all 1.x.0 with a one-digit minor.
			if ( pin.EndsWith( "+" ) ? pin[2] > provider.Version[2] : pin != provider.Version ) return false;
			if ( item.Needs.Count != 0 && !provider.Promises.Contains( "answer:sum" ) || item.SlotImports.Count != 0 && !provider.Slots.Contains( "line" ) ) return false;
		}
		foreach ( var item in set.Values )
		{
			var step = item;
			for ( int n = 0; n < set.Count && step.Requires != ""; n++ ) step = set[step.Requires];
			if ( step.Requires != "" ) return false;
		}
		return true;
	}

	void Generate( List<string> failures )
	{
		for ( int graph = 0; graph < 2048; graph++ )
		{
			var count = 2 + Pick( 4 );
			var live = new Dictionary<string, SBProgram>();
			var offered = new List<SBProgram>();
			for ( int i = 0; i < count; i++ )
			{
				var id = "m" + i;
				var dep = i > 0 && Pick( 3 ) != 0 ? "m" + Pick( i ) + "@1.0.0" + (Pick( 2 ) == 1 ? "+" : "") : "";
				if ( i < count - 1 ) live[id] = Generated( id, "1.0.0", dep, true );
				for ( int j = 1; j <= 2; j++ )
				{
					var pin = Pick( 3 ) == 0 ? dep : "m" + Pick( count ) + "@1." + Pick( 3 ) + ".0" + (Pick( 2 ) == 1 ? "+" : "");
					offered.Add( Generated( id, "1." + j + ".0", pin, false ) );
				}
			}
			var target = "m" + Pick( count - 1 );
			Check( failures, live, offered, offered[offered.Count - 1] );
			Check( failures, live, offered, offered[Pick( count - 1 ) * 2] );
			Check( failures, live, offered, Generated( target, "1.0.0", "", true ) );
			var disable = new SBReleasePlan { Installed = live };
			disable.Disabled.Add( target );
			var snapshot = Graph( live );
			var ok = disable.Resolve( live[target] );
			if ( ok != (SBReleasePlan.Needs( live, target ) == "") || Graph( live ) != snapshot ) failures.Add( "Incorrect disable: " + snapshot );
			if ( ok ) foreach ( var program in disable.Result ) if ( program.Imports.ContainsKey( target ) ) failures.Add( "Live consumer of a disabled module." );
			if ( SBReleasePlan.Needs( live, target ) == "" )
			{
				live.Remove( target );
				Valid( failures, live );
			}
			if ( failures.Count > 0 ) return;
		}
	}

	static void Valid( List<string> failures, Dictionary<string, SBProgram> modules )
	{
		foreach ( var p in modules.Values ) foreach ( var id in p.Imports.Keys )
			if ( !modules.ContainsKey( id ) || !SBHooks.Satisfies( p.Imports[id], modules[id].Version ) ) failures.Add( "Invalid graph: " + Graph( modules ) );
	}

	static void Check( List<string> failures, Dictionary<string, SBProgram> live, List<SBProgram> offers, SBProgram target )
	{
		var before = Graph( live );
		var plan = new SBReleasePlan { Installed = live };
		var reverse = new SBReleasePlan();
		foreach ( var id in live.Keys.Reverse() ) reverse.Installed.Add( id, live[id] );
		foreach ( var option in offers ) plan.Offer( option );
		for ( int i = offers.Count - 1; i >= 0; i-- ) reverse.Offer( offers[i] );
		var ok = plan.Resolve( target );
		if ( reverse.Resolve( target ) != ok || !plan.Result.SequenceEqual( reverse.Result ) ) failures.Add( "Order affected a plan: " + before );
		if ( before != Graph( live ) || !ok && (plan.Result.Count != 0 || plan.Reason == "") ) failures.Add( "Partial change on refusal: " + before );
		var set = new Dictionary<string, SBProgram>();
		set.Add( target.Id, target );
		var expected = live.ContainsKey( target.Id ) && !Keeps( live[target.Id], target ) ? 99 : Minimum( live, offers, set, 0, 0, 99 );
		if ( ok != (expected != 99) ) failures.Add( "Exhaustive resolution disagreed: " + before + " -> " + target.Id + target.Version + " " + plan.Reason );
		if ( !ok ) return;
		var cost = 0;
		foreach ( var p in plan.Result )
		{
			if ( p == target || live.ContainsKey( p.Id ) && live[p.Id] == p ) continue;
			if ( live.ContainsKey( p.Id ) && !SBRegistryWire.Newer( p.Version, live[p.Id].Version ) ) failures.Add( "Downgraded companion " + p.Id );
			cost++;
		}
		if ( cost != expected ) failures.Add( "Expected " + expected + " companion changes, got " + cost + ": " + before );
		live.Clear();
		foreach ( var module in plan.Result )
		{
			foreach ( var id in module.Imports.Keys ) if ( !live.ContainsKey( id ) ) failures.Add( "Started before provider " + id );
			live.Add( module.Id, module );
		}
		if ( !live.ContainsKey( target.Id ) || live[target.Id] != target ) failures.Add( "Target was not included." );
		if ( !Fits( live ) ) failures.Add( "Unsatisfied promise, slot or dependency: " + Graph( live ) );
		Valid( failures, live );
	}

	static void Versions( List<string> failures )
	{
		var cases = JsonNode.Parse( Cases ) as JsonArray;
		for ( var i = 0; i < cases.Count; i++ )
		{
			var value = cases[i][0].GetValue<string>();
			if ( SBRegistryWire.Version( value ) != cases[i][1].GetValue<bool>() ) failures.Add( "Version case " + i );
		}
		if ( !SBRegistryWire.Newer( "1.0.10", "1.0.9" ) || SBRegistryWire.Newer( "1.0.9", "1.0.10" )
			|| !SBHooks.Satisfies( "0.1.0+", "0.10.1" ) || SBHooks.Satisfies( "0.1.0+", "1.0.0" )
			|| SBHooks.Satisfies( "1.0.0", "1.0.1" ) || SBHooks.Satisfies( "1.0.01", "1.0.01" ) ) failures.Add( "Pin order or bounds" );
	}
}
