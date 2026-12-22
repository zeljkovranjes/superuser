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
		if ( frames.Peak != 100 || frames.P99 != 99 ) failures.Add( "P99 included the 1% outlier." );
		frames.Clear();
		frames.Add( 2 );
		if ( frames.P99 != 2 || SUPerfFrames.Spike( 30, 20, -1 ) || !SUPerfFrames.Spike( 31, 20, -1 ) || SUPerfFrames.Spike( 100, 20, 0 ) || !SUPerfFrames.Spike( 10, 20, 9 ) ) failures.Add( "Spike threshold, equality or reset is incorrect." );
		if ( SUPerfPolicy.Permission( "highlight" ) != SuperuserPermissions.PerformanceAct ) failures.Add( "Viewers may not mark locations." );
		if ( !SUPerfFrames.Outside( 52, 10, -1 ) || SUPerfFrames.Outside( 20, 10, 1 ) || SUPerfFrames.Spike( 22, 10, -1 ) || SUPerfFrames.Load( 125, 1.25 ) != 10 ) failures.Add( "Load or idle time was confused with tick duration." );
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
				distribution.Add( duration );
			}
			distribution.Roll( j * 100, frames );
		}
		if ( distribution.Stats( 60 )["peakMs"].GetValue<double>() != 2 || distribution.Stats( 300 )["peakMs"].GetValue<double>() != 70 || distribution.Stats( 300 )["p99Ms"].GetValue<double>() != 2 ) failures.Add( "Frame peak or nearest rank did not follow the selected window." );
		var grid = new SUPerfGrid();
		for ( int i = 0; i < 5; i++ ) grid.Include( new Vector3( -1 - i, 25, 10 ), 0, i < 3 ? "a" : "b" );
		grid.Include( new Vector3( 1, 25, 10 ), 900, "a" );
		var groups = grid.Hot();
		if ( groups.Count != 1 || groups[0].Owner != "a" || Math.Abs( groups[0].Center.x + 14f / 6 ) > 0.001 || groups[0].Count != 6 ) failures.Add( "A pile across a cell border was split." );
		grid.Include( new Vector3( 452, 25, 10 ), 900, "b" );
		grid.Include( new Vector3( 456, 25, 10 ), 900, "b" );
		if ( grid.Hot().Count != 2 ) failures.Add( "High-speed cluster missed." );
		var other = new Vector3( 200, 200, 0 );
		grid.Include( other, 0, null );
		grid.Include( other, 0, null );
		grid.Probe( SUPerfGrid.Key( other ), false );
		if ( grid.Hot().Count != 2 ) failures.Add( "Shallow contact marked as a cluster." );
		grid.Probe( SUPerfGrid.Key( other ), true );
		if ( grid.Hot().Count != 3 ) failures.Add( "Deep overlap in a quiet cell missed." );
		var data = new JsonObject();
		var row = new JsonObject();
		var injected = "=sum(1,2)\"\nnext";
		row["name"] = JsonValue.Create( injected );
		var players = new JsonArray();
		players.Add( row );
		data["players"] = players;
		var csv = SUPerfReport.Encode( data, true, 512 );
		if ( !csv.Contains( "\"'=sum(1,2)\"\"\nnext\"" ) || JsonNode.Parse( SUPerfReport.Encode( data, false, 512 ) )["players"][0]["name"].ToString() != injected || SUPerfReport.Encode( data, true, 25 ) is not null || SUPerfReport.Encode( data, false, 10 ) is not null ) failures.Add( "Unsafe, unbounded or corrupt export." );
		var ranks = SuperuserDefaultRanks.Create();
		var admin = "76561199000000002";
		var guest = "76561199000000003";
		ranks.AddUser( new SuperuserRankUser( admin ).Join( "admin" ) );
		var resolver = new SuperuserRankResolver( ranks, new SuperuserOwners(), SuperuserPermissions.All(), false );
		if ( resolver.Explain( guest, SUPerfPolicy.Permission( "view" ) ).IsAllowed || !resolver.MayAct( admin, SUPerfPolicy.Permission( "freeze" ), guest ).IsAllowed || resolver.Explain( admin, SUPerfPolicy.Permission( "freezeAll" ) ).IsAllowed || resolver.Explain( admin, SUPerfPolicy.Permission( "pause" ) ).IsAllowed || SUPerfPolicy.Permission( "unknown" ) != "" ) failures.Add( "Profiler gates do not separate view, moderation, module and emergency access." );
		var program = SBCompiler.Compile( "module \"lowcost\" {} on(\"profiler.spike\")(ms, awake){ profiler.metric(\"cost\", ms); } on(\"start\")(){profiler.threshold(\"alerts\",0);let value=profiler.read(\"frameMs\",0);}" );
		if ( program.MinSuperuser != "0.1.19" || SBCatalog.Find( "metrics.fps" ).Since != SBProgram.Baseline || SBCatalog.Find( "metrics.frameMs" ).Since != SBProgram.Baseline || SUPerfPolicy.Threshold( "alerts", 2 ) || SUPerfPolicy.Threshold( "bad", 0 ) ) failures.Add( "Profiler minimum build or extension policy failed." );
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
}
