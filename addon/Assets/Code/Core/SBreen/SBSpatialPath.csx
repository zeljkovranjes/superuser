/// <summary>Open paths use 3D arc length. Polygon calls instead close and validate the XY footprint using space.prism rules.</summary>
public sealed class SBSpatialPath
{
	readonly SBGeometry _points;
	readonly double[] _lengths;
	double Length => _lengths[_points.Count - 1];

	SBSpatialPath( SBGeometry draft )
	{
		_points = draft;
		_lengths = new double[draft.Count];
		for ( var i = 1; i < draft.Count; i++ )
		{
			var x = draft.X( i ) - draft.X( i - 1 );
			var y = draft.Y( i ) - draft.Y( i - 1 );
			var z = draft.Z( i ) - draft.Z( i - 1 );
			_lengths[i] = _lengths[i - 1] + Math.Sqrt( x * x + y * y + z * z );
		}
	}

	// At a corner take the incoming tangent. Skip coincident points, including repeated starts.
	int Segment( double distance, int first )
	{
		for ( var i = first; i < _points.Count; i++ )
			if ( _lengths[i] >= distance && _lengths[i] > _lengths[i - 1] ) return i;
		return 0;
	}

	string Sample( double distance, int edge )
	{
		if ( edge == 0 || distance <= 0 ) return _points.At( 0 );
		if ( distance >= Length ) return _points.At( _points.Count - 1 );
		var i = edge - 1;
		var t = (distance - _lengths[i]) / (_lengths[edge] - _lengths[i]);
		return SBGeometry.Point( _points.X( i ) + (_points.X( edge ) - _points.X( i )) * t,
			_points.Y( i ) + (_points.Y( edge ) - _points.Y( i )) * t, _points.Z( i ) + (_points.Z( edge ) - _points.Z( i )) * t );
	}

	SBValue At( double distance, bool tangent )
	{
		distance = Math.Clamp( distance, 0.0, Length );
		var edge = Segment( distance, 1 );
		if ( !tangent ) return SBDataValue.Text( Sample( distance, edge ) );
		if ( edge == 0 ) return SBDataValue.Text( "" );
		return SBSpatialVector.At( _points, edge ).Sub( SBSpatialVector.At( _points, edge - 1 ) ).Unit().Value();
	}

	SBValue Resample( SBValue count )
	{
		if ( count.Kind != "int" || !SuperuserArgumentParser.IsInteger( count.Text ) ) throw new Exception( "Expected a sample count." );
		var n = SuperuserArgumentParser.ReadInteger( count.Text );
		if ( n < 2 || n > SBGeometry.MaxPoints ) throw new Exception( "Choose 2 to 32 path samples." );
		var points = new string[(int)n];
		points[0] = _points.At( 0 );
		points[points.Length - 1] = _points.At( _points.Count - 1 );
		var edge = 1;
		for ( var i = 1; i < points.Length - 1; i++ )
		{
			var distance = Length * i / (points.Length - 1);
			if ( Length > 0 ) edge = Segment( distance, edge );
			points[i] = Sample( distance, edge );
			if ( points[i] == "" ) return SBDataValue.Text( "" );
		}
		return SBDataValue.Text( string.Join( ";", points ) );
	}

	// Squared distances in integer hundredths stay below 2^53 even at the world limits.
	static SBValue NearestIndex( SBGeometry points, SBSpatialVector point )
	{
		var x = Math.Round( point.X * 100 );
		var y = Math.Round( point.Y * 100 );
		var z = Math.Round( point.Z * 100 );
		var best = -1.0;
		var index = 0;
		for ( var i = 0; i < points.Count; i++ )
		{
			var dx = x - X( points, i );
			var dy = y - Y( points, i );
			var dz = z - Math.Round( points.Z( i ) * 100 );
			var distance = dx * dx + dy * dy + dz * dz;
			if ( best >= 0 && distance >= best ) continue;
			best = distance;
			index = i;
		}
		return SBDataValue.Int( index );
	}

	SBValue Nearest( string name, SBSpatialVector point, double ahead )
	{
		var best = -1.0;
		var along = 0.0;
		for ( var i = 0; i < _points.Count; i++ )
		{
			var x = point.X - _points.X( i );
			var y = point.Y - _points.Y( i );
			var z = point.Z - _points.Z( i );
			var at = _lengths[i];
			if ( i + 1 < _points.Count )
			{
				var dx = _points.X( i + 1 ) - _points.X( i );
				var dy = _points.Y( i + 1 ) - _points.Y( i );
				var dz = _points.Z( i + 1 ) - _points.Z( i );
				var squared = dx * dx + dy * dy + dz * dz;
				if ( squared == 0 ) continue;
				var t = Math.Clamp( (x * dx + y * dy + z * dz) / squared, 0.0, 1.0 );
				x -= dx * t;
				y -= dy * t;
				z -= dz * t;
				at += t * (_lengths[i + 1] - _lengths[i]);
			}
			var distance = x * x + y * y + z * z;
			if ( best >= 0 && distance >= best ) continue;
			best = distance;
			along = at;
		}
		if ( name == "path3.distance" ) return SBSpatialKit.Number( Math.Sqrt( best ) );
		if ( name == "path3.progress" ) return SBSpatialKit.Number( Length == 0 ? 0 : along / Length );
		return At( along + ahead, false );
	}

	static SBValue Bezier( SBGeometry p, double t )
	{
		// De Casteljau: at most 32 controls, one shrinking workspace, no rounding between levels.
		var work = new double[p.Count * 3];
		for ( var i = 0; i < p.Count; i++ )
		{
			work[3 * i] = p.X( i );
			work[3 * i + 1] = p.Y( i );
			work[3 * i + 2] = p.Z( i );
		}
		for ( var end = work.Length - 3; end > 0; end -= 3 )
			for ( var j = 0; j < end; j++ ) work[j] += (work[j + 3] - work[j]) * t;
		return SBDataValue.Text( SBGeometry.Point( work[0], work[1], work[2] ) );
	}

	static SBValue Spline( SBGeometry p, double fraction )
	{
		if ( p.Count == 1 || fraction == 1 ) return SBDataValue.Text( p.At( p.Count - 1 ) );
		var position = fraction * (p.Count - 1);
		var i = (int)Math.Floor( position );
		var t = position - i;
		var t2 = t * t;
		var t3 = t2 * t;
		var a = SBSpatialVector.At( p, Math.Max( 0, i - 1 ) );
		var b = SBSpatialVector.At( p, i );
		var c = SBSpatialVector.At( p, i + 1 );
		var d = SBSpatialVector.At( p, Math.Min( p.Count - 1, i + 2 ) );
		return b.Interpolate( c, 3 * t2 - 2 * t3 ).Along( c.Sub( a ), 0.5 * (t3 - 2 * t2 + t) ).Along( d.Sub( b ), 0.5 * (t3 - t2) ).Value();
	}

	// Triangle fan in integer hundredths, relative to a vertex to reduce cancellation at world limits.
	static double X( SBGeometry p, int i ) => Math.Round( p.X( i ) * 100 );
	static double Y( SBGeometry p, int i ) => Math.Round( p.Y( i ) * 100 );
	static double Turn( SBGeometry p, int a, int b, int c ) => (X( p, b ) - X( p, a )) * (Y( p, c ) - Y( p, a )) - (Y( p, b ) - Y( p, a )) * (X( p, c ) - X( p, a ));

	public static double SignedArea( SBGeometry p )
	{
		var total = 0.0;
		for ( var i = 2; i < p.Count; i++ ) total += Turn( p, 0, i - 1, i );
		return total / 20000.0;
	}

	public static double Perimeter( SBGeometry p )
	{
		var total = 0.0;
		for ( var i = 0; i < p.Count; i++ )
		{
			var next = (i + 1) % p.Count;
			var x = p.X( next ) - p.X( i );
			var y = p.Y( next ) - p.Y( i );
			total += Math.Sqrt( x * x + y * y );
		}
		return total;
	}

	static SBValue Polygon( string name, SBGeometry p )
	{
		if ( name == "path3.perimeter" ) return SBSpatialKit.Number( Perimeter( p ) );
		var area = SignedArea( p );
		if ( name == "path3.area" ) return SBSpatialKit.Number( Math.Abs( area ) );
		if ( name == "path3.winding" ) return SBDataValue.Int( Math.Sign( area ) );
		if ( name == "path3.convex" )
		{
			for ( var i = 0; i < p.Count; i++ )
				if ( Turn( p, i, (i + 1) % p.Count, (i + 2) % p.Count ) * area < 0 ) return SBDataValue.Bool( false );
			return SBDataValue.Bool( true );
		}
		var x = 0.0;
		var y = 0.0;
		for ( var i = 2; i < p.Count; i++ )
		{
			var weight = Turn( p, 0, i - 1, i );
			x += weight * (X( p, i - 1 ) + X( p, i ) - 2 * X( p, 0 ));
			y += weight * (Y( p, i - 1 ) + Y( p, i ) - 2 * Y( p, 0 ));
		}
		return SBDataValue.Text( SBGeometry.Point( p.X( 0 ) + x / (6000000.0 * area), p.Y( 0 ) + y / (6000000.0 * area), 0 ) );
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		var text = args[0].Text;
		var polygon = name == "path3.area" || name == "path3.perimeter" || name == "path3.winding" || name == "path3.convex" || name == "path3.centroid";
		// A canonical point has at most 29 characters; cap the draft before adding the validation prefix.
		if ( text.Length > SBGeometry.MaxPoints * 30 - 1 || text.Contains( ":" ) ) throw new Exception( "Expected a space point draft." );
		var draft = SBGeometry.Decode( polygon ? "prism:0:1:" + text : text );
		if ( draft is null ) throw new Exception( polygon ? "Expected a simple XY polygon." : "Expected 1 to 32 space points." );
		if ( polygon ) return Polygon( name, draft );
		switch ( name )
		{
			case "path3.nearest_index": return NearestIndex( draft, SBSpatialVector.Read( args[1] ) );
			case "path3.bezier": return Bezier( draft, Math.Clamp( SBSpatialKit.Read( args[1] ), 0.0, 1.0 ) );
			case "path3.catmull_rom": return Spline( draft, Math.Clamp( SBSpatialKit.Read( args[1] ), 0.0, 1.0 ) );
			case "path3.ascent":
				var rise = 0.0;
				for ( var i = 1; i < draft.Count; i++ ) rise += Math.Max( 0.0, draft.Z( i ) - draft.Z( i - 1 ) );
				return SBSpatialKit.Number( rise );
			case "path3.reverse":
				var points = new string[draft.Count];
				for ( var i = 0; i < draft.Count; i++ ) points[i] = draft.At( draft.Count - i - 1 );
				return SBDataValue.Text( string.Join( ";", points ) );
		}
		var path = new SBSpatialPath( draft );
		switch ( name )
		{
			case "path3.length": return SBSpatialKit.Number( path.Length );
			case "path3.point_at": return path.At( SBSpatialKit.Read( args[1] ), false );
			case "path3.sample":
			case "path3.tangent": return path.At( SBSpatialKit.Read( args[1] ) * path.Length, name == "path3.tangent" );
			case "path3.resample": return path.Resample( args[1] );
			case "path3.closest":
			case "path3.distance":
			case "path3.progress":
			case "path3.look_ahead": return path.Nearest( name, SBSpatialVector.Read( args[1] ), name == "path3.look_ahead" ? SBSpatialKit.Read( args[2] ) : 0.0 );
		}
		throw new Exception( "Unknown path operation." );
	}
}
