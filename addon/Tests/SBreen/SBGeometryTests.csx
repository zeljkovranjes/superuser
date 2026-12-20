public static class SBGeometryTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Draft( failures );
		Volumes( failures );
		Polygon( failures );
		Capacity( failures );
		Assets( failures );
		return failures;
	}

	static void Draft( List<string> failures )
	{
		var a = SBGeometry.Point( -0.004, 3.099, -99999.99 );
		var b = SBGeometry.Point( 0.01, -0.09, 99999.99 );
		if ( a != "0,3.1,-99999.99" || b != "0.01,-0.09,99999.99" || SBGeometry.Single( b ).At( 0 ) != b ) failures.Add( "Point quantization is not canonical." );
		if ( SBGeometry.Point( SuperuserArgumentParser.MaximumMagnitude, 0, 0 ) != "" || SBGeometry.Point( 0, -100000, 0 ) != "" ) failures.Add( "Outside-world points must not be clamped into a zone." );
		foreach ( var bad in new[] { "", "0,0", "0,0,", "0,0,0,1", " 0,0,0", "-0,0,0", "00,0,0", "+1,0,0", "0,0,NaN", "0,0,1e2", "0,0,0.0", "0,0,1.20", "0,0,0.123", "0,0,.3", "0,0,0;", "0,0,100000", "0,0,0\0", new string( '1', 1024 ) } )
			if ( SBGeometry.Decode( bad ) is not null ) failures.Add( "Malformed point accepted: " + bad );
		var draft = SBGeometry.Append( SBGeometry.Append( "", a ), b );
		var three = SBGeometry.Append( draft, "0,0,0" );
		if ( draft != a + ";" + b || SBGeometry.Append( draft, "" ) != draft || SBGeometry.Append( draft, draft ) != draft
			|| SBGeometry.Single( draft ) is not null || SBGeometry.Valid( draft ) || SBGeometry.Remove( three, 1 ) != a + ";0,0,0"
			|| SBGeometry.Remove( three, 2 ) != draft || SBGeometry.Remove( draft, 0 ) != b || SBGeometry.Remove( a, 0 ) != "" ) failures.Add( "Picking, missing or undoing lost the wrong point." );
		var args = new List<SBValue> { new SBValue( "string", draft ), new SBValue( "int", "4294967296" ) };
		if ( SBSpaceValues.Call( "space.remove", args ).Text != draft || SBSpaceValues.Call( "space.at", args ).Text != "" ) failures.Add( "A large point index wrapped to zero." );
		if ( SBGeometry.Distance( "0,0,0", "3,4,12" ) != 13 || SBGeometry.Distance( a, "" ) != -1 ) failures.Add( "Distance must use all axes and distinguish an aim miss." );
	}

	static void Volumes( List<string> failures )
	{
		var box = SBGeometry.Box( "5,-1,8", "-5,1,-8" );
		if ( box != "box:-5,-1,-8;5,1,8" || !SBGeometry.Contains( box, "5,-1,-8" ) || SBGeometry.Contains( box, "0,0,8.01" )
			|| SBGeometry.Box( "1,1,1", "1,2,2" ) != "" || SBGeometry.Contains( box, "" ) ) failures.Add( "Box bounds, empty hit or corner order incorrect." );
		var sphere = SBGeometry.Sphere( "-90000.01,0,1", 5 );
		if ( !SBGeometry.Contains( sphere, "-89997.01,0,5" ) || SBGeometry.Contains( sphere, "-89997.01,0,5.01" )
			|| SBGeometry.Sphere( "0,0,0", 0.004 ) != "" || SBGeometry.Sphere( "", 5 ) != "" ) failures.Add( "Sphere boundary or radius incorrect." );
		foreach ( var bad in new[] { "", "0,0,0", "box:0,0,0", "box:1,1,1;-1,-1,-1", "box:0,0,0;0,1,1", "sphere:0:0,0,0", "sphere:-1:0,0,0", "sphere:1:0,0,0;1,1,1", "prism:1:1:0,0,0;1,0,0;0,1,0", "prism:-1:1:0,0,0;1,0,0", "prism:-1:1:0,0,0;1,0,0;0,1,0;", "other:0,0,0" } )
			if ( SBGeometry.Valid( bad ) || SBGeometry.Contains( bad, "0,0,0" ) ) failures.Add( "Malformed stored shape matched: " + bad );
	}

	static void Polygon( List<string> failures )
	{
		var points = "0,0,12;8,0,-10;8,8,0;4,4,1;0,8,0";
		var prism = SBGeometry.Prism( points, -1.5, 5.25 );
		var reversed = SBGeometry.Prism( "0,8,0;4,4,1;8,8,0;8,0,-10;0,0,12", -1.5, 5.25 );
		foreach ( var shape in new[] { prism, reversed } )
		{
			foreach ( var hit in new[] { "4,1,0", "1,6,0", "7,6,0", "0,8,5.25", "4,4,-1.5", "5.03,5.03,1", "0,4,1", "4,0,0" } )
				if ( !SBGeometry.Contains( shape, hit ) ) failures.Add( "Concave interior, edge or cap missed: " + hit );
			foreach ( var miss in new[] { "4,4.01,0", "5.03,5.04,1", "1,1,-1.51", "4,4,5.26", "8.01,0,0", "4,8,0" } )
				if ( SBGeometry.Contains( shape, miss ) ) failures.Add( "Concave notch, exterior or height matched: " + miss );
		}
		foreach ( var bad in new[] { "0,0,0;1,1,1;2,2,2", "0,0,0;3,0,0;1,0,0;0,5,0", "0,0,0;3,0,0;3,0,2;1,1,0", "0,0,0;2,2,0;0,2,0;2,0,0", "0,0,0;4,0,0;3,2,0;2,0,1;1,2,0", "0,0,0;3,0,0;0,3,0;0,0,2" } )
			if ( SBGeometry.Prism( bad, 0, 1 ) != "" || SBGeometry.Contains( "prism:0:1:" + bad, "0,0,0" ) ) failures.Add( "Degenerate or self-intersecting footprint accepted: " + bad );
		if ( SBGeometry.Prism( points, 1, 0 ) != "" || SBGeometry.Prism( points, 1, 1.004 ) != "" ) failures.Add( "Inverted or quantized-flat prism accepted." );
		var args = new List<SBValue> { new SBValue( "string", prism ) };
		if ( SBSpaceValues.Call( "space.points", args ).Text != points || SBSpaceValues.Call( "space.floor", args ).Text != "-1.5" || SBSpaceValues.Call( "space.ceiling", args ).Text != "5.25" ) failures.Add( "Editing a saved prism lost original heights or point order." );
	}

	static void Capacity( List<string> failures )
	{
		var points = "";
		for ( var edge = 0; edge < 4; edge++ )
		{
			for ( var step = 0; step < 8; step++ )
			{
				var x = edge == 0 ? step : edge == 1 ? 8 : edge == 2 ? 8 - step : 0;
				var y = edge == 0 ? 0 : edge == 1 ? step : edge == 2 ? 8 : 8 - step;
				points = SBGeometry.Append( points, SBGeometry.Point( -99999.99 + x, -99999.99 + y, -99999.99 ) );
			}
		}
		var shape = SBGeometry.Prism( points, -99999.99, -99991.99 );
		var saved = new JsonObject();
		saved["shape"] = JsonValue.Create( shape );
		var loaded = SuperuserJson.Text( SuperuserJson.Parse( saved.ToJsonString() ), "shape", 1024, "sBreen" );
		var geometry = SBGeometry.Decode( loaded );
		if ( geometry is null || geometry.Count != 32 || geometry.Kind != "prism" || !SBGeometry.Contains( loaded, "-99995,-99995,-99995" )
			|| SBGeometry.Append( points, "1,2,3" ) != points || SBGeometry.Decode( points + ";1,2,3" ) is not null ) failures.Add( "A full 32-point draft must round-trip through KV and reject a 33rd point." );
	}

	static void Assets( List<string> failures )
	{
		if ( SBSpaceValues.Asset( "Models\\Props\\Box.vmdl_c" ) != "models/props/box.vmdl" || SBSpaceValues.Asset( "demo.crate" ) != "demo.crate" ) failures.Add( "Spawn identifiers and resource paths must be comparable." );
		foreach ( var bad in new[] { "../outside.vmdl", "/absolute.vmdl", "x://example/path.vmdl", "unrelated payload", "models/a.vmdl?key=abc", "a\nb.vmdl", new string( 'x', 260 ) + ".vmdl" } )
			if ( SBSpaceValues.Asset( bad ) != "" ) failures.Add( "Non-asset event data escaped." );
	}
}
