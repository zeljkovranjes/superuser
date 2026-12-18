public static class SuperuserCombatTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var fights = new SuperuserCombat();
		var start = new Vector3( 10, 20, 30 );
		var end = new Vector3( 45, -12, 0 );
		fights.Hit( "a", "b", 1, 10, start, Vector3.Zero );
		fights.Hit( "c", "b", 2, 20, start, end );
		fights.Hit( "b", "a", 3, 0, end, start );
		fights.Hit( "b", "a", 5, 100, end, start );
		var line = fights.Finish( "b", "a", 5, end, start );
		if ( !line.Contains( "victim hit first at (10, 20, 30)" ) || !line.Contains( "both hit" ) || !line.Contains( "reply: 1 hit / 100 damage" )
			|| !line.Contains( "kill at (45, -12, 0)" ) ) failures.Add( "A retaliation kill must show who began it, the reply and both locations." );
		if ( fights.Finish( "b", "a", 6, start, end ) != "killed" ) failures.Add( "Combat crossed a respawn." );
		if ( !fights.Finish( "c", "b", 7, start, end ).Contains( "one-sided" ) ) failures.Add( "An unrelated death lost the original encounter." );
		fights.Hit( "a", "c", 8, 20, start, end );
		fights.Hit( "c", "a", 40, 90, end, start );
		if ( !fights.Finish( "c", "a", 40, end, start ).Contains( "killer hit first" ) ) failures.Add( "An expired encounter was counted as retaliation." );
		fights.Hit( "a", "c", 41, 15, start, end );
		fights.Forget( "a" );
		if ( fights.Finish( "a", "c", 42, start, end ) != "killed" ) failures.Add( "Combat crossed a disconnect." );
		return failures;
	}
}
