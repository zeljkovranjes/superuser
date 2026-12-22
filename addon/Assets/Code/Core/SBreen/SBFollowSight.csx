/// <summary>Spend a fraction of real frame time, not a fixed number of rays. Drawn subjects have
/// first claim; within a class the oldest result wins. The frame ordinal breaks timestamp ties.</summary>
public sealed class SBFollowSight
{
	public const double Interval = 0.2;
	// Compare frame timestamps with a microsecond of tolerance at the exact deadline.
	public const double Tolerance = 0.000001;
	public const double Lifetime = 0.5;
	public long Ticks;
	public int UncheckedHides;
	List<long> _order = new List<long>();
	int _cursor, _required;

	public void Begin( double elapsed )
	{
		// 0.51%: 255, 85 and 25.5 microseconds at 20, 60 and 200 frames per second.
		Ticks = Math.Clamp( (long)(elapsed * 51000 + 0.5), 255L, 3400L );
		_order.Clear();
		_cursor = _required = UncheckedHides = 0;
	}

	public void Offer( bool visible, int checkedFrame )
	{
		var group = visible ? 0L : 1L << 52;
		_order.Add( group | ((long)checkedFrame << 18) | (long)_order.Count );
	}

	public void Reserve( int checkedFrame )
	{
		// Rescue the oldest clear results before optional work. Even many active modules
		// cannot force more than one full field of checks outside the normal time slice.
		if ( _required < SBFollowOptions.Maximum ) _required++;
		_order.Add( long.MinValue | ((long)checkedFrame << 18) | (long)_order.Count );
	}

	public bool Expire( SBFollowProjection point, double now, bool walls, bool shown )
	{
		if ( !point.Expire( now, walls ) ) return false;
		if ( shown && !walls ) UncheckedHides++;
		return true;
	}

	public int Take( long elapsed )
	{
		if ( _cursor >= _order.Count || elapsed >= Ticks && _cursor >= _required ) return -1;
		if ( _cursor == 0 && _order.Count > 1 ) _order.Sort();
		return (int)(_order[_cursor++] & 262143L);
	}
}
