/// <summary>Spend a fraction of real frame time, not a fixed number of rays. Drawn subjects have
/// first claim; within a class the oldest result wins. The frame ordinal breaks timestamp ties.</summary>
public sealed class SBFollowSight
{
	public const double Lifetime = 0.2;
	public long Ticks;
	List<long> _order = new List<long>();
	int _cursor;

	public void Begin( double elapsed )
	{
		// 0.51%: 255, 85 and 25.5 microseconds at 20, 60 and 200 frames per second.
		Ticks = Math.Clamp( (long)(elapsed * 51000 + 0.5), 255L, 3400L );
		_order.Clear();
		_cursor = 0;
	}

	public void Offer( bool visible, int checkedFrame )
	{
		// At most 32 modules x 8 surfaces x 1024 actors. Sort primitive tickets outside the VM.
		var group = visible ? 0L : 1L << 52;
		_order.Add( group | ((long)checkedFrame << 18) | (long)_order.Count );
	}

	public int Take( long elapsed )
	{
		if ( _cursor >= _order.Count || elapsed >= Ticks ) return -1;
		if ( _cursor == 0 && _order.Count > 1 ) _order.Sort();
		return (int)(_order[_cursor++] & 262143L);
	}
}
