/// <summary>Log transport, least-privilege filtering and group boundaries independent of the engine.</summary>
public static class SuperuserInvestigationTests
{
	const long Pivot = 639123456789012345L;

	public static List<string> Run()
	{
		var failures = new List<string>();
		Requests( failures );
		Permissions( failures );
		Filters( failures );
		Snapshots( failures );
		Pages( failures );
		return failures;
	}

	static SuperuserMenuRequest Request( string kind, string extra )
	{
		return SuperuserMenuRequest.Parse( "{\"op\":\"log\",\"id\":1,\"kind\":\"" + kind
			+ "\",\"command\":\"\",\"actor\":\"\",\"target\":\"\",\"outcome\":\"\",\"page\":0" + extra + "}" );
	}

	static void Requests( List<string> failures )
	{
		var legacy = Request( "audit", "" );
		Check( failures, "old audit requests keep ungrouped paging", legacy is not null && !legacy.Grouped );
		var full = Request( "all", ",\"player\":\"102\",\"search\":\" Target \",\"category\":\"failed\",\"around\":639123456789012345" );
		Check( failures, "the full request keeps tick precision", full is not null && full.AroundTicks == Pivot && full.Player == "102" && full.Search == "Target" && full.Category == "failed" );
		Check( failures, "reject unknown streams and noncombined windows", Request( "other", "" ) is null && Request( "chat", ",\"around\":15" ) is null );
		var bad = new List<string>
		{
			"\"around\":-1", "\"around\":3155378976000000000", "\"around\":12.5", "\"around\":\"0\"", "\"player\":null",
			"\"stream\":\"bad\"", "\"since\":-1", "\"through\":0", "\"since\":1,\"through\":2", "\"since\":1,\"expanded\":[\"chat:abc\"]",
			"\"player\":\"0102\"", "\"player\":\"name\"", "\"category\":\"maybe\"", "\"search\":\"a\\n\"", "\"search\":\"" + new string( 'a', 65 ) + "\"",
			"\"search\":\"ok\",\"clip\":true", "\"expanded\":true", "\"expanded\":[\"x\",\"x\"]", "\"expanded\":[null]",
			"\"expanded\":[\"1\",\"2\",\"3\",\"4\",\"5\",\"6\",\"7\",\"8\",\"9\"]",
		};
		foreach ( var field in bad ) Check( failures, "reject " + field, Request( "all", "," + field ) is null );
	}

	static void Permissions( List<string> failures )
	{
		Check( failures, "a staff member sees only their own results without audit read",
			SuperuserLogFilter.CanReadAudit( "101", "101", "warn", false, false ) && !SuperuserLogFilter.CanReadAudit( "101", "102", "warn", false, true ) );
		Check( failures, "review text in command arguments cannot bypass either permission",
			!SuperuserLogFilter.CanReadAudit( "101", "101", "acreview", false, true ) && !SuperuserLogFilter.CanReadAudit( "101", "102", "acreview", true, false ) );
		Check( failures, "chat is independent of audit read", !SuperuserLogFilter.CanRead( "chat", true, false, true )
			&& SuperuserLogFilter.CanRead( "chat", false, true, false ) && !SuperuserLogFilter.CanRead( "kills", false, true, true ) );
		foreach ( var kind in new List<string> { "damage", "pickups", "respawns" } )
			Check( failures, kind + " cannot be requested with chat or review access alone", !SuperuserLogFilter.CanRead( kind, false, true, true )
				&& SuperuserLogFilter.CanRead( kind, true, false, false ) && Request( kind, "" ) is not null );
		Check( failures, "flags require both permissions", !SuperuserLogFilter.CanRead( "anticheat", true, true, false )
			&& !SuperuserLogFilter.CanRead( "anticheat", false, true, true ) && SuperuserLogFilter.CanRead( "anticheat", true, false, true ) );
	}

	static SuperuserLogFilter Filter( string extra )
	{
		return new SuperuserLogFilter( Request( "all", extra ), ( string id ) => id == "103" ? "Second target" : "First" );
	}

	static void Filters( List<string> failures )
	{
		var audit = SuperuserAuditEntry.Create( "a2", SuperuserAuditStage.Outcome, 1796472000, "101", "Staff", "ban", "griefing",
			new List<string> { "102", "103" }, "denied", "Denied by immunity" );
		var row = SuperuserMenuLogEntry.Audit( audit, 0 );
		Check( failures, "exact actor and secondary target, not partial ID", Filter( ",\"player\":\"101\"" ).Match( row ) is not null
			&& Filter( ",\"player\":\"10\"" ).Match( row ) is null && Filter( ",\"player\":\"103\"" ).Match( row ).TargetSteamId == "103" );
		Check( failures, "mixed-case search across secondary names, replies and actors", Filter( ",\"search\":\"seCOND\"" ).Match( row ).TargetSteamId == "103"
			&& Filter( ",\"search\":\"Immunity\"" ).Match( row ) is not null && Filter( ",\"search\":\"staff\"" ).Match( row ) is not null );
		var failed = Filter( ",\"category\":\"failed\"" );
		var punishments = Filter( ",\"category\":\"punishments\"" );
		Check( failures, "refused punishment appears in both filters", failed.Match( row ) is not null && punishments.Match( row ) is not null );
		row.Command = "rank";
		row.Outcome = "success";
		Check( failures, "unrelated success is not a failed command or punishment", failed.Match( row ) is null && punishments.Match( row ) is null );
		var flags = Filter( ",\"category\":\"anticheat\"" );
		Check( failures, "category gates entire streams", flags.Includes( "anticheat" ) && !flags.Includes( "audit" ) && !punishments.Includes( "kills" ) );
		var damage = new SuperuserMenuLogEntry { Kind = "damage", ActorSteamId = "101", TargetSteamId = "102", Text = "17 damage (impact)" };
		var hits = new SuperuserLogFilter( Request( "damage", ",\"player\":\"102\",\"search\":\"Impact\"" ), null );
		Check( failures, "player pivots match both sides of a hit and keep the cause filter",
			hits.Includes( "damage" ) && !hits.Includes( "kills" ) && hits.Match( damage ) == damage
			&& Filter( ",\"player\":\"101\"" ).Match( damage ) == damage && Filter( ",\"player\":\"103\"" ).Match( damage ) is null );
		damage.ActorSteamId = "";
		Check( failures, "an uncredited hit remains in the victim's history only", hits.Match( damage ) == damage
			&& Filter( ",\"player\":\"101\"" ).Match( damage ) is null );
		var window = Filter( ",\"around\":639123456789012345" );
		var eventRow = Event( "a", Pivot - 300000000L, "joined" );
		Check( failures, "inclusive start", window.Match( eventRow ) is not null );
		eventRow.AtTicks--;
		Check( failures, "one tick before", window.Match( eventRow ) is null );
		eventRow.AtTicks = Pivot + 300000000L;
		Check( failures, "inclusive end", window.Match( eventRow ) is not null );
		eventRow.AtTicks++;
		Check( failures, "one tick after", window.Match( eventRow ) is null );
	}

	static void Snapshots( List<string> failures )
	{
		var frozen = Filter( ",\"through\":7" );
		var recent = Filter( ",\"since\":7,\"stream\":\"connections\",\"search\":\"join\",\"around\":639123456789012345" );
		Check( failures, "action narrows the time window without enabling another stream",
			recent.Includes( "connections" ) && !recent.Includes( "chat" ) && !recent.Includes( "audit" ) );
		var before = Event( "before", Pivot, "joined" );
		before.Arrival = 7;
		var next = Event( "next", Pivot, "joined" );
		next.Arrival = 8;
		var repeat = Event( "repeat", Pivot, "joined" );
		repeat.Arrival = 8;
		var other = Event( "other", Pivot, "left" );
		other.Arrival = 8;
		Check( failures, "equal-time arrivals do not move the frozen page",
			frozen.Match( before ) is not null && frozen.Match( next ) is null );
		Check( failures, "new counts include every matching repeat but not history, old or nonmatching rows",
			recent.Match( next ) is not null && recent.Match( repeat ) is not null && recent.Match( before ) is null
			&& recent.Match( other ) is null && recent.Match( Event( "history", Pivot, "joined" ) ) is null );
		Check( failures, "another invalidation alone cannot count the same entry twice", Filter( ",\"since\":8" ).Match( next ) is null );
		var command = SuperuserMenuRequest.Parse( "{\"op\":\"log\",\"id\":1,\"kind\":\"all\",\"command\":\"speed\",\"actor\":\"101\",\"target\":\"\",\"outcome\":\"\",\"page\":0,\"search\":\"flag\"}" );
		var actions = new SuperuserLogFilter( command, ( string id ) => "" );
		var flag = Event( "flag", Pivot, "flag" );
		flag.Kind = "anticheat";
		flag.Command = "speed";
		Check( failures, "a clicked command can be an anticheat check and excludes activity", actions.Includes( "anticheat" )
			&& !actions.Includes( "connections" ) && actions.Match( flag ) is not null );
		flag.Command = "aim";
		Check( failures, "other checks stay out even when the search matches", actions.Match( flag ) is null );
	}

	static SuperuserMenuLogEntry Event( string id, long at, string text )
	{
		var row = new SuperuserMenuLogEntry();
		row.Kind = "connections";
		row.Id = id;
		row.ActorSteamId = "101";
		row.AtTicks = at;
		row.Text = text;
		return row;
	}

	static void Pages( List<string> failures )
	{
		var filter = Filter( "" );
		var flag = Event( "flag", Pivot + 1, "Suspicious" );
		flag.Kind = "anticheat";
		flag.ClipId = "clip1";
		flag.Note = "Needs review";
		flag.Review = "unreviewed";
		Check( failures, "search review notes", Filter( ",\"search\":\"NEEDS\"" ).Match( flag ) is not null );
		var rows = new List<SuperuserMenuLogEntry>
		{
			Event( "outside", Pivot - 50000001L, "joined" ), Event( "first", Pivot, "joined" ), Event( "between", Pivot - 10, "left" ),
			Event( "second", Pivot - 50000000L, "joined" ), flag,
		};
		var collapsed = Request( "all", "" );
		var first = new SuperuserLogWindow( rows, filter, collapsed, 0, 2 );
		var head = first.Items;
		var tail = new SuperuserLogWindow( rows, filter, collapsed, 1, 2 ).Items;
		Check( failures, "global newest with metadata only", head[0]["id"].GetValue<string>() == "flag" && head[0]["clipId"].GetValue<string>() == "clip1"
			&& head[0]["note"].GetValue<string>() == "Needs review" && head[0]["clip"] is null );
		Check( failures, "collapse before paging, no repeated leader on the next page", first.Count == 4 && head[1]["id"].GetValue<string>() == "first"
			&& head[1]["groupCount"].GetValue<int>() == 2 && tail[0]["id"].GetValue<string>() == "between"
			&& tail[1]["id"].GetValue<string>() == "outside" && tail[1]["groupId"] is null );
		var open = Request( "all", ",\"expanded\":[\"connections:first\"]" );
		var next = new SuperuserLogWindow( rows, filter, open, 1, 2 );
		Check( failures, "expanded groups can span pages", next.Count == 5 && next.Items[0]["id"].GetValue<string>() == "second"
			&& next.Items[0]["groupIndex"].GetValue<int>() == 1 && next.Items[1]["id"].GetValue<string>() == "between" );

		rows.Clear();
		for ( int i = 0; i < 45; i++ )
		{
			for ( int j = 0; j < (i < 5 ? 4 : 1); j++ )
				rows.Add( Event( i + "-" + j, Pivot - i * 60000000L - j, "joined" ) );
		}
		var one = new SuperuserLogWindow( rows, filter, collapsed, 0, 20 );
		var two = new SuperuserLogWindow( rows, filter, collapsed, 1, 20 );
		var three = new SuperuserLogWindow( rows, filter, collapsed, 2, 20 );
		Check( failures, "twenty raw events in five clusters still produce a full first page", one.Count == 45 && one.Items.Count == 20
			&& one.Items[0]["groupCount"].GetValue<int>() == 4 && one.Items[19]["id"].GetValue<string>() == "19-0" );
		Check( failures, "full middle and only the final page partial", two.Items.Count == 20 && two.Items[0]["id"].GetValue<string>() == "20-0"
			&& two.Items[19]["id"].GetValue<string>() == "39-0" && three.Items.Count == 5 && three.Items[0]["id"].GetValue<string>() == "40-0" );
		var multiple = Request( "all", ",\"expanded\":[\"connections:0-0\",\"connections:3-0\"]" );
		var expanded = new SuperuserLogWindow( rows, filter, multiple, 0, 20 );
		Check( failures, "multiple expansions repack instead of overflowing", expanded.Count == 51 && expanded.Items.Count == 20
			&& expanded.Items[1]["id"].GetValue<string>() == "0-1" && expanded.Items[19]["id"].GetValue<string>() == "13-0" );
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "Investigation: " + what );
	}
}
