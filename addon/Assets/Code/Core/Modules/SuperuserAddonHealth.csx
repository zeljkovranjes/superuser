/// <summary>
/// Keeps an addon from filling the log or taking the server's frame for good. Its OnTick is its own doing: when that
/// keeps failing or takes too long, the addon is stopped. Everything else it hears can be caused by a player, and no
/// player may be able to stop an addon: when those calls take too long, they pause.
/// </summary>
public sealed class SuperuserAddonHealth
{
	/// <summary>The one call that can stop an addon.</summary>
	public const string Judged = "OnTick";

	/// <summary>Errors in a minute that stop an addon.</summary>
	public const int MaximumErrors = 30;

	/// <summary>Milliseconds OnTick may use within this many seconds.</summary>
	public const double TickMilliseconds = 2500.0;
	public const int TickSeconds = 10;

	// One call counts for at most this much, so it takes three
	const double MostOfOneCall = 1250.0;

	/// <summary>Milliseconds of a second all other calls together may use, and the longest they pause for using more.</summary>
	public const double EventMilliseconds = 250.0;
	public const double MaximumPause = 10.0;

	double _errorsFrom = -1000.0;
	int _errors;
	double[] _ticks = new double[TickSeconds];
	int[] _tickSeconds = new int[TickSeconds];
	double _uncounted;
	double _events;
	double _eventsFrom;
	double _pausedUntil;

	/// <summary>Records an OnTick that took <paramref name="milliseconds"/> and ended at <paramref name="now"/>. Why the addon must stop, or null.</summary>
	public string Tick( double milliseconds, bool threw, string error, double now )
	{
		var counted = Math.Min( milliseconds, MostOfOneCall );
		// The rest of a very long call is no time that passed: calls of 30 seconds would always be alone in their ten
		_uncounted += (milliseconds - counted) / 1000.0;
		var second = (int)(now - _uncounted);
		var slot = Math.Abs( second % TickSeconds );
		if ( _tickSeconds[slot] != second )
		{
			_tickSeconds[slot] = second;
			_ticks[slot] = 0.0;
		}
		_ticks[slot] += counted;
		var used = 0.0;
		for ( int i = 0; i < TickSeconds; i++ ) if ( _tickSeconds[i] > second - TickSeconds ) used += _ticks[i];
		if ( used > TickMilliseconds ) return $"Its OnTick used more than {TickMilliseconds / 1000.0} seconds within {TickSeconds} seconds.";
		if ( !threw ) return null;
		if ( now - _errorsFrom >= 60.0 )
		{
			_errorsFrom = now;
			_errors = 0;
		}
		_errors++;
		return _errors >= MaximumErrors ? $"Its OnTick failed {_errors} times in a minute. Last error: {error}" : null;
	}

	/// <summary>Whether its events pause now.</summary>
	public bool Paused( double now ) => now < _pausedUntil;

	/// <summary>
	/// Records any other call. True when its events pause from now on: as long as it takes to be back at the share it
	/// may use, so a call of 300 ms costs a second and one of 2 seconds costs 8.
	/// </summary>
	public bool Event( double milliseconds, double now )
	{
		var began = now - milliseconds / 1000.0;
		if ( began - _eventsFrom >= 1.0 )
		{
			_eventsFrom = began;
			_events = 0.0;
		}
		_events += milliseconds;
		if ( _events <= EventMilliseconds ) return false;
		_pausedUntil = now + Math.Min( _events / EventMilliseconds, MaximumPause );
		_eventsFrom = _pausedUntil;
		_events = 0.0;
		return true;
	}
}
