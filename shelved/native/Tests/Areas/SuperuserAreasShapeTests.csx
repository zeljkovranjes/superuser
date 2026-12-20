/// <summary>Box and polygon containment.</summary>
public static class SuperuserAreasShapeTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		if ( !SuperuserAreasShape.Box( 1, 1, 1, 0, 0, 0, 2, 2, 2 ) ) failures.Add( "inside box" );
		if ( SuperuserAreasShape.Box( 3, 1, 1, 0, 0, 0, 2, 2, 2 ) ) failures.Add( "outside box" );
		var xs = new List<float> { 0, 4, 4, 0 };
		var ys = new List<float> { 0, 0, 4, 4 };
		if ( !SuperuserAreasShape.Polygon( 2, 2, 1, 0, 2, xs, ys ) ) failures.Add( "inside polygon" );
		if ( SuperuserAreasShape.Polygon( 8, 2, 1, 0, 2, xs, ys ) ) failures.Add( "outside polygon" );
		var room = SuperuserAreaVolume.Parse( "room", "box 0 0 0 100 400 200 Hi" );
		room.Out( 90, 200, 48 );
		if ( !(room.OutX == 148 && room.OutY == 200 && !room.Contains( room.OutX, room.OutY, 10 )) ) failures.Add( "someone inside with nowhere to go back to leaves across the nearest side" );
		room.Out( 50, 5, 48 );
		if ( !(room.OutX == 50 && room.OutY == -48) ) failures.Add( "the nearest side may be the lower one" );
		var box = SuperuserAreaVolume.Parse( "lobby", "box -1 -2 -3 4 5 6 Please be nice" );
		var saved = SuperuserAreaVolume.Read( SuperuserJson.Parse( box.Write().ToJsonString() ) );
		if ( !saved.Contains( -1, 0, 6 ) || saved.Contains( -2, 0, 0 ) || saved.Message != "Please be nice" ) failures.Add( "box after restart" );
		var polygon = SuperuserAreaVolume.Parse( "court", "polygon -1.5 2 0,0 4,0 0,4 Welcome, everyone" );
		saved = SuperuserAreaVolume.Read( SuperuserJson.Parse( polygon.Write().ToJsonString() ) );
		if ( !saved.Contains( 1, 1, -1 ) || saved.Contains( 3, 3, 0 ) || saved.Contains( 1, 1, 3 ) || saved.Message != "Welcome, everyone" )
			failures.Add( "polygon bounds or message after restart" );
		foreach ( var invalid in new[] { "polygon 0 4 1,1 2,2 3,3", "box 1 0 0 0 1 1", "box 0 0 NaN 1 1 1" } )
		{
			try
			{
				SuperuserAreaVolume.Parse( "invalid", invalid );
				failures.Add( "accepted " + invalid );
			}
			catch ( Exception ) { }
		}
		return failures;
	}
}
