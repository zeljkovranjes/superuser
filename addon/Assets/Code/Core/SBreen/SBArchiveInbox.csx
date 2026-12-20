/// <summary>One receiver per private hub. A ticket has a single contiguous sequence and a hard deadline, independent of other tickets.</summary>
public sealed class SBArchiveInbox
{
	const int MaximumActive = 4;
	List<Guid> _tickets = new List<Guid>();
	List<int> _counts = new List<int>();
	List<double> _until = new List<double>();
	List<List<string>> _parts = new List<List<string>>();

	void Remove( int i )
	{
		_tickets.RemoveAt( i );
		_counts.RemoveAt( i );
		_until.RemoveAt( i );
		_parts.RemoveAt( i );
	}

	public void Expire( double now )
	{
		for ( int i = _until.Count - 1; i >= 0; i-- ) if ( now >= _until[i] ) Remove( i );
	}

	public string Accept( double now, int chunk, Guid ticket, int index, int count, string piece )
	{
		Expire( now );
		if ( index < 0 || index >= count || count > (SBArchiveWire.Maximum + chunk - 1) / chunk || string.IsNullOrEmpty( piece ) || piece.Length > chunk
			|| index < count - 1 && piece.Length != chunk || index * chunk + piece.Length > SBArchiveWire.Maximum ) return null;
		var i = _tickets.IndexOf( ticket );
		if ( i < 0 )
		{
			if ( index != 0 ) return null;
			if ( count == 1 ) return piece;
			if ( _tickets.Count == MaximumActive ) Remove( 0 );
			i = _tickets.Count;
			_tickets.Add( ticket );
			_counts.Add( count );
			_until.Add( now + 30 );
			_parts.Add( new List<string>() );
		}
		var parts = _parts[i];
		if ( _counts[i] != count || index != parts.Count ) return null;
		parts.Add( piece );
		if ( parts.Count != count ) return null;
		Remove( i );
		return string.Join( "", parts );
	}
}
