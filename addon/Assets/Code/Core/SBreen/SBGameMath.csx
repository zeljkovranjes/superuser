/// <summary>Stateless scalar operations. No iteration over a caller's level, elapsed ticks or number of shots.</summary>
public static class SBGameMath
{
	const double Inch = 0.0254;

	static double Checked( double value )
	{
		if ( !double.IsFinite( value ) || Math.Abs( value ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Game math value out of range." );
		return value;
	}

	static SBValue Number( double value ) => SBDataValue.Number( Checked( value ) );
	static SBValue Whole( double value ) => SBDataValue.Int( (long)Checked( value ) );

	static double Read( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( !SBChecker.Number( v.Kind ) || !SuperuserArgumentParser.IsNumber( v.Text ) || v.Kind == "int" && !SuperuserArgumentParser.IsInteger( v.Text ) )
			throw new Exception( "Expected a number." );
		return Checked( SuperuserArgumentParser.ReadNumber( v.Text ) );
	}

	static double Amount( List<SBValue> args, int index )
	{
		var n = Read( args, index );
		if ( n < 0 ) throw new Exception( "Expected a non-negative amount." );
		return n;
	}

	static double Positive( List<SBValue> args, int index )
	{
		var n = Read( args, index );
		if ( n <= 0 ) throw new Exception( "Expected a positive number." );
		return n;
	}

	static double Fraction( List<SBValue> args, int index )
	{
		var n = Read( args, index );
		if ( n < 0 || n > 1 ) throw new Exception( "Expected a fraction from 0 to 1." );
		return n;
	}

	static long Count( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( v.Kind != "int" || v.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( v.Text ) ) throw new Exception( "Expected a whole count." );
		var n = SuperuserArgumentParser.ReadInteger( v.Text );
		if ( n < 0 || n > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Count out of range." );
		return n;
	}

	static long Size( List<SBValue> args, int index )
	{
		var n = Count( args, index );
		if ( n == 0 ) throw new Exception( "Expected a positive count." );
		return n;
	}

	static string Code( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( !SBChecker.Text( v.Kind ) || v.Text.Length > 16 ) throw new Exception( "Expected a short unit or mode name." );
		return v.Text;
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( name.StartsWith( "balance." ) ) return Balance( name, args );
		if ( name.StartsWith( "progression." ) ) return Progression( name, args );
		if ( name.StartsWith( "motion_math." ) ) return Number( Motion( name, args ) );
		if ( name.StartsWith( "units." ) ) return Number( Units( name, args ) );
		return Number( Animation( name, args ) );
	}

	static double Animation( string name, List<SBValue> args )
	{
		var a = Read( args, 0 );
		var t = Math.Clamp( a, 0.0, 1.0 );
		switch ( name )
		{
			case "math.remap":
				var from = Read( args, 1 );
				var span = Read( args, 2 ) - from;
				if ( span == 0 ) throw new Exception( "Cannot remap an empty range." );
				var start = Read( args, 3 );
				var end = Read( args, 4 );
				return start + (end - start) * ((a - from) / span);
			case "math.approach":
				var target = Read( args, 1 );
				var step = Amount( args, 2 );
				return a < target ? Math.Min( a + step, target ) : Math.Max( a - step, target );
			case "math.damp":
				var goal = Read( args, 1 );
				var halfLife = Positive( args, 2 );
				var dt = Amount( args, 3 );
				return dt == 0 ? a : goal + (a - goal) * Math.Pow( 0.5, dt / halfLife );
			case "math.spring":
				var rest = Read( args, 1 );
				var velocity = Read( args, 2 );
				var omega = 2 * Math.PI * Positive( args, 3 );
				var seconds = Amount( args, 4 );
				var component = args.Count == 5 ? "position" : Code( args, 5 );
				// Analytic critical damping. Both components are evaluated from the same initial state.
				var decay = Math.Exp( -omega * seconds );
				var change = (velocity + omega * (a - rest)) * seconds;
				if ( component == "velocity" ) return (velocity - omega * change) * decay;
				if ( component != "position" ) throw new Exception( "Spring component must be position or velocity." );
				return seconds == 0 ? a : rest + (a - rest + change) * decay;
			case "math.ease":
				var curve = Code( args, 1 );
				var direction = Code( args, 2 );
				if ( direction == "in" ) return EaseIn( t, curve );
				if ( direction == "out" ) return 1 - EaseIn( 1 - t, curve );
				if ( direction == "inOut" ) return t < 0.5 ? EaseIn( 2 * t, curve ) / 2 : 1 - EaseIn( 2 - 2 * t, curve ) / 2;
				throw new Exception( "Unknown easing direction." );
			case "ease.bezier": return Bezier( t, Fraction( args, 1 ), Read( args, 2 ), Fraction( args, 3 ), Read( args, 4 ) );
			case "ease.hermite": return Hermite( t, Read( args, 1 ), Read( args, 2 ), Read( args, 3 ), Read( args, 4 ) );
			case "ease.catmullRom":
				var previous = Read( args, 1 );
				var left = Read( args, 2 );
				var right = Read( args, 3 );
				var next = Read( args, 4 );
				return Hermite( t, left, right, (right - previous) / 2, (next - left) / 2 );
			case "ease.steps":
				var steps = Size( args, 1 );
				if ( a <= 0 || a > 1 ) return t;
				return FloorDelta( args[0].Text, steps, "0", "0" ) / (double)steps;
			case "ease.fade":
				var attack = Amount( args, 1 );
				var hold = Amount( args, 2 );
				var release = Amount( args, 3 );
				if ( a < 0 || a >= attack + hold + release ) return 0;
				if ( a < attack ) return a / attack;
				return a < attack + hold ? 1 : 1 - (a - attack - hold) / release;
			case "ease.pingPong":
				var leg = Positive( args, 1 );
				return 1 - Math.Abs( 1 - Math.Abs( a ) % (2 * leg) / leg );
			case "ease.smootherstep": return t * t * t * (t * (6 * t - 15) + 10);
			case "ease.bias":
				var midpoint = Fraction( args, 1 );
				if ( midpoint == 0 || midpoint == 1 ) throw new Exception( "Bias midpoint must be strictly between 0 and 1." );
				return midpoint * t / (midpoint * t + (1 - midpoint) * (1 - t));
			case "ease.shake":
				if ( a < 0 ) throw new Exception( "Expected non-negative seconds." );
				return Math.Sin( 2 * Math.PI * Positive( args, 1 ) * a ) * Math.Pow( 0.5, a / Positive( args, 2 ) );
			case "ease.stagger": return Math.Clamp( (a - Count( args, 1 ) * Amount( args, 2 )) / Positive( args, 3 ), 0.0, 1.0 );
		}
		throw new Exception( "Unknown game math operation." );
	}

	static double EaseIn( double t, string curve )
	{
		switch ( curve )
		{
			case "quad": return t * t;
			case "cubic": return t * t * t;
			case "quart": return t * t * t * t;
			case "quint": return t * t * t * t * t;
			case "sine": return t == 1 ? 1 : 1 - Math.Cos( t * Math.PI / 2 );
			case "circ": return 1 - Math.Sqrt( 1 - t * t );
			case "expo": return t == 0 ? 0 : Math.Pow( 2, 10 * (t - 1) );
			case "back": return t * t * (2.70158 * t - 1.70158);
			case "elastic": return t == 0 || t == 1 ? t : Math.Pow( 2, 10 * (t - 1) ) * Math.Cos( (1 - t) * 20 * Math.PI / 3 );
			case "bounce": return 1 - BounceOut( 1 - t );
		}
		throw new Exception( "Unknown easing curve." );
	}

	static double BounceOut( double t )
	{
		if ( t < 1 / 2.75 ) return 7.5625 * t * t;
		if ( t < 2 / 2.75 ) { t -= 1.5 / 2.75; return 7.5625 * t * t + 0.75; }
		if ( t < 2.5 / 2.75 ) { t -= 2.25 / 2.75; return 7.5625 * t * t + 0.9375; }
		t -= 2.625 / 2.75;
		return 7.5625 * t * t + 0.984375;
	}

	static double Hermite( double t, double start, double end, double s0, double s1 )
	{
		var u = 1 - t;
		return start * u * u * (1 + 2 * t) + end * t * t * (1 + 2 * u) + t * u * (s0 * u - s1 * t);
	}

	static double Cubic( double t, double a, double b ) => t * (3 * (1 - t) * ((1 - t) * a + t * b) + t * t);

	// With x controls in [0,1], x is monotone even if x1 > x2. Bisect instead of dividing by a possibly flat tangent.
	static double Bezier( double t, double x1, double y1, double x2, double y2 )
	{
		if ( t == 0 || t == 1 ) return t;
		var low = 0.0;
		var high = 1.0;
		for ( var i = 0; i < 48; i++ )
		{
			var mid = (low + high) / 2;
			var x = Cubic( mid, x1, x2 );
			if ( x == t ) return Cubic( mid, y1, y2 );
			if ( x < t ) low = mid;
			else high = mid;
		}
		return Cubic( (low + high) / 2, y1, y2 );
	}

	static int Point( string text )
	{
		var point = text.IndexOf( '.' );
		return point < 0 ? text.Length : point;
	}

	// Column zero is the whole part. Positive columns are individual fractional digits.
	static long Column( string text, int point, int column )
	{
		var negative = text[0] == '-';
		if ( column > 0 )
		{
			if ( point + column >= text.Length ) return 0;
			var digit = text[point + column] - '0';
			return negative ? -digit : digit;
		}
		var start = negative || text[0] == '+' ? 1 : 0;
		long whole = 0;
		for ( var i = start; i < point; i++ ) whole = whole * 10 + (text[i] - '0');
		return negative ? -whole : whole;
	}

	// Floor(a * count - b - c) on validated plain decimals. Carry from right to left
	// so no power-of-ten scaling can overflow or erase a tiny remainder at a boundary.
	// Callers keep the whole product within VM range or one additional hit.
	static long FloorDelta( string a, long count, string b, string c )
	{
		var x = Point( a );
		var y = Point( b );
		var z = Point( c );
		var last = Math.Max( a.Length - x, Math.Max( b.Length - y, c.Length - z ) ) - 1;
		long carry = 0;
		for ( var i = last; i > 0; i-- )
		{
			carry += Column( a, x, i ) * count - Column( b, y, i ) - Column( c, z, i );
			// Integer division truncates toward zero; negative columns must borrow.
			carry = (carry < 0 ? carry - 9 : carry) / 10;
		}
		return Column( a, x, 0 ) * count - Column( b, y, 0 ) - Column( c, z, 0 ) + carry;
	}

	public static bool GapAtLeast( string end, string start, string minimum ) => FloorDelta( end, 1, start, minimum ) >= 0;

	static long Hits( List<SBValue> args )
	{
		// Estimate in binary, then settle the boundary on the original decimal digits.
		var estimate = Amount( args, 0 ) / Positive( args, 1 );
		var hits = (long)Math.Min( estimate, SuperuserArgumentParser.MaximumMagnitude );
		var health = args[0].Text;
		var damage = args[1].Text;
		while ( hits > 0 && FloorDelta( damage, hits - 1, health, "0" ) >= 0 ) hits--;
		while ( FloorDelta( damage, hits, health, "0" ) < 0 )
		{
			if ( hits >= SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Game math value out of range." );
			hits++;
		}
		return hits;
	}

	static SBValue Balance( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "balance.armorDamage":
			case "balance.effectiveHealth":
				var amount = Amount( args, 0 );
				var armor = 1 + Amount( args, 1 ) / Positive( args, 2 );
				return Number( name == "balance.armorDamage" ? amount / armor : amount * armor );
			case "balance.resistance":
				var first = Fraction( args, 0 );
				return Number( first + (1 - first) * Fraction( args, 1 ) );
			case "balance.shieldLeak":
				var incoming = Amount( args, 0 );
				return Number( Math.Max( incoming - Amount( args, 1 ), incoming * Fraction( args, 2 ) ) );
			case "balance.criticalDamage": return Number( Amount( args, 0 ) * (1 + Fraction( args, 1 ) * (Amount( args, 2 ) - 1)) );
			case "balance.hitsToKill": return Whole( Hits( args ) );
			case "balance.timeToKill":
				var gaps = Math.Max( 0L, Hits( args ) - 1 );
				return Number( gaps * 60.0 / Positive( args, 2 ) + (gaps / Size( args, 3 )) * Amount( args, 4 ) );
			case "balance.sustainedDps": return Number( Amount( args, 0 ) / (60 / Positive( args, 1 ) + Amount( args, 3 ) / Size( args, 2 )) );
			case "balance.falloff":
				var distance = Amount( args, 0 );
				var near = Amount( args, 1 );
				var far = Amount( args, 2 );
				if ( near >= far ) throw new Exception( "Falloff near must be below far." );
				return Number( 1 - (1 - Fraction( args, 3 )) * Math.Clamp( (distance - near) / (far - near), 0.0, 1.0 ) );
			case "balance.splash": return Number( Amount( args, 0 ) * Math.Pow( Math.Max( 0.0, 1 - Amount( args, 1 ) / Positive( args, 2 ) ), Positive( args, 3 ) ) );
			case "balance.reloadAmount": return Whole( Math.Clamp( Count( args, 1 ) - Count( args, 0 ), 0L, Count( args, 2 ) ) );
			case "balance.burstDuration":
				var intervals = Math.Max( 0L, Count( args, 0 ) - 1 );
				var pauses = intervals / Size( args, 1 );
				return Number( (intervals - pauses) * 60.0 / Positive( args, 2 ) + pauses * Amount( args, 3 ) );
			case "balance.regen":
				var capacity = Amount( args, 1 );
				var initial = Math.Clamp( Read( args, 0 ), 0.0, capacity );
				var active = Math.Max( 0.0, Amount( args, 3 ) - Amount( args, 4 ) );
				return Number( Math.Clamp( initial + active * Read( args, 2 ), 0.0, capacity ) );
			case "balance.cooldown": return Number( Amount( args, 0 ) / (1 + Amount( args, 1 ) / 100) );
			case "balance.charges": return Whole( Math.Min( Count( args, 1 ), Count( args, 0 ) + Count( args, 2 ) / Size( args, 3 ) ) );
			case "balance.pulses":
				var period = Size( args, 2 );
				return Whole( Math.Max( 0L, Count( args, 1 ) / period - Count( args, 0 ) / period ) );
			case "balance.shotsBeforeOverheat":
				var room = Count( args, 1 ) - Count( args, 0 );
				var gain = Size( args, 2 );
				var net = gain - Count( args, 3 );
				if ( room <= gain ) return Whole( room <= 0 ? 0 : 1 );
				return Whole( net <= 0 ? -1L : 1 + (room - gain + net - 1) / net );
			case "balance.lifesteal": return Number( Math.Min( Math.Min( Amount( args, 0 ), Amount( args, 1 ) ) * Fraction( args, 2 ), Amount( args, 3 ) ) );
			case "balance.captureTime":
				var advantage = Count( args, 0 ) - Count( args, 1 );
				var solo = Amount( args, 2 );
				var extra = Amount( args, 3 );
				return Number( advantage <= 0 ? -1 : solo / (1 + (advantage - 1) * extra) );
			case "balance.respawnWait":
				var elapsed = Count( args, 0 );
				var minimum = Count( args, 1 );
				var wave = Size( args, 2 );
				return Whole( minimum + (wave - (elapsed + minimum) % wave) % wave );
		}
		throw new Exception( "Unknown balance operation." );
	}

	static SBValue Progression( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "progression.xpForLevel": return Whole( Cost( Size( args, 0 ) - 1, Size( args, 1 ), Count( args, 2 ) ) );
			case "progression.levelForXp":
			case "progression.levelProgress":
				var xp = Count( args, 0 );
				var first = Size( args, 1 );
				var step = Count( args, 2 );
				var levels = Levels( xp, first, step );
				if ( name == "progression.levelForXp" ) return Whole( levels + 1 );
				return Number( (xp - Cost( levels, first, step )) / (first + (double)levels * step) );
			case "progression.xpAward":
				var gap = Math.Max( 0L, Size( args, 1 ) - Size( args, 2 ) );
				return Number( Amount( args, 0 ) * Math.Pow( 0.5, gap / Positive( args, 3 ) ) );
			case "progression.restedXp":
				var earned = Amount( args, 0 );
				return Number( earned + Math.Min( Amount( args, 1 ), earned * Amount( args, 2 ) ) );
			case "progression.prestige": return Whole( Math.Floor( Math.Pow( Amount( args, 0 ) / Positive( args, 1 ), Positive( args, 2 ) ) ) );
			case "progression.softCap":
				var stat = Amount( args, 0 );
				var knee = Amount( args, 1 );
				var room = Positive( args, 2 );
				return Number( stat <= knee ? stat : knee + (stat - knee) * room / (stat - knee + room) );
			case "progression.streak": return Number( Amount( args, 0 ) * (1 + Math.Min( (Size( args, 1 ) - 1) * Amount( args, 2 ), Amount( args, 3 ) )) );
			case "progression.upgradeCost": return Whole( Shop( Size( args, 0 ), Count( args, 1 ), Count( args, 2 ), -1 ) );
			case "progression.affordable": return Whole( Shop( Size( args, 1 ), Count( args, 2 ), Count( args, 3 ), Count( args, 0 ) ) );
			case "progression.discount":
				var price = Count( args, 0 );
				return Whole( price - BasisPoints( price, Count( args, 1 ), false ) );
			case "progression.splitReward":
				var pool = Count( args, 0 );
				var members = Size( args, 1 );
				var index = Count( args, 2 );
				if ( index >= members ) throw new Exception( "Reward index outside party." );
				return Whole( pool / members + (index < pool % members ? 1 : 0) );
			case "progression.bundleCost":
				var quantity = Count( args, 0 );
				var single = (double)Count( args, 1 );
				var pack = Size( args, 2 );
				var bundle = (double)Count( args, 3 );
				return Whole( Math.Min( quantity * single, (quantity / pack) * bundle + Math.Min( bundle, (quantity % pack) * single ) ) );
			case "progression.stackSpace":
				var slots = Count( args, 0 );
				var size = Size( args, 1 );
				var partialCount = Count( args, 2 );
				if ( partialCount >= size ) throw new Exception( "Partial stack must be smaller than a full one." );
				return Whole( (double)slots * size + (partialCount > 0 ? size - partialCount : 0) );
			case "progression.pityChance":
				var chance = Fraction( args, 0 );
				var misses = Count( args, 1 );
				var soft = Count( args, 2 );
				var hard = Count( args, 3 );
				if ( hard <= soft ) throw new Exception( "Guarantee must be later than the soft limit." );
				return Number( chance + (1 - chance) * Math.Clamp( (double)(misses - soft) / (hard - soft), 0.0, 1.0 ) );
			case "progression.waveBudget":
				var points = Amount( args, 0 );
				var wave = Size( args, 1 );
				var growth = Amount( args, 2 );
				var party = 1 + (Size( args, 3 ) - 1) * Amount( args, 4 );
				return Number( points == 0 ? 0 : points * party * Math.Pow( 1 + growth, wave - 1 ) );
		}
		throw new Exception( "Unknown progression operation." );
	}

	// Cost of n completed level-ups. Compare integers, without a quadratic root rounding below a threshold.
	// All costs in the VM's range are exact doubles. Larger costs need only compare greater than the XP input.
	static double Cost( double n, double first, double step ) => n * first + n * (n - 1) / 2 * step;

	static long Levels( long xp, long first, long step )
	{
		long low = 0;
		var high = xp / first;
		if ( step == 0 ) return high;
		// 2^50 exceeds the maximum VM integer.
		for ( var i = 0; i < 50 && low < high; i++ )
		{
			var mid = (low + high + 1) / 2;
			if ( Cost( mid, first, step ) <= xp ) low = mid;
			else high = mid - 1;
		}
		return low;
	}

	// Split whole units and remainder so a large price times 10000 cannot overflow a long.
	static long BasisPoints( long price, long rate, bool roundUp )
	{
		if ( rate > 10000 ) throw new Exception( "Basis points must be 0 to 10000." );
		return price / 10000 * rate + (price % 10000 * rate + (roundUp ? 9999 : 0)) / 10000;
	}

	static long Shop( long price, long growth, long count, long budget )
	{
		if ( count > SBVm.MaximumItems || growth > 10000 ) throw new Exception( "Use 0 to 32 upgrades and 0 to 10000 basis points." );
		long total = 0;
		for ( var i = 0; i < count; i++ )
		{
			if ( budget >= 0 && price > budget - total ) return i;
			total += price;
			if ( total > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Upgrade price out of range." );
			if ( i + 1 < count ) price += BasisPoints( price, growth, true );
		}
		return budget < 0 ? total : count;
	}

	static double Motion( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "motion_math.position":
				var dt = Amount( args, 3 );
				return Read( args, 0 ) + (Read( args, 1 ) + 0.5 * Read( args, 2 ) * dt) * dt;
			case "motion_math.velocity": return Read( args, 0 ) + Read( args, 1 ) * Amount( args, 2 );
			case "motion_math.arrivalTime":
				var distance = Amount( args, 0 );
				var speed = Amount( args, 1 );
				var squared = speed * speed + 2 * Read( args, 2 ) * distance;
				if ( distance == 0 ) return 0;
				if ( squared < 0 || squared == 0 && speed == 0 ) return -1;
				return 2 * distance / (speed + Math.Sqrt( squared ));
			case "motion_math.stoppingDistance":
				var initial = Amount( args, 0 );
				return initial * (initial / (2 * Positive( args, 1 )) + Amount( args, 2 ));
			case "motion_math.speedLimit":
				var end = Amount( args, 2 );
				return Math.Sqrt( end * end + 2 * Positive( args, 1 ) * Amount( args, 0 ) );
			case "motion_math.travelTime":
				var length = Amount( args, 0 );
				var cap = Positive( args, 1 );
				var ramps = 1 / Positive( args, 2 ) + 1 / Positive( args, 3 );
				var rampDistance = cap * cap * ramps / 2;
				return length <= rampDistance ? Math.Sqrt( 2 * length * ramps ) : cap * ramps + (length - rampDistance) / cap;
			case "motion_math.jumpSpeed": return Math.Sqrt( 2 * Amount( args, 0 ) * Positive( args, 1 ) );
			case "motion_math.jumpGravity":
				var apex = Positive( args, 1 );
				return 2 * Positive( args, 0 ) / (apex * apex);
			case "motion_math.landingTime":
				var launch = Read( args, 0 );
				var height = Amount( args, 1 );
				var gravity = Positive( args, 2 );
				var impact = Math.Sqrt( launch * launch + 2 * gravity * height );
				// Use the conjugate for downward launches to avoid subtracting nearly equal speeds.
				return launch < 0 ? 2 * height / (impact - launch) : (launch + impact) / gravity;
			case "motion_math.apexHeight":
				var up = Math.Max( 0.0, Read( args, 0 ) );
				return up * up / (2 * Positive( args, 1 ));
			case "motion_math.throwSpeed":
				var time = Positive( args, 1 );
				return Read( args, 0 ) / time + Positive( args, 2 ) * time / 2;
			case "motion_math.projectileDrop":
				var flight = Amount( args, 0 ) / Positive( args, 1 );
				return Positive( args, 2 ) * flight * flight / 2;
			case "motion_math.minLaunchSpeed":
				var range = Amount( args, 0 );
				var rise = Read( args, 1 );
				var direct = Math.Sqrt( range * range + rise * rise );
				return Math.Sqrt( Positive( args, 2 ) * (rise < 0 ? range * range / (direct - rise) : direct + rise) );
			case "motion_math.interceptTime":
				var gap = Amount( args, 0 );
				var closing = Amount( args, 1 ) - Read( args, 2 );
				return gap == 0 ? 0 : closing <= 0 ? -1 : gap / closing;
			case "motion_math.rebound":
				var surface = Read( args, 1 );
				return surface + (surface - Read( args, 0 )) * Fraction( args, 2 );
			case "motion_math.collisionVelocity":
				var velocity = Read( args, 0 );
				var mass = Positive( args, 1 );
				var other = Read( args, 2 );
				var otherMass = Positive( args, 3 );
				return velocity + (1 + Fraction( args, 4 )) * (other - velocity) * otherMass / (mass + otherMass);
			case "motion_math.dragSpeed":
				var v = Read( args, 0 );
				return v / (1 + Math.Abs( v ) * Amount( args, 1 ) * Amount( args, 2 ));
			case "motion_math.terminalSpeed": return Math.Sqrt( Positive( args, 0 ) / Positive( args, 1 ) );
		}
		throw new Exception( "Unknown motion operation." );
	}

	static double Units( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "units.soundDelay":
				var celsius = Read( args, 1 );
				if ( celsius < -50 || celsius > 50 ) throw new Exception( "Use air temperatures from -50 to 50 C." );
				return Amount( args, 0 ) * Inch / (331.3 + 0.606 * celsius);
			case "units.kineticEnergy":
				var speed = Read( args, 1 ) * Inch;
				return Amount( args, 0 ) * speed * speed / 2;
			case "units.wheelSpeed": return Read( args, 0 ) * Math.PI * Positive( args, 1 ) / 30;
		}
		var value = name == "units.area" || name == "units.volume" || name == "units.mass" ? Amount( args, 0 ) : Read( args, 0 );
		return value * (Scale( name, Code( args, 1 ) ) / Scale( name, Code( args, 2 ) ));
	}

	// SI scale of each unit. Keep the dimensions separate, even for conversions between identical codes.
	static double Scale( string name, string unit )
	{
		switch ( name )
		{
			case "units.length":
				if ( unit == "u" ) return Inch;
				if ( unit == "ft" ) return 0.3048;
				if ( unit == "yd" ) return 0.9144;
				if ( unit == "mi" ) return 1609.344;
				if ( unit == "mm" ) return 0.001;
				if ( unit == "cm" ) return 0.01;
				if ( unit == "m" ) return 1;
				if ( unit == "km" ) return 1000;
				break;
			case "units.area":
				if ( unit == "u2" ) return Inch * Inch;
				if ( unit == "ft2" ) return 0.09290304;
				if ( unit == "yd2" ) return 0.83612736;
				if ( unit == "cm2" ) return 0.0001;
				if ( unit == "m2" ) return 1;
				if ( unit == "km2" ) return 1000000;
				if ( unit == "ha" ) return 10000;
				if ( unit == "acre" ) return 4046.8564224;
				break;
			case "units.volume":
				if ( unit == "u3" ) return Inch * Inch * Inch;
				if ( unit == "ft3" ) return 0.028316846592;
				if ( unit == "cm3" ) return 0.000001;
				if ( unit == "m3" ) return 1;
				if ( unit == "L" ) return 0.001;
				if ( unit == "USgal" ) return 0.003785411784;
				break;
			case "units.speed":
				if ( unit == "u/s" ) return Inch;
				if ( unit == "ft/s" ) return 0.3048;
				if ( unit == "m/s" ) return 1;
				if ( unit == "km/h" ) return 1 / 3.6;
				if ( unit == "mph" ) return 0.44704;
				if ( unit == "kt" ) return 1852.0 / 3600;
				break;
			case "units.mass":
				if ( unit == "g" ) return 0.001;
				if ( unit == "kg" ) return 1;
				if ( unit == "t" ) return 1000;
				if ( unit == "oz" ) return 0.028349523125;
				if ( unit == "lb" ) return 0.45359237;
				break;
			case "units.acceleration":
				if ( unit == "u/s2" ) return Inch;
				if ( unit == "ft/s2" ) return 0.3048;
				if ( unit == "m/s2" ) return 1;
				if ( unit == "g" ) return 9.80665;
				break;
			case "units.force":
				if ( unit == "kg*u/s2" ) return Inch;
				if ( unit == "N" ) return 1;
				if ( unit == "kN" ) return 1000;
				if ( unit == "lbf" ) return 4.4482216152605;
				break;
			case "units.energy":
				if ( unit == "kg*u2/s2" ) return Inch * Inch;
				if ( unit == "J" ) return 1;
				if ( unit == "kJ" ) return 1000;
				if ( unit == "Wh" ) return 3600;
				if ( unit == "kWh" ) return 3600000;
				if ( unit == "ft*lbf" ) return 1.3558179483314004;
				break;
		}
		throw new Exception( "Invalid unit for this quantity." );
	}
}
