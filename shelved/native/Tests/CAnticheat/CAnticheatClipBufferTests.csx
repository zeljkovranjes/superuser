/// <summary>Rolling evidence is timed by the host, not by how many frames or shots the player supplied.</summary>
public static class CAnticheatClipBufferTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var buffer = new CAnticheatClipBuffer();
		var feet = new Vector3( 1, 2, 3 );
		var eyes = new Angles( 17.25f, -92, 4 );
		var speed = new Vector3( -17, 22, 3.25f );
		var end = new Vector3( 100, 200, 300 );
		buffer.Trace( 0, feet, end, false );
		Check( failures, "no playable pose yet", buffer.Freeze( 0 ) is null );
		buffer.Frame( 0.25, feet, eyes, speed, "A\"B", 11 );
		buffer.Trace( 0.31, end, feet, true );
		buffer.Trace( 0.31, end, feet, false );
		var frozen = buffer.Freeze( 0.31 );
		buffer.Frame( 0.5, end, eyes, speed, "switched", 0 );
		var snapshot = JsonNode.Parse( frozen ) as JsonObject;
		var poses = snapshot["frames"] as JsonArray;
		var paths = snapshot["traces"] as JsonArray;
		var pose = poses[0] as JsonArray;
		Check( failures, "a frozen pose keeps its world coordinates, eyes, velocity, weapon and flags after switching",
			poses.Count == 1 && pose[0].GetValue<double>() == 0.25 && pose[3].GetValue<int>() == 3
			&& pose[4].GetValue<double>() == 17.25 && pose[5].GetValue<int>() == -92 && pose[6].GetValue<int>() == 4
			&& pose[7].GetValue<int>() == -17 && pose[9].GetValue<double>() == 3.25 && pose[10].GetValue<string>() == "A\"B" && pose[11].GetValue<int>() == 11 );
		Check( failures, "traces before and after the pose share its clock and preserve tied event order",
			paths.Count == 3 && paths[0][0].GetValue<int>() == 0 && !paths[0][7].GetValue<bool>() && paths[0][6].GetValue<int>() == 300
			&& paths[1][0].GetValue<double>() == 0.31 && paths[1][1].GetValue<int>() == 100 && paths[1][7].GetValue<bool>() && !paths[2][7].GetValue<bool>() );

		var other = new CAnticheatClipBuffer();
		for ( int i = 0; i <= 600; i++ ) other.Frame( i / 60.0, feet, eyes, speed, "other", 1 );
		var sampled = JsonNode.Parse( other.Freeze( 10 ) ) as JsonObject;
		var rows = sampled["frames"] as JsonArray;
		Check( failures, "host frames are decimated to 12 Hz and another player's shots never leak in",
			rows.Count >= 120 && rows.Count <= 121 && rows[0][10].GetValue<string>() == "other" && (sampled["traces"] as JsonArray).Count == 0 );
		other.Frame( 28, feet, eyes, speed, "new body", 0 );
		other.Frame( 28, feet, eyes, speed, "new body", 4 );
		other.Frame( 28.01, feet, eyes, speed, "too soon", 0 );
		rows = JsonNode.Parse( other.Freeze( 28.01 ) )["frames"] as JsonArray;
		Check( failures, "a hitch invents no poses and a death in the same host frame has one timestamp",
			rows.Count == 1 && rows[0][0].GetValue<int>() == 0 && rows[0][11].GetValue<int>() == 4 );

		for ( int i = 0; i <= 200; i++ )
		{
			var at = new Vector3( i, 0, 0 );
			buffer.Frame( 1 + i * 0.125, at, eyes, speed, "gun", 2 );
			buffer.Trace( 25 + i / 200.0, feet, at, i % 2 == 0 );
		}

		var wrapped = JsonNode.Parse( buffer.Freeze( 26 ) ) as JsonObject;
		rows = wrapped["frames"] as JsonArray;
		paths = wrapped["traces"] as JsonArray;
		Check( failures, "wrapped poses keep the inclusive ten-second boundary and sort oldest first",
			rows.Count == 81 && rows[0][1].GetValue<int>() == 120 && rows[80][0].GetValue<int>() == 10 && rows[80][1].GetValue<int>() == 200 );
		Check( failures, "a burst retains the newest 128 paths, with the original endpoints",
			paths.Count == 128 && paths[0][4].GetValue<int>() == 73 && !paths[0][7].GetValue<bool>() && paths[127][4].GetValue<int>() == 200 );
		Check( failures, "idle clips expire even without new writes", buffer.Freeze( 36.001 ) is null );

		var extreme = new Vector3( -999999.25f, -999999.25f, -999999.25f );
		var invalid = new Vector3( float.NaN, 0, 0 );
		var longName = "武器武器武器武器武器武器武器武器武器武器武器武器武器武器武器武器武器";
		for ( int i = 0; i < 151; i++ )
		{
			buffer.Frame( 100 + i * 0.05, extreme, eyes, extreme, longName, 4 );
			buffer.Trace( 100 + i * 0.05, extreme, feet, true );
		}

		buffer.Trace( 108, feet, invalid, false );
		buffer.Frame( 108, invalid, eyes, speed, "invalid", 0 );
		var encoded = buffer.Freeze( 108 );
		var bounded = JsonNode.Parse( encoded ) as JsonObject;
		rows = bounded["frames"] as JsonArray;
		paths = bounded["traces"] as JsonArray;
		Check( failures, "full rings with escaped names fit the answer and invalid coordinates cannot corrupt a clip",
			encoded.Length <= CAnticheatClipBuffer.MostBytes && rows.Count == 151 && paths.Count == 128
			&& rows[150][10].GetValue<string>().StartsWith( "武器" ) && paths[127][7].GetValue<bool>() );
		return failures;
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "CAnticheatClipBuffer: " + what );
	}
}
