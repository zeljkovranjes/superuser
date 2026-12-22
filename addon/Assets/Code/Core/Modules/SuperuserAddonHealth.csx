/// <summary>
/// Decides when an addon is stopped for its own errors or for being slow, so it can't fill the log or take the
/// server's frame for good. Only its OnTick counts: everything else an addon hears can be caused by a player, and no
/// player may be able to stop one. One bad call never does either.
/// </summary>
public sealed class SuperuserAddonHealth
{
	/// <summary>The one call that is judged.</summary>
	public const string Judged = "OnTick";

	/// <summary>Errors in a minute that stop an addon.</summary>
	public const int MaximumErrors = 30;

	/// <summary>Milliseconds of every second an addon may use, and for how many seconds it may use more without a break.</summary>
	public const double SlowMilliseconds = 250.0;
	public const int SlowSeconds = 10;

	// A call that takes many seconds counts for this many, so it takes at least two
	const int MostAtOnce = 5;

	double _errorsFrom = -1000.0;
	int _errors;
	int _second = -1;
	double _used;
	int _slow;

	/// <summary>Records a call that took <paramref name="milliseconds"/> and ended at <paramref name="now"/>. Why the addon must stop, or null.</summary>
	public string Record( double milliseconds, bool threw, string error, double now )
	{
		var second = (int)now;
		if ( second != _second )
		{
			// The server's seconds are as long as the addon makes them: a call of 3 seconds used all three
			var passed = Math.Max( 1, second - _second );
			_slow = _second >= 0 && _used > SlowMilliseconds * passed ? _slow + Math.Min( passed, MostAtOnce ) : 0;
			_second = second;
			_used = 0.0;
		}
		_used += milliseconds;
		if ( _slow >= SlowSeconds ) return $"Its OnTick used more than {(int)SlowMilliseconds} ms of every second for {SlowSeconds} seconds.";
		if ( !threw ) return null;
		if ( now - _errorsFrom >= 60.0 )
		{
			_errorsFrom = now;
			_errors = 0;
		}
		_errors++;
		return _errors >= MaximumErrors ? $"Its OnTick failed {_errors} times in a minute. Last error: {error}" : null;
	}
}
