/// <summary>
/// Tells a server-wide event from one player's doing: when the same check wants to flag several different players
/// within a few seconds, the cause is the server (a hitch, a blast, a map event), not them. A hint is held for
/// <see cref="Span"/> seconds and dropped when <see cref="Players"/> or more different players were noted by its
/// check around it. Times are host seconds.
/// </summary>
public sealed class CAnticheatCrowd
{
	public const int MostNotes = 512;
	/// <summary>Seconds either side of a hint that count as the same moment.</summary>
	public const double Span = 3;
	/// <summary>This many different players at once is the server, not them.</summary>
	public const int Players = 3;

	List<string> _checks = new List<string>();
	List<string> _ids = new List<string>();
	List<double> _at = new List<double>();

	/// <summary>How many hints were dropped as server-wide since the start.</summary>
	public long Dropped { get; private set; }

	/// <summary>A check wanted to flag a player.</summary>
	public void Note( string check, string steamId, double now )
	{
		// Old notes go first; they are in time order
		var old = 0;
		while ( old < _at.Count && (now - _at[old] > Span * 4 || _at.Count - old >= MostNotes) ) old++;
		if ( old > 0 )
		{
			_checks.RemoveRange( 0, old );
			_ids.RemoveRange( 0, old );
			_at.RemoveRange( 0, old );
		}

		_checks.Add( check );
		_ids.Add( steamId );
		_at.Add( now );
	}

	/// <summary>How many different players the check noted within <see cref="Span"/> of <paramref name="at"/>.</summary>
	public int Count( string check, double at )
	{
		var seen = new HashSet<string>();
		for ( int i = 0; i < _at.Count; i++ )
			if ( _checks[i] == check && Math.Abs( _at[i] - at ) <= Span ) seen.Add( _ids[i] );
		return seen.Count;
	}

	/// <summary>Whether a hint by <paramref name="check"/> at <paramref name="at"/> was part of a server-wide event; counts it when so.</summary>
	public bool Drops( string check, double at )
	{
		if ( Count( check, at ) < Players ) return false;
		Dropped++;
		return true;
	}
}
