/// <summary>One in-flight message per lease and direction. Each piece includes the transfer id so
/// a lost first piece cannot splice the end of one document onto the beginning of another.</summary>
public sealed class SBDesignTransfer
{
	public const int Chunk = 6000;
	public const int Tag = 32;
	int _limit, _count, _next, _size;
	string _id;
	List<string> _pieces;
	public double Until;
	public Guid Lease;
	SBWindowLimit _input = new SBWindowLimit( 40, 5 );
	SBWindowLimit _edits = new SBWindowLimit( 4, 5 );

	public SBDesignTransfer( int limit ) { _limit = limit; }
	public bool AllowPiece( double now ) => _input.Allow( now );
	public bool AllowEdit( double now ) => _edits.Allow( now );

	public string Add( int index, int count, string piece, double now )
	{
		var snapshot = _limit == SBDesignWire.Maximum;
		var maximum = snapshot ? 1 + (SBDesignBook.MaxSaved + 2) * ((SBDesign.Maximum + 32 + Chunk - 1) / Chunk) : (_limit + Chunk - 1) / Chunk;
		if ( count < 1 || count > maximum || index < 0 || index >= count || piece is null
			|| piece.Length <= Tag || piece.Length > Chunk + Tag || !snapshot && index < count - 1 && piece.Length != Chunk + Tag )
		{
			_pieces = null;
			return null;
		}
		var id = piece.Substring( 0, Tag );
		if ( index == 0 && _id != id )
		{
			_id = id;
			_count = count;
			_next = 0;
			_size = 0;
			Until = now + 10;
			_pieces = new List<string>();
		}
		// Only client uploads must finish promptly. Host snapshots share a server-wide
		// rate limit; another lease may use the bandwidth for longer than ten seconds.
		// A new tagged snapshot or a retired lease discards this bounded partial one.
		if ( _pieces is null || _id != id || count != _count || index != _next || !snapshot && now > Until || _size + piece.Length - Tag > _limit )
		{
			_pieces = null;
			return null;
		}
		Until = now + 10;
		_size += piece.Length - Tag;
		_pieces.Add( piece.Substring( Tag ) );
		_next++;
		if ( _next < count ) return null;
		var text = _pieces.Count == 1 ? _pieces[0] : string.Join( "", _pieces );
		_pieces = null;
		return text;
	}
}
