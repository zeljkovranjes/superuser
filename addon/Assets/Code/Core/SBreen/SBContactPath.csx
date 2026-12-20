/// <summary>
/// Reusable sweep scratch. Volumes are numbered in the same order as the store: lowest index wins.
/// Resolve each closed boundary before leaving it, including zero-duration contacts. Adjacent samples
/// with the same winner coalesce; a lower-priority contact resumes when the covering one ends.
/// </summary>
public sealed class SBContactPath
{
	List<double> _time = new List<double>();
	List<int> _change = new List<int>();
	List<int> _order = new List<int>();
	int[] _active;
	public List<int> Winners = new List<int>();

	public void Begin( int count )
	{
		if ( _active is null || _active.Length < count ) _active = new int[count];
		_order.Clear();
		Winners.Clear();
	}

	void Mark( double time, int change )
	{
		var n = _order.Count;
		_order.Add( n );
		if ( n == _time.Count )
		{
			_time.Add( time );
			_change.Add( change );
		}
		else
		{
			_time[n] = time;
			_change[n] = change;
		}
	}

	public void Span( int row, double enter, double leave )
	{
		Mark( enter, row + 1 );
		Mark( leave, -row - 1 );
	}

	void Visit( int row )
	{
		if ( Winners.Count == 0 || Winners[Winners.Count - 1] != row ) Winners.Add( row );
	}

	public void Finish()
	{
		if ( _order.Count > 2 ) _order.Sort( ( a, b ) => _time[a].CompareTo( _time[b] ) );
		var winner = -1;
		var i = 0;
		if ( _order.Count == 0 || _time[_order[0]] > 0 ) Visit( -1 );
		while ( i < _order.Count )
		{
			var t = _time[_order[i]];
			var start = i;
			while ( i < _order.Count && _time[_order[i]] == t )
			{
				var row = _change[_order[i]] - 1;
				if ( row >= 0 )
				{
					_active[row]++;
					if ( winner < 0 || row < winner ) winner = row;
				}
				i++;
			}
			Visit( winner );
			for ( var j = start; j < i; j++ )
			{
				var row = -_change[_order[j]] - 1;
				if ( row >= 0 ) _active[row]--;
			}
			while ( winner >= 0 && _active[winner] == 0 )
			{
				winner++;
				if ( winner == _active.Length ) winner = -1;
			}
			if ( t < 1 ) Visit( winner );
		}
	}
}
