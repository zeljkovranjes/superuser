public static class SUPerfTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		if ( !SBCatalog.Find( "profiler.read" ).Signature.Contains( "Fields: " + string.Join( ", ", SUPerfWindow.Fields ) + "." ) ) failures.Add( "The profiler.read field list no longer matches available samples." );
		var history = new SUPerfWindow( 2 );
		for ( int i = 0; i < 935; i++ ) { history.Begin( i ); history.Set( 1, i * 2 ); }
		if ( history.At( 899, 1 ) != 70 || history.At( 900, 1 ) != -1 || history.At( 0, 1 ) != 1868 || history.Length( 60 ) != 60 || history.Length( 300 ) != 300 || history.Length( 900 ) != 900 ) failures.Add( "Wrapped or overlapping time windows are incorrect." );
		history.Set( 1, 0 );
		if ( history.Bucket( 0, 3, 1, true ) != 1866 || history.Bucket( 0, 3, 1, false ) != (1866 + 1864) / 3.0 ) failures.Add( "A decimated chart omitted a peak or sample." );
		history.Begin( 950 );
		if ( history.Length( 60 ) != 45 ) failures.Add( "Gaps counted as live samples." );
		var frames = new SUPerfFrames();
		for ( int i = 1; i <= 100; i++ ) frames.Add( i );
		if ( frames.Peak != 100 || frames.P99() != 99 ) failures.Add( "P99 included the 1% outlier." );
		frames.Clear();
		frames.Add( 2 );
		if ( frames.P99() != 2 || SUPerfFrames.Spike( 30, 20, -1 ) || !SUPerfFrames.Spike( 31, 20, -1 ) || SUPerfFrames.Spike( 100, 20, 0 ) || !SUPerfFrames.Spike( 10, 20, 9 ) ) failures.Add( "Spike threshold, equality or reset is incorrect." );
		if ( SUPerfPolicy.Permission( "highlight" ) != SuperuserPermissions.PerformanceAct ) failures.Add( "Viewers may not mark locations." );
		if ( !SUPerfFrames.Outside( 52, 10, -1 ) || SUPerfFrames.Outside( 20, 10, 1 ) || SUPerfFrames.Spike( 22, 10, -1 ) || SUPerfFrames.Load( 125, 1.25 ) != 10 ) failures.Add( "Load or idle time was confused with tick duration." );
		var pressure = new SUPerfWindow( 3 );
		for ( int i = 1; i <= 4; i++ )
		{
			pressure.Begin( i );
			pressure.Set( 1, i < 3 ? 1 : 90 );
			pressure.Set( 2, i < 3 ? 16 : 120 );
		}
		if ( Math.Abs( pressure.Share( 1, 2, 2 ) - 0.75 ) > 0.001 || pressure.Share( 1, 2, 0 ) < 0.6 || pressure.Share( 1, 2, 4 ) != -1 ) failures.Add( "Physics pressure was measured over the wrong samples." );
		pressure.Set( 1, -1 );
		if ( pressure.Share( 1, 2, 2 ) != -1 ) failures.Add( "Unmeasured physics was treated as known." );
		var hitches = new SUPerfHitches();
		if ( hitches.Felt( 137, 0 ) || hitches.Felt( 137, 20 ) || hitches.Felt( 60, 21 ) || hitches.Felt( 150, 22 ) || !hitches.Felt( 150, 24 ) || !hitches.Felt( 500, 90 ) )
			failures.Add( "An alert needs one long freeze or three hitches within ten seconds." );
		var hitch = new JsonObject();
		hitch["ms"] = JsonValue.Create( 86.0 );
		hitch["gameMs"] = JsonValue.Create( 84.0 );
		hitch["physicsMs"] = JsonValue.Create( 1.0 );
		hitch["scriptMs"] = JsonValue.Create( 1.0 );
		hitch["part"] = JsonValue.Create( SUPerfReason.Dominant( 1, 1, 84, 1, 1, 2 ) );
		hitch["change"] = JsonValue.Create( 160 );
		hitch["likelyPile"] = JsonValue.Create( "1, 2, 3" );
		hitch["likelyOwner"] = JsonValue.Create( "Guest" );
		if ( SUPerfReason.Describe( hitch ) != "Mostly game code: 84 of 86 ms. s&box doesn't let addons see which component." || SUPerfReason.Change( hitch ) != "160 more objects since the last scan" ) failures.Add( "A nearby pile or burst was blamed for unrelated game work." );
		hitch["part"] = JsonValue.Create( SUPerfReason.Dominant( 61, 1, 16, 1, 1, 2 ) );
		hitch["physicsMs"] = JsonValue.Create( 61.0 );
		hitch["ms"] = JsonValue.Create( 78.0 );
		if ( SUPerfReason.Describe( hitch ) != "Mostly physics: 61 of 78 ms" || SUPerfReason.Context( hitch ) != "Likely pile at 1, 2, 3 (Guest)" || !SUPerfReason.LikelyPile( "physics", 18, 20, false, 1 ) || SUPerfReason.LikelyPile( "physics", 10, 20, false, 1 ) || SUPerfReason.LikelyPile( "game", 20, 20, false, 1 ) || SUPerfReason.LikelyPile( "physics", 20, 20, false, 7 ) ) failures.Add( "Pile evidence is ambiguous or stale." );
		hitch["part"] = JsonValue.Create( SUPerfReason.Dominant( 1, 40, 11, 1, 1, 2 ) );
		hitch["ms"] = JsonValue.Create( 52.0 );
		hitch["scriptMs"] = JsonValue.Create( 40.0 );
		var moduleCosts = new JsonArray();
		var cost = new JsonObject();
		cost["name"] = JsonValue.Create( "perfwatch" );
		cost["ms"] = JsonValue.Create( 40.0 );
		moduleCosts.Add( cost );
		hitch["modules"] = moduleCosts;
		if ( SUPerfReason.Describe( hitch ) != "Mostly module perfwatch: 40 of 52 ms" || SUPerfReason.Dominant( 20, 20, 1, 1, 1, 1 ) != "" ) failures.Add( "Exclusive module work or an unclear cause was misclassified." );
		var distribution = new SUPerfDistribution();
		for ( int j = 1; j <= 2; j++ )
		{
			frames.Clear();
			for ( int i = 0; i < 100; i++ )
			{
				var duration = j == 1 && i < 2 ? 70 : j;
				frames.Add( duration );
				distribution.Add( j * 100, duration );
			}
			distribution.Roll( j * 100, frames );
		}
		if ( distribution.Stats( 60 )["peakMs"].GetValue<double>() != 2 || distribution.Stats( 300 )["peakMs"].GetValue<double>() != 70 || distribution.Stats( 300 )["p99Ms"].GetValue<double>() != 2 ) failures.Add( "Frame peak or nearest rank did not follow the selected window." );
		var groups = Piles( 0 );
		if ( groups.Count != 1 || groups[0].Owner != "a" || Math.Abs( groups[0].Center.x + 14f / 6 ) > 0.001 || groups[0].Count != 6 ) failures.Add( "A pile across a cell border was split." );
		if ( Piles( 1 ).Count != 2 ) failures.Add( "High-speed cluster missed." );
		if ( Piles( 2 ).Count != 2 ) failures.Add( "Shallow contact marked as a cluster." );
		if ( Piles( 3 ).Count != 3 ) failures.Add( "Deep overlap in a quiet cell missed." );
		var row = new JsonObject();
		var injected = "=sum(1,2)\"\nnext";
		row["name"] = JsonValue.Create( injected );
		if ( !Report( row, true, 512 ).Contains( "\"'=sum(1,2)\"\"\nnext\"" ) || JsonNode.Parse( Report( row, false, 512 ) )["players"][1]["name"].ToString() != injected || Report( row, true, 90 ) is not null || Report( row, false, 10 ) is not null ) failures.Add( "Unsafe, unbounded or corrupt export." );
		Turns( failures );
		Totals( failures );
		Delivery( failures );
		var ranks = SuperuserDefaultRanks.Create();
		var admin = "76561199000000002";
		var guest = "76561199000000003";
		ranks.AddUser( new SuperuserRankUser( admin ).Join( "admin" ) );
		var resolver = new SuperuserRankResolver( ranks, new SuperuserOwners(), SuperuserPermissions.All(), false );
		if ( resolver.Explain( guest, SUPerfPolicy.Permission( "view" ) ).IsAllowed || !resolver.MayAct( admin, SUPerfPolicy.Permission( "freeze" ), guest ).IsAllowed || resolver.Explain( admin, SUPerfPolicy.Permission( "freezeAll" ) ).IsAllowed || resolver.Explain( admin, SUPerfPolicy.Permission( "pause" ) ).IsAllowed || SUPerfPolicy.Permission( "unknown" ) != "" ) failures.Add( "Profiler gates do not separate view, moderation, module and emergency access." );
		var program = SBCompiler.Compile( "module \"lowcost\" {} on(\"profiler.spike\")(ms, awake){ profiler.metric(\"cost\", ms); } on(\"start\")(){profiler.threshold(\"alerts\",0);let value=profiler.read(\"frameMs\",0);}" );
		if ( program.MinSuperuser != "0.1.20" || SBCatalog.Find( "metrics.fps" ).Since != SBProgram.Baseline || SBCatalog.Find( "metrics.frameMs" ).Since != SBProgram.Baseline || SUPerfPolicy.Threshold( "alerts", 2 ) || SUPerfPolicy.Threshold( "bad", 0 ) ) failures.Add( "Profiler minimum build or extension policy failed." );
		foreach ( var size in new int[] { 64, 128 } )
		{
			var rows = new List<SuperuserTableRow>();
			for ( int i = 0; i < size; i++ )
			{
				var ranked = new SuperuserTableRow { Key = "players:" + i };
				ranked.Cells.Add( "Staff " + i.ToString( "D3" ) );
				ranked.SortKeys.Add( ranked.Cells[0] );
				for ( int n = 1; n < 7; n++ )
				{
					var value = ((i * (n * 2 + 1) + n) % size).ToString();
					ranked.Cells.Add( value );
					ranked.SortKeys.Add( value );
				}
				rows.Add( ranked );
			}
			for ( int field = 0; field < 7; field++ )
			foreach ( var descending in new bool[] { true, false } )
			{
				var order = SuperuserTableView.Arrange( rows, "", field, descending );
				var last = rows[order[order.Count - 1]];
				var matches = SuperuserTableView.Arrange( rows, last.Cells[0].ToLowerInvariant(), field, descending );
				if ( order.Count != size || matches.Count != 1 || rows[matches[0]].Key != last.Key ) failures.Add( "A player on the last page was lost during sorting or filtering." );
			}
		}
		return failures;
	}

	// The worst case: one connection fills its frame, a new pass starts as soon as it may, and every other kind of work always waits.
	static void Turns( List<string> failures )
	{
		foreach ( var frames in new int[] { 20, 30, 50 } )
		foreach ( var connections in new int[] { 20, 32, 50, 64, 128 } )
		{
			var turns = new SUPerfTurns();
			var served = new int[5];
			var waited = 0;
			var left = 0;
			var began = 0;
			var longest = 0;
			for ( int frame = 1; frame <= frames * 30; frame++ )
			{
				if ( left == 0 && (frame - 1) % frames == 0 ) { left = connections; began = frame; }
				var turn = turns.Next( left > 0, true, true, true );
				if ( turn == SUPerfTurns.Connections && --left == 0 ) longest = Math.Max( longest, frame - began + 1 );
				served[turn] = frame;
				for ( int kind = SUPerfTurns.Report; kind <= SUPerfTurns.Scan; kind++ ) waited = Math.Max( waited, frame - served[kind] );
			}
			if ( served[SUPerfTurns.None] != 0 || waited > 6 || longest == 0 || longest > connections * 2 + 1 ) failures.Add( $"{connections} connections at {frames} FPS: other work waited {waited} frames, one pass took {longest}." );
		}
		var idle = new SUPerfTurns();
		for ( int i = 0; i < 4; i++ ) if ( idle.Next( true, false, false, false ) != SUPerfTurns.Connections || idle.Next( false, false, false, false ) != SUPerfTurns.None ) failures.Add( "A free frame was not used, or work was invented." );
		if ( idle.Next( false, false, false, true ) != SUPerfTurns.Scan || idle.Next( false, false, true, false ) != SUPerfTurns.Pages ) failures.Add( "Waiting work lost its turn to work that does not exist." );
	}

	static List<SUPerfCell> Piles( int stage )
	{
		var grid = new SUPerfGrid();
		for ( int i = 0; i < 5; i++ ) grid.Include( new Vector3( -1 - i, 25, 10 ), 0, i < 3 ? "a" : "b" );
		grid.Include( new Vector3( 1, 25, 10 ), 900, "a" );
		if ( stage > 0 )
		{
			grid.Include( new Vector3( 452, 25, 10 ), 900, "b" );
			grid.Include( new Vector3( 456, 25, 10 ), 900, "b" );
		}
		if ( stage > 1 )
		{
			var other = new Vector3( 200, 200, 0 );
			grid.Include( other, 0, null );
			grid.Include( other, 0, null );
			grid.Probe( SUPerfGrid.Key( other ), stage > 2 );
		}
		while ( !grid.Merge() ) { }
		return grid.Groups;
	}

	static string Report( JsonObject row, bool csv, int maximum )
	{
		var writer = new SUPerfReportWriter( csv, maximum );
		foreach ( var section in SUPerfReportWriter.Sections )
		{
			if ( section.StartsWith( "players" ) || section.StartsWith( "commands" ) ) writer.Begin( section );
			if ( section.StartsWith( "players" ) ) { writer.Row( row ); writer.Row( row ); }
		}
		return writer.Finish();
	}

	// Rolling sums against a plain recount, including windows nobody asked for in a while.
	static void Totals( List<string> failures )
	{
		var totals = new SUPerfTotals();
		var records = new List<double>();
		for ( int i = 0; i < 1100; i++ )
		{
			var value = (i * 37 % 101) / 4.0;
			records.Add( value );
			totals.Add( i, value, 2, value );
			if ( i % 90 != 0 && i < 1095 ) continue;
			foreach ( var seconds in new int[] { 60, 300, 900 } )
			{
				if ( seconds == 300 && i < 1095 ) continue;
				var sum = 0.0;
				var peak = -1.0;
				var first = Math.Max( 0, i - seconds + 1 );
				for ( int j = first; j <= i; j++ ) { sum += records[j]; peak = Math.Max( peak, records[j] ); }
				var span = totals.Over( seconds, i );
				if ( Math.Abs( span.Total - sum ) > 0.001 || span.Count != (i - first + 1) * 2 || span.Peak != peak ) { failures.Add( "A rolling total differs from its records: " + seconds + " s at " + i ); return; }
			}
		}
		if ( totals.Over( 60, 5000 ).Count != 0 || totals.Over( 60, 5000 ).Peak != -1 ) failures.Add( "Records outlived their window." );
	}

	// Two viewers, one of them joining late, read a changing page through changes only. Both must hold exactly what the server holds.
	static void Delivery( List<string> failures )
	{
		var history = new SUPerfWindow( SUPerfWindow.Fields.Length );
		var trace = new SUPerfTrace( history, 60, 20, true );
		SUPerfPage last = null;
		JsonObject early = null;
		JsonObject late = null;
		var first = new SUPerfInbox();
		var second = new SUPerfInbox();
		for ( int i = 0; i < 100; i++ )
		{
			history.Begin( i );
			history.Set( 3, i );
			history.Set( 4, i % 17 );
			if ( i % 7 == 3 ) continue;
			while ( !trace.Advance() ) { }
			var page = new SUPerfPage { Tab = "entities" };
			page.Values["now"] = "{\"time\":" + i + "}";
			page.Values["owned"] = "true";
			page.Logs["timeline"] = trace.Log();
			var players = new SUPerfLog();
			for ( int n = 0; n < 128 - i % 5; n++ ) players.Items.Add( "{\"name\":\"Player " + (n < 100 ? n : n + i) + " with a long display name\"}" );
			page.Logs["players"] = players;
			if ( i % 20 < 10 ) page.Logs["gauge:a.b"] = new SUPerfLog { First = i, Items = new List<string> { "[1,2]" } };
			var before = early?.ToJsonString();
			var kept = early;
			early = Send( first, page, last, early, failures );
			if ( kept is not null && kept.ToJsonString() != before ) failures.Add( "A paused page changed." );
			if ( i >= 50 ) late = Send( second, page, i == 50 ? null : last, late, failures );
			foreach ( var view in new List<JsonObject> { early, late } )
			{
				if ( view is null ) { if ( i < 50 ) continue; failures.Add( "A page never arrived." ); return; }
				var points = view["timeline"] as JsonArray;
				var rows = view["players"] as JsonArray;
				var good = points.Count == page.Logs["timeline"].Items.Count && rows.Count == players.Items.Count && view["now"]["time"].GetValue<int>() == i && view["owned"].GetValue<bool>() && view["gauge:a.b"] is null != page.Logs.ContainsKey( "gauge:a.b" );
				for ( int n = 0; good && n < points.Count; n++ ) good = points[n].ToJsonString() == page.Logs["timeline"].Items[n];
				for ( int n = 0; good && n < rows.Count; n += 9 ) good = rows[n].ToJsonString() == players.Items[n];
				if ( !good || rows[rows.Count - 1].ToJsonString() != players.Items[players.Items.Count - 1] ) { failures.Add( "A viewer's page differs from the server's at second " + i ); return; }
			}
			last = page;
		}
		// Finished groups are sent once: this second costs the open point alone.
		var next = new SUPerfPage { Tab = "entities" };
		history.Begin( 100 );
		while ( !trace.Advance() ) { }
		next.Logs["timeline"] = trace.Log();
		if ( new SUPerfPacket( next, last, false, "{\"actions\":[]}" ).Next().Length > 400 ) failures.Add( "The whole timeline was sent again." );
		var change = JsonNode.Parse( new SUPerfPacket( next, last, false, "{\"actions\":[]}" ).Next() ) as JsonObject;
		var stranger = new SUPerfInbox();
		if ( stranger.Accept( change, null ) is not null || !stranger.Lost ) failures.Add( "A change was applied to a page this machine does not have." );
	}

	static JsonObject Send( SUPerfInbox inbox, SUPerfPage page, SUPerfPage last, JsonObject current, List<string> failures )
	{
		var packet = new SUPerfPacket( page, last, false, "{\"actions\":[]}" );
		JsonObject result = null;
		while ( !packet.Done )
		{
			var text = packet.Next();
			if ( text.Length > SUPerfPacket.MaximumText + 1000 ) failures.Add( "A message exceeds its size." );
			result = inbox.Accept( JsonNode.Parse( text ) as JsonObject, current );
			if ( result is not null != packet.Done ) failures.Add( "A page was shown before its last message." );
		}
		return result;
	}
}
