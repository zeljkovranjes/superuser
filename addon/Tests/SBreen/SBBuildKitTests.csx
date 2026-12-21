public static class SBBuildKitTests
{
	static SBValue T( string text ) => SBDataValue.Text( text );
	static SBValue I( long value ) => SBDataValue.Int( value );
	static SBValue N( double value ) => SBDataValue.Number( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );

	static SBValue Invoke( string name, SBValue a, SBValue b, SBValue c, SBValue d, SBValue e, SBValue f )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		if ( e is not null ) args.Add( e );
		if ( f is not null ) args.Add( f );
		return SBBuildKit.Call( name, args );
	}

	static void Check( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null )
	{
		try
		{
			var actual = Invoke( name, a, b, c, d, e, f );
			if ( actual.Kind != expected.Kind || actual.Text != expected.Text )
				failures.Add( name + ": expected " + expected.Kind + " " + expected.Text + ", got " + actual.Kind + " " + actual.Text );
		}
		catch ( Exception error ) { failures.Add( name + ": " + error.Message ); }
	}

	static void Reject( List<string> failures, string name, string reason, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null )
	{
		try
		{
			Invoke( name, a, b, c, d, e, f );
			failures.Add( name + " accepted invalid input: " + reason );
		}
		catch ( Exception error )
		{
			if ( !error.Message.Contains( reason ) ) failures.Add( name + " unexpected error: " + error.Message );
		}
	}

	public static List<string> Run()
	{
		var f = new List<string>();
		BuildTests( f );
		PropCalcTests( f );
		QuotaTests( f );
		return f;
	}

	static void BuildTests( List<string> f )
	{
		var box = T( "box:0,0,0;10,20,30" );
		var small = T( "box:0,0,0;2,2,2" );
		var target = T( "box:10,10,10;16,16,16" );

		Check( f, "build.axis_snap", T( "5,7.8,12.2" ), T( "3.4,7.8,12.2" ), T( "x" ), N( 5 ) );
		Check( f, "build.axis_snap", T( "3.4,7.8,12.5" ), T( "3.4,7.8,12.2" ), T( "Z" ), N( 2.5 ) );
		Reject( f, "build.axis_snap", "axis", T( "1,2,3" ), T( "w" ), N( 5 ) );
		Reject( f, "build.axis_snap", "0.01", T( "1,2,3" ), T( "x" ), N( 0.005 ) );

		Check( f, "build.grid_snap", T( "10,30,16" ), T( "13,27,19" ), N( 10 ), N( 8 ) );
		Check( f, "build.grid_snap", T( "11,32,19" ), T( "13,28,19" ), N( 10 ), N( 8 ), T( "1,2,3" ) );
		Reject( f, "build.grid_snap", "0.01", T( "1,2,3" ), N( 0 ), N( 8 ) );

		Check( f, "build.angle_snap", T( "0,45,-180" ), T( "14,44,-179" ), N( 45 ) );
		Check( f, "build.angle_snap", T( "0,-180,0" ), T( "0,179,0" ), N( 90 ) );
		Reject( f, "build.angle_snap", "positive", T( "0,0,0" ), N( 0 ) );
		Reject( f, "build.angle_snap", "180", T( "0,0,0" ), N( 181 ) );

		Check( f, "build.cardinal_yaw", N( 0 ), N( 44 ) );
		Check( f, "build.cardinal_yaw", N( 90 ), N( 46 ) );
		Check( f, "build.cardinal_yaw", N( -180 ), N( 540 ) );

		Check( f, "build.face_normal", T( "1,0,0" ), T( "front" ) );
		Check( f, "build.face_normal", T( "-1,0,0" ), T( "BACK" ) );
		Check( f, "build.face_normal", T( "0,1,0" ), T( "left" ) );
		Check( f, "build.face_normal", T( "0,-1,0" ), T( "-y" ) );
		Check( f, "build.face_normal", T( "0,0,1" ), T( "up" ) );
		Check( f, "build.face_normal", T( "0,0,-1" ), T( "down" ) );
		Reject( f, "build.face_normal", "face direction", T( "diagonal" ) );

		Check( f, "build.stack_offset", T( "0,0,30" ), box, T( "up" ) );
		Check( f, "build.stack_offset", T( "-12,0,0" ), box, T( "back" ), N( 2 ) );
		Check( f, "build.stack_offset", T( "0,15,0" ), box, T( "left" ), N( -5 ) );
		Check( f, "build.stack_offset", T( "" ), T( "box:0,0,0;60000,10,10" ), T( "front" ), N( 50000 ) );

		Check( f, "build.stack_next", box, box, T( "front" ), I( 0 ) );
		Check( f, "build.stack_next", T( "box:36,0,0;46,20,30" ), box, T( "front" ), I( 3 ), N( 2 ) );
		Reject( f, "build.stack_next", "0 to 32", box, T( "front" ), I( -1 ) );
		Reject( f, "build.stack_next", "0 to 32", box, T( "front" ), I( 33 ) );

		Check( f, "build.stack_relative", T( "0,12,0" ), T( "10,20,30" ), T( "0,90,0" ), T( "front" ), N( 2 ) );
		Check( f, "build.stack_relative", T( "20,0,0" ), T( "10,20,30" ), T( "0,90,0" ), T( "right" ) );
		Reject( f, "build.stack_relative", "negative", T( "-1,2,3" ), T( "0,0,0" ), T( "front" ) );

		Check( f, "build.nudge", T( "1,7,3" ), T( "1,2,3" ), T( "0,90,0" ), T( "front" ), N( 5 ) );
		Check( f, "build.nudge", T( "1,2,-1" ), T( "1,2,3" ), T( "0,0,0" ), T( "down" ), N( 4 ) );

		Check( f, "build.align_boxes", T( "box:10,0,0;12,2,2" ), small, target, T( "x" ), T( "min" ) );
		Check( f, "build.align_boxes", T( "box:14,0,0;16,2,2" ), small, target, T( "x" ), T( "max" ) );
		Check( f, "build.align_boxes", T( "box:12,0,0;14,2,2" ), small, target, T( "x" ), T( "center" ) );
		Check( f, "build.align_boxes", T( "box:7,0,0;9,2,2" ), small, target, T( "x" ), T( "before" ), N( 1 ) );
		Check( f, "build.align_boxes", T( "box:17,0,0;19,2,2" ), small, target, T( "x" ), T( "after" ), N( 1 ) );
		Reject( f, "build.align_boxes", "alignment mode", small, target, T( "x" ), T( "flush" ) );

		Check( f, "build.place_on_surface", T( "box:0,0,0;2,4,6" ) != null ? T( "10,20,34" ) : T( "" ), T( "box:0,0,0;2,4,6" ), T( "10,20,30" ), T( "0,0,5" ), N( 1 ) );
		Check( f, "build.place_on_surface", T( "1.32,1.76,0" ), T( "box:0,0,0;2,4,6" ), T( "0,0,0" ), T( "3,4,0" ) );
		Reject( f, "build.place_on_surface", "nonzero", small, T( "0,0,0" ), T( "0,0,0" ) );

		Check( f, "build.mirror_point", T( "-1,4,5" ), T( "3,4,5" ), T( "1,0,0" ), T( "x" ) );
		Check( f, "build.mirror_point", T( "3,6,5" ), T( "3,4,5" ), T( "0,5,0" ), T( "y" ) );

		Check( f, "build.mirror_angles", T( "0,-45,0" ), T( "0,45,0" ), T( "y" ) );
		Check( f, "build.mirror_angles", T( "0,135,0" ), T( "0,45,0" ), T( "x" ) );
		Check( f, "build.mirror_angles", T( "-30,180,0" ), T( "-30,0,0" ), T( "x" ) );

		Check( f, "build.pivot_rotate", T( "1,1,0" ), T( "2,0,0" ), T( "1,0,0" ), T( "0,90,0" ) );

		Check( f, "build.line_array", T( "0,0,0;2,0,1;4,0,2" ), T( "0,0,0" ), T( "2,0,1" ), I( 3 ) );
		Reject( f, "build.line_array", "1 to 32", T( "0,0,0" ), T( "1,0,0" ), I( 0 ) );
		Reject( f, "build.line_array", "1 to 32", T( "0,0,0" ), T( "1,0,0" ), I( 33 ) );

		Check( f, "build.ring_array", T( "2,0,5;0,2,5;-2,0,5;0,-2,5" ), T( "0,0,5" ), N( 2 ), I( 4 ) );
		Check( f, "build.ring_array", T( "2,0,0;0,2,0;-2,0,0" ), T( "0,0,0" ), N( 2 ), I( 3 ), N( 0 ), N( 180 ) );
		Reject( f, "build.ring_array", "positive", T( "0,0,0" ), N( 0 ), I( 4 ) );
		Reject( f, "build.ring_array", "360", T( "0,0,0" ), N( 2 ), I( 4 ), N( 0 ), N( 400 ) );

		Check( f, "build.grid_array", T( "1,1,0;3,1,0;1,4,0;3,4,0" ), T( "1,1,0" ), T( "2,0,0" ), T( "0,3,0" ), I( 2 ), I( 2 ) );
		Reject( f, "build.grid_array", "32", T( "0,0,0" ), T( "1,0,0" ), T( "0,1,0" ), I( 6 ), I( 6 ) );

		Check( f, "build.stair_array", T( "0,0,0;0,4,2;0,8,4" ), T( "0,0,0" ), T( "0,5,9" ), N( 4 ), N( 2 ), I( 3 ) );
		Reject( f, "build.stair_array", "nonzero XY", T( "0,0,0" ), T( "0,0,5" ), N( 4 ), N( 2 ), I( 3 ) );

		Check( f, "build.arch_array", T( "0,10,0;0,0,10;0,-10,0" ), T( "0,0,0" ), N( 0 ), N( 10 ), N( 0 ), N( 180 ), I( 3 ) );
		Reject( f, "build.arch_array", "360", T( "0,0,0" ), N( 0 ), N( 10 ), N( 0 ), N( 400 ), I( 3 ) );

		Check( f, "build.rebase_point", T( "7,12,14" ), T( "3,4,5" ), T( "1,1,1" ), T( "10,10,10" ), N( 90 ) );
		Check( f, "build.rebase_point", T( "12,13,14" ), T( "3,4,5" ), T( "1,1,1" ), T( "10,10,10" ) );
	}

	static void PropCalcTests( List<string> f )
	{
		Check( f, "propcalc.asset_clean", T( "models/props/wood_crate01a.vmdl" ), T( " Models\\Props\\Wood_Crate01a.VMDL_C " ) );
		Check( f, "propcalc.asset_clean", T( "" ), T( " \\Models\\Props\\Wood_Crate01a.VMDL_C " ) );
		Check( f, "propcalc.asset_clean", T( "facepunch.box" ), T( "Facepunch.Box" ) );
		Check( f, "propcalc.asset_clean", T( "crate.vmdl" ), T( "Crate.VMDL_C" ) );
		Check( f, "propcalc.asset_clean", T( "" ), T( "../secret.vmdl" ) );
		Check( f, "propcalc.asset_clean", T( "" ), T( "/abs/crate.vmdl" ) );
		Check( f, "propcalc.asset_clean", T( "" ), T( "https://example.com/crate.vmdl" ) );
		Check( f, "propcalc.asset_clean", T( "" ), T( "models/noext" ) );
		Check( f, "propcalc.asset_clean", T( "" ), T( "76561199000000001.vmdl" ) );

		Check( f, "propcalc.asset_name", T( "crate" ), T( "models/props/crate.vmdl_c" ) );
		Check( f, "propcalc.asset_name", T( "crate" ), T( "crate.vmdl" ) );
		Check( f, "propcalc.asset_name", T( "box" ), T( "facepunch.box" ) );
		Check( f, "propcalc.asset_name", T( "" ), T( "../bad.vmdl" ) );

		Check( f, "propcalc.asset_ext", T( "vmdl" ), T( "models/props/crate.vmdl_c" ) );
		Check( f, "propcalc.asset_ext", T( "vmdl" ), T( "crate.vmdl" ) );
		Check( f, "propcalc.asset_ext", T( "prefab" ), T( "prefabs/turret.prefab" ) );
		Check( f, "propcalc.asset_ext", T( "" ), T( "facepunch.box" ) );

		Check( f, "propcalc.asset_dir", T( "models/props" ), T( "models/props/crate.vmdl" ) );
		Check( f, "propcalc.asset_dir", T( "" ), T( "crate.vmdl" ) );
		Check( f, "propcalc.asset_dir", T( "" ), T( "facepunch.box" ) );

		Check( f, "propcalc.asset_kind", T( "model" ), T( "crate.vmdl_c" ) );
		Check( f, "propcalc.asset_kind", T( "prefab" ), T( "a/b.prefab" ) );
		Check( f, "propcalc.asset_kind", T( "entity" ), T( "a/b.sent" ) );
		Check( f, "propcalc.asset_kind", T( "package" ), T( "Facepunch.Box" ) );
		Check( f, "propcalc.asset_kind", T( "other" ), T( "materials/brick.vmat_c" ) );
		Check( f, "propcalc.asset_kind", T( "" ), T( "bad" ) );

		Check( f, "propcalc.asset_in_folder", B( true ), T( "models/props_c17/crate.vmdl_c" ), T( "models\\Props_C17\\" ) );
		Check( f, "propcalc.asset_in_folder", B( false ), T( "models/props_c17/crate.vmdl" ), T( "models/props" ) );
		Check( f, "propcalc.asset_in_folder", B( false ), T( "facepunch.box" ), T( "facepunch" ) );

		Check( f, "propcalc.asset_title", T( "Wood Crate 01a" ), T( "models/props/wood_crate-01a.vmdl_c" ) );
		Check( f, "propcalc.asset_title", T( "Metal Fence" ), T( "facepunch.metal_fence" ) );
		Check( f, "propcalc.asset_title", T( "" ), T( "models/___.vmdl" ) );

		Check( f, "propcalc.is_package", B( true ), T( "facepunch.box" ) );
		Check( f, "propcalc.is_package", B( false ), T( "Facepunch.Box" ) );
		Check( f, "propcalc.is_package", B( false ), T( "crate.vmdl" ) );
		Check( f, "propcalc.is_package", B( false ), T( "models/crate.vmdl" ) );

		Check( f, "propcalc.stack_count", I( 4 ), N( 100 ), N( 25 ) );
		Check( f, "propcalc.stack_count", I( 3 ), N( 100 ), N( 25 ), N( 5 ) );
		Check( f, "propcalc.stack_count", I( 3 ), N( 0.3 ), N( 0.1 ) );
		Check( f, "propcalc.stack_count", I( 0 ), N( 10 ), N( 20 ) );
		Reject( f, "propcalc.stack_count", "positive", N( 100 ), N( 0 ) );

		Check( f, "propcalc.even_spacing", N( 20 ), N( 100 ), I( 3 ), N( 20 ) );
		Check( f, "propcalc.even_spacing", N( 0 ), N( 50 ), I( 2 ), N( 25 ) );
		Reject( f, "propcalc.even_spacing", "smaller", N( 50 ), I( 3 ), N( 20 ) );
		Reject( f, "propcalc.even_spacing", "integer", N( 50 ), I( 1 ), N( 10 ) );

		Check( f, "propcalc.stair_fit", I( 6 ), N( 96 ), N( 16 ) );
		Check( f, "propcalc.stair_fit", I( 7 ), N( 100 ), N( 16 ) );
		Check( f, "propcalc.stair_fit", I( 0 ), N( 0 ), N( 16 ) );
		Reject( f, "propcalc.stair_fit", "positive", N( 10 ), N( 0 ) );

		Check( f, "propcalc.ramp_pitch", N( 45 ), N( 10 ), N( 10 ) );
		Check( f, "propcalc.ramp_pitch", N( -45 ), N( 10 ), N( -10 ) );
		Reject( f, "propcalc.ramp_pitch", "positive", N( 0 ), N( 10 ) );

		Check( f, "propcalc.min_clearance", N( 5 ), T( "box:0,0,0;2,2,2" ), T( "box:5,6,2;7,8,4" ) );
		Check( f, "propcalc.min_clearance", N( 0 ), T( "box:0,0,0;4,4,4" ), T( "box:2,2,2;6,6,6" ) );

		Check( f, "propcalc.overlap_depth", T( "3,2,1" ), T( "box:0,0,0;4,4,4" ), T( "box:1,2,3;5,6,7" ) );
		Check( f, "propcalc.overlap_depth", T( "0,0,0" ), T( "box:0,0,0;4,4,4" ), T( "box:4,0,0;6,4,4" ) );

		Check( f, "propcalc.rotated_bounds", T( "box:8,19,27;12,21,33" ), T( "2,4,6" ), T( "0,90,0" ), T( "10,20,30" ) );
		Reject( f, "propcalc.rotated_bounds", "positive", T( "0,4,6" ), T( "0,0,0" ) );

		Check( f, "propcalc.footprint_area", N( 20 ), T( "box:1,2,3;5,7,9" ) );
		Check( f, "propcalc.aspect_ratio", N( 4 ), T( "box:0,0,0;2,8,4" ) );
		Check( f, "propcalc.fit_scale", N( 2.5 ), T( "box:0,0,0;2,8,4" ), N( 20 ) );
		Reject( f, "propcalc.fit_scale", "positive", T( "box:0,0,0;2,8,4" ), N( 0 ) );
	}

	static void QuotaTests( List<string> f )
	{
		Check( f, "quota.remaining", I( 20 ), I( 30 ), I( 50 ) );
		Check( f, "quota.remaining", I( 0 ), I( 60 ), I( 50 ) );
		Reject( f, "quota.remaining", "integer", I( -1 ), I( 50 ) );

		Check( f, "quota.can_spawn", B( true ), I( 45 ), I( 50 ), I( 5 ) );
		Check( f, "quota.can_spawn", B( false ), I( 46 ), I( 50 ), I( 5 ) );
		Check( f, "quota.can_spawn", B( false ), I( 50 ), I( 50 ) );

		Check( f, "quota.over_limit", I( 15 ), I( 65 ), I( 50 ) );
		Check( f, "quota.over_limit", I( 0 ), I( 40 ), I( 50 ) );

		Check( f, "quota.utilization", N( 0.25 ), I( 25 ), I( 100 ) );
		Check( f, "quota.utilization", N( 1 ), I( 120 ), I( 100 ) );
		Check( f, "quota.utilization", N( 0 ), I( 0 ), I( 0 ) );
		Check( f, "quota.utilization", N( 1 ), I( 5 ), I( 0 ) );

		Check( f, "quota.tier_limit", I( 175 ), I( 100 ), N( 1.5 ), I( 25 ), I( 200 ) );
		Check( f, "quota.tier_limit", I( 200 ), I( 100 ), N( 2.5 ), I( 25 ), I( 200 ) );
		Check( f, "quota.tier_limit", I( 0 ), I( 10 ), N( 0.5 ), I( -20 ) );
		Check( f, "quota.tier_limit", I( 500 ), I( 1000000000000000L ), N( 2 ), I( 10 ), I( 500 ) );

		Check( f, "quota.fair_share", I( 25 ), I( 200 ), I( 8 ), I( 10 ), I( 40 ) );
		Check( f, "quota.fair_share", I( 10 ), I( 200 ), I( 50 ), I( 10 ), I( 40 ) );
		Check( f, "quota.fair_share", I( 40 ), I( 200 ), I( 2 ), I( 10 ), I( 40 ) );
		Reject( f, "quota.fair_share", "Minimum cap", I( 200 ), I( 2 ), I( 50 ), I( 40 ) );

		Check( f, "quota.server_headroom", I( 150 ), I( 800 ), I( 1000 ), I( 50 ) );
		Check( f, "quota.server_headroom", I( 0 ), I( 960 ), I( 1000 ), I( 50 ) );
		Check( f, "quota.server_headroom", I( 0 ), I( 0 ), I( 50 ), I( 60 ) );

		Check( f, "quota.size_cost", I( 4 ), T( "box:0,0,0;4,4,4" ), N( 16 ) );
		Check( f, "quota.size_cost", I( 32 ), T( "box:0,0,0;10,10,10" ), N( 10 ), I( 1 ), I( 32 ) );
		Check( f, "quota.size_cost", I( 2 ), T( "box:0,0,0;1,1,1" ), N( 100 ), I( 2 ), I( 10 ) );
		Reject( f, "quota.size_cost", "Minimum cost", T( "box:0,0,0;2,2,2" ), N( 1 ), I( 5 ), I( 3 ) );

		Check( f, "quota.stack_budget", I( 3 ), I( 40 ), I( 50 ), I( 8 ), I( 3 ) );
		Check( f, "quota.stack_budget", I( 2 ), I( 40 ), I( 50 ), I( 2 ), I( 3 ) );
		Check( f, "quota.stack_budget", I( 0 ), I( 55 ), I( 50 ), I( 5 ), I( 1 ) );

		Check( f, "quota.cooldown_wait", N( 0.5 ), N( 10 ), N( 11.5 ), N( 2 ) );
		Check( f, "quota.cooldown_wait", N( 0 ), N( 10 ), N( 15 ), N( 2 ) );
		Check( f, "quota.cooldown_wait", N( 2 ), N( 15 ), N( 10 ), N( 2 ) );

		Check( f, "quota.burst_tokens", N( 5 ), N( 2 ), N( 10 ), N( 13 ), N( 1.5 ), N( 5 ) );
		Check( f, "quota.burst_tokens", N( 4 ), N( 1 ), N( 10 ), N( 12 ), N( 1.5 ), N( 5 ) );
		Check( f, "quota.burst_tokens", N( 2 ), N( 2 ), N( 15 ), N( 10 ), N( 1.5 ), N( 5 ) );

		Check( f, "quota.evict_count", I( 25 ), I( 520 ), I( 450 ), I( 25 ) );
		Check( f, "quota.evict_count", I( 10 ), I( 460 ), I( 450 ), I( 25 ) );
		Check( f, "quota.evict_count", I( 0 ), I( 400 ), I( 450 ), I( 25 ) );
	}
}
