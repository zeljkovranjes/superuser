/// <summary>Zero-based line starts. Shift the tail by one shared offset, not thousands of
/// individual writes. Only lines crossed since the previous edit change bases.</summary>
public sealed class SuperuserCodeTextLines
{
	List<int> _starts = new List<int> { 0 };
	int _split = 1;
	int _shift;
	int _length;

	public int Count => _starts.Count;
	public int Start( int row ) => row < _split ? _starts[row] : _shift + _starts[row];

	public int Row( int offset )
	{
		var lo = 0;
		var hi = Count;
		while ( lo + 1 < hi )
		{
			var mid = (lo + hi) / 2;
			if ( Start( mid ) <= offset ) lo = mid;
			else hi = mid;
		}
		return lo;
	}

	public void Load( string text )
	{
		_length = text.Length;
		_shift = 0;
		_starts.Clear();
		_starts.Add( 0 );
		_split = 1;
		for ( int i = text.IndexOf( '\n' ); i >= 0; i = text.IndexOf( '\n', i + 1 ) )
			_starts.Add( i + 1 );
	}

	public void Change( string text, int start, int end )
	{
		var first = Row( start ) + 1;
		var after = end == start ? first : Row( end ) + 1;
		if ( _shift == 0 ) _split = first;
		while ( _split > first ) { _split--; _starts[_split] -= _shift; }
		while ( _split < first ) { _starts[_split] += _shift; _split++; }
		if ( after > first ) _starts.RemoveRange( first, after - first );
		var limit = end + text.Length - _length;
		_shift += text.Length - _length;
		_length = text.Length;
		if ( limit == start ) return;
		var next = text.IndexOf( '\n', start, limit - start );
		if ( next < 0 ) return;
		var more = new List<int>();
		while ( next >= 0 )
		{
			more.Add( ++next );
			next = text.IndexOf( '\n', next, limit - next );
		}
		_starts.InsertRange( first, more );
		_split += more.Count;
	}
}
