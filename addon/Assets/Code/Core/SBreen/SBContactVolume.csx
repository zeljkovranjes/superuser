/// <summary>
/// A decoded volume and its broad phase. Each face of the subject's world AABB moves linearly
/// between observations; a change of size is not a teleport of the centre. No spatial sampling step.
/// </summary>
public sealed class SBContactVolume
{
	SBGeometry _shape;
	public double Left;
	public double Right;
	public double Bottom;
	public double Top;
	double _lo;
	double _hi;
	double[] _starts;
	double[] _ends;
	int _edges;

	public SBContactVolume( string text )
	{
		_shape = SBGeometry.Decode( text );
		if ( _shape is null || _shape.Kind == "points" ) throw new Exception( "Invalid contact volume." );
		Left = _shape.X( 0 ) - _shape.Radius;
		Right = _shape.X( 0 ) + _shape.Radius;
		Bottom = _shape.Y( 0 ) - _shape.Radius;
		Top = _shape.Y( 0 ) + _shape.Radius;
		for ( var i = 1; i < _shape.Count; i++ )
		{
			Left = Math.Min( Left, _shape.X( i ) );
			Right = Math.Max( Right, _shape.X( i ) );
			Bottom = Math.Min( Bottom, _shape.Y( i ) );
			Top = Math.Max( Top, _shape.Y( i ) );
		}
		if ( _shape.Kind == "prism" )
		{
			_starts = new double[_shape.Count];
			_ends = new double[_shape.Count];
		}
	}

	public bool Includes( SBGeometry point ) => _shape.Includes( point );

	bool Inside( double x, double y )
	{
		var inside = false;
		var a = _shape.Count - 1;
		for ( var b = 0; b < _shape.Count; b++ )
		{
			var y1 = _shape.Y( a );
			var y2 = _shape.Y( b );
			if ( (y1 > y) != (y2 > y) && x < _shape.X( a ) + (y - y1) * (_shape.X( b ) - _shape.X( a )) / (y2 - y1) ) inside = !inside;
			a = b;
		}
		return inside;
	}

	// Clip against a linearly changing signed separation. Only non-positive separation touches.
	bool Clip( double a, double b )
	{
		if ( a > 0 && b > 0 ) return false;
		if ( a > 0 ) _lo = Math.Max( _lo, a / (a - b) );
		else if ( b > 0 ) _hi = Math.Min( _hi, a / (a - b) );
		return _lo <= _hi;
	}

	bool Broad( BBox a, BBox b )
	{
		_lo = 0;
		_hi = 1;
		return Clip( a.Mins.x - Right, b.Mins.x - Right ) && Clip( Left - a.Maxs.x, Left - b.Maxs.x )
			&& Clip( a.Mins.y - Top, b.Mins.y - Top ) && Clip( Bottom - a.Maxs.y, Bottom - b.Maxs.y )
			&& Clip( a.Mins.z - _shape.Ceiling, b.Mins.z - _shape.Ceiling ) && Clip( _shape.Floor - a.Maxs.z, _shape.Floor - b.Maxs.z );
	}

	public bool Touches( BBox bounds )
	{
		if ( !bounds.Mins.IsFinite || !bounds.Maxs.IsFinite || !Broad( bounds, bounds ) ) return false;
		if ( _shape.Kind == "box" ) return true;
		if ( _shape.Kind == "sphere" ) return Distance( bounds, bounds, 0 ) <= _shape.Radius * _shape.Radius;
		if ( Inside( bounds.Center.x, bounds.Center.y ) ) return true;
		for ( var i = 0; i < _shape.Count; i++ ) if ( Edge( bounds, bounds, i ) ) return true;
		return false;
	}

	public void Sweep( SBContactPath path, int row, BBox a, BBox b )
	{
		if ( !a.Mins.IsFinite || !a.Maxs.IsFinite || !b.Mins.IsFinite || !b.Maxs.IsFinite || !Broad( a, b ) ) return;
		if ( _shape.Kind == "box" ) path.Span( row, _lo, _hi );
		else if ( _shape.Kind == "sphere" ) Sphere( path, row, a, b );
		else Prism( path, row, a, b );
	}

	// On each interval between face crossings the squared distance to the sphere centre is a
	// quadratic. Solve its sublevel set exactly, including tangencies and grazing a rounded corner.
	static double Mix( double a, double b, double t ) => a + (b - a) * t;

	static double Axis( double low, double high, double p )
	{
		var d = Math.Max( 0.0, Math.Max( low - p, p - high ) );
		return d * d;
	}

	double Distance( BBox a, BBox b, double t )
	{
		return Axis( Mix( a.Mins.x, b.Mins.x, t ), Mix( a.Maxs.x, b.Maxs.x, t ), _shape.X( 0 ) )
			+ Axis( Mix( a.Mins.y, b.Mins.y, t ), Mix( a.Maxs.y, b.Maxs.y, t ), _shape.Y( 0 ) )
			+ Axis( Mix( a.Mins.z, b.Mins.z, t ), Mix( a.Maxs.z, b.Maxs.z, t ), _shape.Z( 0 ) );
	}

	static double Cut( double lo, double hi, double a, double b, double p )
	{
		if ( a == b ) return hi;
		var t = (p - a) / (b - a);
		return t > lo && t < hi ? t : hi;
	}

	void Sphere( SBContactPath path, int row, BBox a, BBox b )
	{
		var radius2 = _shape.Radius * _shape.Radius;
		var lo = _lo;
		var left = Distance( a, b, lo ) - radius2;
		if ( lo == _hi && left <= 0 ) path.Span( row, lo, lo );
		while ( lo < _hi )
		{
			var hi = Cut( lo, _hi, a.Mins.x, b.Mins.x, _shape.X( 0 ) );
			hi = Cut( lo, hi, a.Maxs.x, b.Maxs.x, _shape.X( 0 ) );
			hi = Cut( lo, hi, a.Mins.y, b.Mins.y, _shape.Y( 0 ) );
			hi = Cut( lo, hi, a.Maxs.y, b.Maxs.y, _shape.Y( 0 ) );
			hi = Cut( lo, hi, a.Mins.z, b.Mins.z, _shape.Z( 0 ) );
			hi = Cut( lo, hi, a.Maxs.z, b.Maxs.z, _shape.Z( 0 ) );
			var right = Distance( a, b, hi ) - radius2;
			if ( left <= 0 && right <= 0 ) path.Span( row, lo, hi );
			else
			{
				var middle = Distance( a, b, (lo + hi) * 0.5 ) - radius2;
				var q = 2.0 * (left + right - 2.0 * middle);
				var h = (left - right + q) * 0.5;
				var disc = h * h - q * left;
				if ( q > 0 && disc >= 0 )
				{
					var delta = Math.Sqrt( disc );
					var start = left <= 0 ? lo : Mix( lo, hi, Math.Max( 0.0, (h - delta) / q ) );
					var end = right <= 0 ? hi : Mix( lo, hi, Math.Min( 1.0, (h + delta) / q ) );
					if ( start <= end ) path.Span( row, start, end );
				}
			}
			lo = hi;
			left = right;
		}
	}

	// Separating axes of a rectangle and a segment: X, Y and the segment's normal.
	bool Edge( BBox a, BBox b, int i )
	{
		var j = (i + 1) % _shape.Count;
		var x = _shape.X( i );
		var y = _shape.Y( i );
		var u = _shape.X( j );
		var v = _shape.Y( j );
		var nx = y - v;
		var ny = u - x;
		var line = nx * x + ny * y;
		return Clip( a.Mins.x - Math.Max( x, u ), b.Mins.x - Math.Max( x, u ) )
			&& Clip( Math.Min( x, u ) - a.Maxs.x, Math.Min( x, u ) - b.Maxs.x )
			&& Clip( a.Mins.y - Math.Max( y, v ), b.Mins.y - Math.Max( y, v ) )
			&& Clip( Math.Min( y, v ) - a.Maxs.y, Math.Min( y, v ) - b.Maxs.y )
			&& Clip( Project( a, nx, ny ) - line, Project( b, nx, ny ) - line )
			&& Clip( Project( a, -nx, -ny ) + line, Project( b, -nx, -ny ) + line );
	}

	static double Project( BBox box, double nx, double ny ) =>
		nx * (nx < 0 ? box.Maxs.x : box.Mins.x) + ny * (ny < 0 ? box.Maxs.y : box.Mins.y);

	// Where no edge intersects the box, its centre's inside/outside status cannot change. This
	// also covers concave footprints and several separate passages through the same volume.
	void Prism( SBContactPath path, int row, BBox a, BBox b )
	{
		var start = _lo;
		var end = _hi;
		_edges = 0;
		for ( var i = 0; i < _shape.Count; i++ )
		{
			_lo = start;
			_hi = end;
			if ( !Edge( a, b, i ) ) continue;
			var k = _edges;
			while ( k > 0 && _starts[k - 1] > _lo )
			{
				_starts[k] = _starts[k - 1];
				_ends[k] = _ends[k - 1];
				k--;
			}
			_starts[k] = _lo;
			_ends[k] = _hi;
			_edges++;
		}
		var cursor = start;
		for ( var i = 0; i <= _edges; i++ )
		{
			var next = i == _edges ? end : _starts[i];
			if ( cursor < next || _edges == 0 )
			{
				var t = (cursor + next) * 0.5;
				if ( Inside( Mix( a.Center.x, b.Center.x, t ), Mix( a.Center.y, b.Center.y, t ) ) ) path.Span( row, cursor, next );
			}
			if ( i == _edges ) break;
			path.Span( row, next, _ends[i] );
			cursor = Math.Max( cursor, _ends[i] );
		}
	}
}
