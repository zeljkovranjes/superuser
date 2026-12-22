/// <summary>Nearest visible placements across a module, also enforcing each subject's rank limit on its own surface.</summary>
public sealed class SBFollowSelection
{
	public int Count;
	public int[] Index = new int[SBFollowOptions.Maximum];
	List<long> _tickets = new List<long>();
	double _next;
	bool _moved;
	int[] _rank = new int[129];

	// Membership changes are immediate. Keep the nearest fast lane current when two players
	// overtake each other, but coalesce all movement since the last ranking into one pass.
	public bool Due( double now, bool changed, bool moved )
	{
		if ( moved ) _moved = true;
		if ( !changed && (!_moved || now < _next || Count < 2 && _tickets.Count == Count) ) return false;
		_moved = false;
		_next = now + 0.2;
		return true;
	}

	public bool Crowded => _tickets.Count > Count;

	public static int ScreenLayer( bool followed ) => followed ? 50 : SBChatLayout.Layer - 2;
	public static int Depth( int rank ) => SBFollowOptions.Maximum - rank;

	public void Begin()
	{
		Count = 0;
		_tickets.Clear();
	}

	public void Offer( int index, float distance, int layer, int limit )
	{
		if ( !float.IsFinite( distance ) ) return;
		// Twenty fractional bits preserve sub-pixel ordering across the full range. The suffix holds
		// the stable roster index (1024 actors x 8 layers), surface bit and cap. No script comparator.
		var key = (long)(distance * 1048576f) << 28;
		_tickets.Add( key | ((long)index << 15) | ((long)layer << 7) | (long)limit );
		_rank[layer] = 0;
	}

	public void Finish()
	{
		_tickets.Sort();
		for ( int i = 0; i < _tickets.Count && Count < Index.Length; i++ )
		{
			var ticket = _tickets[i];
			var layer = (int)((ticket >> 7) & 255L);
			if ( _rank[layer] >= (int)(ticket & 127L) ) continue;
			_rank[layer]++;
			Index[Count++] = (int)((ticket >> 15) & 8191L);
		}
	}
}
