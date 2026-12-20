public static class SBGameMathTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		// This seed/index gives 2147483647 after the last XOR, before reduction.
		var unit = SuperuserArgumentParser.ReadNumber( SBNoise.Call( "rng.unit", Args( "0 504802476" ) ).Text );
		if ( unit < 0 || unit >= 1 ) failures.Add( "Unit sample outside [0,1)." );
		if ( SBNoise.Call( "rng.integer", Args( "0 504802476 7 7" ) ).Text != "7" ) failures.Add( "Roll exceeded the inclusive maximum." );
		if ( SBNoise.Call( "rng.normal", Args( "0 504802476 7 0" ) ).Text != "7" ) failures.Add( "Boundary sample lost the normal mean." );
		Animation( failures );
		Balance( failures );
		Progression( failures );
		Motion( failures );
		Units( failures );
		Reject( failures, "math.remap", "1 3 3 0 1" );
		Reject( failures, "math.damp", "1 2 0 1" );
		Reject( failures, "math.spring", "1 2 3 1 1 unknown" );
		Reject( failures, "math.ease", "0 unknown in" );
		Reject( failures, "math.ease", "1 sine unknown" );
		Reject( failures, "ease.bezier", "0 1.1 0 0 1" );
		Reject( failures, "ease.bias", "0 1" );
		Reject( failures, "balance.timeToKill", "0 1 0 4 1" );
		Reject( failures, "balance.resistance", "0.5 -1" );
		Reject( failures, "balance.charges", "1 3 500 0" );
		Reject( failures, "balance.hitsToKill", "1000000000000000 0.01" );
		Reject( failures, "progression.xpForLevel", "0 100 50" );
		Reject( failures, "progression.levelForXp", "1000000000000000 1 0" );
		Reject( failures, "progression.upgradeCost", "1 1000 33" );
		Reject( failures, "progression.upgradeCost", "1000000000000000 10000 2" );
		Reject( failures, "progression.affordable", "1000 5 10001 0" );
		Reject( failures, "progression.splitReward", "20 3 3" );
		Reject( failures, "progression.splitReward", "20 3 1.5" );
		Reject( failures, "progression.stackSpace", "1000000000000000 1000000000000000 0" );
		Reject( failures, "progression.pityChance", "0.1 3 10 10" );
		Reject( failures, "progression.waveBudget", "10 1000000000000000 1 1 0" );
		Reject( failures, "motion_math.landingTime", "1 1 -9.81" );
		Reject( failures, "motion_math.collisionVelocity", "5 1 0 0 1" );
		Reject( failures, "units.length", "1 kg kg" );
		Reject( failures, "units.length", "1000000000000000 km mm" );
		Reject( failures, "units.volume", "-1 ft3 u3" );
		Reject( failures, "units.soundDelay", "1000 51" );
		Reject( failures, "units.unknown", "1 ft m" );
		foreach ( var text in new[] { "NaN", "-Infinity", "1e20", "1000000000000001", new string( '9', 4096 ) } )
		{
			try { SBGameMath.Call( "ease.smootherstep", new List<SBValue> { new SBValue( "number", text ) } ); failures.Add( "Invalid input was clamped into a valid blend." ); }
			catch ( Exception e ) { if ( !e.Message.Contains( "number" ) && !e.Message.Contains( "range" ) ) failures.Add( e.Message ); }
		}
		return failures;
	}

	static void Animation( List<string> failures )
	{
		Expect( failures, "math.remap", "15 10 0 0 100", -50 );
		Expect( failures, "math.approach", "4 -2 1.5", 2.5 );
		Expect( failures, "math.approach", "-3 -1 9", -1 );
		Expect( failures, "math.damp", "0 8 0.5 1", 6 );
		Expect( failures, "math.spring", "1 0 0 0.159154943092 1", 0.735758882343 );
		Expect( failures, "math.spring", "1 0 0 0.159154943092 1 velocity", -0.367879441171 );
		Expect( failures, "math.spring", "5 8 -2 3 0 velocity", -2 );
		Expect( failures, "math.ease", "0.5 quad in", 0.25 );
		Expect( failures, "math.ease", "0.5 cubic out", 0.875 );
		Expect( failures, "math.ease", "0.25 quart inOut", 0.03125 );
		Expect( failures, "math.ease", "0.75 quint inOut", 0.984375 );
		Expect( failures, "math.ease", "0.5 sine in", 0.292893218813 );
		Expect( failures, "math.ease", "0.5 circ in", 0.133974596216 );
		Expect( failures, "math.ease", "0.5 expo in", 0.03125 );
		Expect( failures, "math.ease", "0.5 back in", -0.0876975 );
		Expect( failures, "math.ease", "0.5 elastic in", -0.015625 );
		Expect( failures, "math.ease", "0.5 bounce out", 0.765625 );
		foreach ( var curve in new[] { "quad", "cubic", "quart", "quint", "sine", "circ", "expo", "back", "elastic", "bounce" } )
		{
			foreach ( var direction in new[] { "in", "out", "inOut" } )
			{
				Expect( failures, "math.ease", "-1 " + curve + " " + direction, 0 );
				Expect( failures, "math.ease", "2 " + curve + " " + direction, 1 );
			}
		}
		Expect( failures, "ease.bezier", "0.5 0.25 1 0.75 1", 0.875 );
		Expect( failures, "ease.bezier", "0.125 0 0 0 1", 0.5 );
		Expect( failures, "ease.hermite", "0.5 1 5 8 -4", 4.5 );
		Expect( failures, "ease.catmullRom", "0.5 -2 1 5 6", 3.125 );
		Expect( failures, "ease.steps", "0.49 4", 0.25 );
		Expect( failures, "ease.steps", "0.29 100", 0.29 );
		Expect( failures, "ease.steps", "0.289999999999 100", 0.28 );
		Expect( failures, "ease.fade", "1.25 0 1 1", 0.75 );
		Expect( failures, "ease.fade", "0 0 1 0", 1 );
		Expect( failures, "ease.fade", "1 0 1 0", 0 );
		Expect( failures, "ease.pingPong", "-3.5 2", 0.25 );
		Expect( failures, "ease.smootherstep", "0.25", 0.103515625 );
		Expect( failures, "ease.bias", "0.5 0.8", 0.8 );
		Expect( failures, "ease.shake", "0.25 1 0.25", 0.5 );
		Expect( failures, "ease.stagger", "0.75 2 0.25 0.5", 0.5 );
	}

	static void Balance( List<string> failures )
	{
		Expect( failures, "balance.armorDamage", "90 100 50", 30 );
		Expect( failures, "balance.effectiveHealth", "30 100 50", 90 );
		Expect( failures, "balance.resistance", "0.5 0.4", 0.7 );
		Expect( failures, "balance.shieldLeak", "100 60 0.2", 40 );
		Expect( failures, "balance.shieldLeak", "100 150 0.2", 20 );
		Expect( failures, "balance.criticalDamage", "100 0.25 1.5", 112.5 );
		Integer( failures, "balance.hitsToKill", "100 33", 4 );
		Integer( failures, "balance.hitsToKill", "2.1 0.3", 7 );
		Integer( failures, "balance.hitsToKill", "0.33 0.03", 11 );
		Integer( failures, "balance.hitsToKill", "0.330000000001 0.03", 12 );
		Expect( failures, "balance.timeToKill", "0.33 0.03 60 20 0", 10 );
		Expect( failures, "balance.timeToKill", "100 20 600 2 1", 2.4 );
		Expect( failures, "balance.timeToKill", "40 20 600 2 1", 0.1 );
		Expect( failures, "balance.sustainedDps", "20 600 10 1", 100 );
		Expect( failures, "balance.falloff", "150 100 200 0.4", 0.7 );
		Expect( failures, "balance.splash", "100 2 4 2", 25 );
		Integer( failures, "balance.reloadAmount", "7 10 2", 2 );
		Expect( failures, "balance.burstDuration", "8 3 600 0.5", 1.5 );
		Expect( failures, "balance.regen", "12 20 2 5 2", 18 );
		Expect( failures, "balance.regen", "12 20 -10 5 2", 0 );
		Expect( failures, "balance.cooldown", "6 50", 4 );
		Integer( failures, "balance.charges", "1 3 1999 1000", 2 );
		Integer( failures, "balance.charges", "1 3 99999 1000", 3 );
		Integer( failures, "balance.pulses", "100 400 100", 3 );
		Integer( failures, "balance.pulses", "400 100 100", 0 );
		Integer( failures, "balance.shotsBeforeOverheat", "2 20 6 2", 4 );
		Integer( failures, "balance.shotsBeforeOverheat", "2 20 6 6", -1 );
		Integer( failures, "balance.shotsBeforeOverheat", "18 20 6 6", 1 );
		Expect( failures, "balance.lifesteal", "80 30 0.5 20", 15 );
		Expect( failures, "balance.captureTime", "4 1 10 0.5", 5 );
		Expect( failures, "balance.captureTime", "2 2 10 0.5", -1 );
		Integer( failures, "balance.respawnWait", "7000 3000 5000", 3000 );
		Integer( failures, "balance.respawnWait", "7001 3000 5000", 7999 );
	}

	static void Progression( List<string> failures )
	{
		Integer( failures, "progression.xpForLevel", "4 100 25", 375 );
		Integer( failures, "progression.levelForXp", "374 100 25", 3 );
		Integer( failures, "progression.levelForXp", "375 100 25", 4 );
		Integer( failures, "progression.levelForXp", "800000020000000 1 1", 40000001 );
		Expect( failures, "progression.levelProgress", "410 100 25", 0.2 );
		Expect( failures, "progression.levelProgress", "375 100 25", 0 );
		Expect( failures, "progression.xpAward", "80 11 5 3", 20 );
		Expect( failures, "progression.restedXp", "100 30 0.5", 130 );
		Integer( failures, "progression.prestige", "9900 100 0.5", 9 );
		Expect( failures, "progression.softCap", "150 100 50", 125 );
		Expect( failures, "progression.streak", "50 6 0.2 0.5", 75 );
		Integer( failures, "progression.upgradeCost", "5 1000 3", 18 );
		Integer( failures, "progression.upgradeCost", "1 10000 32", 4294967295L );
		Integer( failures, "progression.affordable", "18 5 1000 4", 3 );
		Integer( failures, "progression.affordable", "17 5 1000 4", 2 );
		Integer( failures, "progression.discount", "999999999999999 9999", 100000000000L );
		Integer( failures, "progression.splitReward", "17 3 1", 6 );
		Integer( failures, "progression.splitReward", "17 3 2", 5 );
		Integer( failures, "progression.bundleCost", "9 3 5 10", 20 );
		Integer( failures, "progression.bundleCost", "6 3 5 10", 13 );
		Integer( failures, "progression.stackSpace", "4 20 15", 85 );
		Integer( failures, "progression.stackSpace", "4 20 0", 80 );
		Expect( failures, "progression.pityChance", "0.1 8 6 10", 0.55 );
		Expect( failures, "progression.waveBudget", "100 3 0.5 3 0.25", 337.5 );
	}

	static void Motion( List<string> failures )
	{
		Expect( failures, "motion_math.position", "10 5 -2 3", 16 );
		Expect( failures, "motion_math.velocity", "5 -2 3", -1 );
		Expect( failures, "motion_math.arrivalTime", "16 10 -2", 2 );
		Expect( failures, "motion_math.arrivalTime", "26 10 -2", -1 );
		Expect( failures, "motion_math.arrivalTime", "25 10 -2", 5 );
		Expect( failures, "motion_math.stoppingDistance", "10 2 0.5", 30 );
		Expect( failures, "motion_math.speedLimit", "16 2 6", 10 );
		Expect( failures, "motion_math.travelTime", "8 10 2 2", 4 );
		Expect( failures, "motion_math.travelTime", "100 10 2 2", 15 );
		Expect( failures, "motion_math.jumpSpeed", "20 10", 20 );
		Expect( failures, "motion_math.jumpGravity", "20 2", 10 );
		Expect( failures, "motion_math.landingTime", "20 0 10", 4 );
		Expect( failures, "motion_math.landingTime", "-10 15 10", 1 );
		Expect( failures, "motion_math.apexHeight", "20 10", 20 );
		Expect( failures, "motion_math.apexHeight", "-20 10", 0 );
		Expect( failures, "motion_math.throwSpeed", "-5 2 10", 7.5 );
		Expect( failures, "motion_math.projectileDrop", "100 50 10", 20 );
		Expect( failures, "motion_math.minLaunchSpeed", "4 -3 8", 4 );
		Expect( failures, "motion_math.interceptTime", "15 8 3", 3 );
		Expect( failures, "motion_math.interceptTime", "15 8 9", -1 );
		Expect( failures, "motion_math.rebound", "-4 2 0.5", 5 );
		Expect( failures, "motion_math.collisionVelocity", "10 1 0 3 1", -5 );
		Expect( failures, "motion_math.dragSpeed", "-10 0.05 2", -5 );
		Expect( failures, "motion_math.terminalSpeed", "10 0.025", 20 );
	}

	static void Units( List<string> failures )
	{
		Expect( failures, "units.length", "100 u m", 2.54 );
		Expect( failures, "units.area", "1 ft2 u2", 144 );
		Expect( failures, "units.volume", "1 USgal u3", 231 );
		Expect( failures, "units.speed", "-88 ft/s mph", -60 );
		Expect( failures, "units.mass", "16 oz lb", 1 );
		Expect( failures, "units.acceleration", "1 g m/s2", 9.80665 );
		Expect( failures, "units.force", "10 kg*u/s2 N", 0.254 );
		Expect( failures, "units.energy", "1 kWh kJ", 3600 );
		Expect( failures, "units.soundDelay", "3313 0", 0.254 );
		Expect( failures, "units.kineticEnergy", "2 -100", 6.4516 );
		Expect( failures, "units.wheelSpeed", "-60 2", -12.566370614359 );
	}

	static List<SBValue> Args( string text )
	{
		var args = new List<SBValue>();
		foreach ( var token in text.Split( ' ' ) )
		{
			var kind = SuperuserArgumentParser.IsInteger( token ) ? "int" : SuperuserArgumentParser.IsNumber( token ) ? "number" : "string";
			args.Add( new SBValue( kind, token ) );
		}
		return args;
	}

	static void Expect( List<string> failures, string name, string args, double expected )
	{
		var result = SBGameMath.Call( name, Args( args ) );
		if ( result.Kind != "number" || !SuperuserArgumentParser.IsNumber( result.Text ) || Math.Abs( SuperuserArgumentParser.ReadNumber( result.Text ) - expected ) > 0.000000001 )
			failures.Add( name + "(" + args + ") returned " + result.Text + " instead of " + SuperuserArgumentParser.Format( expected ) );
	}

	static void Integer( List<string> failures, string name, string args, long expected )
	{
		var result = SBGameMath.Call( name, Args( args ) );
		if ( result.Kind != "int" || result.Text != SuperuserArgumentParser.Whole( expected ) )
			failures.Add( name + "(" + args + ") returned " + result.Text + " instead of " + SuperuserArgumentParser.Whole( expected ) );
	}

	static void Reject( List<string> failures, string name, string args )
	{
		try { SBGameMath.Call( name, Args( args ) ); failures.Add( name + " accepted invalid input: " + args ); }
		catch ( Exception e ) { if ( e.Message == "" ) failures.Add( name + " gave no input error." ); }
	}
}
