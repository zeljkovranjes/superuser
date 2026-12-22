/// <summary>
/// Decides when an addon is stopped for its own errors or for being slow, so it can't fill the log or take the
/// server's frame for good. Both are judged over whole seconds: one bad call never stops an addon.
/// </summary>
public sealed class SuperuserAddonHealth
{
	/// <summary>Errors in a minute that stop an addon.</summary>
	public const int MaximumErrors = 30;

	/// <summary>Milliseconds of every second an addon may use, and for how many seconds in a row it may use more.</summary>
	public const double SlowMilliseconds = 250.0;
	public const int SlowSeconds = 10;

	double _errorsFrom = -1000.0;
	int _errors;
	int _second = -1;
	double _used;
	int _slow;

	/// <summary>Records a call that took <paramref name="milliseconds"/>. Why the addon must stop, or null.</summary>
	public string Record( double milliseconds, bool threw, string error, double now )
	{
		var second = (int)now;
		if ( second != _second )
		{
			_slow = _used > SlowMilliseconds && second == _second + 1 ? _slow + 1 : 0;
			_second = second;
			_used = 0.0;
		}
		_used += milliseconds;
		if ( _slow >= SlowSeconds ) return $"It used more than {(int)SlowMilliseconds} ms of every second for {SlowSeconds} seconds.";
		if ( !threw ) return null;
		if ( now - _errorsFrom >= 60.0 )
		{
			_errorsFrom = now;
			_errors = 0;
		}
		_errors++;
		return _errors >= MaximumErrors ? $"It failed {_errors} times in a minute. Last error: {error}" : null;
	}
}
