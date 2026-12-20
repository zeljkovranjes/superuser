/// <summary>Pure geometry: no scene queries, object lookups, player handles or persistent state.</summary>
public static class SBSpatialKit
{
	public static double Read( SBValue value )
	{
		if ( !SBChecker.Number( value.Kind ) || !SuperuserArgumentParser.IsNumber( value.Text ) ) throw new Exception( "Expected a spatial number." );
		var n = SuperuserArgumentParser.ReadNumber( value.Text );
		if ( !double.IsFinite( n ) || Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Spatial number out of range." );
		return n;
	}

	public static double Nonnegative( SBValue value )
	{
		var n = Read( value );
		if ( n < 0 ) throw new Exception( "Expected a nonnegative spatial number." );
		return n;
	}

	public static SBValue Number( double n )
	{
		if ( !double.IsFinite( n ) || Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Spatial result out of range." );
		return SBDataValue.Number( n );
	}

	public static double Radians( double angle ) => (angle % 360.0) * (Math.PI / 180.0);
	public static double Degrees( double angle ) => angle * (180.0 / Math.PI);

	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( name.StartsWith( "vec2." ) ) return Flat( name, args );
		if ( name.StartsWith( "vec3." ) ) return Vector( name, args );
		if ( name.StartsWith( "angles." ) || name.StartsWith( "transform." ) ) return SBSpatialFrame.Call( name, args );
		if ( name.StartsWith( "bounds." ) ) return SBSpatialBounds.Call( name, args );
		if ( name.StartsWith( "path3." ) ) return SBSpatialPath.Call( name, args );
		throw new Exception( "Unknown spatial operation." );
	}

	static SBValue Flat( string name, List<SBValue> args )
	{
		if ( name == "vec2.polar" )
		{
			var yaw = Radians( Read( args[0] ) );
			var length = Nonnegative( args[1] );
			return SBDataValue.Text( SBGeometry.Point( Math.Cos( yaw ) * length, Math.Sin( yaw ) * length, 0 ) );
		}
		var a = SBSpatialVector.Read( args[0] ).Flat();
		switch ( name )
		{
			case "vec2.flatten": return a.Value();
			case "vec2.heading":
				if ( a.Squared == 0 ) throw new Exception( "Heading needs a horizontal direction." );
				return Number( Degrees( Math.Atan2( a.Y, a.X ) ) );
			case "vec2.rotate":
				var turn = Radians( Read( args[1] ) );
				var cos = Math.Cos( turn );
				var sin = Math.Sin( turn );
				return SBDataValue.Text( SBGeometry.Point( a.X * cos - a.Y * sin, a.X * sin + a.Y * cos, 0 ) );
			case "vec2.distance": return Number( a.Sub( SBSpatialVector.Read( args[1] ) ).Horizontal );
			case "vec2.direction":
				var delta = SBSpatialVector.Read( args[1] ).Flat().Sub( a );
				return delta.Squared == 0 ? SBDataValue.Text( "" ) : delta.Unit().Value();
			case "vec2.signed_angle":
				var b = SBSpatialVector.Read( args[1] ).Flat().Units();
				if ( a.Squared == 0 || b.Squared == 0 ) throw new Exception( "Expected nonzero XY directions." );
				a = a.Units();
				return Number( Degrees( Math.Atan2( a.X * b.Y - a.Y * b.X, a.Dot( b ) ) ) );
			case "vec2.side":
			case "vec2.segment_hit":
				var origin = a.Units();
				var line = SBSpatialVector.Read( args[1] ).Units().Sub( origin );
				var start = SBSpatialVector.Read( args[2] ).Units();
				var offset = start.Sub( origin );
				var side = line.X * offset.Y - line.Y * offset.X;
				if ( name == "vec2.side" ) return SBDataValue.Int( Math.Sign( side ) );
				var other = SBSpatialVector.Read( args[3] ).Units().Sub( start );
				var determinant = line.X * other.Y - line.Y * other.X;
				if ( determinant == 0 ) return SBDataValue.Text( "" );
				var t = (offset.X * other.Y - offset.Y * other.X) / determinant;
				var u = -side / determinant;
				if ( t < 0 || t > 1 || u < 0 || u > 1 ) return SBDataValue.Text( "" );
				return SBDataValue.Text( SBGeometry.Point( (origin.X + line.X * t) / 100, (origin.Y + line.Y * t) / 100, 0 ) );
		}
		throw new Exception( "Unknown vec2 operation." );
	}

	static SBValue Vector( string name, List<SBValue> args )
	{
		var a = SBSpatialVector.Read( args[0] );
		switch ( name )
		{
			case "vec3.length_squared": return Number( a.Units().Squared / 10000.0 );
			case "vec3.normalized": return a.Squared == 0 ? SBDataValue.Text( "" ) : a.Unit().Value();
			case "vec3.scale": return a.Scale( Read( args[1] ) ).Value();
			case "vec3.with_length":
			case "vec3.clamp_length":
				var limit = Nonnegative( args[1] );
				var length = a.Length;
				if ( name == "vec3.clamp_length" && length <= limit ) return a.Value();
				return length == 0 ? SBDataValue.Text( "" ) : a.Scale( limit / length ).Value();
			case "vec3.snap":
				var grid = Nonnegative( args[1] );
				if ( grid < 0.01 ) throw new Exception( "Grid spacing must be at least 0.01." );
				return SBDataValue.Text( SBGeometry.Point( Math.Round( a.X / grid ) * grid, Math.Round( a.Y / grid ) * grid, Math.Round( a.Z / grid ) * grid ) );
		}
		var b = SBSpatialVector.Read( args[1] );
		switch ( name )
		{
			case "vec3.add": return a.Add( b ).Value();
			case "vec3.sub": return a.Sub( b ).Value();
			case "vec3.multiply": return SBDataValue.Text( SBGeometry.Point( a.X * b.X, a.Y * b.Y, a.Z * b.Z ) );
			case "vec3.dot": return Number( a.Units().Dot( b.Units() ) / 10000.0 );
			case "vec3.cross": return a.Cross( b ).Value();
			case "vec3.direction":
				var offset = b.Sub( a );
				return offset.Squared == 0 ? SBDataValue.Text( "" ) : offset.Unit().Value();
			case "vec3.distance_squared": return Number( a.Units().Sub( b.Units() ).Squared / 10000.0 );
			case "vec3.angle":
				if ( a.Squared == 0 || b.Squared == 0 ) throw new Exception( "Angle needs two nonzero vectors." );
				return Number( Degrees( Math.Atan2( a.Cross( b ).Length, a.Dot( b ) ) ) );
			case "vec3.lerp": return a.Interpolate( b, Read( args[2] ) ).Value();
			case "vec3.approach":
				var step = Nonnegative( args[2] );
				var distance = b.Sub( a ).Length;
				return step >= distance ? b.Value() : a.Interpolate( b, step / distance ).Value();
			case "vec3.project":
			case "vec3.reject":
			case "vec3.reflect":
				if ( b.Squared == 0 ) return SBDataValue.Text( "" );
				var factor = a.Dot( b ) / b.Squared;
				if ( name == "vec3.project" ) return b.Scale( factor ).Value();
				return a.Along( b, name == "vec3.reflect" ? -2 * factor : -factor ).Value();
			case "vec3.rotate_axis":
				var radians = Radians( Read( args[2] ) );
				if ( b.Squared == 0 ) return SBDataValue.Text( "" );
				var axis = b.Unit();
				var cosine = Math.Cos( radians );
				return a.Scale( cosine ).Along( axis.Cross( a ), Math.Sin( radians ) ).Along( axis, axis.Dot( a ) * (1 - cosine) ).Value();
			case "vec3.closest_on_line":
			case "vec3.closest_on_segment":
				var end = SBSpatialVector.Read( args[2] );
				var edge = end.Sub( b );
				if ( edge.Squared == 0 ) return name == "vec3.closest_on_line" ? SBDataValue.Text( "" ) : b.Value();
				var t = a.Sub( b ).Dot( edge ) / edge.Squared;
				return b.Interpolate( end, name == "vec3.closest_on_segment" ? Math.Clamp( t, 0.0, 1.0 ) : t ).Value();
			case "vec3.plane_distance":
			case "vec3.project_plane":
				var normal = SBSpatialVector.Read( args[2] ).Unit();
				var signed = a.Sub( b ).Dot( normal );
				return name == "vec3.plane_distance" ? Number( signed ) : a.Along( normal, -signed ).Value();
			case "vec3.ray_plane":
				var plane = SBSpatialVector.Read( args[2] ).Units();
				var n = SBSpatialVector.Read( args[3] ).Units();
				var denominator = b.Units().Dot( n );
				if ( denominator == 0 ) return SBDataValue.Text( "" );
				var hit = plane.Sub( a.Units() ).Dot( n ) / denominator;
				return hit < 0 ? SBDataValue.Text( "" ) : a.Along( b, hit ).Value();
			case "vec3.barycentric":
				var origin = b.Units();
				var ab = SBSpatialVector.Read( args[2] ).Units().Sub( origin );
				var ac = SBSpatialVector.Read( args[3] ).Units().Sub( origin );
				var area = ab.Cross( ac );
				if ( area.Squared == 0 ) return SBDataValue.Text( "" );
				var ap = a.Units().Sub( origin );
				var u = ap.Cross( ac ).Dot( area ) / area.Squared;
				var v = ab.Cross( ap ).Dot( area ) / area.Squared;
				return SBDataValue.Text( SBGeometry.Point( 1 - u - v, u, v ) );
			case "vec3.ray_triangle":
				var first = SBSpatialVector.Read( args[2] ).Units();
				var e1 = SBSpatialVector.Read( args[3] ).Units().Sub( first );
				var e2 = SBSpatialVector.Read( args[4] ).Units().Sub( first );
				var ray = b.Units();
				var p = ray.Cross( e2 );
				var determinant = e1.Dot( p );
				if ( determinant == 0 ) return SBDataValue.Text( "" );
				var relative = a.Units().Sub( first );
				var q = relative.Cross( e1 );
				var s = relative.Dot( p ) / determinant;
				var r = ray.Dot( q ) / determinant;
				var depth = e2.Dot( q ) / determinant;
				if ( s < 0 || r < 0 || s + r > 1 || depth < 0 ) return SBDataValue.Text( "" );
				return a.Along( b, depth ).Value();
			case "vec3.triangle_normal":
				a = a.Units();
				var cross = b.Units().Sub( a ).Cross( SBSpatialVector.Read( args[2] ).Units().Sub( a ) );
				return cross.Squared == 0 ? SBDataValue.Text( "" ) : cross.Unit().Value();
			case "vec3.trajectory":
				var acceleration = SBSpatialVector.Read( args[2] );
				var seconds = Nonnegative( args[3] );
				return a.Along( b, seconds ).Along( acceleration, 0.5 * seconds * seconds ).Value();
			case "vec3.intercept_time": return Intercept( b.Sub( a ), SBSpatialVector.Read( args[2] ), Nonnegative( args[3] ) );
			case "vec3.closest_time":
				var separation = SBSpatialVector.Read( args[2] ).Sub( a );
				var velocity = SBSpatialVector.Read( args[3] ).Sub( b );
				return Number( velocity.Squared == 0 ? 0 : Math.Max( 0.0, -separation.Dot( velocity ) / velocity.Squared ) );
		}
		throw new Exception( "Unknown vec3 operation." );
	}

	// Solve |offset + velocity*t| = speed*t. Use the conjugate root to avoid subtracting nearly equal values.
	static SBValue Intercept( SBSpatialVector offset, SBSpatialVector velocity, double speed )
	{
		if ( speed == 0 ) throw new Exception( "Projectile speed must be positive." );
		var c = offset.Squared;
		if ( c == 0 ) return Number( 0 );
		var a = velocity.Squared - speed * speed;
		var b = offset.Dot( velocity );
		var d = b * b - a * c;
		if ( d < 0 || (a >= 0 && b >= 0) ) return Number( -1 );
		var root = Math.Sqrt( d );
		return Number( b < 0 ? c / (root - b) : (-b - root) / a );
	}
}
