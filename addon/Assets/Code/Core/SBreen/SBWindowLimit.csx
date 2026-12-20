public sealed class SBWindowLimit
{
	readonly int _limit;
	readonly double _seconds;
	readonly List<double> _times = new List<double>();
	int _next;

	public SBWindowLimit( int limit, double seconds )
	{
		_limit = limit;
		_seconds = seconds;
	}

	public bool Allow( double now )
	{
		if ( _times.Count < _limit ) _times.Add( now );
		else
		{
			if ( now - _times[_next] < _seconds ) return false;
			_times[_next] = now;
			_next = (_next + 1) % _limit;
		}
		return true;
	}
}
