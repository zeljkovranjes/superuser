/// <summary>
/// A linked server against a network in memory: a full load misses nothing that changes meanwhile and is there again after a
/// restart, punishments made offline or whose answer got lost arrive exactly once, a refused one stays on this server, and
/// a punishment and its outbox entry survive a crash together. Also what the links of a server may ask together.
/// </summary>
public static class SUNetTests
{
	const long Noon = 1796472000;
	const string Admin = "76561199000000001";

	public static List<string> Run()
	{
		var failures = new List<string>();
		var network = new SUNetFakeNetwork();
		for ( var i = 0; i < 9; i++ ) network.Add( "a" + i + "000000", SUNetFakeNetwork.Player( 100 + i ), "f0" );
		var sync = new SUNetSync( new SuperuserRemoteText() );
		var problem = sync.Link( SUNetFakeNetwork.Url, false, "pairing-secret-for-tests", Admin, "Server", 0.0 );
		var asked = 0;
		var ledger = new SuperuserModerationLedger();
		for ( var second = 0; second < 40 && sync.State != SUNetSync.Linked; second++ )
		{
			// Halfway through the load another server bans someone and undoes nothing
			if ( sync.State == SUNetSync.Loading && ++asked == 2 ) network.Add( "b0000000", SUNetFakeNetwork.Player( 200 ), "f0" );
			Turn( sync, network, ledger, second );
		}
		for ( var second = 40; second < 50; second++ ) Turn( sync, network, ledger, second );
		Check( failures, "a load in pages misses nothing, also what came while loading", problem is null && sync.State == SUNetSync.Linked && sync.Book.Count == 10
			&& sync.Book.Active( SUNetFakeNetwork.Player( 200 ), "ban", sync.Here, Noon ) is not null );

		var store = new SuperuserMemoryStore();
		for ( var i = 0; i < 200 && sync.Book.IsDirty; i++ ) sync.Book.SaveNext( store );
		var again = new SUNetBook();
		for ( var step = 0; step < 100 && !again.LoadStep( store, step ); step++ ) { }
		Check( failures, "the saved copy holds the same punishments and place", again.Count == 10 && again.Cursor == sync.Book.Cursor && again.Active( SUNetFakeNetwork.Player( 104 ), "ban", sync.Here, Noon ) is not null );

		// The backend goes away: two bans wait, one of them again after its answer got lost
		network.Offline = true;
		Ban( sync, ledger, "c1000000", 301, true );
		for ( var second = 50; second < 80; second++ ) Turn( sync, network, ledger, second );
		Ban( sync, ledger, "c2000000", 302, true );
		var waited = sync.Outbox.Made.Count == 2 && !sync.Online && sync.Book.Count == 10;
		network.Offline = false;
		network.LoseAnswer = true;
		for ( var second = 80; second < 240; second++ ) Turn( sync, network, ledger, second );
		Check( failures, "bans made offline arrive exactly once, also after a lost answer", waited && sync.Outbox.Made.Count == 0 && network.Taken.Count == 2
			&& network.Taken["c1000000"] == 1 && network.Taken["c2000000"] == 1 && sync.Book.ById( "c2000000" ) is not null );

		network.Deny = true;
		Ban( sync, ledger, "c3000000", 303, true );
		for ( var second = 240; second < 250; second++ ) Turn( sync, network, ledger, second );
		Check( failures, "a refused network ban is kept and named, never dropped silently", sync.Refused.Count > 0 && SUNetJson.TextOf( sync.Refused[0][1] ) == "denied" && sync.Outbox.Find( "c3000000" ) is not null );

		Crash( failures );
		Lists( failures );
		Budget( failures );
		Check( failures, "making an owner from another server is caught however it is written",
			SUNetRemoteRules.NamesOwner( new List<string> { "rank", Admin, "owner" } ) && SUNetRemoteRules.NamesOwner( new List<string> { "rank", Admin, "Owner" } )
			&& SUNetRemoteRules.NamesOwner( new List<string> { "group", "parent", "helper", "OWNER " } ) && !SUNetRemoteRules.NamesOwner( new List<string> { "rank", Admin, "helper" } ) );
		Check( failures, "nothing with staff notes goes through the network's log",
			SUNetRoute.Read( new SUNetOrder(), new List<string> { "note " + Admin + " private" }, new List<string>() ) != "" && !SUNetRemoteRules.Runs( "note" ) && !SUNetRemoteRules.Runs( "history" )
			&& SUNetRoute.Read( new SUNetOrder(), new List<string> { "warn " + Admin + " spam" }, new List<string>() ) == "" );
		return failures;
	}

	// One second: what is due goes out, every answer comes back
	static void Turn( SUNetSync sync, SUNetFakeNetwork network, SuperuserModerationLedger ledger, double now )
	{
		sync.Tick( now );
		if ( sync.Wants( now, sync.Outbox.Made.Count > 0 ) ) sync.Sync( now, (long)(now * 1000.0) + 1, new SUNetBeat { Players = 1 }, SUNetBatch.Build( sync.Outbox, sync.Book, ledger, sync.Here, null ), "-" );
		for ( var i = 0; i < 20; i++ )
		{
			var request = sync.TakeOutgoing();
			if ( request is null ) return;
			request.Answer = network.Answer( request );
			sync.Heard( request, now );
		}
	}

	static void Ban( SUNetSync sync, SuperuserModerationLedger ledger, string id, int player, bool everywhere )
	{
		ledger.Restore( ledger.DraftRestriction( id, SuperuserModerationKind.Ban, SUNetFakeNetwork.Player( player ), Admin, "cheating", "", SuperuserDuration.Parse( "perm" ), Noon ) );
		sync.Outbox.Made.Add( new SUNetMade { Id = id, Everywhere = everywhere, Rank = "admin" } );
	}

	static void Crash( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var data = Load( store );
		var journal = new SuperuserJournal();
		journal.Open( store, Noon );
		var outbox = new SUNetOutbox();
		var record = data.Ledger.DraftRestriction( "000000b1", SuperuserModerationKind.Ban, SUNetFakeNetwork.Player( 5 ), Admin, "cheating", "", SuperuserDuration.Parse( "1d" ), Noon );
		var text = outbox.Text( new SUNetMade { Id = record.Id, Everywhere = true, Rank = "admin" } );
		var written = journal.CommitBoth( store, SuperuserJournalChange.Record( record ), SuperuserJournalChange.ModuleState( SuperuserModuleChanges.Data( "superuser", SUNetOutbox.FileName, 1, text ) ) );
		// The process dies here: neither was saved
		var after = Load( store );
		var next = new SuperuserJournal();
		next.Open( store, Noon );
		for ( var call = 0; call < 20 && !next.Replay( store, after, Noon ); call++ ) { }
		var read = SUNetOutbox.Read( after.ModuleData.Read( store, "superuser", SUNetOutbox.FileName, Noon ) );
		Check( failures, "a ban and its outbox entry survive a crash together", written is null && after.Ledger.ById( record.Id ) is not null && read.Find( record.Id ) is SUNetMade made && made.Everywhere );
	}

	// Rows come, change, are lifted and run out while lists of them are open
	static void Lists( List<string> failures )
	{
		var book = new SUNetBook();
		var wrong = "";
		for ( var i = 1; i <= 600; i++ )
		{
			var number = i * 7919 % 97;
			var type = number % 3 == 0 ? "gag" : number % 5 == 0 ? "warn" : "ban";
			var created = (Noon - number * 1000L % 7000L) * 1000L;
			var expires = number % 4 == 0 ? (Noon + i % 50) * 1000L : 0L;
			var row = $"[{i},\"{number.ToString( "D8" )}\",\"{type}\",\"{SUNetFakeNetwork.Player( number % 40 )}\",\"Name {number}\",\"{(i % 2 == 0 ? "Aimbot" : "Spam")}\",{expires},\"{Admin}\",\"Admin\",\"f0\",\"{(number % 6 == 0 ? "f0" : "")}\",0,{(i % 7 == 0 ? 1 : 0)},\"\",\"\",{created},{created}]";
			book.Take( JsonNode.Parse( row ) as JsonArray );
			var now = Noon + i / 10;
			foreach ( var wanted in new SUNetFilter[] { new SUNetFilter(), new SUNetFilter { Type = "ban", Duration = "permanent" }, new SUNetFilter { Search = "aimbot" }, new SUNetFilter { Scope = "local" }, new SUNetFilter { Search = "#0000001" } } )
			{
				var right = book.All().Where( one => one.InForce( now ) && (wanted.Type == "" || one.Type == wanted.Type) && (wanted.Duration == "" || one.Expires == 0) && (wanted.Scope == "" || !one.Everywhere)
					&& (wanted.Search == "" || one.Reason == "Aimbot" && wanted.Search == "aimbot" || one.Id.StartsWith( wanted.Search.Substring( 1 ) )) ).Select( one => one.Id ).OrderBy( id => id ).ToList();
				var shown = book.Filter( wanted, now );
				var ids = new List<string>();
				for ( var at = 0; at < shown.Count; at++ )
				{
					ids.Add( shown.At( at ).Id );
					if ( at > 0 && shown.At( at ).Created > shown.At( at - 1 ).Created ) wrong = "order after " + i;
				}
				ids.Sort( string.CompareOrdinal );
				if ( string.Join( ",", ids ) != string.Join( ",", right ) ) wrong = wanted.Key + " after " + i;
			}
		}
		Check( failures, "an open list stays what working it out again would give, the newest first: " + wrong, wrong == "" );
	}

	static SuperuserData Load( SuperuserStore store )
	{
		var data = new SuperuserData();
		for ( var frame = 0; frame < 50 && !data.Step( store, Noon ); frame++ ) { }
		return data;
	}

	// Two busy links share one budget for two minutes: never more than allowed, and each gets its share
	static void Budget( List<string> failures )
	{
		var budget = new SuperuserRemoteBudget();
		var busy = budget.Join();
		var late = budget.Join();
		var starts = new List<double>();
		var mine = 0;
		var kept = true;
		for ( var i = 0; i < 1200; i++ )
		{
			var now = i / 10.0;
			for ( var member = 0; member < 2; member++ )
			{
				if ( member == 1 && now < 20.0 ) continue;
				if ( !budget.Start( member == 0 ? busy : late, now ) ) continue;
				starts.Add( now );
				if ( member == 1 ) mine++;
				budget.End();
			}
			var ten = 0;
			var sixty = 0;
			foreach ( var start in starts )
			{
				if ( now - start < 10.0 ) ten++;
				if ( now - start < 60.0 ) sixty++;
			}
			if ( ten > SuperuserRemoteBudget.MostIn10 || sixty > SuperuserRemoteBudget.MostIn60 ) kept = false;
		}
		Check( failures, "links share the server's limits and none starves", kept && starts.Count >= 200 && mine >= 45 );
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( what );
	}
}
