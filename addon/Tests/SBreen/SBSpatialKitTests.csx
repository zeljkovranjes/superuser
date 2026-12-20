public static class SBSpatialKitTests
{
	static SBValue P( string text ) => SBDataValue.Text( text );
	static SBValue N( double value ) => SBDataValue.Number( value );
	static SBValue I( int value ) => SBDataValue.Int( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );

	static void Check( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		if ( e is not null ) args.Add( e );
		var actual = SBSpatialKit.Call( name, args );
		if ( actual.Kind != expected.Kind || actual.Text != expected.Text ) failures.Add( name + ": expected " + expected.Kind + " " + expected.Text + ", got " + actual.Kind + " " + actual.Text );
	}

	static void Reject( List<string> failures, string name, string reason, SBValue a, SBValue b = null )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		try { SBSpatialKit.Call( name, args ); failures.Add( name + " accepted invalid input: " + a.Text ); }
		catch ( Exception error ) { if ( !error.Message.Contains( reason ) ) failures.Add( name + ": " + error.Message ); }
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var zero = P( "0,0,0" );
		var x = P( "1,0,0" );
		var y = P( "0,1,0" );
		var z = P( "0,0,1" );
		var xy = P( "3,4,0" );
		var xyz = P( "3,4,12" );
		var miss = P( "" );
		Check( failures, "vec2.flatten", xy, xyz );
		Check( failures, "vec2.polar", P( "0,-4,0" ), N( -90 ), N( 4 ) );
		Check( failures, "vec2.heading", N( 45 ), P( "1,1,-5" ) );
		Check( failures, "vec2.rotate", P( "-4,3,0" ), xyz, N( 90 ) );
		Check( failures, "vec2.distance", N( 5 ), xyz, zero );
		Check( failures, "vec2.direction", P( "0.6,0.8,0" ), z, xyz );
		Check( failures, "vec2.signed_angle", N( -90 ), y, x );
		Check( failures, "vec2.side", I( -1 ), zero, y, x );
		Check( failures, "vec2.segment_hit", P( "1,1,0" ), zero, P( "2,2,8" ), P( "0,2,1" ), P( "2,0,9" ) );
		Check( failures, "vec2.segment_hit", miss, zero, x, y, P( "1,1,0" ) );

		Check( failures, "vec3.add", P( "3,4,1" ), xy, z );
		Check( failures, "vec3.sub", P( "0,0,12" ), xyz, xy );
		Check( failures, "vec3.scale", P( "-6,-8,0" ), xy, N( -2 ) );
		Check( failures, "vec3.multiply", P( "9,16,0" ), xyz, xy );
		Check( failures, "vec3.dot", N( 25 ), xyz, xy );
		Check( failures, "vec3.cross", z, x, y );
		Check( failures, "vec3.length_squared", N( 169 ), xyz );
		Check( failures, "vec3.distance_squared", N( 144 ), xyz, xy );
		Check( failures, "vec3.normalized", P( "0.6,0.8,0" ), xy );
		Check( failures, "vec3.normalized", miss, zero );
		Check( failures, "vec3.direction", x, P( "-99999.99,0,0" ), P( "99999.99,0,0" ) );
		Check( failures, "vec3.with_length", P( "6,8,0" ), xy, N( 10 ) );
		Check( failures, "vec3.clamp_length", P( "1.5,2,0" ), xy, N( 2.5 ) );
		Check( failures, "vec3.lerp", P( "3,4,6" ), xy, xyz, N( 0.5 ) );
		Check( failures, "vec3.approach", P( "3,4,2" ), xy, xyz, N( 2 ) );
		Check( failures, "vec3.approach", xyz, xyz, xyz, N( 0 ) );
		Check( failures, "vec3.angle", N( 90 ), xy, z );
		Check( failures, "vec3.project", P( "0,0,12" ), xyz, P( "0,0,3" ) );
		Check( failures, "vec3.reject", xy, xyz, z );
		Check( failures, "vec3.reflect", P( "3,4,-12" ), xyz, z );
		Check( failures, "vec3.rotate_axis", z, y, x, N( 90 ) );
		Check( failures, "vec3.snap", P( "5,5,10" ), xyz, N( 5 ) );
		Check( failures, "vec3.closest_on_line", P( "3,0,0" ), xyz, zero, x );
		Check( failures, "vec3.closest_on_segment", x, xyz, zero, x );
		Check( failures, "vec3.closest_on_segment", y, xyz, y, y );
		Check( failures, "vec3.plane_distance", N( -1 ), xy, z, z );
		Check( failures, "vec3.project_plane", P( "3,4,1" ), xyz, z, z );
		Check( failures, "vec3.ray_plane", P( "3,4,1" ), xy, z, z, z );
		Check( failures, "vec3.ray_plane", miss, xyz, z, z, z );
		Check( failures, "vec3.ray_plane", miss, xy, x, z, z );
		Check( failures, "vec3.triangle_normal", z, zero, x, y );
		Check( failures, "vec3.triangle_normal", miss, zero, P( "0.1,0.3,0" ), P( "0.3,0.9,0" ) );
		Check( failures, "vec3.barycentric", P( "0.25,0.5,0.25" ), P( "0.5,0.25,-3" ), zero, x, y );
		Check( failures, "vec3.ray_triangle", P( "0.1,0.2,0" ), P( "0.1,0.2,-1" ), z, zero, x, y );
		Check( failures, "vec3.ray_triangle", miss, P( "1,1,-1" ), z, zero, x, y );
		Check( failures, "vec3.trajectory", P( "6,8,-19" ), z, xy, P( "0,0,-10" ), N( 2 ) );
		Check( failures, "vec3.intercept_time", N( 2 ), zero, P( "4,0,0" ), x, N( 3 ) );
		Check( failures, "vec3.intercept_time", N( -1 ), zero, x, x, N( 1 ) );
		Check( failures, "vec3.intercept_time", N( 0.5 ), zero, x, P( "-1,0,0" ), N( 1 ) );
		Check( failures, "vec3.closest_time", N( 3 ), zero, x, xy, zero );

		var yaw = P( "0,90,0" );
		Check( failures, "angles.wrap", N( -180 ), N( 540 ) );
		Check( failures, "angles.delta", N( 20 ), N( 170 ), N( -170 ) );
		Check( failures, "angles.lerp", N( -180 ), N( 170 ), N( -170 ), N( 0.5 ) );
		Check( failures, "angles.approach", N( 175 ), N( 170 ), N( -170 ), N( 5 ) );
		Check( failures, "angles.look_at", P( "-90,0,0" ), xy, xyz );
		Check( failures, "angles.forward", y, yaw );
		Check( failures, "angles.left", z, P( "0,0,90" ) );
		Check( failures, "angles.up", x, P( "90,0,0" ) );
		Check( failures, "angles.in_cone", B( true ), yaw, zero, P( "1,1,0" ), N( 45 ) );
		Check( failures, "angles.in_cone", B( false ), yaw, zero, zero, N( 180 ) );
		Check( failures, "angles.compose", P( "30,90,20" ), yaw, P( "30,0,20" ) );
		Check( failures, "angles.relative", P( "30,0,20" ), yaw, P( "30,90,20" ) );
		Check( failures, "transform.rotate", P( "-4,3,12" ), yaw, xyz );
		Check( failures, "transform.unrotate", P( "4,-3,12" ), yaw, xyz );
		Check( failures, "transform.to_world", P( "-1,7,12" ), yaw, xy, xyz );
		Check( failures, "transform.to_local", xyz, yaw, xy, P( "-1,7,12" ) );

		var box = P( "box:0,0,0;2,2,2" );
		var middle = P( "1,1,1" );
		var sphere = P( "sphere:1:0,0,0" );
		var prism = P( "prism:-1:1:0,0,0;3,0,0;0,4,0" );
		Check( failures, "bounds.from_center", box, middle, middle );
		Check( failures, "bounds.center", P( "1.5,2,0" ), prism );
		Check( failures, "bounds.size", P( "2,2,2" ), sphere );
		Check( failures, "bounds.enclosing", P( "box:0,0,-1;3,4,1" ), prism );
		Check( failures, "bounds.corners", P( "0,0,0;2,0,0;2,2,0;0,2,0;0,0,2;2,0,2;2,2,2;0,2,2" ), box );
		Check( failures, "bounds.bounding_sphere", P( "sphere:1.74:1,1,1" ), box );
		Check( failures, "bounds.expand", P( "box:-1,-1,-1;3,3,3" ), box, N( 1 ) );
		Check( failures, "bounds.expand", miss, box, N( -2 ) );
		Check( failures, "bounds.translate", P( "prism:0:2:1,1,1;4,1,1;1,5,1" ), prism, middle );
		Check( failures, "bounds.union", P( "box:-1,-1,-1;2,2,2" ), box, sphere );
		Check( failures, "bounds.intersection", P( "box:1,1,1;2,2,2" ), box, P( "box:1,1,1;3,3,3" ) );
		Check( failures, "bounds.intersection", miss, box, P( "box:2,0,0;3,1,1" ) );
		Check( failures, "bounds.overlaps", B( true ), box, P( "sphere:1:3,1,1" ) );
		Check( failures, "bounds.overlaps", B( false ), P( "sphere:1:3,3,1" ), box );
		Check( failures, "bounds.overlaps", B( true ), P( "sphere:0.1:0.3,0,0" ), P( "sphere:0.2:0,0,0" ) );
		Check( failures, "bounds.signed_distance", N( -1 ), box, middle );
		Check( failures, "bounds.closest", P( "0.6,0.8,0" ), sphere, xy );
		Check( failures, "bounds.segment_hit", P( "2,1,1" ), box, P( "4,1,1" ), middle );
		Check( failures, "bounds.segment_hit", y, sphere, P( "-2,1,0" ), P( "2,1,0" ) );
		Check( failures, "bounds.segment_hit", miss, sphere, xy, xy );
		Check( failures, "bounds.volume", N( 12 ), prism );
		Check( failures, "bounds.surface_area", N( 36 ), prism );

		var path = P( "0,0,0;3,0,0;3,4,0" );
		var footprint = P( "0,0,0;3,0,5;0,4,0" );
		var target = P( "4,2,0" );
		Check( failures, "path3.length", N( 7 ), path );
		Check( failures, "path3.ascent", N( 5 ), footprint );
		Check( failures, "path3.sample", P( "3,0.5,0" ), path, N( 0.5 ) );
		Check( failures, "path3.point_at", P( "3,2,0" ), path, N( 5 ) );
		Check( failures, "path3.tangent", y, path, N( 0.5 ) );
		Check( failures, "path3.tangent", x, P( "0,0,0;0,0,0;1,0,0" ), N( 0 ) );
		Check( failures, "path3.tangent", miss, zero, N( 1 ) );
		Check( failures, "path3.resample", P( "0,0,0;3,0.5,0;3,4,0" ), path, I( 3 ) );
		Check( failures, "path3.resample", P( "0,0,0;0,0,0;0,0,0" ), zero, I( 3 ) );
		Check( failures, "path3.nearest_index", I( 1 ), path, target );
		Check( failures, "path3.nearest_index", I( 0 ), P( "0.1,0,0;0.3,0,0" ), P( "0.2,0,0" ) );
		Check( failures, "path3.closest", P( "3,2,0" ), path, target );
		Check( failures, "path3.distance", N( 1 ), path, target );
		Check( failures, "path3.progress", N( 5.0 / 7.0 ), path, target );
		Check( failures, "path3.look_ahead", P( "2,0,0" ), path, target, N( -3 ) );
		Check( failures, "path3.reverse", P( "3,4,0;3,0,0;0,0,0" ), path );
		Check( failures, "path3.bezier", P( "2.25,1,0" ), path, N( 0.5 ) );
		Check( failures, "path3.catmull_rom", P( "1.5,-0.25,0" ), path, N( 0.25 ) );
		Check( failures, "path3.area", N( 6 ), footprint );
		Check( failures, "path3.perimeter", N( 12 ), footprint );
		Check( failures, "path3.winding", I( -1 ), P( "0,4,0;3,0,0;0,0,0" ) );
		Check( failures, "path3.convex", B( false ), P( "0,0,0;4,0,0;4,4,0;2,1,0;0,4,0" ) );
		Check( failures, "path3.centroid", P( "1,1.33,0" ), footprint );

		Reject( failures, "vec3.scale", "number", x, new SBValue( "number", "NaN" ) );
		Reject( failures, "angles.wrap", "number", new SBValue( "number", "Infinity" ) );
		Reject( failures, "angles.wrap", "range", new SBValue( "number", "1000000000000001" ) );
		Reject( failures, "vec3.normalized", "space point", P( "1,NaN,0" ) );
		Reject( failures, "vec3.angle", "nonzero", x, zero );
		Reject( failures, "vec2.polar", "nonnegative", N( 0 ), N( -1 ) );
		Check( failures, "vec3.add", miss, P( "99999.99,0,0" ), x );
		Check( failures, "vec3.scale", miss, xy, N( 1e15 ) );
		Reject( failures, "bounds.volume", "range", P( "sphere:99999.99:0,0,0" ) );
		Reject( failures, "bounds.overlaps", "box or sphere", prism, box );
		Reject( failures, "path3.area", "polygon", P( "0,0,0;1,1,0;0,1,0;1,0,0" ) );
		Reject( failures, "path3.resample", "32", path, SBDataValue.Int( 4294967299L ) );
		Reject( failures, "path3.resample", "32", path, I( 33 ) );
		var full = "0,0,0";
		for ( var i = 1; i < 32; i++ ) full += ";" + SBGeometry.Point( i, 0, 0 );
		Check( failures, "path3.resample", P( full ), P( "0,0,0;31,0,0" ), I( 32 ) );
		Reject( failures, "path3.length", "32", P( full + ";32,0,0" ) );
		return failures;
	}
}
