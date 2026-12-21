public static class SBKinematicsTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Trajectory( failures );
		MotionCalc( failures );
		VehicleCalc( failures );
		Boundaries( failures );
		return failures;
	}

	static SBValue P( string text ) => SBDataValue.Text( text );
	static SBValue N( double value ) => SBDataValue.Number( value );
	static SBValue I( long value ) => SBDataValue.Int( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );

	static List<SBValue> List( SBValue a, SBValue b, SBValue c, SBValue d, SBValue e, SBValue f, SBValue g )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		if ( e is not null ) args.Add( e );
		if ( f is not null ) args.Add( f );
		if ( g is not null ) args.Add( g );
		return args;
	}

	static void Check( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null, SBValue g = null )
	{
		var actual = SBKinematics.Call( name, List( a, b, c, d, e, f, g ) );
		if ( actual.Kind == expected.Kind )
		{
			if ( actual.Text == expected.Text ) return;
			if ( expected.Kind == "number" && SuperuserArgumentParser.IsNumber( actual.Text )
				&& Math.Abs( SuperuserArgumentParser.ReadNumber( actual.Text ) - SuperuserArgumentParser.ReadNumber( expected.Text ) ) < 1e-8 )
				return;
		}
		failures.Add( name + ": expected " + expected.Kind + " " + expected.Text + ", got " + actual.Kind + " " + actual.Text );
	}

	static void Reject( List<string> failures, string name, string reason, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null, SBValue g = null )
	{
		try { SBKinematics.Call( name, List( a, b, c, d, e, f, g ) ); failures.Add( name + " accepted invalid input: " + reason ); }
		catch ( Exception error ) { if ( !error.Message.Contains( reason ) ) failures.Add( name + ": " + error.Message ); }
	}

	static void Trajectory( List<string> f )
	{
		var zero = P( "0,0,0" );
		Check( f, "trajectory.jump_velocity", P( "50,0,100" ), zero, P( "100,0,0" ), N( 50 ), N( 100 ) );
		Check( f, "trajectory.jump_velocity", zero, zero, zero, N( 0 ), N( 100 ) );
		Check( f, "trajectory.flight_time", N( 2 ), zero, P( "100,0,0" ), N( 50 ), N( 100 ) );
		Check( f, "trajectory.flight_time", N( 1.4472135955 ), zero, P( "0,0,40" ), N( 10 ), N( 100 ) );
		Check( f, "trajectory.apex_point", P( "20,0,60" ), P( "0,0,10" ), P( "20,0,100" ), N( 100 ) );
		Check( f, "trajectory.apex_point", P( "1,2,3" ), P( "1,2,3" ), P( "5,0,-10" ), N( 100 ) );
		Check( f, "trajectory.land_point", P( "24,0,0" ), zero, P( "30,0,40" ), N( 0 ), N( 100 ) );
		Check( f, "trajectory.land_point", P( "20,0,0" ), P( "0,0,20" ), P( "10,0,0" ), N( 0 ), N( 10 ) );
		Check( f, "trajectory.land_point", P( "" ), zero, P( "10,0,10" ), N( 20 ), N( 10 ) );
		Check( f, "trajectory.arc_lerp", P( "50,0,25" ), zero, P( "100,0,0" ), N( 25 ), N( 0.5 ) );
		Check( f, "trajectory.arc_lerp", P( "100,0,0" ), zero, P( "100,0,0" ), N( 25 ), N( 2 ) );
		Check( f, "trajectory.arc_points", P( "0,0,0;10,0,5;20,0,0" ), zero, P( "10,0,10" ), N( 10 ), N( 2 ), I( 3 ) );
		Check( f, "trajectory.bounce_point", P( "500,0,20" ), P( "0,0,20" ), P( "5,0,0" ), N( 0 ), N( 10 ), N( 1 ), N( 100 ) );
		Check( f, "trajectory.bounce_point", P( "25,0,0" ), P( "0,0,20" ), P( "5,0,0" ), N( 0 ), N( 10 ), N( 0 ), N( 5 ) );
		Check( f, "trajectory.bounce_point", P( "0,0,5" ), P( "0,0,20" ), zero, N( 0 ), N( 10 ), N( 0.5 ), N( 3 ) );

		var path = P( "0,0,0;10,0,0;10,10,0" );
		var square = P( "0,0,0;10,0,0;10,10,0;0,10,0" );
		Check( f, "trajectory.platform_pos", P( "10,10,0" ), path, N( 5 ), N( 5 ), P( "once" ) );
		Check( f, "trajectory.platform_pos", P( "10,5,0" ), path, N( 5 ), N( 5 ), P( "pingpong" ) );
		Check( f, "trajectory.platform_pos", P( "5,0,0" ), path, N( 5 ), N( 5 ), P( "loop" ) );
		Check( f, "trajectory.platform_pos", P( "0,5,0" ), square, N( 10 ), N( 3.5 ), P( "circuit" ) );
		Check( f, "trajectory.platform_dir", P( "1,0,0" ), P( "0,0,0;10,0,0" ), N( 5 ), N( 1 ), P( "once" ) );
		Check( f, "trajectory.platform_dir", P( "" ), P( "0,0,0;10,0,0" ), N( 5 ), N( 2 ), P( "once" ) );
		Check( f, "trajectory.platform_dir", P( "-1,0,0" ), P( "0,0,0;10,0,0" ), N( 5 ), N( 3 ), P( "pingpong" ) );
		Check( f, "trajectory.platform_cycle", N( 8 ), path, N( 5 ), P( "pingpong" ) );
		Check( f, "trajectory.platform_cycle", N( 6 ), P( "0,0,0;3,0,0;3,4,0" ), N( 2 ), P( "circuit" ) );
		Check( f, "trajectory.platform_dwell", zero, P( "0,0,0;10,0,0" ), N( 5 ), N( 2 ), N( 1 ), B( true ) );
		Check( f, "trajectory.platform_dwell", P( "5,0,0" ), P( "0,0,0;10,0,0" ), N( 5 ), N( 2 ), N( 3 ), B( true ) );
		Check( f, "trajectory.platform_dwell", P( "10,0,0" ), P( "0,0,0;10,0,0" ), N( 5 ), N( 2 ), N( 5 ), B( true ) );
		Check( f, "trajectory.platform_dwell", P( "5,0,0" ), P( "0,0,0;10,0,0" ), N( 5 ), N( 2 ), N( 7 ), B( true ) );

		Check( f, "trajectory.ease_point", P( "25,0,0" ), zero, P( "100,0,0" ), N( 0.5 ), P( "quad" ), P( "in" ) );
		Check( f, "trajectory.ease_point", P( "50,0,0" ), zero, P( "100,0,0" ), N( 0.5 ), P( "linear" ), P( "out" ) );
		Check( f, "trajectory.ease_point", P( "50,0,0" ), zero, P( "100,0,0" ), N( 0.5 ), P( "smootherstep" ), P( "inOut" ) );
		Check( f, "trajectory.damp_point", P( "6,12,0" ), zero, P( "8,16,0" ), N( 0.5 ), N( 1 ) );
		Check( f, "trajectory.spring_point", P( "0.74,0,0" ), P( "1,0,0" ), zero, zero, N( 0.159154943092 ), N( 1 ) );
		Check( f, "trajectory.pendulum_point", P( "50,0,100" ), P( "0,0,100" ), N( 50 ), N( 90 ), N( 4 ), N( 0 ) );
		Check( f, "trajectory.pendulum_point", P( "0,0,50" ), P( "0,0,100" ), N( 50 ), N( 90 ), N( 4 ), N( 1 ) );
		Check( f, "trajectory.orbit_point", P( "10,25,32" ), P( "10,20,30" ), N( 5 ), N( 2 ), N( 90 ), N( 1 ), N( 0 ) );
		Check( f, "trajectory.hermite_point", P( "5,0,0" ), zero, P( "10,0,0" ), P( "10,0,0" ), P( "10,0,0" ), N( 1 ), N( 0.5 ) );
	}

	static void MotionCalc( List<string> f )
	{
		var zero = P( "0,0,0" );
		Check( f, "motioncalc.ground_accel", P( "100,0,0" ), zero, P( "1,0,0" ), N( 200 ), N( 10 ), N( 0.05 ) );
		Check( f, "motioncalc.air_accel", P( "300,30,0" ), P( "300,0,0" ), P( "0,1,0" ), N( 200 ), N( 10 ), N( 0.015 ) );
		Check( f, "motioncalc.friction", P( "120,0,0" ), P( "200,0,0" ), N( 8 ), N( 100 ), N( 0.05 ) );
		Check( f, "motioncalc.friction", P( "10,0,0" ), P( "50,0,0" ), N( 8 ), N( 100 ), N( 0.05 ) );
		Check( f, "motioncalc.wish_dir", P( "1,0,0" ), N( 0 ), N( 1 ), N( 0 ) );
		Check( f, "motioncalc.wish_dir", P( "0,-1,0" ), N( 0 ), N( 0 ), N( 1 ) );
		Check( f, "motioncalc.wish_dir", zero, N( 45 ), N( 0 ), N( 0 ) );
		Check( f, "motioncalc.slide_velocity", P( "10,0,0" ), P( "10,0,-10" ), P( "0,0,1" ), N( 1 ) );
		Check( f, "motioncalc.slide_velocity", P( "10,0,10" ), P( "10,0,10" ), P( "0,0,1" ), N( 1.5 ) );
		Check( f, "motioncalc.slide_velocity", P( "0,0,5" ), P( "0,0,-10" ), P( "0,0,1" ), N( 1.5 ) );
		Check( f, "motioncalc.slope_angle", N( 0 ), P( "0,0,1" ) );
		Check( f, "motioncalc.slope_angle", N( 90 ), P( "1,0,0" ) );
		Check( f, "motioncalc.walkable", B( true ), P( "0.7,0,0.72" ) );
		Check( f, "motioncalc.walkable", B( false ), P( "0.8,0,0.6" ) );
		Check( f, "motioncalc.jump_range", N( 100 ), N( 200 ), N( 200 ), N( 800 ), N( 0 ) );
		Check( f, "motioncalc.jump_range", N( -1 ), N( 200 ), N( 200 ), N( 800 ), N( 100 ) );
		Check( f, "motioncalc.move_cap", N( 400 ), N( 200 ), N( 400 ), N( 0.3 ), B( true ), B( false ) );
		Check( f, "motioncalc.move_cap", N( 60 ), N( 200 ), N( 400 ), N( 0.3 ), B( true ), B( true ) );
		Check( f, "motioncalc.gravity_scale", N( 600 ), N( 600 ), N( 1 ), N( 50 ), N( 2 ) );
		Check( f, "motioncalc.gravity_scale", N( 1200 ), N( 600 ), N( 1 ), N( -50 ), N( 2 ) );
		Check( f, "motioncalc.buoyancy", N( 600 ), N( 1 ), N( 1000 ), N( 500 ), N( 600 ) );
		Check( f, "motioncalc.buoyancy", N( 0 ), N( 0.5 ), N( 1000 ), N( 500 ), N( 600 ) );
		Check( f, "motioncalc.water_drag", P( "50,0,0" ), P( "100,0,0" ), N( 0.69314718056 ), N( 1 ) );
		Check( f, "motioncalc.ladder_velocity", P( "0,0,200" ), N( 1 ), N( 0 ), N( 200 ), P( "1,0,0" ) );
		Check( f, "motioncalc.ladder_velocity", P( "0,200,0" ), N( 0 ), N( 1 ), N( 200 ), P( "1,0,0" ) );
		Check( f, "motioncalc.noclip_velocity", P( "300,-400,0" ), P( "1,0,0" ), P( "0,-1,0" ), P( "0,0,1" ), N( 3 ), N( 4 ), N( 0 ), N( 500 ) );
		Check( f, "motioncalc.coyote_ready", B( true ), N( 0.1 ), N( 0.15 ), N( 0.05 ), N( 0.1 ) );
		Check( f, "motioncalc.coyote_ready", B( false ), N( 0.2 ), N( 0.15 ), N( 0.05 ), N( 0.1 ) );
		Check( f, "motioncalc.optimal_strafe", N( 90 ), N( 300 ), N( 200 ), N( 10 ), N( 0.015 ) );
		Check( f, "motioncalc.optimal_strafe", N( 0 ), N( 10 ), N( 200 ), N( 10 ), N( 0.005 ), N( 30 ) );
		Check( f, "motioncalc.bob_offset", N( 4 ), N( 200 ), N( 200 ), N( 0.25 ), N( 4 ), N( 1 ) );
	}

	static void VehicleCalc( List<string> f )
	{
		Check( f, "vehiclecalc.ackermann_inner", N( 53.1301023542 ), N( 45 ), N( 100 ), N( 50 ) );
		Check( f, "vehiclecalc.ackermann_outer", N( 38.6598082541 ), N( 45 ), N( 100 ), N( 50 ) );
		Check( f, "vehiclecalc.turn_radius", N( 100 ), N( 100 ), N( 45 ) );
		Check( f, "vehiclecalc.turn_rate", N( 57.2957795131 ), N( 100 ), N( 100 ), N( 45 ) );
		Check( f, "vehiclecalc.speed_steer", N( 12 ), N( 0.5 ), N( 500 ), N( 40 ), N( 1000 ), N( 0.2 ) );
		Check( f, "vehiclecalc.wheel_rpm", N( 30 ), N( 31.4159265359 ), N( 10 ) );
		Check( f, "vehiclecalc.wheel_spin", N( 80 ), N( 350 ), N( 31.4159265359 ), N( 10 ), N( 0.5 ) );
		Check( f, "vehiclecalc.slip_angle", N( 45 ), N( 100 ), N( 100 ) );
		Check( f, "vehiclecalc.slip_angle", N( 0 ), N( 0 ), N( 0 ) );
		Check( f, "vehiclecalc.slip_ratio", N( 0.333333333333 ), N( 150 ), N( 100 ) );
		Check( f, "vehiclecalc.slip_ratio", N( -0.5 ), N( 50 ), N( 100 ) );
		Check( f, "vehiclecalc.grip_curve", N( 1 ), N( 10 ), N( 10 ), N( 0.5 ) );
		Check( f, "vehiclecalc.grip_curve", N( 0.5 ), N( 90 ), N( 10 ), N( 0.5 ) );
		Check( f, "vehiclecalc.suspension_force", N( 600 ), N( 20 ), N( 15 ), N( 16 ), N( 100 ), N( 10 ), N( 0.1 ) );
		Check( f, "vehiclecalc.suspension_force", N( 0 ), N( 20 ), N( 25 ), N( 20 ), N( 100 ), N( 10 ), N( 0.1 ) );
		Check( f, "vehiclecalc.axle_load", N( 600 ), N( 1000 ), N( 0.5 ), N( 0.5 ), N( 20 ), N( 100 ) );
		Check( f, "vehiclecalc.engine_rpm", N( 6000 ), N( 500 ), N( 3 ), N( 4 ), N( 800 ), N( 7000 ) );
		Check( f, "vehiclecalc.engine_rpm", N( 800 ), N( 0 ), N( 3 ), N( 4 ), N( 800 ), N( 7000 ) );
		Check( f, "vehiclecalc.auto_gear", I( 3 ), N( 6500 ), I( 2 ), I( 5 ), N( 6000 ), N( 2500 ) );
		Check( f, "vehiclecalc.auto_gear", I( 1 ), N( 2000 ), I( 2 ), I( 5 ), N( 6000 ), N( 2500 ) );
		Check( f, "vehiclecalc.torque_factor", N( 0.4 ), N( 1000 ), N( 1000 ), N( 5000 ), N( 7000 ), N( 0.4 ) );
		Check( f, "vehiclecalc.torque_factor", N( 1 ), N( 5000 ), N( 1000 ), N( 5000 ), N( 7000 ), N( 0.4 ) );
		Check( f, "vehiclecalc.torque_factor", N( 0 ), N( 7000 ), N( 1000 ), N( 5000 ), N( 7000 ), N( 0.4 ) );
		Check( f, "vehiclecalc.drag_step", N( 80 ), N( 100 ), N( 10 ), N( 0.001 ), N( 1 ) );
		Check( f, "vehiclecalc.drag_step", N( 0 ), N( -5 ), N( 10 ), N( 0 ), N( 1 ) );
	}

	static void Boundaries( List<string> f )
	{
		var zero = P( "0,0,0" );
		Reject( f, "trajectory.jump_velocity", "clearance", zero, P( "10,0,0" ), N( 0 ), N( 100 ) );
		Reject( f, "trajectory.apex_point", "positive", zero, zero, N( 0 ) );
		Reject( f, "trajectory.arc_points", "32", zero, zero, N( 10 ), N( 1 ), I( 33 ) );
		Reject( f, "trajectory.arc_points", "integer", zero, zero, N( 10 ), N( 1 ), N( 2.5 ) );
		Reject( f, "trajectory.bounce_point", "floor_z", P( "0,0,-1" ), zero, N( 0 ), N( 10 ), N( 0.5 ), N( 1 ) );
		Reject( f, "trajectory.platform_pos", "mode", P( "0,0,0;10,0,0" ), N( 5 ), N( 1 ), P( "warp" ) );
		Reject( f, "trajectory.platform_pos", "draft", P( "box:0,0,0;1,1,1" ), N( 5 ), N( 1 ), P( "once" ) );
		Reject( f, "trajectory.ease_point", "curve", zero, P( "1,0,0" ), N( 0.5 ), P( "elastic" ), P( "in" ) );
		Reject( f, "trajectory.pendulum_point", "amplitude", zero, N( 10 ), N( 95 ), N( 2 ), N( 0 ) );
		Reject( f, "motioncalc.slide_velocity", "nonzero", zero, zero );
		Reject( f, "motioncalc.walkable", "Max slope", P( "0,0,1" ), N( 90 ) );
		Reject( f, "motioncalc.ladder_velocity", "Ladder normal", N( 1 ), N( 0 ), N( 100 ), P( "0,0,1" ) );
		Reject( f, "vehiclecalc.turn_radius", "Steer angle", N( 100 ), N( 0 ) );
		Reject( f, "vehiclecalc.turn_radius", "range", N( 1e15 ), N( 0.01 ) );
		Reject( f, "vehiclecalc.auto_gear", "max_gear", N( 3000 ), I( 1 ), I( 13 ), N( 5000 ), N( 2000 ) );
		Reject( f, "vehiclecalc.torque_factor", "peak_rpm", N( 2000 ), N( 3000 ), N( 3000 ), N( 5000 ) );
		foreach ( var text in new[] { "NaN", "Infinity", "1e20", "1000000000000001" } )
		{
			try
			{
				SBKinematics.Call( "vehiclecalc.wheel_rpm", new List<SBValue> { new SBValue( "number", text ), N( 10 ) } );
				f.Add( "Accepted invalid number: " + text );
			}
			catch ( Exception e )
			{
				if ( !e.Message.Contains( "number" ) && !e.Message.Contains( "range" ) ) f.Add( e.Message );
			}
		}
	}
}
