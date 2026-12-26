/// <summary>Whether lag is worth telling staff about: one long freeze, or several hitches close together. A single busy update isn't.</summary>
public sealed class SUPerfHitches
{
	const double Hitch = 100;
	const double Freeze = 500;
	const double Window = 10;
	const int Several = 3;
	List<double> _at = new List<double>();

	/// <summary>Called once a second with that second's longest spike in milliseconds, 0 for none.</summary>
	public bool Felt( double ms, double now )
	{
		if ( ms < Hitch ) return false;
		while ( _at.Count > 0 && now - _at[0] > Window ) _at.RemoveAt( 0 );
		_at.Add( now );
		return ms >= Freeze || _at.Count >= Several;
	}
}
