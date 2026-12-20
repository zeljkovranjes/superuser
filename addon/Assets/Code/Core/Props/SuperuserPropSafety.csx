/// <summary>Host-side spawn budgets use a rolling second, independent of the wall clock and game speed.</summary>
public sealed class SuperuserPropSafety
{
	const int MaximumOwners = 256;
	Dictionary<string, List<float>> _accepted = new Dictionary<string, List<float>>();

	/// <summary>Admit a whole batch or none of it. Removing a prop or reconnecting doesn't buy another slot.</summary>
	public bool Admit( string owner, float now, int count, int limit, float seconds = 1f )
	{
		if ( limit == 0 || count == 0 ) return true;
		if ( count > limit ) return false;
		if ( !_accepted.ContainsKey( owner ) )
		{
			if ( _accepted.Count >= MaximumOwners )
			{
				string expired = null;
				foreach ( var id in _accepted.Keys )
				{
					var times = _accepted[id];
					if ( times[times.Count - 1] > now - seconds ) continue;
					expired = id;
					break;
				}
				if ( expired is null ) return false;
				_accepted.Remove( expired );
			}
			_accepted[owner] = new List<float>();
		}

		var history = _accepted[owner];
		var first = 0;
		while ( first < history.Count && history[first] <= now - seconds ) first++;
		if ( first > 0 ) history.RemoveRange( 0, first );
		if ( history.Count > limit - count ) return false;
		for ( var i = 0; i < count; i++ ) history.Add( now );
		return true;
	}

	public void Reset()
	{
		_accepted.Clear();
	}

	/// <summary>Only very deep overlaps count: adjacent pieces, thin contacts and ordinary piles don't.</summary>
	public static bool Embedded( BBox a, BBox b )
	{
		return EmbeddedAxis( a.Mins.x, a.Maxs.x, b.Mins.x, b.Maxs.x )
			&& EmbeddedAxis( a.Mins.y, a.Maxs.y, b.Mins.y, b.Maxs.y )
			&& EmbeddedAxis( a.Mins.z, a.Maxs.z, b.Mins.z, b.Maxs.z );
	}

	static bool EmbeddedAxis( float low, float high, float otherLow, float otherHigh )
	{
		var middle = (low + high) * 0.5f;
		var otherMiddle = (otherLow + otherHigh) * 0.5f;
		return middle > otherLow && middle < otherHigh && otherMiddle > low && otherMiddle < high;
	}

	/// <summary>Preserve direction for a finite overspeed. Never normalize NaN, infinity or an overflowing length.</summary>
	public static Vector3 Limited( Vector3 velocity, float limit )
	{
		if ( limit == 0f ) return velocity;
		var square = velocity.LengthSquared;
		if ( !float.IsFinite( square ) ) return Vector3.Zero;
		if ( square <= limit * limit ) return velocity;
		return velocity * (limit / MathF.Sqrt( square ));
	}

}
