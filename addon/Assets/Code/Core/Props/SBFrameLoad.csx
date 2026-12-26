/// <summary>
/// Sustained server lag. Slow updates fill a bucket and normal ones drain it, so one freeze, a loading hitch or a drop
/// from a very high frame rate never counts: only lag that lasts does.
/// </summary>
public sealed class SBFrameLoad
{
	/// <summary>Fewer than 20 updates a second is where players start to feel it.</summary>
	public const double Noticeable = 50;
	// However long one update froze, it is one freeze
	const double MostPerUpdate = 1;
	const int Baseline = 12;

	public bool Lagging { get; private set; }
	double _slowest;
	double _seconds;
	int _percent;
	int _updates;
	double _last = -1;
	double _average;
	int _samples;
	double _slow;
	int _count;

	/// <summary>Updates slower than this many milliseconds, for this long. A percent above zero also asks them to be that much slower than usual.</summary>
	public SBFrameLoad( double milliseconds, double seconds, int percent, int updates )
	{
		_slowest = milliseconds / 1000;
		_seconds = seconds;
		_percent = percent;
		_updates = updates;
	}

	public void SampleLoad( double now )
	{
		if ( now == _last ) return;
		var delta = now - _last;
		var first = _last < 0;
		_last = now;
		if ( first || delta <= 0 ) return;
		if ( delta >= _slowest && (_percent == 0 || _samples >= Baseline && delta >= _average * (1 + _percent / 100.0)) )
		{
			_count++;
			_slow = Math.Min( _seconds, _slow + Math.Min( delta, MostPerUpdate ) );
			if ( _count >= _updates && _slow >= _seconds ) Lagging = true;
			return;
		}
		_slow -= delta;
		if ( _slow <= 0 )
		{
			_slow = 0;
			_count = 0;
			Lagging = false;
		}
		if ( _samples < Baseline ) _samples++;
		_average += (delta - _average) / _samples;
	}
}
