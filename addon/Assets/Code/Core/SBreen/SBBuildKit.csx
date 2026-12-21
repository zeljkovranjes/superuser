/// <summary>Pure GMod-style sandbox construction, prop calculations, and server quota math.</summary>
public static class SBBuildKit
{
	public const long MaxInteger = (long)SuperuserArgumentParser.MaximumMagnitude;

	public static SBValue Call( string name, List<SBValue> args )
	{
		foreach ( var arg in args )
			if ( arg.Text.Length > SBVm.MaximumText ) throw new Exception( "Argument exceeds 4096 characters." );
		if ( name.StartsWith( "propcalc." ) ) return SBBuildKitPropCalc.Call( name, args );
		if ( name.StartsWith( "quota." ) ) return SBBuildKitQuota.Call( name, args );
		if ( name.StartsWith( "build." ) ) return Build( name, args );
		throw new Exception( "Unknown BuildKit operation." );
	}

	public static long ReadInt( List<SBValue> args, int index )
	{
		var value = args[index];
		if ( value.Kind != "int" || value.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( value.Text ) )
			throw new Exception( "Expected an integer." );
		var n = SuperuserArgumentParser.ReadInteger( value.Text );
		if ( Math.Abs( n ) > MaxInteger ) throw new Exception( "Integer out of range." );
		return n;
	}

	public static long ReadRangeInt( List<SBValue> args, int index, long min, long max )
	{
		var n = ReadInt( args, index );
		if ( n < min || n > max ) throw new Exception( "Expected an integer from " + min + " to " + max + "." );
		return n;
	}

	public static double ReadNum( List<SBValue> args, int index ) => SBSpatialKit.Read( args[index] );
	public static double ReadNonnegNum( List<SBValue> args, int index ) => SBSpatialKit.Nonnegative( args[index] );

	public static double ReadPosNum( List<SBValue> args, int index )
	{
		var n = ReadNum( args, index );
		if ( n <= 0 ) throw new Exception( "Expected a positive number." );
		return n;
	}

	public static SBValue IntVal( long n )
	{
		if ( Math.Abs( n ) > MaxInteger ) throw new Exception( "Integer result out of range." );
		return SBDataValue.Int( n );
	}

	public static SBValue NumVal( double n ) => SBSpatialKit.Number( n );

	public static void ReadBox( SBValue arg, out SBSpatialVector min, out SBSpatialVector max )
	{
		var shape = SBGeometry.Decode( arg.Text );
		if ( shape is null || shape.Kind != "box" ) throw new Exception( "Expected a box shape." );
		min = new SBSpatialVector( shape.X( 0 ), shape.Y( 0 ), shape.Z( 0 ) );
		max = new SBSpatialVector( shape.X( 1 ), shape.Y( 1 ), shape.Z( 1 ) );
	}

	public static int AxisIndex( string text )
	{
		var lower = text.ToLowerInvariant();
		if ( lower == "x" ) return 0;
		if ( lower == "y" ) return 1;
		if ( lower == "z" ) return 2;
		throw new Exception( "Expected axis x, y or z." );
	}

	public static void FaceDir( string text, out int axis, out int sign )
	{
		var lower = text.ToLowerInvariant();
		switch ( lower )
		{
			case "front": case "+x": case "x": axis = 0; sign = 1; return;
			case "back": case "-x": axis = 0; sign = -1; return;
			case "left": case "+y": case "y": axis = 1; sign = 1; return;
			case "right": case "-y": axis = 1; sign = -1; return;
			case "up": case "+z": case "z": axis = 2; sign = 1; return;
			case "down": case "-z": axis = 2; sign = -1; return;
		}
		throw new Exception( "Expected a face direction: front, back, left, right, up, down, +x, -x, +y, -y, +z or -z." );
	}

	public static double WrapDeg( double degrees )
	{
		var n = degrees % 360.0;
		return n >= 180.0 ? n - 360.0 : n < -180.0 ? n + 360.0 : n;
	}

	// Matches SBSpatialFrame: +X forward, +Y left, +Z up; roll about X, pitch about Y, yaw about Z.
	public static void Basis( SBSpatialVector angles, out SBSpatialVector forward, out SBSpatialVector left, out SBSpatialVector up )
	{
		var pitch = SBSpatialKit.Radians( angles.X );
		var yaw = SBSpatialKit.Radians( angles.Y );
		var roll = SBSpatialKit.Radians( angles.Z );
		var cp = Math.Cos( pitch ); var sp = Math.Sin( pitch );
		var cy = Math.Cos( yaw ); var sy = Math.Sin( yaw );
		var cr = Math.Cos( roll ); var sr = Math.Sin( roll );
		forward = new SBSpatialVector( cp * cy, cp * sy, -sp );
		left = new SBSpatialVector( sr * sp * cy - cr * sy, sr * sp * sy + cr * cy, sr * cp );
		up = new SBSpatialVector( cr * sp * cy + sr * sy, cr * sp * sy - sr * cy, cr * cp );
	}

	static SBValue Orientation( SBSpatialVector forward, SBSpatialVector left, SBSpatialVector up )
	{
		var horizontal = forward.Horizontal;
		var pitch = SBSpatialKit.Degrees( Math.Atan2( -forward.Z, horizontal ) );
		var yaw = horizontal < 1e-12 ? Math.Atan2( -left.X, left.Y ) : Math.Atan2( forward.Y, forward.X );
		var roll = horizontal < 1e-12 ? 0.0 : Math.Atan2( left.Z, up.Z );
		return SBDataValue.Text( SBGeometry.Point( pitch, SBSpatialKit.Degrees( yaw ), SBSpatialKit.Degrees( roll ) ) );
	}

	static SBSpatialVector ShiftAxis( SBSpatialVector v, int axis, double delta )
	{
		return new SBSpatialVector(
			axis == 0 ? v.X + delta : v.X,
			axis == 1 ? v.Y + delta : v.Y,
			axis == 2 ? v.Z + delta : v.Z
		);
	}

	static SBValue Build( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "build.axis_snap":
			{
				var p = SBSpatialVector.Read( args[0] );
				var axis = AxisIndex( args[1].Text );
				var step = ReadNonnegNum( args, 2 );
				if ( step < 0.01 ) throw new Exception( "Snap step must be at least 0.01." );
				var x = axis == 0 ? Math.Round( p.X / step ) * step : p.X;
				var y = axis == 1 ? Math.Round( p.Y / step ) * step : p.Y;
				var z = axis == 2 ? Math.Round( p.Z / step ) * step : p.Z;
				return SBDataValue.Text( SBGeometry.Point( x, y, z ) );
			}
			case "build.grid_snap":
			{
				var p = SBSpatialVector.Read( args[0] );
				var stepXy = ReadNonnegNum( args, 1 );
				var stepZ = ReadNonnegNum( args, 2 );
				if ( stepXy < 0.01 || stepZ < 0.01 ) throw new Exception( "Grid steps must be at least 0.01." );
				var orig = args.Count > 3 ? SBSpatialVector.Read( args[3] ) : new SBSpatialVector( 0, 0, 0 );
				var x = orig.X + Math.Round( (p.X - orig.X) / stepXy ) * stepXy;
				var y = orig.Y + Math.Round( (p.Y - orig.Y) / stepXy ) * stepXy;
				var z = orig.Z + Math.Round( (p.Z - orig.Z) / stepZ ) * stepZ;
				return SBDataValue.Text( SBGeometry.Point( x, y, z ) );
			}
			case "build.angle_snap":
			{
				var a = SBSpatialVector.Read( args[0] );
				var step = ReadPosNum( args, 1 );
				if ( step > 180.0 ) throw new Exception( "Angle snap step cannot exceed 180 degrees." );
				var p = WrapDeg( Math.Round( WrapDeg( a.X ) / step ) * step );
				var y = WrapDeg( Math.Round( WrapDeg( a.Y ) / step ) * step );
				var r = WrapDeg( Math.Round( WrapDeg( a.Z ) / step ) * step );
				return SBDataValue.Text( SBGeometry.Point( p, y, r ) );
			}
			case "build.cardinal_yaw":
			{
				var y = WrapDeg( ReadNum( args, 0 ) );
				return NumVal( WrapDeg( Math.Round( y / 90.0 ) * 90.0 ) );
			}
			case "build.face_normal":
			{
				FaceDir( args[0].Text, out var axis, out var sign );
				return SBDataValue.Text( SBGeometry.Point( axis == 0 ? sign : 0, axis == 1 ? sign : 0, axis == 2 ? sign : 0 ) );
			}
			case "build.stack_offset":
			case "build.stack_next":
			{
				ReadBox( args[0], out var min, out var max );
				FaceDir( args[1].Text, out var axis, out var sign );
				var step = name == "build.stack_next" ? ReadRangeInt( args, 2, 0, SBGeometry.MaxPoints ) : 1L;
				var gapIdx = name == "build.stack_next" ? 3 : 2;
				var gap = args.Count > gapIdx ? ReadNum( args, gapIdx ) : 0.0;
				var extent = axis == 0 ? max.X - min.X : axis == 1 ? max.Y - min.Y : max.Z - min.Z;
				var shift = step * (extent + gap) * sign;
				if ( !double.IsFinite( shift ) || Math.Abs( shift ) > SuperuserArgumentParser.MaximumMagnitude ) return SBDataValue.Text( "" );
				if ( name == "build.stack_offset" )
					return SBDataValue.Text( SBGeometry.Point( axis == 0 ? shift : 0, axis == 1 ? shift : 0, axis == 2 ? shift : 0 ) );
				var newMin = ShiftAxis( min, axis, shift ).Point();
				var newMax = ShiftAxis( max, axis, shift ).Point();
				return SBDataValue.Text( SBGeometry.Box( newMin, newMax ) );
			}
			case "build.stack_relative":
			{
				var size = SBSpatialVector.Read( args[0] );
				if ( size.X < 0 || size.Y < 0 || size.Z < 0 ) throw new Exception( "Prop size cannot be negative." );
				var angles = SBSpatialVector.Read( args[1] );
				FaceDir( args[2].Text, out var axis, out var sign );
				var gap = args.Count > 3 ? ReadNum( args, 3 ) : 0.0;
				Basis( angles, out var f, out var l, out var u );
				var dir = axis == 0 ? f : axis == 1 ? l : u;
				var extent = axis == 0 ? size.X : axis == 1 ? size.Y : size.Z;
				var dist = (extent + gap) * sign;
				if ( !double.IsFinite( dist ) || Math.Abs( dist ) > SuperuserArgumentParser.MaximumMagnitude ) return SBDataValue.Text( "" );
				return dir.Scale( dist ).Value();
			}
			case "build.nudge":
			{
				var p = SBSpatialVector.Read( args[0] );
				var angles = SBSpatialVector.Read( args[1] );
				FaceDir( args[2].Text, out var axis, out var sign );
				var dist = ReadNum( args, 3 );
				Basis( angles, out var f, out var l, out var u );
				var dir = axis == 0 ? f : axis == 1 ? l : u;
				return p.Along( dir, sign * dist ).Value();
			}
			case "build.align_boxes":
			{
				ReadBox( args[0], out var sMin, out var sMax );
				ReadBox( args[1], out var tMin, out var tMax );
				var axis = AxisIndex( args[2].Text );
				var mode = args[3].Text.ToLowerInvariant();
				var gap = args.Count > 4 ? ReadNum( args, 4 ) : 0.0;
				var aMin = axis == 0 ? sMin.X : axis == 1 ? sMin.Y : sMin.Z;
				var aMax = axis == 0 ? sMax.X : axis == 1 ? sMax.Y : sMax.Z;
				var bMin = axis == 0 ? tMin.X : axis == 1 ? tMin.Y : tMin.Z;
				var bMax = axis == 0 ? tMax.X : axis == 1 ? tMax.Y : tMax.Z;
				double delta;
				switch ( mode )
				{
					case "min": delta = bMin - aMin; break;
					case "max": delta = bMax - aMax; break;
					case "center": delta = 0.5 * (bMin + bMax) - 0.5 * (aMin + aMax); break;
					case "before": delta = (bMin - gap) - aMax; break;
					case "after": delta = (bMax + gap) - aMin; break;
					default: throw new Exception( "Expected alignment mode: min, max, center, before or after." );
				}
				return SBDataValue.Text( SBGeometry.Box( ShiftAxis( sMin, axis, delta ).Point(), ShiftAxis( sMax, axis, delta ).Point() ) );
			}
			case "build.place_on_surface":
			{
				ReadBox( args[0], out var min, out var max );
				var surfPoint = SBSpatialVector.Read( args[1] );
				var normal = SBSpatialVector.Read( args[2] );
				if ( normal.Squared == 0 ) throw new Exception( "Expected a nonzero surface normal." );
				var n = normal.Unit();
				var offset = args.Count > 3 ? ReadNum( args, 3 ) : 0.0;
				var half = max.Sub( min ).Scale( 0.5 );
				var clearance = Math.Abs( n.X ) * half.X + Math.Abs( n.Y ) * half.Y + Math.Abs( n.Z ) * half.Z + offset;
				return surfPoint.Along( n, clearance ).Value();
			}
			case "build.mirror_point":
			{
				var p = SBSpatialVector.Read( args[0] );
				var pivot = SBSpatialVector.Read( args[1] );
				var axis = AxisIndex( args[2].Text );
				var x = axis == 0 ? 2.0 * pivot.X - p.X : p.X;
				var y = axis == 1 ? 2.0 * pivot.Y - p.Y : p.Y;
				var z = axis == 2 ? 2.0 * pivot.Z - p.Z : p.Z;
				return SBDataValue.Text( SBGeometry.Point( x, y, z ) );
			}
			case "build.mirror_angles":
			{
				var angles = SBSpatialVector.Read( args[0] );
				var axis = AxisIndex( args[1].Text );
				Basis( angles, out var f, out var l, out var u );
				var mf = new SBSpatialVector( axis == 0 ? -f.X : f.X, axis == 1 ? -f.Y : f.Y, axis == 2 ? -f.Z : f.Z );
				var mu = new SBSpatialVector( axis == 0 ? -u.X : u.X, axis == 1 ? -u.Y : u.Y, axis == 2 ? -u.Z : u.Z );
				var ml = mu.Cross( mf );
				return Orientation( mf, ml, mu );
			}
			case "build.pivot_rotate":
			{
				var p = SBSpatialVector.Read( args[0] );
				var pivot = SBSpatialVector.Read( args[1] );
				var angles = SBSpatialVector.Read( args[2] );
				Basis( angles, out var f, out var l, out var u );
				var rel = p.Sub( pivot );
				var rot = f.Scale( rel.X ).Along( l, rel.Y ).Along( u, rel.Z );
				return pivot.Add( rot ).Value();
			}
			case "build.line_array":
			{
				var start = SBSpatialVector.Read( args[0] );
				var step = SBSpatialVector.Read( args[1] );
				var count = (int)ReadRangeInt( args, 2, 1, SBGeometry.MaxPoints );
				var pts = new string[count];
				for ( var i = 0; i < count; i++ )
				{
					pts[i] = start.Along( step, i ).Point();
					if ( pts[i] == "" ) return SBDataValue.Text( "" );
				}
				return SBDataValue.Text( string.Join( ";", pts ) );
			}
			case "build.ring_array":
			{
				var center = SBSpatialVector.Read( args[0] );
				var radius = ReadPosNum( args, 1 );
				var count = (int)ReadRangeInt( args, 2, 1, SBGeometry.MaxPoints );
				var startYaw = args.Count > 3 ? ReadNum( args, 3 ) : 0.0;
				var sweep = args.Count > 4 ? ReadNum( args, 4 ) : 360.0;
				if ( Math.Abs( sweep ) > 360.0 ) throw new Exception( "Sweep angle cannot exceed 360 degrees." );
				var full = Math.Abs( Math.Abs( sweep ) - 360.0 ) < 1e-9;
				var step = count <= 1 ? 0.0 : full ? sweep / count : sweep / (count - 1);
				var pts = new string[count];
				for ( var i = 0; i < count; i++ )
				{
					var rad = SBSpatialKit.Radians( startYaw + i * step );
					pts[i] = SBGeometry.Point( center.X + Math.Cos( rad ) * radius, center.Y + Math.Sin( rad ) * radius, center.Z );
					if ( pts[i] == "" ) return SBDataValue.Text( "" );
				}
				return SBDataValue.Text( string.Join( ";", pts ) );
			}
			case "build.grid_array":
			{
				var origin = SBSpatialVector.Read( args[0] );
				var stepX = SBSpatialVector.Read( args[1] );
				var stepY = SBSpatialVector.Read( args[2] );
				var cols = (int)ReadRangeInt( args, 3, 1, SBGeometry.MaxPoints );
				var rows = (int)ReadRangeInt( args, 4, 1, SBGeometry.MaxPoints );
				if ( cols * rows > SBGeometry.MaxPoints ) throw new Exception( "Grid array cannot exceed 32 points." );
				var pts = new string[cols * rows];
				var k = 0;
				for ( var r = 0; r < rows; r++ )
				{
					var rowBase = origin.Along( stepY, r );
					for ( var c = 0; c < cols; c++ )
					{
						pts[k] = rowBase.Along( stepX, c ).Point();
						if ( pts[k] == "" ) return SBDataValue.Text( "" );
						k++;
					}
				}
				return SBDataValue.Text( string.Join( ";", pts ) );
			}
			case "build.stair_array":
			{
				var start = SBSpatialVector.Read( args[0] );
				var dir = SBSpatialVector.Read( args[1] ).Flat();
				if ( dir.Squared == 0 ) throw new Exception( "Stair forward direction needs a nonzero XY component." );
				dir = dir.Unit();
				var run = ReadNum( args, 2 );
				var rise = ReadNum( args, 3 );
				var count = (int)ReadRangeInt( args, 4, 1, SBGeometry.MaxPoints );
				var pts = new string[count];
				for ( var i = 0; i < count; i++ )
				{
					pts[i] = SBGeometry.Point( start.X + dir.X * (i * run), start.Y + dir.Y * (i * run), start.Z + i * rise );
					if ( pts[i] == "" ) return SBDataValue.Text( "" );
				}
				return SBDataValue.Text( string.Join( ";", pts ) );
			}
			case "build.arch_array":
			{
				var center = SBSpatialVector.Read( args[0] );
				var yawRad = SBSpatialKit.Radians( ReadNum( args, 1 ) );
				var radius = ReadPosNum( args, 2 );
				var startDeg = ReadNum( args, 3 );
				var endDeg = ReadNum( args, 4 );
				var span = endDeg - startDeg;
				if ( Math.Abs( span ) > 360.0 ) throw new Exception( "Arch span cannot exceed 360 degrees." );
				var count = (int)ReadRangeInt( args, 5, 1, SBGeometry.MaxPoints );
				var leftX = -Math.Sin( yawRad );
				var leftY = Math.Cos( yawRad );
				var full = Math.Abs( Math.Abs( span ) - 360.0 ) < 1e-9;
				var step = count <= 1 ? 0.0 : full ? span / count : span / (count - 1);
				var pts = new string[count];
				for ( var i = 0; i < count; i++ )
				{
					var rad = SBSpatialKit.Radians( startDeg + i * step );
					var along = Math.Cos( rad ) * radius;
					var up = Math.Sin( rad ) * radius;
					pts[i] = SBGeometry.Point( center.X + leftX * along, center.Y + leftY * along, center.Z + up );
					if ( pts[i] == "" ) return SBDataValue.Text( "" );
				}
				return SBDataValue.Text( string.Join( ";", pts ) );
			}
			case "build.rebase_point":
			{
				var p = SBSpatialVector.Read( args[0] );
				var oldOrigin = SBSpatialVector.Read( args[1] );
				var newOrigin = SBSpatialVector.Read( args[2] );
				var yawDelta = args.Count > 3 ? ReadNum( args, 3 ) : 0.0;
				var rel = p.Sub( oldOrigin );
				if ( yawDelta == 0.0 ) return newOrigin.Add( rel ).Value();
				var rad = SBSpatialKit.Radians( yawDelta );
				var cos = Math.Cos( rad );
				var sin = Math.Sin( rad );
				return SBDataValue.Text( SBGeometry.Point(
					newOrigin.X + rel.X * cos - rel.Y * sin,
					newOrigin.Y + rel.X * sin + rel.Y * cos,
					newOrigin.Z + rel.Z
				) );
			}
		}
		throw new Exception( "Unknown build operation." );
	}
}
