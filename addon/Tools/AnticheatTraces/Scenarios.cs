// Inputs are world trajectories in units and seconds, not derived detector values. All scenarios
// use the same receiver (including the malicious ones). No per-network threshold adjustments.
readonly record struct Pose( double X, double Z = 0, double Vx = 0, double Vz = 0, bool Ground = true,
	string Mode = "walk", double Pitch = 0, double Yaw = 0, bool Allowed = false, int Body = 1, double Gravity = -800 )
{
	public bool Finite => double.IsFinite( X ) && double.IsFinite( Z ) && double.IsFinite( Vx ) && double.IsFinite( Vz )
		&& double.IsFinite( Pitch ) && double.IsFinite( Yaw );
}

record Scenario( string Name, Func<double, Pose> Path, string Expected = null, double Start = 5, double End = 14,
	bool Pause = false, bool Hitch = false, bool Spike = false, bool Flood = false, double FireEvery = 0,
	double WeaponDelay = 0, double HitDistance = 0, bool Blocked = false, bool Exempt = false, bool Moved = false,
	bool Bypass = false, bool Oversample = false, bool Probe = false, double GroundSpeed = 0, bool Impact = false,
	bool LongGap = false, bool Penetrating = false )
{
	const double Run = 470;
	static Pose Running( double t ) => new( Run * t, Vx: Run );
	static Pose Standing( double t ) => new( 0 );
	static Pose Travel( double t, double speed ) => t < 5 ? Running( t ) : new( Run * 5 + speed * (t - 5), Vx: speed );
	static Pose Jump( double t )
	{
		var a = t % 1.1;
		return Arc( a, 0, 340 ) with { X = t * Run, Vx = Run };
	}

	// Constant signed gravity, no drag. The same equation applies to launch pads, jumps and
	// freefall. https://www1.grc.nasa.gov/beginners-guide-to-aeronautics/ballistic-flight-equations/
	static Pose Arc( double t, double height, double up, double gravity = -800 )
	{
		var z = height + up * t + gravity * t * t / 2;
		return new( 0, Math.Max( 0, z ), Vz: z > 0 ? up + gravity * t : 0, Ground: z <= 0, Gravity: gravity );
	}

	static Pose Launch( double t, double vx, double up )
	{
		if ( t < 5 ) return Standing( t );
		var a = t - 5;
		var flight = up / 400;
		return Arc( a, 0, up ) with { X = vx * Math.Min( a, flight ), Vx = a < flight ? vx : 0 };
	}

	static Pose Ascent( double z, double speed = 2400 ) => new( 0, z, Vz: speed, Ground: false, Mode: "noclip", Allowed: true );
	static Pose Release( double t, double up = 0, double gravity = -800 )
	{
		if ( t < 4 ) return Standing( t ) with { Allowed = true, Gravity = gravity };
		if ( t < 10 ) return Ascent( 2400 * (t - 4) ) with { Gravity = gravity };
		return Arc( t - 10, 14400, up, gravity ) with { Allowed = true };
	}

	static Pose Reenter( double t )
	{
		if ( t < 14 ) return Release( t );
		// Re-enter without touching ground. 14,400 - 400 * 4^2 = 8,000.
		if ( t < 16 ) return Ascent( 8000 + (t - 14) * 2400 );
		return Arc( t - 16, 12800, 0 ) with { Allowed = true };
	}

	static Pose Carry( double t )
	{
		var travel = Math.Clamp( t - 4, 0, 12 );
		return Release( t ) with { X = travel * 1200, Vx = t is >= 4 and < 16 ? 1200 : 0 };
	}
	static Pose Blink( double t ) => new( t < 5 ? 0 : 4096 );
	static Pose Flight( double t, double start, double speed, double climb )
	{
		if ( t < start ) return start == 5 ? Standing( t ) : Release( t );
		var altitude = start == 5 ? 100 : Release( start ).Z;
		return new( (t - start) * speed, altitude + (t - start) * climb, speed, climb, Ground: false, Allowed: start != 5 );
	}

	public static IEnumerable<Scenario> Cases()
	{
		yield return new( "sprint", Running );
		yield return new( "jump", Jump );
		yield return new( "stairs", t => Running( t ) with { Z = 12 * Math.Floor( t * 8 ) } );
		yield return new( "strafe+16%", t => Jump( t ) with { X = t * Run * 1.16, Vx = Run * 1.16 }, End: 25 );
		yield return new( "moving-platform", t => new( t * (Run + 100), Vx: Run + 100 ), GroundSpeed: 100 );
		yield return new( "cliff", t => t < 5 ? new( 0, 14400 ) : Arc( t - 5, 14400, 0 ) );
		yield return new( "bounce", t => t < 5 ? new( 0, 3600 ) : t < 8 ? Arc( t - 5, 3600, 0 ) : Arc( t - 8, 0, 1000 ) );
		yield return new( "launch-pad", t => Launch( t, 180, 1800 ) );
		yield return new( "knockback", t => Launch( t, 1150, 650 ), Impact: true );
		yield return new( "unmarked-launch", t => Launch( t, 1150, 650 ) );
		yield return new( "ladder", t => new( 0, 240 * t, Vz: 240, Ground: false, Mode: "ladder" ) );
		yield return new( "water", t => new( 90 * t, 200 + 60 * Math.Sin( t ), 90, 60 * Math.Cos( t ), false, "swim" ) );
		yield return new( "vehicle", t => new( 1800 * t, Vx: 1800, Mode: "seated" ) );
		yield return new( "stall-catchup", Running, Spike: true );
		yield return new( "host-hitch", Running, Hitch: true );
		yield return new( "respawn", t => Blink( t ) with { Body = t < 5 ? 1 : 2 } );
		yield return new( "staff-move", Blink, Moved: true );
		yield return new( "exempt-teleport", Blink, Exempt: true );
		yield return new( "noclip-land", t => Release( t ), End: 20 );
		yield return new( "noclip-upward-release", t => Release( t, 900 ), End: 21 );
		yield return new( "noclip-low-gravity", t => Release( t, 0, -180 ), End: 26 );
		yield return new( "noclip-reenter", Reenter, End: 25 );
		yield return new( "noclip-repeat", t => Release( t % 19 ), End: 38 );
		yield return new( "noclip-lag", t => Release( t ), End: 20, Spike: true );
		yield return new( "noclip-hitch", t => Release( t ), End: 20, Hitch: true );
		yield return new( "noclip-pause", t => Release( t ), End: 24, Pause: true );
		yield return new( "noclip-carry", Carry, End: 21 );
		yield return new( "noclip-freeze", t => Release( t ), End: 24, LongGap: true );
		yield return new( "pitch-limit", t => new( 0, Pitch: Math.Sin( t ) * 89, Yaw: (t * 95 + 180) % 360 - 180 ) );
		yield return new( "human-flick", t => new( 0, Yaw: 90 * Math.Sin( 3 * t ) ), FireEvery: 0.25, WeaponDelay: 0.25, HitDistance: 800 );
		yield return new( "fast-gun", Standing, FireEvery: 0.02, WeaponDelay: 0.02 );
		yield return new( "bunched-gun", Standing, Spike: true, FireEvery: 0.1, WeaponDelay: 0.1 );
		yield return new( "legit-hit", Standing, FireEvery: 0.2, WeaponDelay: 0.2, HitDistance: 800 );
		yield return new( "legit-penetration", Standing, FireEvery: 0.2, WeaponDelay: 0.2, HitDistance: 800, Blocked: true, Penetrating: true );
		yield return new( "request-burst", Standing, Spike: true );
		yield return new( "bypass", t => Travel( t, 1450 ), Bypass: true );
		yield return new( "invalid-position", t => t < 5 ? new( 0 ) : new( double.NaN ), "invalid" );
		yield return new( "invalid-angle", t => new( 0, Pitch: t < 5 ? 0 : double.PositiveInfinity ), "invalid" );
		yield return new( "pitch", t => new( 0, Pitch: t < 5 ? 0 : 150 ), "pitch" );
		yield return new( "speed", t => Travel( t, Run * 1.8 ), "speed", End: 19 );
		yield return new( "flight", t => Flight( t, 5, 100, 320 ), "fly" );
		yield return new( "hover", t => Flight( t, 5, 130, 0 ), "hover" );
		yield return new( "post-release-hover", t => Flight( t, 12, 130, 0 ), "hover", 12, 24, Spike: true );
		yield return new( "post-release-flight", t => Flight( t, 12, 80, 350 ), "fly", 12, 24 );
		yield return new( "post-landing-speed", t => t < 18 ? Release( t ) : new( 1000 * (t - 18), Vx: 1000, Allowed: true ), "speed", 18, 29 );
		yield return new( "forbidden-noclip", t => t < 5 ? new( 0 ) : Ascent( 500 * (t - 5), 500 ) with { Allowed = false }, "noclip" );
		yield return new( "blink", Blink, "teleport" );
		yield return new( "rpc-flood", Standing, "flood", Flood: true );
		yield return new( "movement-flood", t => Travel( t, 1050 ), "rate", End: 19, Oversample: true );
		yield return new( "snap-fire", t => new( 0, Yaw: t < 5 ? 0 : (int)((t - 5) / 0.25) % 2 * 160 ), "snap", FireEvery: 0.25, WeaponDelay: 0.25, HitDistance: 800 );
		yield return new( "rapid-fire", Standing, "rapid", FireEvery: 0.02, WeaponDelay: 0.12 );
		yield return new( "reach", Standing, "reach", FireEvery: 0.2, WeaponDelay: 0.2, HitDistance: 4096 );
		yield return new( "wall", Standing, "wall", FireEvery: 0.2, WeaponDelay: 0.2, HitDistance: 800, Blocked: true );

		// Observationally ambiguous counterexamples. Always report these separately, including misses.
		yield return new( "unmarked-map-teleport", Blink, Probe: true );
		yield return new( "rate-only", Running, "rate", Oversample: true, Probe: true );
		yield return new( "stationary-after-release", t => Flight( t, 12, 0, 0 ), "hover", 12, 24, Probe: true );
		yield return new( "speed+35%", t => Travel( t, Run * 1.35 ), "speed", End: 25, Probe: true );
	}
}
