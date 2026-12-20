/// <summary>Extents of canonical drafts or volumes. Narrow-phase tests accept only boxes and spheres.</summary>
public sealed class SBSpatialBounds
{
	readonly SBGeometry _shape;
	readonly SBSpatialVector _min;
	readonly SBSpatialVector _max;
	double _enter;
	double _exit = 1;

	SBSpatialBounds( string text )
	{
		_shape = SBGeometry.Decode( text );
		if ( _shape is null ) throw new Exception( "Expected a space shape or draft." );
		var x = _shape.X( 0 );
		var y = _shape.Y( 0 );
		var maxX = x;
		var maxY = y;
		for ( var i = 1; i < _shape.Count; i++ )
		{
			x = Math.Min( x, _shape.X( i ) );
			y = Math.Min( y, _shape.Y( i ) );
			maxX = Math.Max( maxX, _shape.X( i ) );
			maxY = Math.Max( maxY, _shape.Y( i ) );
		}
		_min = new SBSpatialVector( x - _shape.Radius, y - _shape.Radius, _shape.Floor );
		_max = new SBSpatialVector( maxX + _shape.Radius, maxY + _shape.Radius, _shape.Ceiling );
	}

	SBSpatialVector Center() => _shape.Kind == "sphere" ? SBSpatialVector.At( _shape, 0 ) : _min.Interpolate( _max, 0.5 );

	void RequireSolid()
	{
		if ( _shape.Kind != "box" && _shape.Kind != "sphere" ) throw new Exception( "Expected a box or sphere." );
	}

	void RequireBox()
	{
		if ( _shape.Kind != "box" ) throw new Exception( "Expected a box." );
	}

	static SBValue Box( SBSpatialVector low, SBSpatialVector high )
	{
		if ( low.X >= high.X || low.Y >= high.Y || low.Z >= high.Z ) return SBDataValue.Text( "" );
		return SBDataValue.Text( SBGeometry.Box( low.Point(), high.Point() ) );
	}

	static SBSpatialVector Min( SBSpatialVector a, SBSpatialVector b ) => new SBSpatialVector( Math.Min( a.X, b.X ), Math.Min( a.Y, b.Y ), Math.Min( a.Z, b.Z ) );
	static SBSpatialVector Max( SBSpatialVector a, SBSpatialVector b ) => new SBSpatialVector( Math.Max( a.X, b.X ), Math.Max( a.Y, b.Y ), Math.Max( a.Z, b.Z ) );

	SBSpatialVector Clamp( SBSpatialVector point ) => Min( _max, Max( _min, point ) );

	bool Overlaps( SBSpatialBounds b )
	{
		RequireSolid();
		b.RequireSolid();
		if ( _shape.Kind == "box" && b._shape.Kind == "box" )
			return _max.X >= b._min.X && _min.X <= b._max.X && _max.Y >= b._min.Y && _min.Y <= b._max.Y && _max.Z >= b._min.Z && _min.Z <= b._max.Z;
		var center = _shape.Kind == "sphere" ? Center() : b.Center();
		var closest = _shape.Kind == "box" ? Clamp( center ) : b._shape.Kind == "box" ? b.Clamp( center ) : b.Center();
		var radius = Math.Round( (_shape.Radius + b._shape.Radius) * 100 );
		return center.Units().Sub( closest.Units() ).Squared <= radius * radius;
	}

	SBValue Proximity( SBSpatialVector point, bool distance )
	{
		RequireSolid();
		if ( _shape.Kind == "sphere" )
		{
			var center = Center();
			var delta = point.Sub( center );
			var length = delta.Length;
			if ( distance ) return SBSpatialKit.Number( length - _shape.Radius );
			return length <= _shape.Radius ? point.Value() : center.Along( delta, _shape.Radius / length ).Value();
		}
		var closest = Clamp( point );
		if ( !distance ) return closest.Value();
		var gap = point.Sub( closest );
		if ( gap.Squared > 0 ) return SBSpatialKit.Number( gap.Length );
		var depth = Min( point.Sub( _min ), _max.Sub( point ) );
		return SBSpatialKit.Number( -Math.Min( depth.X, Math.Min( depth.Y, depth.Z ) ) );
	}

	// Each slab narrows the closed interval of segment parameters still inside the box.
	bool Slab( double start, double delta, double low, double high )
	{
		if ( delta == 0 ) return start >= low && start <= high;
		var a = (low - start) / delta;
		var b = (high - start) / delta;
		_enter = Math.Max( _enter, Math.Min( a, b ) );
		_exit = Math.Min( _exit, Math.Max( a, b ) );
		return _enter <= _exit;
	}

	SBValue Hit( SBSpatialVector a, SBSpatialVector b )
	{
		RequireSolid();
		var start = a.Units();
		var delta = b.Units().Sub( start );
		if ( _shape.Kind == "box" )
		{
			var low = _min.Units();
			var high = _max.Units();
			if ( !Slab( start.X, delta.X, low.X, high.X ) || !Slab( start.Y, delta.Y, low.Y, high.Y ) || !Slab( start.Z, delta.Z, low.Z, high.Z ) ) return SBDataValue.Text( "" );
			return a.Interpolate( b, _enter ).Value();
		}
		var offset = Center().Units().Sub( start );
		var radius = Math.Round( _shape.Radius * 100 );
		var outside = offset.Squared - radius * radius;
		if ( outside <= 0 ) return a.Value();
		var forward = offset.Dot( delta );
		if ( forward <= 0 ) return SBDataValue.Text( "" );
		var d = radius * radius * delta.Squared - offset.Cross( delta ).Squared;
		if ( d < 0 ) return SBDataValue.Text( "" );
		var t = outside / (forward + Math.Sqrt( d ));
		return t > 1 ? SBDataValue.Text( "" ) : a.Interpolate( b, t ).Value();
	}

	SBValue Measure( bool volume )
	{
		if ( _shape.Kind == "sphere" )
		{
			var r = _shape.Radius;
			var area = 4 * Math.PI * r * r;
			return SBSpatialKit.Number( volume ? area * r / 3 : area );
		}
		if ( _shape.Kind == "box" )
		{
			var size = _max.Sub( _min );
			return SBSpatialKit.Number( volume ? size.X * size.Y * size.Z : 2 * (size.X * size.Y + size.Y * size.Z + size.Z * size.X) );
		}
		if ( _shape.Kind != "prism" ) throw new Exception( "Expected a closed volume." );
		var footprint = Math.Abs( SBSpatialPath.SignedArea( _shape ) );
		var height = _shape.Ceiling - _shape.Floor;
		return SBSpatialKit.Number( volume ? footprint * height : 2 * footprint + SBSpatialPath.Perimeter( _shape ) * height );
	}

	SBValue Corners()
	{
		RequireBox();
		var points = new string[8];
		for ( var i = 0; i < 8; i++ )
		{
			var x = i % 4 == 0 || i % 4 == 3 ? _min.X : _max.X;
			points[i] = SBGeometry.Point( x, i % 4 < 2 ? _min.Y : _max.Y, i < 4 ? _min.Z : _max.Z );
		}
		return SBDataValue.Text( string.Join( ";", points ) );
	}

	SBValue Translate( SBSpatialVector shift )
	{
		if ( _shape.Kind == "sphere" ) return SBDataValue.Text( SBGeometry.Sphere( Center().Add( shift ).Point(), _shape.Radius ) );
		if ( _shape.Kind == "box" ) return Box( _min.Add( shift ), _max.Add( shift ) );
		if ( _shape.Kind != "prism" ) throw new Exception( "Expected a closed volume." );
		var points = new string[_shape.Count];
		for ( var i = 0; i < points.Length; i++ )
		{
			points[i] = SBGeometry.Point( _shape.X( i ) + shift.X, _shape.Y( i ) + shift.Y, _shape.Z( i ) + shift.Z );
			if ( points[i] == "" ) return SBDataValue.Text( "" );
		}
		return SBDataValue.Text( SBGeometry.Prism( string.Join( ";", points ), _shape.Floor + shift.Z, _shape.Ceiling + shift.Z ) );
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( name == "bounds.from_center" )
		{
			var center = SBSpatialVector.Read( args[0] );
			var half = SBSpatialVector.Read( args[1] );
			return Box( center.Sub( half ), center.Add( half ) );
		}
		var a = new SBSpatialBounds( args[0].Text );
		switch ( name )
		{
			case "bounds.center": return a.Center().Value();
			case "bounds.size": return a._max.Sub( a._min ).Value();
			case "bounds.enclosing": return Box( a._min, a._max );
			case "bounds.corners": return a.Corners();
			case "bounds.bounding_sphere":
				a.RequireBox();
				// Quantizing the center can move it off the true midpoint. Round the farthest corner radius outward.
				var midpoint = a.Center().Point();
				var rounded = SBSpatialVector.At( SBGeometry.Single( midpoint ), 0 ).Units();
				var far = Max( rounded.Sub( a._min.Units() ), a._max.Units().Sub( rounded ) );
				return SBDataValue.Text( SBGeometry.Sphere( midpoint, Math.Ceiling( far.Length ) / 100.0 ) );
			case "bounds.expand":
				a.RequireSolid();
				var margin = SBSpatialKit.Read( args[1] );
				if ( a._shape.Kind == "sphere" ) return SBDataValue.Text( SBGeometry.Sphere( a._shape.At( 0 ), a._shape.Radius + margin ) );
				var change = new SBSpatialVector( margin, margin, margin );
				return Box( a._min.Sub( change ), a._max.Add( change ) );
			case "bounds.translate": return a.Translate( SBSpatialVector.Read( args[1] ) );
			case "bounds.union":
			case "bounds.intersection":
				var b = new SBSpatialBounds( args[1].Text );
				if ( name == "bounds.union" ) return Box( Min( a._min, b._min ), Max( a._max, b._max ) );
				a.RequireBox();
				b.RequireBox();
				return Box( Max( a._min, b._min ), Min( a._max, b._max ) );
			case "bounds.overlaps": return SBDataValue.Bool( a.Overlaps( new SBSpatialBounds( args[1].Text ) ) );
			case "bounds.signed_distance":
			case "bounds.closest": return a.Proximity( SBSpatialVector.Read( args[1] ), name == "bounds.signed_distance" );
			case "bounds.segment_hit": return a.Hit( SBSpatialVector.Read( args[1] ), SBSpatialVector.Read( args[2] ) );
			case "bounds.volume":
			case "bounds.surface_area": return a.Measure( name == "bounds.volume" );
		}
		throw new Exception( "Unknown bounds operation." );
	}
}
