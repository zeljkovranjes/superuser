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

	/// <summary>
	/// Milliseconds of a second the events an addon can stop something in may use together, and the same again for all its
	/// other calls. Apart, because a pause of the first refuses what players do: nothing unrelated may cause that.
	/// </summary>
	public const double EventMilliseconds = 250.0;

	/// <summary>The longest pause for using more.</summary>
	public const double MaximumPause = 10.0;

	double _errorsFrom = -1000.0;
	int _errors;
	double[] _ticks = new double[TickSeconds];
	int[] _tickSeconds = new int[TickSeconds];
	double _uncounted;
	double[] _events = new double[2];
	double[] _eventsFrom = new double[2];
	double[] _pausedUntil = new double[2];
	HashSet<string> _heard = new HashSet<string>();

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

	/// <summary>
	/// s&amp;box cut a call off because a loop or calls inside calls never ended. It counts as the slowest one there is:
	/// the third stops an addon whose OnTick does it, any other pauses such calls for the longest time. Why the addon must
	/// stop, or null.
	/// </summary>
	public string Endless( string hook, double now )
	{
		if ( hook == Judged ) return Tick( MostOfOneCall, false, null, now ) is null ? null : "Its OnTick never ended: s&box cut it off three times.";
		_heard.Add( hook );
		Event( hook, EventMilliseconds * MaximumPause, now );
		return null;
	}

	/// <summary>Whether its events pause now: those it can stop something in, or all others.</summary>
	public bool Paused( bool protections, double now ) => now < _pausedUntil[protections ? 1 : 0];

	/// <summary>
	/// Records any other call. True when such calls pause from now on: as long as it takes to be back at the share they
	/// may use, so a call of 300 ms costs a second and one of 2 seconds costs 8. The first call of each event isn't
	/// counted, because the script engine compiles it then.
	/// </summary>
	public bool Event( string hook, double milliseconds, double now )
	{
		if ( _heard.Add( hook ) ) return false;
		var kind = SuperuserAddonSource.IsProtection( hook ) ? 1 : 0;
		var began = now - milliseconds / 1000.0;
		if ( began - _eventsFrom[kind] >= 1.0 )
		{
			_eventsFrom[kind] = began;
			_events[kind] = 0.0;
		}
		_events[kind] += milliseconds;
		if ( _events[kind] <= EventMilliseconds ) return false;
		_pausedUntil[kind] = Math.Max( _pausedUntil[kind], now + Math.Min( _events[kind] / EventMilliseconds, MaximumPause ) );
		_eventsFrom[kind] = _pausedUntil[kind];
		_events[kind] = 0.0;
		return true;
	}
}
