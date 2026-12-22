/// <summary>One ticket per selected placement. Keep the service lane across frames so even a client
/// with time for only one update still services an oldest ticket every third grant.</summary>
public sealed class SBFollowBudget
{
	public const int Capacity = SBFollowOptions.Maximum * 32;
	public const int BuildLimit = 2;
	public const int CloseCount = 8;
	public const long NormalTicks = 12000;
	public const long BuildTicks = 24000;
	public int Count, Builds, Served, LongestWait;
	List<int> _required = new List<int>();
	int _refresh;
	List<long> _near = new List<long>();
	List<long> _old = new List<long>();
	List<long> _aimed = new List<long>();
	List<long> _combat = new List<long>();
	int _nextCombat;
	bool[] _done = new bool[Capacity];
	bool[] _build = new bool[Capacity];
	bool[] _script = new bool[Capacity];
	int _frame, _lane, _nextNear, _nextOld, _nextAim;

	// Distribute nearby updates over at most 100 ms. Frame time, not a fixed work count,
	// limits the actual grants. Leave some service for the far field even at low frame rates.
	public static int Cadence( double seconds ) => seconds <= 0 ? 1 : (int)Math.Clamp( Math.Round( 0.1 / seconds ), 1, 20 );
	public static int Period( int count, int cadence ) =>
		Math.Max( 1, (int)Math.Ceiling( (count - CloseCount) / Math.Max( 2.0, 4.0 - (double)CloseCount / cadence ) ) );

	public void Begin( int frame )
	{
		if ( Count == Served + _refresh || Served >= 3 ) _lane = 0;
		_frame = frame;
		Count = Builds = Served = LongestWait = 0;
		_nextNear = _nextOld = _nextAim = _nextCombat = 0;
		_combat.Clear();
		_refresh = 0;
		_required.Clear();
		_near.Clear();
		_old.Clear();
		_aimed.Clear();
	}

	// Withdrawals and combat values on their last eligible frame preempt optional work. Only a live
	// template may reserve a refresh; it never builds a new mount or runs an input handler.
	public void Require()
	{
		_required.Add( Count++ );
	}

	public void Offer( int since, float distance, bool aimed, bool build, bool script, bool combat = false )
	{
		// Primitive tickets keep comparison and sorting outside the script interpreter. The low
		// digits preserve stable order for equally distant subjects and simultaneous arrivals.
		var near = (long)(distance * 4096f) * Capacity + Count;
		_near.Add( near );
		if ( aimed ) _aimed.Add( near );
		if ( combat ) _combat.Add( (long)since * Capacity + Count );
		_old.Add( (long)since * Capacity + Count );
		_done[Count] = false;
		_build[Count] = build;
		_script[Count] = script;
		Count++;
		if ( _frame - since > LongestWait ) LongestWait = _frame - since;
	}

	int Pick( List<long> order, ref int cursor, bool full )
	{
		if ( cursor == 0 && order.Count > 1 ) order.Sort();
		while ( cursor < order.Count )
		{
			var slot = (int)(order[cursor++] % Capacity);
			if ( _done[slot] || _build[slot] && Builds >= BuildLimit || full && _script[slot] ) continue;
			return slot;
		}
		return -1;
	}

	public int Take( long ticks, bool frameFull )
	{
		if ( _refresh < _required.Count ) return _required[_refresh++];
		if ( Served + _refresh == Count || ticks >= (Builds == 0 ? NormalTicks : BuildTicks) ) return -1;
		// Reserve a turn for the oldest on every third frame under sustained load.
		// Combat deadlines have already been serviced above.
		var best = _lane == 2 && Served == 0 && _nextCombat < _combat.Count && _old.Count > _combat.Count
			? Pick( _old, ref _nextOld, frameFull ) : -1;
		if ( best < 0 && (_lane == 0 || _nextCombat < _combat.Count) ) best = Pick( _aimed, ref _nextAim, frameFull );
		if ( best < 0 && _nextCombat < _combat.Count ) best = Pick( _combat, ref _nextCombat, frameFull );
		if ( best < 0 ) best = _lane == 2 ? Pick( _old, ref _nextOld, frameFull ) : Pick( _near, ref _nextNear, frameFull );
		if ( best < 0 ) return -1;
		_done[best] = true;
		if ( _build[best] ) Builds++;
		Served++;
		// Once the reticle and nearest have had a turn, drain distinct old tickets. Repeating
		// the fast lanes each round otherwise updates the same few players on every frame.
		_lane = Served >= 3 ? 2 : (_lane + 1) % 3;
		return best;
	}
}
