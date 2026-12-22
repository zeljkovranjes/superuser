/// <summary>
/// Which kind of profiler work a frame does. Connections get every second frame while anything else waits, because a full
/// server has over a hundred of them; reports, pages and scans share the rest in order. So a waiting report, page or scan
/// is served within six frames, and one pass over the connections takes at most two frames each.
/// </summary>
public sealed class SUPerfTurns
{
	public const int None = 0;
	public const int Connections = 1;
	public const int Report = 2;
	public const int Pages = 3;
	public const int Scan = 4;
	bool _even;
	int _last = Scan;

	public int Next( bool connections, bool report, bool pages, bool scan )
	{
		_even = !_even;
		if ( connections && (_even || !report && !pages && !scan) ) return Connections;
		for ( int i = 0; i < 3; i++ )
		{
			_last = _last == Scan ? Report : _last + 1;
			if ( _last == Report ? report : _last == Pages ? pages : scan ) return _last;
		}
		return None;
	}
}
