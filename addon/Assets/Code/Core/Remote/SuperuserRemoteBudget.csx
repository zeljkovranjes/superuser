/// <summary>
/// The requests all links of a game server make together: remote storage, the Registry and the network each have a link, and
/// the engine was only proven to handle what one may do. At most <see cref="MostFlying"/> on their way,
/// <see cref="MostIn10"/> started in any 10 s and <see cref="MostIn60"/> in any minute (Picasso's proven limits). When
/// several links wait, the one that started a request longest ago goes first, so none starves another.
/// </summary>
public sealed class SuperuserRemoteBudget
{
	public const int MostFlying = 4;
	public const int MostIn10 = 40;
	public const int MostIn60 = 110;
	// A link that hasn't asked for this long isn't waiting any more
	const double WaitingSeconds = 1.0;

	// When the last MostIn60 requests started, oldest at _next (a ring: no allocation)
	double[] _starts = new double[110];
	int _next;
	int _flying;
	List<double> _askedAt = new List<double>();
	List<double> _startedAt = new List<double>();

	public SuperuserRemoteBudget()
	{
		for ( var i = 0; i < _starts.Length; i++ ) _starts[i] = -1000.0;
	}

	public int Flying => _flying;

	/// <summary>A link's number in this budget.</summary>
	public int Join()
	{
		_askedAt.Add( -1000.0 );
		_startedAt.Add( -1000.0 );
		return _askedAt.Count - 1;
	}

	/// <summary>Whether link <paramref name="member"/>, which has a request waiting, may start it now; true counts it as started.</summary>
	public bool Start( int member, double now )
	{
		_askedAt[member] = now;
		if ( _flying >= MostFlying ) return false;
		if ( now - _starts[_next] < 60.0 || now - _starts[(_next + MostIn60 - MostIn10) % MostIn60] < 10.0 ) return false;
		for ( var i = 0; i < _askedAt.Count; i++ )
			if ( i != member && now - _askedAt[i] < WaitingSeconds && _startedAt[i] < _startedAt[member] ) return false;
		_starts[_next] = now;
		_next = (_next + 1) % MostIn60;
		_startedAt[member] = now;
		_askedAt[member] = -1000.0;
		_flying++;
		return true;
	}

	/// <summary>A request came back, ran out of time or was dropped.</summary>
	public void End()
	{
		if ( _flying > 0 ) _flying--;
	}
}
