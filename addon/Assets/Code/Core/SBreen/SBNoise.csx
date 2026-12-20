public static class SBNoise
{
	const long Prime = 2147483647L;

	static long Mix( long key, long n )
	{
		var h = ((key % Prime) * 48271L + n % Prime + 19937L) % Prime;
		if ( h < 0 ) h += Prime;
		h = ((h ^ (h >> 16)) * 73244475L) % Prime;
		h = ((h ^ (h >> 16)) * 73244475L) % Prime;
		// The final XOR can produce Prime itself. Keep every sample in [0, Prime).
		return (h ^ (h >> 16)) % Prime;
	}

	static double Gradient( long key, int d, int i, int j, int k, double x, double y, double z )
	{
		var hash = Mix( Mix( Mix( key, i ), j ), k );
		if ( d == 1 ) return hash % 2 == 0 ? x : -x;
		var axis = d == 2 ? hash % 8 : hash % 12;
		if ( d == 2 && axis >= 4 ) return axis == 4 ? x : axis == 5 ? -x : axis == 6 ? y : -y;
		var u = axis < 8 ? x : y;
		var v = axis < 4 ? y : z;
		return ((axis % 2 == 0 ? u : -u) + (axis % 4 < 2 ? v : -v)) * 0.7071067811865476;
	}

	static double Fade( double t ) => t * t * t * (t * (6.0 * t - 15.0) + 10.0);

	static double Perlin( long key, int d, double x, double y, double z )
	{
		var i = (int)Math.Floor( x ); var j = (int)Math.Floor( y ); var k = (int)Math.Floor( z );
		x -= i; y -= j; z -= k;
		var u = Fade( x ); var v = Fade( y ); var w = Fade( z );
		var sum = 0.0;
		for ( var corner = 0; corner < (1 << d); corner++ )
		{
			var a = corner & 1; var b = (corner >> 1) & 1; var c = corner >> 2;
			var weight = (a == 0 ? 1.0 - u : u) * (b == 0 ? 1.0 - v : v) * (c == 0 ? 1.0 - w : w);
			sum += weight * Gradient( key, d, i + a, j + b, k + c, x - a, y - b, z - c );
		}
		return sum;
	}

	static double Simplex( long key, int d, double x, double y, double z )
	{
		var skew = (x + y + z) * (d == 1 ? 0.0 : d == 2 ? 0.3660254037844386 : 1.0 / 3.0);
		var g = d == 1 ? 0.0 : d == 2 ? 0.2113248654051871 : 1.0 / 6.0;
		var i = (int)Math.Floor( x + skew );
		var j = d > 1 ? (int)Math.Floor( y + skew ) : 0;
		var k = d > 2 ? (int)Math.Floor( z + skew ) : 0;
		var unskew = (i + j + k) * g;
		x += unskew - i;
		if ( d > 1 ) y += unskew - j;
		if ( d > 2 ) z += unskew - k;
		var rx = (d > 1 && y > x ? 1 : 0) + (d > 2 && z > x ? 1 : 0);
		var ry = (x >= y ? 1 : 0) + (d > 2 && z > y ? 1 : 0);
		var rz = (x >= z ? 1 : 0) + (y >= z ? 1 : 0);
		var sum = 0.0;
		for ( int n = 0; n <= d; n++ )
		{
			var a = n > rx ? 1 : 0; var b = d > 1 && n > ry ? 1 : 0; var c = d > 2 && n > rz ? 1 : 0;
			var u = x - a + n * g; var v = d > 1 ? y - b + n * g : 0.0; var w = d > 2 ? z - c + n * g : 0.0;
			var t = (d == 1 ? 1.0 : 0.5) - u * u - v * v - w * w;
			if ( t > 0 ) sum += t * t * t * t * Gradient( key, d, i + a, j + b, k + c, u, v, w );
		}
		return sum * (d == 1 ? 2.5 : d == 2 ? 70.0 : 76.0);
	}

	static double N( List<SBValue> args, int at )
	{
		if ( at >= args.Count ) return 0;
		var n = SuperuserArgumentParser.ReadNumber( args[at].Text );
		if ( !double.IsFinite( n ) || Math.Abs( n ) > 1000000 ) throw new Exception( "Sample parameter out of range." );
		return n;
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		var key = SuperuserArgumentParser.ReadInteger( args[0].Text );
		if ( name.StartsWith( "rng." ) )
		{
			var sample = Mix( key, SuperuserArgumentParser.ReadInteger( args[1].Text ) );
			if ( name == "rng.unit" ) return SBDataValue.Number( (double)sample / Prime );
			if ( name == "rng.integer" )
			{
				var low = SuperuserArgumentParser.ReadInteger( args[2].Text );
				var span = SuperuserArgumentParser.ReadInteger( args[3].Text ) - low + 1L;
				if ( span <= 0 || span > 1000000 ) throw new Exception( "Roll range must contain 1 to 1000000 integers." );
				return SBDataValue.Int( low + sample * span / Prime );
			}
			var deviation = N( args, 3 );
			if ( name != "rng.normal" || deviation < 0 ) throw new Exception( "Invalid normal distribution." );
			var radius = Math.Sqrt( -2.0 * Math.Log( (sample + 0.5) / Prime ) );
			var normal = N( args, 2 ) + radius * Math.Cos( 2.0 * Math.PI * Mix( sample, key ) / Prime ) * deviation;
			if ( !double.IsFinite( normal ) ) throw new Exception( "Invalid normal sample." );
			return SBDataValue.Number( normal );
		}
		var start = name == "noise.fbm" ? 2 : 1;
		var d = args.Count - start;
		var x = N( args, start ); var y = N( args, start + 1 ); var z = N( args, start + 2 );
		if ( name == "noise.simplex" ) return SBDataValue.Number( Simplex( key, d, x, y, z ) );
		if ( name == "noise.perlin" ) return SBDataValue.Number( Perlin( key, d, x, y, z ) );
		var n = SuperuserArgumentParser.ReadInteger( args[1].Text );
		if ( name != "noise.fbm" || n < 1 || n > 8 ) throw new Exception( "Expected one to eight octaves." );
		var sum = 0.0; var scale = 1.0; var total = 0.0;
		for ( var i = 0; i < n; i++ )
		{
			sum += scale * Perlin( key, d, x, y, z ); total += scale;
			x *= 2; y *= 2; z *= 2; scale *= 0.5;
		}
		return SBDataValue.Number( sum / total );
	}
}
