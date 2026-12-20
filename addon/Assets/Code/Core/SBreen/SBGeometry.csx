/// <summary>
/// Geometry crosses the VM and KV boundary as text. A draft is x,y,z;x,y,z;... with no trailing separator.
/// A volume adds box:, sphere:radius: or prism:floor:ceiling:. The parser checks the same canonical form
/// writers produce. Integer hundredths keep orientation and squared distance exact even at opposite limits.
/// </summary>
public sealed class SBGeometry
{
	public const int MaxPoints = 32;
	const int Limit = 9999999;
	const int Invalid = Limit + 1;
	// 32 triples of up to three -99999.99 coordinates, plus the longest volume prefix, fit one KV value.
	const int MaxPointLength = 29;
	const int MaxLength = MaxPoints * (MaxPointLength + 1) - 1 + 26;

	public string Kind { get; private set; }
	public int Count => _xyz.Length / 3;
	public double X( int index ) => _xyz[index * 3] / 100.0;
	public double Y( int index ) => _xyz[index * 3 + 1] / 100.0;
	public double Z( int index ) => _xyz[index * 3 + 2] / 100.0;
	public double Floor => _low / 100.0;
	public double Ceiling => _high / 100.0;
	public double Radius => _radius / 100.0;
	double[] _xyz;
	double _low;
	double _high;
	double _radius;
	int _cursor;

	static int Units( double value )
	{
		if ( !double.IsFinite( value ) || Math.Abs( value ) > Limit / 100.0 ) return Invalid;
		return (int)Math.Round( value * 100.0 );
	}

	// Formatting an already quantized integer avoids binary fractional tails in large world coordinates.
	static string DecimalText( double units )
	{
		var n = (int)Math.Abs( units );
		var text = (units < 0 ? "-" : "") + SuperuserArgumentParser.Whole( n / 100 );
		var fraction = n % 100;
		if ( fraction == 0 ) return text;
		text += "." + (char)('0' + fraction / 10);
		if ( fraction % 10 != 0 ) text += (char)('0' + fraction % 10);
		return text;
	}

	public static string Point( double x, double y, double z )
	{
		var a = Units( x );
		var b = Units( y );
		var c = Units( z );
		if ( a == Invalid || b == Invalid || c == Invalid ) return "";
		return DecimalText( a ) + "," + DecimalText( b ) + "," + DecimalText( c );
	}

	// Only canonical plain decimals. No locale, exponent, whitespace, leading zeroes, -0 or redundant places.
	int ReadUnits( string text )
	{
		var negative = _cursor < text.Length && text[_cursor] == '-';
		if ( negative ) _cursor++;
		var start = _cursor;
		var whole = 0;
		while ( _cursor < text.Length && text[_cursor] >= '0' && text[_cursor] <= '9' )
		{
			if ( _cursor - start >= 5 ) return Invalid;
			whole = whole * 10 + (text[_cursor] - '0');
			_cursor++;
		}
		if ( _cursor == start || (_cursor > start + 1 && text[start] == '0') ) return Invalid;
		var value = whole * 100;
		if ( Take( text, '.' ) )
		{
			if ( _cursor >= text.Length || text[_cursor] < '0' || text[_cursor] > '9' ) return Invalid;
			value += (text[_cursor] - '0') * 10;
			_cursor++;
			if ( _cursor < text.Length && text[_cursor] >= '0' && text[_cursor] <= '9' )
			{
				value += text[_cursor] - '0';
				_cursor++;
			}
			if ( text[_cursor - 1] == '0' ) return Invalid;
		}
		if ( negative && value == 0 ) return Invalid;
		return negative ? -value : value;
	}

	bool Take( string text, char token )
	{
		if ( _cursor == text.Length || text[_cursor] != token ) return false;
		_cursor++;
		return true;
	}

	public static SBGeometry Decode( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > MaxLength ) return null;
		var geometry = new SBGeometry();
		return geometry.Read( text ) ? geometry : null;
	}

	bool Read( string text )
	{
		Kind = "points";
		var tag = text.IndexOf( ':' );
		if ( tag >= 0 )
		{
			if ( tag > 6 ) return false;
			Kind = text.Substring( 0, tag );
			_cursor = tag + 1;
			if ( Kind == "prism" )
			{
				_low = ReadUnits( text );
				if ( _low == Invalid || !Take( text, ':' ) ) return false;
				_high = ReadUnits( text );
				if ( _high == Invalid || _low >= _high || !Take( text, ':' ) ) return false;
			}
			else if ( Kind == "sphere" )
			{
				_radius = ReadUnits( text );
				if ( _radius <= 0 || _radius == Invalid || !Take( text, ':' ) ) return false;
			}
			else if ( Kind != "box" ) return false;
		}

		var count = 1;
		var separator = text.IndexOf( ';', _cursor );
		while ( separator >= 0 )
		{
			if ( ++count > MaxPoints ) return false;
			separator = text.IndexOf( ';', separator + 1 );
		}
		if ( (Kind == "prism" && count < 3) || (Kind == "sphere" && count != 1) || (Kind == "box" && count != 2) ) return false;
		_xyz = new double[count * 3];
		for ( var i = 0; i < _xyz.Length; i++ )
		{
			if ( i > 0 && !Take( text, i % 3 == 0 ? ';' : ',' ) ) return false;
			var n = ReadUnits( text );
			if ( n == Invalid ) return false;
			_xyz[i] = n;
		}
		if ( _cursor != text.Length ) return false;
		if ( Kind == "prism" ) return SimplePolygon();
		if ( Kind == "sphere" )
		{
			_low = _xyz[2] - _radius;
			_high = _xyz[2] + _radius;
			return true;
		}
		if ( Kind == "box" && (_xyz[0] >= _xyz[3] || _xyz[1] >= _xyz[4] || _xyz[2] >= _xyz[5]) ) return false;
		_low = _xyz[2];
		_high = _xyz[2];
		for ( var i = 5; i < _xyz.Length; i += 3 )
		{
			_low = Math.Min( _low, _xyz[i] );
			_high = Math.Max( _high, _xyz[i] );
		}
		return true;
	}

	public static SBGeometry Single( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > MaxPointLength || text.Contains( ";" ) || text.Contains( ":" ) ) return null;
		return Decode( text );
	}

	public string At( int index )
	{
		if ( index < 0 || index >= Count ) return "";
		var i = index * 3;
		return DecimalText( _xyz[i] ) + "," + DecimalText( _xyz[i + 1] ) + "," + DecimalText( _xyz[i + 2] );
	}

	public static string Append( string points, string point )
	{
		if ( points == "" ) return Single( point ) is null ? "" : point;
		var draft = Decode( points );
		if ( draft is null || draft.Kind != "points" ) return "";
		if ( draft.Count == MaxPoints || Single( point ) is null ) return points;
		return points + ";" + point;
	}

	public static string Remove( string points, int index )
	{
		var draft = Decode( points );
		if ( draft is null || draft.Kind != "points" ) return "";
		if ( index < 0 || index >= draft.Count ) return points;
		var start = 0;
		for ( var i = 0; i < index; i++ ) start = points.IndexOf( ';', start ) + 1;
		var end = points.IndexOf( ';', start );
		if ( end < 0 ) return start == 0 ? "" : points.Substring( 0, start - 1 );
		return points.Remove( start, end - start + 1 );
	}

	public static string Box( string a, string b )
	{
		var p = Single( a );
		var q = Single( b );
		if ( p is null || q is null || p.X( 0 ) == q.X( 0 ) || p.Y( 0 ) == q.Y( 0 ) || p.Z( 0 ) == q.Z( 0 ) ) return "";
		var low = Point( Math.Min( p.X( 0 ), q.X( 0 ) ), Math.Min( p.Y( 0 ), q.Y( 0 ) ), Math.Min( p.Z( 0 ), q.Z( 0 ) ) );
		var high = Point( Math.Max( p.X( 0 ), q.X( 0 ) ), Math.Max( p.Y( 0 ), q.Y( 0 ) ), Math.Max( p.Z( 0 ), q.Z( 0 ) ) );
		return "box:" + low + ";" + high;
	}

	public static string Sphere( string center, double radius )
	{
		var r = Units( radius );
		if ( r == Invalid || r <= 0 || Single( center ) is null ) return "";
		return "sphere:" + DecimalText( r ) + ":" + center;
	}

	public static string Prism( string points, double floor, double ceiling )
	{
		var low = Units( floor );
		var high = Units( ceiling );
		if ( low == Invalid || high == Invalid || low >= high || string.IsNullOrEmpty( points ) || points.Length > MaxLength ) return "";
		var shape = "prism:" + DecimalText( low ) + ":" + DecimalText( high ) + ":" + points;
		return Decode( shape ) is null ? "" : shape;
	}

	static double Squared( SBGeometry a, SBGeometry b )
	{
		var x = a._xyz[0] - b._xyz[0];
		var y = a._xyz[1] - b._xyz[1];
		var z = a._xyz[2] - b._xyz[2];
		return x * x + y * y + z * z;
	}

	public static double Distance( string a, string b )
	{
		var p = Single( a );
		var q = Single( b );
		return p is null || q is null ? -1.0 : Math.Sqrt( Squared( p, q ) ) / 100.0;
	}

	// All polygon offsets below address the X slot in _xyz. Z belongs to the editable draft, not the footprint.
	double Side( int a, int b, double x, double y )
	{
		return (_xyz[b] - _xyz[a]) * (y - _xyz[a + 1]) - (_xyz[b + 1] - _xyz[a + 1]) * (x - _xyz[a]);
	}

	bool Between( int a, int b, double x, double y )
	{
		return x >= Math.Min( _xyz[a], _xyz[b] ) && x <= Math.Max( _xyz[a], _xyz[b] )
			&& y >= Math.Min( _xyz[a + 1], _xyz[b + 1] ) && y <= Math.Max( _xyz[a + 1], _xyz[b + 1] );
	}

	// Adjacent edges may continue straight, but may not reverse. Non-adjacent edges may not even touch.
	bool SimplePolygon()
	{
		var n = _xyz.Length;
		for ( var a = 0; a < n; a += 3 )
		{
			var b = (a + 3) % n;
			var next = (b + 3) % n;
			if ( _xyz[a] == _xyz[b] && _xyz[a + 1] == _xyz[b + 1] ) return false;
			if ( Side( a, b, _xyz[next], _xyz[next + 1] ) == 0 && !Between( a, next, _xyz[b], _xyz[b + 1] ) ) return false;
			var minX = Math.Min( _xyz[a], _xyz[b] );
			var maxX = Math.Max( _xyz[a], _xyz[b] );
			var minY = Math.Min( _xyz[a + 1], _xyz[b + 1] );
			var maxY = Math.Max( _xyz[a + 1], _xyz[b + 1] );
			for ( var c = a + 6; c < n; c += 3 )
			{
				var d = (c + 3) % n;
				if ( d == a || minX > Math.Max( _xyz[c], _xyz[d] ) || maxX < Math.Min( _xyz[c], _xyz[d] )
					|| minY > Math.Max( _xyz[c + 1], _xyz[d + 1] ) || maxY < Math.Min( _xyz[c + 1], _xyz[d + 1] ) ) continue;
				var ac = Side( a, b, _xyz[c], _xyz[c + 1] );
				var ad = Side( a, b, _xyz[d], _xyz[d + 1] );
				if ( ac * ad > 0 ) continue;
				var ca = Side( c, d, _xyz[a], _xyz[a + 1] );
				var cb = Side( c, d, _xyz[b], _xyz[b + 1] );
				if ( ca * cb <= 0 ) return false;
			}
		}
		return true;
	}

	public static bool Valid( string shape )
	{
		var volume = Decode( shape );
		return volume is not null && volume.Kind != "points";
	}

	public static bool Contains( string shape, string point )
	{
		var p = Single( point );
		if ( p is null ) return false;
		var volume = Decode( shape );
		return volume is not null && volume.Includes( p );
	}

	// Cached volumes can test a decoded canonical point without a float round-trip.
	public bool Includes( SBGeometry p )
	{
		if ( p is null || p.Kind != "points" || p.Count != 1 ) return false;
		var z = p._xyz[2];
		if ( Kind == "points" || z < _low || z > _high ) return false;
		if ( Kind == "sphere" ) return Squared( this, p ) <= _radius * _radius;
		var x = p._xyz[0];
		var y = p._xyz[1];
		if ( Kind == "box" ) return Between( 0, 3, x, y );

		// A half-open crossing counts vertices only once. Test the closed edge first, including horizontal edges.
		var inside = false;
		var a = _xyz.Length - 3;
		for ( var b = 0; b < _xyz.Length; b += 3 )
		{
			var side = Side( a, b, x, y );
			if ( side == 0 && Between( a, b, x, y ) ) return true;
			if ( (_xyz[a + 1] > y) != (_xyz[b + 1] > y) && (side > 0) == (_xyz[b + 1] > _xyz[a + 1]) ) inside = !inside;
			a = b;
		}
		return inside;
	}
}
