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
		grid.Include( new Vector3( 1, 25, 10 ), 900, "b" );
		var groups = grid.Hot();
		if ( groups.Count != 1 || groups[0].Owner != "a" || groups[0].Center.x != -3 || groups[0].Count != 5 ) failures.Add( "Negative cell, centroid or primary owner failed." );
		grid.Include( new Vector3( 2, 25, 10 ), 900, "b" );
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
		return failures;
	}
}
