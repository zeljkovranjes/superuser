/// <summary>When a live view may ask its host again. It backs off while the answer stays the same, so an open page leaves the viewer's request budget to their commands.</summary>
public sealed class SBQueryPace
{
	public const double Every = 5.0;
	public const double Idle = 15.0;
	public const double Pick = 1.5;
	double _next;
	double _last = -Pick;
	double _wait = Every;
	bool _pending;

	/// <summary>True when a request is due. The next one is scheduled even if the caller can't send this one.</summary>
	public bool Due( double now )
	{
		if ( _pending || now < _next ) return false;
		_next = now + _wait;
		return true;
	}

	public void Sent( double now )
	{
		_pending = true;
		_last = now;
	}

	public void Answered( bool changed )
	{
		_pending = false;
		_wait = changed ? Every : Math.Min( _wait + Every, Idle );
	}

	/// <summary>The viewer picked something: ask soon, but quick clicks still share one request.</summary>
	public void Hurry( double now )
	{
		_next = Math.Max( _last + Pick, now );
		_wait = Every;
	}
}
