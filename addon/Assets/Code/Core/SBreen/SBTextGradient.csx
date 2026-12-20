/// <summary>
/// The color ramp travels toward Direction. Reflecting at each end avoids a discontinuity between
/// unlike end colors. Native single-glyph gradients and per-letter runs sample the very same ramp.
/// </summary>
public sealed class SBTextGradient
{
	public List<double> Stops = new List<double>();
	public string Direction = "right";
	public bool Vertical => Direction == "top" || Direction == "bottom";

	public void Add( double ink )
	{
		if ( ink >= 0 && Stops.Count < SBTextEffects.MaximumStops ) Stops.Add( ink );
	}

	public void Finish( string direction )
	{
		Direction = direction;
		if ( Stops.Count == 0 ) Add( SuperuserPrefixColor.ParseHex( "#ff4d4d" ) );
		if ( Stops.Count == 1 ) Add( SuperuserPrefixColor.ParseHex( "#f9cb28" ) );
	}

	// Position is measured from the left or top; elapsed already includes the speed multiplier.
	public double Sample( double position, double elapsed )
	{
		if ( Direction == "left" || Direction == "top" ) position = 1.0 - position;
		return At( position - elapsed / 1500.0 );
	}

	double At( double position )
	{
		var distance = Math.Abs( position % 2.0 );
		var scaled = (distance > 1.0 ? 2.0 - distance : distance) * (Stops.Count - 1);
		var index = (int)Math.Floor( scaled );
		if ( index == Stops.Count - 1 || scaled == index ) return Stops[index];
		return SuperuserPrefixColor.Mix( Stops[index], Stops[index + 1], scaled - index );
	}

	// Only a normalized direction, numeric positions and packed colors reach the style parser.
	// Preserve each stop crossing the glyph, including the turning point of an animated gradient.
	public string Native( double elapsed )
	{
		var offset = (elapsed / 1500.0) % 2.0;
		var count = Stops.Count - 1;
		var value = "linear-gradient(to " + Direction + ", " + SuperuserPrefixColor.ToHex( At( -offset ) ) + " 0%";
		var start = (int)Math.Floor( -offset * count ) + 1;
		for ( int i = start; i < start + count; i++ )
		{
			var position = offset + i / (double)count;
			var percent = (int)Math.Round( 100.0 * position );
			if ( percent > 0 && percent < 100 ) value += ", " + SuperuserPrefixColor.ToHex( At( i / (double)count ) ) + " " + percent + "%";
		}
		return value + ", " + SuperuserPrefixColor.ToHex( At( 1.0 - offset ) ) + " 100%)";
	}
}
