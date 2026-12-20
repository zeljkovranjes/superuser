/// <summary>One immutable sequence. Preserve arrival order for ties without changing the live ring's ordering.</summary>
public sealed class SBArchiveStream
{
	public string Key { get; private set; }
	public int Count => _times.Length;
	double[] _times;
	string[] _values;
	List<int> _order;

	public SBArchiveStream( JsonArray row, SBArchiveEntry entry )
	{
		if ( row is null || row.Count < 3 || row.Count > 513 || row.Count % 2 == 0 ) throw new Exception( "Invalid archive stream size." );
		Key = row[0].GetValue<string>();
		if ( Key.Length < 1 || Key.Length > 128 ) throw new Exception( "Invalid archive key." );
		_times = new double[row.Count / 2];
		_values = new string[Count];
		bool sorted = true;
		for ( int i = 0; i < Count; i++ )
		{
			var time = row[1 + i * 2].GetValue<double>();
			var text = row[2 + i * 2].GetValue<string>();
			if ( !double.IsFinite( time ) || time < entry.Start || time > entry.End || text.Length > SBVm.MaximumText ) throw new Exception( "Invalid archive sample." );
			if ( i > 0 && time < _times[i - 1] ) sorted = false;
			_times[i] = time;
			_values[i] = text;
		}
		if ( sorted ) return;
		_order = new List<int>();
		for ( int i = 0; i < Count; i++ ) _order.Add( i );
		_order.Sort( ( a, b ) => _times[a] == _times[b] ? a - b : _times[a] < _times[b] ? -1 : 1 );
	}

	public string At( int i ) => _values[_order is null ? i : _order[i]];
	public double Time( int i ) => _times[_order is null ? i : _order[i]];

	public int Index( double at )
	{
		int lo = 0;
		int hi = Count;
		while ( lo < hi )
		{
			int middle = (lo + hi) / 2;
			if ( Time( middle ) <= at ) lo = middle + 1;
			else hi = middle;
		}
		return lo - 1;
	}
}
