public static class SBGameMapTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		if ( SBGameMapTarget.Seconds( "5" ) != 5 || SBGameMapTarget.Seconds( "300" ) != 300 || SBGameMapTarget.Seconds( "12" ) != 12 )
			failures.Add( "Map change did not preserve the requested countdown." );
		foreach ( var duration in new[] { "", "0", "4", "301", "5.2", "-10", "10:5", "5\n", "5e1", "4294967301" } )
			if ( SBGameMapTarget.Seconds( duration ) != 0 ) failures.Add( "Accepted unsafe map countdown: " + duration );
		var longest = new string( 'a', 32 );
		if ( !SBGameMapTarget.Valid( longest + "." + longest ) || !SBGameMapTarget.Valid( "my-org.map_2" ) ) failures.Add( "Valid map package refused." );
		foreach ( var bad in new[] { "", "a.", ".b", "a..b", "a.b.c", "a.b#2", "workshop://123", "1234", "maps/abc.scene", "org.map;quit", "a.b\n", "a.b\0", "x" + longest + ".b", "a." + longest + "x" } )
			if ( SBGameMapTarget.Valid( bad ) ) failures.Add( "Invalid map identifier accepted: " + bad );

		var text = "{\"Components\":[{\"__type\":\"Sandbox.MapInstance\",\"MapName\":\"sky\"},{\"__type\":\"Sandbox.MapInstance\",\"UseMapFromLaunch\":true,\"MapName\":\"old\"}]}";
		var root = SuperuserJson.Parse( text );
		var fixedAndLaunch = root["Components"] as JsonArray;
		var one = new[] { root };
		if ( SBGameMapTarget.Configure( one, "../other.scene" ) || SBGameMapTarget.Configure( new[] { root, SuperuserJson.Parse( text ) }, "org.map" )
			|| fixedAndLaunch[1]["MapName"].GetValue<string>() != "old" || !fixedAndLaunch[1]["UseMapFromLaunch"].GetValue<bool>() )
			failures.Add( "Invalid or ambiguous map request modified the scene." );
		if ( !SBGameMapTarget.Configure( one, "org.map" ) || fixedAndLaunch[0]["MapName"].GetValue<string>() != "sky"
			|| fixedAndLaunch[1]["MapName"].GetValue<string>() != "org.map" || fixedAndLaunch[1]["UseMapFromLaunch"].GetValue<bool>()
			|| SBGameMapTarget.Configure( one, "other.map" ) ) failures.Add( "Map selection must override only the launch loader." );
		return failures;
	}
}
