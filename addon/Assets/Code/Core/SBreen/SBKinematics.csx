/// <summary>Stateless GMod-inspired movement, platform trajectory and arcade vehicle kinematics. Bounded CPU and memory.</summary>
public static class SBKinematics
{
	const int MaxBounces = 32;
	const int MaxGears = 12;

	static double Checked( double value )
	{
		if ( !double.IsFinite( value ) || Math.Abs( value ) > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( "Kinematics result out of range." );
		return value;
	}

	static SBValue Number( double value ) => SBDataValue.Number( Checked( value ) );
	static SBValue Whole( long value ) => SBDataValue.Int( value );

	static double Read( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( !SBChecker.Number( v.Kind ) || !SuperuserArgumentParser.IsNumber( v.Text ) || (v.Kind == "int" && !SuperuserArgumentParser.IsInteger( v.Text )) )
			throw new Exception( "Expected a kinematics number." );
		var n = SuperuserArgumentParser.ReadNumber( v.Text );
		if ( !double.IsFinite( n ) || Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( "Kinematics number out of range." );
		return n;
	}

	static double Nonnegative( List<SBValue> args, int index )
	{
		var n = Read( args, index );
		if ( n < 0 ) throw new Exception( "Expected a nonnegative kinematics number." );
		return n;
	}

	static double Positive( List<SBValue> args, int index )
	{
		var n = Read( args, index );
		if ( n <= 0 ) throw new Exception( "Expected a positive kinematics number." );
		return n;
	}

	static double Fraction( List<SBValue> args, int index )
	{
		var n = Read( args, index );
		if ( n < 0 || n > 1 ) throw new Exception( "Expected a fraction from 0 to 1." );
		return n;
	}

	static double Range( List<SBValue> args, int index, double min, double max, string label )
	{
		var n = Read( args, index );
		if ( n < min || n > max ) throw new Exception( label );
		return n;
	}

	static bool BoolArg( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( v.Kind != "bool" ) throw new Exception( "Expected a boolean." );
		return v.Text == "true";
	}

	static long WholeArg( List<SBValue> args, int index, long min, long max, string label )
	{
		var v = args[index];
		if ( v.Kind != "int" || v.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( v.Text ) )
			throw new Exception( "Expected a whole integer." );
		var n = SuperuserArgumentParser.ReadInteger( v.Text );
		if ( n < min || n > max ) throw new Exception( label );
		return n;
	}

	static string Code( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( !SBChecker.Text( v.Kind ) || v.Text.Length > 16 ) throw new Exception( "Expected a short mode name." );
		return v.Text;
	}

	static SBGeometry Draft( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( !SBChecker.Text( v.Kind ) ) throw new Exception( "Expected a point draft." );
		var draft = SBGeometry.Decode( v.Text );
		if ( draft is null || draft.Kind != "points" ) throw new Exception( "Expected a valid space point draft." );
		return draft;
	}

	static double Radians( double degrees ) => (degrees % 360.0) * (Math.PI / 180.0);
	static double Degrees( double radians ) => radians * (180.0 / Math.PI);

	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( name.StartsWith( "trajectory." ) ) return Trajectory( name, args );
		if ( name.StartsWith( "motioncalc." ) ) return MotionCalc( name, args );
		if ( name.StartsWith( "vehiclecalc." ) ) return VehicleCalc( name, args );
		throw new Exception( "Unknown kinematics operation." );
	}

	static SBValue Trajectory( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "trajectory.jump_velocity":
			case "trajectory.flight_time":
				var origin = SBSpatialVector.Read( args[0] );
				var target = SBSpatialVector.Read( args[1] );
				var clearance = Nonnegative( args, 2 );
				var gravity = Positive( args, 3 );
				var peakZ = Math.Max( origin.Z, target.Z ) + clearance;
				var vz = Math.Sqrt( 2.0 * gravity * (peakZ - origin.Z) );
				var tUp = vz / gravity;
				var tDown = Math.Sqrt( 2.0 * gravity * (peakZ - target.Z) ) / gravity;
				var total = tUp + tDown;
				if ( name == "trajectory.flight_time" ) return Number( total );
				if ( total == 0 )
				{
					if ( origin.X != target.X || origin.Y != target.Y )
						throw new Exception( "Horizontal jump needs positive clearance or height difference." );
					return SBDataValue.Text( "0,0,0" );
				}
				return new SBSpatialVector( (target.X - origin.X) / total, (target.Y - origin.Y) / total, vz ).Value();

			case "trajectory.apex_point":
				var apexOrigin = SBSpatialVector.Read( args[0] );
				var apexVel = SBSpatialVector.Read( args[1] );
				var apexG = Positive( args, 2 );
				if ( apexVel.Z <= 0 ) return apexOrigin.Value();
				var apexT = apexVel.Z / apexG;
				return SBDataValue.Text( SBGeometry.Point( apexOrigin.X + apexVel.X * apexT, apexOrigin.Y + apexVel.Y * apexT, apexOrigin.Z + 0.5 * apexVel.Z * apexT ) );

			case "trajectory.land_point":
				var landOrigin = SBSpatialVector.Read( args[0] );
				var landVel = SBSpatialVector.Read( args[1] );
				var floorZ = Read( args, 2 );
				var landG = Positive( args, 3 );
				var h = landOrigin.Z - floorZ;
				if ( h < 0 && landVel.Z <= 0 ) return SBDataValue.Text( "" );
				var disc = landVel.Z * landVel.Z + 2.0 * landG * h;
				if ( disc < 0 ) return SBDataValue.Text( "" );
				if ( h == 0 && landVel.Z <= 0 ) return landOrigin.Value();
				var landT = (h > 0 && landVel.Z < 0) ? 2.0 * h / (Math.Sqrt( disc ) - landVel.Z) : (landVel.Z + Math.Sqrt( disc )) / landG;
				return SBDataValue.Text( SBGeometry.Point( landOrigin.X + landVel.X * landT, landOrigin.Y + landVel.Y * landT, floorZ ) );

			case "trajectory.arc_lerp":
				var arcStart = SBSpatialVector.Read( args[0] );
				var arcEnd = SBSpatialVector.Read( args[1] );
				var lift = Read( args, 2 );
				var tLerp = Math.Clamp( Read( args, 3 ), 0.0, 1.0 );
				var lerped = arcStart.Interpolate( arcEnd, tLerp );
				return SBDataValue.Text( SBGeometry.Point( lerped.X, lerped.Y, lerped.Z + 4.0 * lift * tLerp * (1.0 - tLerp) ) );

			case "trajectory.arc_points":
				var ptsOrigin = SBSpatialVector.Read( args[0] );
				var ptsVel = SBSpatialVector.Read( args[1] );
				var ptsG = Positive( args, 2 );
				var ptsDur = Nonnegative( args, 3 );
				var count = (int)WholeArg( args, 4, 2, SBVm.MaximumItems, "Choose 2 to 32 arc samples." );
				var pts = new string[count];
				for ( var i = 0; i < count; i++ )
				{
					var ti = ptsDur * i / (count - 1);
					var p = SBGeometry.Point( ptsOrigin.X + ptsVel.X * ti, ptsOrigin.Y + ptsVel.Y * ti, ptsOrigin.Z + ptsVel.Z * ti - 0.5 * ptsG * ti * ti );
					if ( p == "" ) return SBDataValue.Text( "" );
					pts[i] = p;
				}
				return SBDataValue.Text( string.Join( ";", pts ) );

			case "trajectory.bounce_point":
				var bPos = SBSpatialVector.Read( args[0] );
				var bVel = SBSpatialVector.Read( args[1] );
				var bFloor = Read( args, 2 );
				var bG = Positive( args, 3 );
				var restitution = Fraction( args, 4 );
				var seconds = Nonnegative( args, 5 );
				if ( bPos.Z < bFloor ) throw new Exception( "Origin must be at or above floor_z." );
				var bx = bPos.X + bVel.X * seconds;
				var by = bPos.Y + bVel.Y * seconds;
				var bz = bPos.Z;
				var bvz = bVel.Z;
				var rem = seconds;
				for ( var b = 0; b < MaxBounces && rem > 0; b++ )
				{
					var bh = bz - bFloor;
					var bDisc = bvz * bvz + 2.0 * bG * bh;
					var tHit = (bh > 0 && bvz < 0) ? 2.0 * bh / (Math.Sqrt( bDisc ) - bvz) : (bvz + Math.Sqrt( bDisc )) / bG;
					if ( rem <= tHit )
					{
						bz += bvz * rem - 0.5 * bG * rem * rem;
						rem = 0;
						break;
					}
					bz = bFloor;
					rem -= tHit;
					bvz = Math.Sqrt( bDisc ) * restitution;
					if ( bvz < 1e-4 )
					{
						bz = bFloor;
						rem = 0;
						break;
					}
					if ( restitution == 1.0 )
					{
						var period = 2.0 * bvz / bG;
						if ( period > 1e-6 ) rem %= period;
					}
				}
				return SBDataValue.Text( SBGeometry.Point( bx, by, bz ) );

			case "trajectory.platform_pos":
			case "trajectory.platform_dir":
			case "trajectory.platform_cycle":
				return Platform( name, args );

			case "trajectory.platform_dwell":
				return PlatformDwell( args );

			case "trajectory.ease_point":
				var eStart = SBSpatialVector.Read( args[0] );
				var eEnd = SBSpatialVector.Read( args[1] );
				var eT = Math.Clamp( Read( args, 2 ), 0.0, 1.0 );
				var curve = Code( args, 3 );
				var dir = Code( args, 4 );
				return eStart.Interpolate( eEnd, EaseValue( eT, curve, dir ) ).Value();

			case "trajectory.damp_point":
				var dCur = SBSpatialVector.Read( args[0] );
				var dTarget = SBSpatialVector.Read( args[1] );
				var halfLife = Positive( args, 2 );
				var dampDt = Nonnegative( args, 3 );
				if ( dampDt == 0 ) return dCur.Value();
				return dCur.Interpolate( dTarget, 1.0 - Math.Pow( 0.5, dampDt / halfLife ) ).Value();

			case "trajectory.spring_point":
				var sCur = SBSpatialVector.Read( args[0] );
				var sTarget = SBSpatialVector.Read( args[1] );
				var sVel = SBSpatialVector.Read( args[2] );
				var omega = 2.0 * Math.PI * Positive( args, 3 );
				var springDt = Nonnegative( args, 4 );
				if ( springDt == 0 ) return sCur.Value();
				var decay = Math.Exp( -omega * springDt );
				var dx = sCur.X - sTarget.X;
				var dy = sCur.Y - sTarget.Y;
				var dz = sCur.Z - sTarget.Z;
				return SBDataValue.Text( SBGeometry.Point(
					sTarget.X + (dx + (sVel.X + omega * dx) * springDt) * decay,
					sTarget.Y + (dy + (sVel.Y + omega * dy) * springDt) * decay,
					sTarget.Z + (dz + (sVel.Z + omega * dz) * springDt) * decay ) );

			case "trajectory.pendulum_point":
				var pivot = SBSpatialVector.Read( args[0] );
				var pLen = Positive( args, 1 );
				var maxAng = Range( args, 2, 0.0, 90.0, "Pendulum amplitude must be 0 to 90 degrees." );
				var periodP = Positive( args, 3 );
				var pElapsed = Nonnegative( args, 4 );
				var pYaw = args.Count > 5 ? Radians( Read( args, 5 ) ) : 0.0;
				var theta = (maxAng * (Math.PI / 180.0)) * Math.Cos( 2.0 * Math.PI * (pElapsed % periodP) / periodP );
				var horiz = pLen * Math.Sin( theta );
				return SBDataValue.Text( SBGeometry.Point(
					pivot.X + horiz * Math.Cos( pYaw ),
					pivot.Y + horiz * Math.Sin( pYaw ),
					pivot.Z - pLen * Math.Cos( theta ) ) );

			case "trajectory.orbit_point":
				var center = SBSpatialVector.Read( args[0] );
				var oRadius = Nonnegative( args, 1 );
				var oHeight = Read( args, 2 );
				var angSpeed = Read( args, 3 );
				var oElapsed = Nonnegative( args, 4 );
				var startAng = args.Count > 5 ? Read( args, 5 ) : 0.0;
				var orbRad = Radians( startAng + angSpeed * oElapsed );
				return SBDataValue.Text( SBGeometry.Point(
					center.X + oRadius * Math.Cos( orbRad ),
					center.Y + oRadius * Math.Sin( orbRad ),
					center.Z + oHeight ) );

			case "trajectory.hermite_point":
				var p0 = SBSpatialVector.Read( args[0] );
				var v0 = SBSpatialVector.Read( args[1] );
				var p1 = SBSpatialVector.Read( args[2] );
				var v1 = SBSpatialVector.Read( args[3] );
				var hDur = Positive( args, 4 );
				var hElapsed = Read( args, 5 );
				var ht = Math.Clamp( hElapsed / hDur, 0.0, 1.0 );
				var ht2 = ht * ht;
				var ht3 = ht2 * ht;
				var h00 = 2.0 * ht3 - 3.0 * ht2 + 1.0;
				var h10 = ht3 - 2.0 * ht2 + ht;
				var h01 = -2.0 * ht3 + 3.0 * ht2;
				var h11 = ht3 - ht2;
				return p0.Scale( h00 ).Along( v0, hDur * h10 ).Along( p1, h01 ).Along( v1, hDur * h11 ).Value();
		}
		throw new Exception( "Unknown trajectory operation." );
	}

	static SBValue Platform( string name, List<SBValue> args )
	{
		var draft = Draft( args, 0 );
		var speed = Positive( args, 1 );
		var modeIndex = name == "trajectory.platform_cycle" ? 2 : 3;
		var mode = Code( args, modeIndex );
		if ( mode != "once" && mode != "pingpong" && mode != "loop" && mode != "circuit" )
			throw new Exception( "Platform mode must be once, pingpong, loop or circuit." );
		var n = draft.Count;
		var segCount = mode == "circuit" && n > 1 ? n : n - 1;
		var cum = new double[segCount + 1];
		for ( var i = 0; i < segCount; i++ )
		{
			var next = (i + 1) % n;
			var dx = draft.X( next ) - draft.X( i );
			var dy = draft.Y( next ) - draft.Y( i );
			var dz = draft.Z( next ) - draft.Z( i );
			cum[i + 1] = cum[i] + Math.Sqrt( dx * dx + dy * dy + dz * dz );
		}
		var totalLen = cum[segCount];
		if ( name == "trajectory.platform_cycle" )
			return Number( (mode == "pingpong" ? 2.0 * totalLen : totalLen) / speed );
		if ( totalLen == 0 ) return name == "trajectory.platform_pos" ? SBDataValue.Text( draft.At( 0 ) ) : SBDataValue.Text( "" );
		var elapsed = Nonnegative( args, 2 );
		var raw = speed * elapsed;
		var reverse = false;
		double d;
		if ( mode == "once" )
		{
			if ( raw >= totalLen )
				return name == "trajectory.platform_pos" ? SBDataValue.Text( draft.At( n - 1 ) ) : SBDataValue.Text( "" );
			d = raw;
		}
		else if ( mode == "pingpong" )
		{
			var cycle = 2.0 * totalLen;
			var m = raw % cycle;
			if ( m <= totalLen ) d = m;
			else { d = cycle - m; reverse = true; }
		}
		else
		{
			d = raw % totalLen;
		}
		var seg = 0;
		for ( var i = 0; i < segCount; i++ )
		{
			if ( cum[i + 1] <= cum[i] ) continue;
			seg = i;
			if ( d <= cum[i + 1] ) break;
		}
		var aIdx = seg;
		var bIdx = (seg + 1) % n;
		var a = SBSpatialVector.At( draft, aIdx );
		var b = SBSpatialVector.At( draft, bIdx );
		if ( name == "trajectory.platform_dir" )
		{
			var delta = reverse ? a.Sub( b ) : b.Sub( a );
			return delta.Squared == 0 ? SBDataValue.Text( "" ) : delta.Unit().Value();
		}
		var span = cum[seg + 1] - cum[seg];
		var t = span == 0 ? 0.0 : (d - cum[seg]) / span;
		return a.Interpolate( b, t ).Value();
	}

	static SBValue PlatformDwell( List<SBValue> args )
	{
		var draft = Draft( args, 0 );
		var speed = Positive( args, 1 );
		var dwell = Nonnegative( args, 2 );
		var elapsed = Nonnegative( args, 3 );
		var pingpong = BoolArg( args, 4 );
		var n = draft.Count;
		if ( n == 1 ) return SBDataValue.Text( draft.At( 0 ) );
		var moveT = new double[n - 1];
		var oneWay = 0.0;
		for ( var i = 0; i < n - 1; i++ )
		{
			var dx = draft.X( i + 1 ) - draft.X( i );
			var dy = draft.Y( i + 1 ) - draft.Y( i );
			var dz = draft.Z( i + 1 ) - draft.Z( i );
			moveT[i] = Math.Sqrt( dx * dx + dy * dy + dz * dz ) / speed;
			oneWay += dwell + moveT[i];
		}
		if ( oneWay == 0 ) return SBDataValue.Text( draft.At( pingpong ? 0 : n - 1 ) );
		if ( !pingpong )
		{
			if ( elapsed >= oneWay ) return SBDataValue.Text( draft.At( n - 1 ) );
			return EvalDwellLeg( draft, moveT, elapsed, dwell, false );
		}
		var cycle = 2.0 * oneWay;
		var m = elapsed % cycle;
		if ( m < oneWay ) return EvalDwellLeg( draft, moveT, m, dwell, false );
		return EvalDwellLeg( draft, moveT, m - oneWay, dwell, true );
	}

	static SBValue EvalDwellLeg( SBGeometry draft, double[] moveT, double t, double dwell, bool backward )
	{
		var n = draft.Count;
		var cursor = 0.0;
		for ( var step = 0; step < n - 1; step++ )
		{
			var idx = backward ? n - 1 - step : step;
			var next = backward ? idx - 1 : idx + 1;
			var segTime = backward ? moveT[next] : moveT[idx];
			if ( t < cursor + dwell ) return SBDataValue.Text( draft.At( idx ) );
			cursor += dwell;
			if ( segTime > 0 && t < cursor + segTime )
			{
				var frac = (t - cursor) / segTime;
				return SBSpatialVector.At( draft, idx ).Interpolate( SBSpatialVector.At( draft, next ), frac ).Value();
			}
			cursor += segTime;
		}
		return SBDataValue.Text( draft.At( backward ? 0 : n - 1 ) );
	}

	static double EaseValue( double t, string curve, string direction )
	{
		if ( curve == "linear" )
		{
			if ( direction == "in" || direction == "out" || direction == "inOut" ) return t;
			throw new Exception( "Unknown easing direction." );
		}
		if ( curve == "smootherstep" )
		{
			if ( direction == "in" || direction == "out" || direction == "inOut" )
				return t * t * t * (t * (6.0 * t - 15.0) + 10.0);
			throw new Exception( "Unknown easing direction." );
		}
		if ( direction == "in" ) return EaseIn( t, curve );
		if ( direction == "out" ) return 1.0 - EaseIn( 1.0 - t, curve );
		if ( direction == "inOut" ) return t < 0.5 ? EaseIn( 2.0 * t, curve ) / 2.0 : 1.0 - EaseIn( 2.0 - 2.0 * t, curve ) / 2.0;
		throw new Exception( "Unknown easing direction." );
	}

	static double EaseIn( double t, string curve )
	{
		switch ( curve )
		{
			case "quad": return t * t;
			case "cubic": return t * t * t;
			case "quart": return t * t * t * t;
			case "quint": return t * t * t * t * t;
			case "sine": return t == 1.0 ? 1.0 : 1.0 - Math.Cos( t * Math.PI / 2.0 );
			case "circ": return 1.0 - Math.Sqrt( 1.0 - t * t );
			case "expo": return t == 0.0 ? 0.0 : Math.Pow( 2.0, 10.0 * (t - 1.0) );
			case "back": return t * t * (2.70158 * t - 1.70158);
		}
		throw new Exception( "Unknown easing curve." );
	}

	static SBValue MotionCalc( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "motioncalc.ground_accel":
				var gVel = SBSpatialVector.Read( args[0] );
				var gDir = SBSpatialVector.Read( args[1] );
				var gWish = Nonnegative( args, 2 );
				var gAccel = Nonnegative( args, 3 );
				var gDt = Nonnegative( args, 4 );
				if ( gDir.Squared == 0 || gWish == 0 || gAccel == 0 || gDt == 0 ) return gVel.Value();
				var gu = gDir.Unit();
				var gAdd = gWish - gVel.Dot( gu );
				if ( gAdd <= 0 ) return gVel.Value();
				return gVel.Along( gu, Math.Min( gAccel * gWish * gDt, gAdd ) ).Value();

			case "motioncalc.air_accel":
				var aVel = SBSpatialVector.Read( args[0] );
				var aDir = SBSpatialVector.Read( args[1] );
				var aWish = Nonnegative( args, 2 );
				var aAccel = Nonnegative( args, 3 );
				var aDt = Nonnegative( args, 4 );
				var aCap = args.Count > 5 ? Nonnegative( args, 5 ) : 30.0;
				if ( aDir.Squared == 0 || aWish == 0 || aAccel == 0 || aDt == 0 ) return aVel.Value();
				var au = aDir.Unit();
				var aAdd = Math.Min( aWish, aCap ) - aVel.Dot( au );
				if ( aAdd <= 0 ) return aVel.Value();
				return aVel.Along( au, Math.Min( aAccel * aWish * aDt, aAdd ) ).Value();

			case "motioncalc.friction":
				var fVel = SBSpatialVector.Read( args[0] );
				var friction = Nonnegative( args, 1 );
				var stopSpeed = Nonnegative( args, 2 );
				var fDt = Nonnegative( args, 3 );
				var speed = fVel.Length;
				if ( speed < 1e-4 ) return SBDataValue.Text( "0,0,0" );
				var control = speed < stopSpeed ? stopSpeed : speed;
				var nextSpeed = Math.Max( 0.0, speed - control * friction * fDt );
				return fVel.Scale( nextSpeed / speed ).Value();

			case "motioncalc.wish_dir":
				var yaw = Radians( Read( args, 0 ) );
				var fwdIn = Read( args, 1 );
				var rightIn = Read( args, 2 );
				var cy = Math.Cos( yaw );
				var sy = Math.Sin( yaw );
				var wx = cy * fwdIn + sy * rightIn;
				var wy = sy * fwdIn - cy * rightIn;
				var wLen = Math.Sqrt( wx * wx + wy * wy );
				if ( wLen < 1e-12 ) return SBDataValue.Text( "0,0,0" );
				return SBDataValue.Text( SBGeometry.Point( wx / wLen, wy / wLen, 0.0 ) );

			case "motioncalc.slide_velocity":
				var sVel = SBSpatialVector.Read( args[0] );
				var sNorm = SBSpatialVector.Read( args[1] ).Unit();
				var overbounce = args.Count > 2 ? Range( args, 2, 1.0, 2.0, "Overbounce must be from 1 to 2." ) : 1.0;
				var into = sVel.Dot( sNorm );
				return into >= 0 ? sVel.Value() : sVel.Along( sNorm, -into * overbounce ).Value();

			case "motioncalc.slope_angle":
				var slNorm = SBSpatialVector.Read( args[0] ).Unit();
				return Number( Degrees( Math.Acos( Math.Clamp( slNorm.Z, -1.0, 1.0 ) ) ) );

			case "motioncalc.walkable":
				var wNorm = SBSpatialVector.Read( args[0] ).Unit();
				var maxSlope = args.Count > 1 ? Range( args, 1, 0.0, 89.9, "Max slope must be 0 to 89.9 degrees." ) : 45.572996;
				return SBDataValue.Bool( wNorm.Z >= Math.Cos( Radians( maxSlope ) ) - 1e-9 );

			case "motioncalc.jump_range":
				var hSpeed = Nonnegative( args, 0 );
				var jSpeed = Nonnegative( args, 1 );
				var jGravity = Positive( args, 2 );
				var jRise = args.Count > 3 ? Read( args, 3 ) : 0.0;
				var jDisc = jSpeed * jSpeed - 2.0 * jGravity * jRise;
				if ( jDisc < 0 ) return Number( -1.0 );
				var jTime = jRise < 0 && jSpeed == 0 ? Math.Sqrt( -2.0 * jRise / jGravity ) : (jSpeed + Math.Sqrt( jDisc )) / jGravity;
				return Number( hSpeed * jTime );

			case "motioncalc.move_cap":
				var walk = Nonnegative( args, 0 );
				var run = Nonnegative( args, 1 );
				var crouchFactor = Fraction( args, 2 );
				var sprint = BoolArg( args, 3 );
				var crouch = BoolArg( args, 4 );
				return Number( crouch ? walk * crouchFactor : sprint ? run : walk );

			case "motioncalc.gravity_scale":
				var baseG = Nonnegative( args, 0 );
				var gScale = Nonnegative( args, 1 );
				var vz = Read( args, 2 );
				var fallMult = args.Count > 3 ? Nonnegative( args, 3 ) : 1.0;
				return Number( vz < 0 ? baseG * gScale * fallMult : baseG * gScale );

			case "motioncalc.buoyancy":
				var sub = Fraction( args, 0 );
				var fluid = Nonnegative( args, 1 );
				var body = Positive( args, 2 );
				var bGrav = Positive( args, 3 );
				return Number( bGrav * ((fluid / body) * sub - 1.0) );

			case "motioncalc.water_drag":
				var wVel = SBSpatialVector.Read( args[0] );
				var drag = Nonnegative( args, 1 );
				var wDt = Nonnegative( args, 2 );
				return wVel.Scale( Math.Exp( -drag * wDt ) ).Value();

			case "motioncalc.ladder_velocity":
				var upIn = Read( args, 0 );
				var rightLad = Read( args, 1 );
				var climb = Nonnegative( args, 2 );
				var lNorm = SBSpatialVector.Read( args[3] ).Flat();
				if ( lNorm.Squared == 0 ) throw new Exception( "Ladder normal needs a nonzero horizontal direction." );
				var ln = lNorm.Unit();
				var lDir = new SBSpatialVector( -ln.Y * rightLad, ln.X * rightLad, upIn );
				var lLen = lDir.Length;
				if ( lLen == 0 || climb == 0 ) return SBDataValue.Text( "0,0,0" );
				return lDir.Scale( lLen > 1.0 ? climb / lLen : climb ).Value();

			case "motioncalc.noclip_velocity":
				var nf = SBSpatialVector.Read( args[0] );
				var nr = SBSpatialVector.Read( args[1] );
				var nu = SBSpatialVector.Read( args[2] );
				var fi = Read( args, 3 );
				var ri = Read( args, 4 );
				var ui = Read( args, 5 );
				var nSpeed = Nonnegative( args, 6 );
				var inLen = Math.Sqrt( fi * fi + ri * ri + ui * ui );
				if ( inLen == 0 || nSpeed == 0 ) return SBDataValue.Text( "0,0,0" );
				var nScale = inLen > 1.0 ? nSpeed / inLen : nSpeed;
				return nf.Scale( fi * nScale ).Along( nr, ri * nScale ).Along( nu, ui * nScale ).Value();

			case "motioncalc.coyote_ready":
				var sinceGround = Nonnegative( args, 0 );
				var coyoteWin = Nonnegative( args, 1 );
				var sinceJump = Nonnegative( args, 2 );
				var bufferWin = Nonnegative( args, 3 );
				return SBDataValue.Bool( sinceGround <= coyoteWin && sinceJump <= bufferWin );

			case "motioncalc.optimal_strafe":
				var oSpeed = Nonnegative( args, 0 );
				var oWish = Nonnegative( args, 1 );
				var oAccel = Nonnegative( args, 2 );
				var oDt = Nonnegative( args, 3 );
				var oCap = args.Count > 4 ? Nonnegative( args, 4 ) : 30.0;
				if ( oSpeed == 0 ) return Number( 0.0 );
				var cosOpt = Math.Clamp( (Math.Min( oWish, oCap ) - oAccel * oWish * oDt) / oSpeed, -1.0, 1.0 );
				return Number( Degrees( Math.Acos( cosOpt ) ) );

			case "motioncalc.bob_offset":
				var bSpeed = Nonnegative( args, 0 );
				var bMax = Positive( args, 1 );
				var bTime = Nonnegative( args, 2 );
				var bAmp = Nonnegative( args, 3 );
				var bFreq = Nonnegative( args, 4 );
				return Number( bAmp * Math.Clamp( bSpeed / bMax, 0.0, 1.0 ) * Math.Sin( 2.0 * Math.PI * bFreq * bTime ) );
		}
		throw new Exception( "Unknown motioncalc operation." );
	}

	static SBValue VehicleCalc( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "vehiclecalc.ackermann_inner":
			case "vehiclecalc.ackermann_outer":
				var steer = Range( args, 0, -89.9, 89.9, "Steer angle must be from -89.9 to 89.9 degrees." );
				var wheelbase = Positive( args, 1 );
				var track = Positive( args, 2 );
				if ( steer == 0 ) return Number( 0.0 );
				var turnR = wheelbase / Math.Tan( Radians( Math.Abs( steer ) ) );
				var offset = name == "vehiclecalc.ackermann_inner" ? -0.5 * track : 0.5 * track;
				var angle = Degrees( Math.Atan2( wheelbase, turnR + offset ) );
				return Number( steer < 0 ? -angle : angle );

			case "vehiclecalc.turn_radius":
				var rBase = Positive( args, 0 );
				var rSteer = Math.Abs( Read( args, 1 ) );
				if ( rSteer < 0.01 || rSteer >= 90.0 )
					throw new Exception( "Steer angle magnitude must be from 0.01 to below 90 degrees." );
				return Number( rBase / Math.Tan( Radians( rSteer ) ) );

			case "vehiclecalc.turn_rate":
				var trSpeed = Read( args, 0 );
				var trBase = Positive( args, 1 );
				var trSteer = Range( args, 2, -89.9, 89.9, "Steer angle must be from -89.9 to 89.9 degrees." );
				return Number( Degrees( trSpeed * Math.Tan( Radians( trSteer ) ) / trBase ) );

			case "vehiclecalc.speed_steer":
				var stIn = Range( args, 0, -1.0, 1.0, "Steer input must be from -1 to 1." );
				var stSpeed = Math.Abs( Read( args, 1 ) );
				var maxSteer = Range( args, 2, 0.0, 89.9, "Max steer angle must be from 0 to 89.9 degrees." );
				var highSpeed = Positive( args, 3 );
				var minRatio = Fraction( args, 4 );
				var stT = Math.Clamp( stSpeed / highSpeed, 0.0, 1.0 );
				return Number( stIn * maxSteer * (1.0 - (1.0 - minRatio) * stT) );

			case "vehiclecalc.wheel_rpm":
				return Number( Read( args, 0 ) * 30.0 / (Math.PI * Positive( args, 1 )) );

			case "vehiclecalc.wheel_spin":
				var wsAng = Read( args, 0 ) % 360.0;
				var wsSpeed = Read( args, 1 );
				var wsRad = Positive( args, 2 );
				var wsDt = Nonnegative( args, 3 );
				var revFrac = (wsSpeed * wsDt / (2.0 * Math.PI * wsRad)) % 1.0;
				var nextAng = (wsAng + revFrac * 360.0) % 360.0;
				if ( nextAng < 0 ) nextAng += 360.0;
				if ( nextAng >= 360.0 ) nextAng = 0.0;
				return Number( nextAng );

			case "vehiclecalc.slip_angle":
				var fwdSpd = Read( args, 0 );
				var latSpd = Read( args, 1 );
				if ( fwdSpd == 0 && latSpd == 0 ) return Number( 0.0 );
				return Number( Degrees( Math.Atan2( latSpd, fwdSpd ) ) );

			case "vehiclecalc.slip_ratio":
				var wSpd = Read( args, 0 );
				var vSpd = Read( args, 1 );
				var denom = Math.Max( Math.Abs( vSpd ), Math.Abs( wSpd ) );
				if ( denom < 1e-6 ) return Number( 0.0 );
				return Number( Math.Clamp( (wSpd - vSpd) / denom, -1.0, 1.0 ) );

			case "vehiclecalc.grip_curve":
				var slipDeg = Math.Min( Math.Abs( Read( args, 0 ) ), 90.0 );
				var peakSlip = Positive( args, 1 );
				if ( peakSlip >= 90.0 ) throw new Exception( "Peak slip angle must be below 90 degrees." );
				var minGrip = Fraction( args, 2 );
				if ( slipDeg <= peakSlip )
				{
					var gt = slipDeg / peakSlip;
					return Number( gt * (2.0 - gt) );
				}
				var ft = (slipDeg - peakSlip) / (90.0 - peakSlip);
				return Number( 1.0 - (1.0 - minGrip) * (ft * ft * (3.0 - 2.0 * ft)) );

			case "vehiclecalc.suspension_force":
				var rest = Positive( args, 0 );
				var curLen = Nonnegative( args, 1 );
				var prevLen = Nonnegative( args, 2 );
				var springK = Nonnegative( args, 3 );
				var damperC = Nonnegative( args, 4 );
				var sDt = Positive( args, 5 );
				if ( curLen >= rest ) return Number( 0.0 );
				var comp = rest - curLen;
				var compVel = (prevLen - curLen) / sDt;
				return Number( Math.Max( 0.0, springK * comp + damperC * compVel ) );

			case "vehiclecalc.axle_load":
				var totalLoad = Nonnegative( args, 0 );
				var baseFrac = Fraction( args, 1 );
				var accelG = Read( args, 2 );
				var cgH = Nonnegative( args, 3 );
				var axBase = Positive( args, 4 );
				return Number( Math.Clamp( totalLoad * (baseFrac + accelG * (cgH / axBase)), 0.0, totalLoad ) );

			case "vehiclecalc.engine_rpm":
				var wRpm = Math.Abs( Read( args, 0 ) );
				var gearR = Math.Abs( Read( args, 1 ) );
				var finalD = Positive( args, 2 );
				var idleRpm = Nonnegative( args, 3 );
				var maxRpm = Read( args, 4 );
				if ( maxRpm < idleRpm ) throw new Exception( "max_rpm must be at least idle_rpm." );
				return Number( Math.Clamp( wRpm * gearR * finalD, idleRpm, maxRpm ) );

			case "vehiclecalc.auto_gear":
				var rpm = Nonnegative( args, 0 );
				var maxGear = WholeArg( args, 2, 1, MaxGears, "max_gear must be from 1 to 12." );
				var curGear = WholeArg( args, 1, 1, maxGear, "current_gear must be from 1 to max_gear." );
				var upRpm = Read( args, 3 );
				var downRpm = Nonnegative( args, 4 );
				if ( upRpm <= downRpm ) throw new Exception( "upshift_rpm must exceed downshift_rpm." );
				if ( rpm >= upRpm && curGear < maxGear ) return Whole( curGear + 1 );
				if ( rpm <= downRpm && curGear > 1 ) return Whole( curGear - 1 );
				return Whole( curGear );

			case "vehiclecalc.torque_factor":
				var tRpm = Nonnegative( args, 0 );
				var tIdle = Nonnegative( args, 1 );
				var tPeak = Read( args, 2 );
				var tMax = Read( args, 3 );
				if ( tPeak <= tIdle || tMax <= tPeak ) throw new Exception( "Require idle_rpm < peak_rpm < max_rpm." );
				var minFactor = args.Count > 4 ? Fraction( args, 4 ) : 0.4;
				if ( tRpm >= tMax ) return Number( 0.0 );
				if ( tRpm <= tIdle ) return Number( minFactor );
				if ( tRpm <= tPeak )
				{
					var rt = (tRpm - tIdle) / (tPeak - tIdle);
					return Number( minFactor + (1.0 - minFactor) * (rt * rt * (3.0 - 2.0 * rt)) );
				}
				var dt = (tRpm - tPeak) / (tMax - tPeak);
				return Number( 1.0 - dt * dt * (3.0 - 2.0 * dt) );

			case "vehiclecalc.drag_step":
				var dSpeed = Read( args, 0 );
				var rolling = Nonnegative( args, 1 );
				var aero = Nonnegative( args, 2 );
				var dDt = Nonnegative( args, 3 );
				if ( dSpeed == 0 || dDt == 0 ) return Number( dSpeed );
				var mag = Math.Abs( dSpeed );
				var nextMag = Math.Max( 0.0, mag - (rolling + aero * mag * mag) * dDt );
				return Number( dSpeed < 0 ? -nextMag : nextMag );
		}
		throw new Exception( "Unknown vehiclecalc operation." );
	}
}
