public static class SBDataSafetyTests
{
	const long Noon = 1796472000;

	public static List<string> Run()
	{
		var failures = Events();
		failures.AddRange( Quotas() );
		QueryLimit( failures );
		Players( failures );
		Numbers( failures );
		Generation( failures );
		SizeLimit( failures );
		TopTie( failures );
		Visibility( failures );
		PacketLimit( failures );
		failures.AddRange( StaffReserve() );
		failures.AddRange( Drain() );
		return failures;
	}

	public static List<string> Events()
	{
		var failures = new List<string>();
		var host = new SBDataScenario( "on(\"join\")(p){ data.setServer(\"round\",8) } on(\"data.serverChanged\")(field){print(field);print(data.server(\"round\"))}" );
		host.Join();
		var locals = new Dictionary<string, SBValue>();
		locals["field"] = SBDataValue.Text( host.Feed.Server.ChangedField );
		SBVm.Run( host.Program.Events[1], locals, host );
		if ( string.Join( ",", host.Printed ) != "round,8" ) failures.Add( "missing server event" );
		return failures;
	}

	public static List<string> Quotas()
	{
		var failures = new List<string>();
		var host = new SBDataScenario( "" );
		var book = host.Feed.Players;
		var self = new SBValue( "player", SBDataScenario.Alice );
		var got = book.Data( "data.set", new List<SBValue> { self, SBDataValue.Text( "title" ), SBDataValue.Text( new string( 'x', 513 ) ) } );
		if ( got.Text != "new" || book.Dirty || book.Problem is null ) failures.Add( "failed write changed the stored value or gave no explanation" );
		var quota = new SBDataQuota();
		quota.Account( "dormant", 2097150 );
		host.Table.Quota = quota;
		if ( host.Table.Db( "db.insert", new List<SBValue>() ).Text != "0" || host.Table.Ids.Count != 0 || host.Table.Dirty ) failures.Add( "separate tables bypassed module total" );
		return failures;
	}

	static void SizeLimit( List<string> failures )
	{
		var table = new SBDataScenario( "" ).Table;
		var name = SBDataValue.Text( "houses" );
		var owner = SBDataValue.Text( "owner" );
		// Escaping makes a 512-character value far larger on disk than in the VM.
		var value = SBDataValue.Text( new string( '"', 512 ) );
		var full = false;
		for ( var i = 0; i < 1050; i++ )
		{
			var id = table.Db( "db.insert", new List<SBValue> { name } );
			if ( id.Text == "0" ) { full = true; break; }
			var result = table.Db( "db.set", new List<SBValue> { name, id, owner, value } );
			if ( result.Text == value.Text ) continue;
			if ( table.Get( id.Text, table.Field( "owner" ) ).Text != "" ) failures.Add( "oversize write changed its row" );
			full = true;
			break;
		}
		var actual = table.Document.ToJsonString().Length;
		if ( !full || actual > SBDataBook.MaximumLength || actual != table.Size || actual < SBDataBook.MaximumLength - 4096 ) failures.Add( "escaped file quota or size accounting" );
	}

	static void TopTie( List<string> failures )
	{
		var table = new SBDataScenario( "" ).Table;
		var args = new List<SBValue> { SBDataValue.Text( "houses" ), SBDataValue.Text( "price" ) };
		var first = table.Db( "db.insert", args );
		for ( var i = 0; i < 10; i++ ) table.Db( "db.insert", args );
		if ( table.Db( "db.top", args ).Text != first.Text ) failures.Add( "db.top did not return the oldest tied row" );
		args.Add( SBDataValue.Int( 9 ) );
		if ( table.Db( "db.top", args ).Text != "10" ) failures.Add( "db.top tie order was not numeric" );
	}

	static void Visibility( List<string> failures )
	{
		var host = new SBDataScenario( "" );
		var view = host.View( SBDataScenario.Bob );
		// An already queued snapshot must not carry a subject hidden before dispatch.
		view.Subjects.Remove( SBDataScenario.Alice );
		var packet = view.Packet( host.Feed );
		if ( packet is null || packet.Contains( SBDataScenario.Alice ) || !packet.Contains( SBDataScenario.Bob ) ) failures.Add( "snapshot exposed a vanished player's id" );
		host.Feed.Changed( SBDataScenario.Alice, "title" );
		if ( view.Packet( host.Feed ) is not null ) failures.Add( "queued update exposed a vanished player" );
	}

	static void PacketLimit( List<string> failures )
	{
		var host = new SBDataScenario( "" );
		var feed = host.Feed;
		var view = host.View( SBDataScenario.Bob );
		for ( var i = 0; i < 24; i++ )
		{
			var name = SBDataValue.Text( "banner" + i );
			var value = SBDataValue.Text( new string( 'x', 500 ) + i );
			feed.Set( "sync.set", new List<SBValue> { name, value } );
		}
		var delivered = new HashSet<string>();
		for ( var i = 0; i < 25; i++ )
		{
			var packet = view.Packet( feed );
			if ( packet is null ) break;
			if ( packet.Length > SBSyncView.PacketSize ) { failures.Add( "sync packet exceeded client limit" ); return; }
			var pairs = host.Cache.Apply( packet );
			for ( var j = 0; j < pairs.Count; j += 2 )
				if ( pairs[j].StartsWith( "banner" ) && !delivered.Add( pairs[j] ) ) failures.Add( "duplicated update at packet boundary" );
		}
		if ( delivered.Count != 24 ) failures.Add( "lost an update at packet boundary" );
	}

	static void QueryLimit( List<string> failures )
	{
		var table = new SBDataScenario( "" ).Table;
		var args = new List<SBValue> { SBDataValue.Text( "houses" ), SBDataValue.Text( "owner" ), SBDataValue.Text( "p32" ) };
		var id = table.Db( "db.insert", args );
		table.Db( "db.set", new List<SBValue> { args[0], id, args[1], args[2] } );
		var limit = new SBWindowLimit( 32, 5 );
		try
		{
			for ( var i = 0; i < 33; i++ )
			{
				var found = limit.Allow( 0.0 ) ? table.Db( "db.find", args ) : table.Refuse( "db.find", args, "quota" );
				if ( found.Text == "0" ) table.Db( "db.insert", args );
			}
			failures.Add( "query treated the limit as a normal result" );
		}
		catch ( Exception e ) { if ( !e.Message.Contains( "quota" ) ) failures.Add( e.Message ); }
		if ( table.Ids.Count != 1 ) failures.Add( "limited db.find caused a duplicate insertion" );
	}

	static void Players( List<string> failures )
	{
		var host = new SBDataScenario( "" );
		var players = host.Feed.Players;
		var args = new List<SBValue> { null, SBDataValue.Text( "coins" ), SBDataValue.Int( 7 ) };
		for ( var i = 0; i < 2100; i++ )
		{
			args[0] = new SBValue( "player", (76561198000000000L + i).ToString() );
			players.Data( "data.set", args );
		}
		var loaded = new SBDataBook( host.Program.Data, "player", players.Document.ToJsonString() );
		if ( loaded.Data( "data.get", args ).Text != "7" ) failures.Add( "player data stopped accepting new players at 2048 rows" );
	}

	static void Numbers( List<string> failures )
	{
		var program = SBCompiler.Compile( "module \"banktest\" {} table \"listings\" { amount:number @index }" );
		var table = new SBDataBook( program.Data, "listings", null );
		var name = SBDataValue.Text( "listings" );
		var field = SBDataValue.Text( "amount" );
		var value = new SBValue( "number", "11871756.5257" );
		var row = table.Db( "db.insert", new List<SBValue> { name } );
		table.Db( "db.set", new List<SBValue> { name, row, field, value } );
		table = new SBDataBook( program.Data, "listings", table.Document.ToJsonString() );
		if ( table.Get( row.Text, table.Field( "amount" ) ).Text != value.Text
			|| table.Db( "db.find", new List<SBValue> { name, field, new SBValue( "number", "+011871756.525700" ) } ).Text != row.Text ) failures.Add( "decimal value drifted or vanished from its index" );
	}

	static void Generation( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var files = new SuperuserModuleData();
		var g = files.NextGeneration( store, "banktest", "scores", Noon );
		files.Apply( store, "banktest", "scores", "{\"v\":2}", g, Noon );
		files.Apply( store, "banktest", "scores", "{\"v\":1}", g, Noon );
		if ( files.Read( store, "banktest", "scores", Noon ) != "{\"v\":2}" ) failures.Add( "staged retry overwrote newer module data" );
		files.Defer( "banktest", "scores", "{\"v\":3}", g + 1 );
		if ( files.NextGeneration( store, "banktest", "scores", Noon ) <= g + 1 ) failures.Add( "generation reused while a newer write was waiting" );
	}

	public static List<string> StaffReserve()
	{
		var failures = new List<string>();
		var memory = new SuperuserSessionStore();
		var store = new SuperuserHandoffStore( memory, false );
		var fill = new string( 'x', 1048576 );
		var module = new SuperuserModuleData();
		module.Apply( store, "banktest", "scores", "{\"players\":1234}", 1, Noon );
		for ( var i = 0; i < 48; i++ ) memory.Write( "fill/" + i, fill );
		if ( module.Check( store, "banktest", "scores", "{}", Noon ) is not null ) failures.Add( "could not shrink a module file at capacity" );
		if ( module.Check( store, "banktest", "sbreen-data-houses", "{}", Noon ) is null ) failures.Add( "module consumed staff reserve" );
		if ( store.Write( "superuser/ranks.a.json", "{}" ) is not null ) failures.Add( "reserve unavailable to staff" );
		return failures;
	}

	public static List<string> Drain()
	{
		var failures = new List<string>();
		var store = new SuperuserMemoryStore();
		var data = new SuperuserData();
		for ( var i = 0; i < 200 && !data.IsLoaded; i++ ) data.Step( store, Noon );
		var journal = new SuperuserJournal();
		journal.Open( store, Noon );
		var change = SuperuserJournalChange.ModuleState( SuperuserModuleChanges.Data( "banktest", "scores", 1, "{}" ) );
		for ( var i = 0; i < 192; i++ ) if ( journal.Commit( store, change ) is not null ) throw new Exception( "failed to fill journal" );
		Func<string> last = () =>
		{
			if ( journal.Live >= 192 ) return "busy";
			return journal.Commit( store, change ) ?? data.ModuleData.Apply( store, "banktest", "scores", "{}", 1, Noon );
		};
		var problem = data.Checkpoint( store, journal, Noon, last );
		if ( problem is not null || journal.Live != 0 || data.ModuleData.Read( store, "banktest", "scores", Noon ) != "{}" ) failures.Add( "last module write was lost: " + problem );
		if ( data.Checkpoint( store, journal, Noon, () => "banktest: module storage full" ) is not null || data.ModuleProblem != "banktest: module storage full" )
			failures.Add( "module error blocked independent backup or left out the affected module" );
		store.RefusePrefix = "superuser/modules/banktest/";
		data.ModuleData.Defer( "banktest", "other", "{}", 2 );
		data.MarkOwners();
		data.Checkpoint( store, journal, Noon, null );
		if ( !data.ModuleData.IsDirty || data.DocumentsDirty || store.Files( "superuser" ).Where( x => x.StartsWith( "owners." ) ).Count() == 0 ) failures.Add( "failed module blocked owner save" );
		return failures;
	}
}
