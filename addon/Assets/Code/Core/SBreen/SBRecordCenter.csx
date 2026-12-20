/// <summary>Choose a point on the middle plane of a saved volume, including concave footprints.</summary>
public static class SBRecordCenter
{
	public static string Of( string shape )
	{
		var volume = SBGeometry.Decode( shape );
		if ( volume is null || volume.Kind == "points" ) return "";
		if ( volume.Kind == "sphere" ) return volume.At( 0 );
		var lowX = volume.X( 0 );
		var highX = lowX;
		var lowY = volume.Y( 0 );
		var highY = lowY;
		for ( int i = 1; i < volume.Count; i++ )
		{
			lowX = Math.Min( lowX, volume.X( i ) );
			highX = Math.Max( highX, volume.X( i ) );
			lowY = Math.Min( lowY, volume.Y( i ) );
			highY = Math.Max( highY, volume.Y( i ) );
		}
		var x = (lowX + highX) / 2;
		var y = (lowY + highY) / 2;
		var z = (volume.Floor + volume.Ceiling) / 2;
		var point = SBGeometry.Point( x, y, z );
		if ( volume.Kind == "box" || SBGeometry.Contains( shape, point ) ) return point;

		// The midpoint can lie in a notch. Half-open crossings pair up into interior intervals.
		var crossings = new List<double>();
		for ( int i = 0; i < volume.Count; i++ )
		{
			var j = (i + 1) % volume.Count;
			if ( (volume.Y( i ) > y) == (volume.Y( j ) > y) ) continue;
			var t = (y - volume.Y( i )) / (volume.Y( j ) - volume.Y( i ));
			crossings.Add( volume.X( i ) + t * (volume.X( j ) - volume.X( i )) );
		}
		crossings.Sort( ( a, b ) => a.CompareTo( b ) );
		var widest = 0.0;
		for ( int i = 1; i < crossings.Count; i += 2 )
		{
			var width = crossings[i] - crossings[i - 1];
			if ( width <= widest ) continue;
			widest = width;
			x = crossings[i - 1] + width / 2;
		}
		point = SBGeometry.Point( x, y, z );
		// A sliver narrower than a hundredth may not contain any representable point on this scan line.
		return SBGeometry.Contains( shape, point ) ? point : SBGeometry.Point( volume.X( 0 ), volume.Y( 0 ), z );
	}
}
