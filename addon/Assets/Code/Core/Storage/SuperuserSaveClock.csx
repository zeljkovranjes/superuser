/// <summary>One fast slot per second. When a document flush is due, it uses that same slot.
/// Check log size on the old slow schedule; a fast slot never requests a table rewrite.</summary>
public sealed class SuperuserSaveClock
{
	public const int None = 0;
	public const int Journal = 1;
	public const int Documents = 2;
	double _next;
	double _documents;
	double _maintain;
	double _compact;
	double _small = -1;
	double _gap = 3;
	bool _documentsFailed;
	bool _commandsFailed;
	public bool Unsaved => _commandsFailed;

	/// <summary>Report once per outage. A successful append doesn't settle a failed document flush.</summary>
	public bool Report( bool documents, string problem )
	{
		var warned = _documentsFailed || _commandsFailed;
		if ( documents ) _documentsFailed = problem is not null;
		else _commandsFailed = problem is not null;
		return !warned && problem is not null;
	}

	public SuperuserSaveClock( double now )
	{
		_next = now + 1;
		_documents = now + 10;
		_maintain = now + 45;
		_compact = now + 300;
	}

	public int Due( double now, bool pending, bool early )
	{
		if ( now < _next ) return None;
		var documents = early || now >= _documents || (pending && now + 1 > _documents);
		if ( !pending && !documents ) return None;
		_next = now + 1;
		if ( !documents ) return Journal;
		_documents = now + 10;
		return Documents;
	}

	/// <summary>True some seconds after the first small change that waits for a document flush, and at most that often.</summary>
	public bool Small( double now, bool waiting )
	{
		var due = waiting && _small >= 0 && now >= _small;
		if ( !waiting || due ) _small = -1;
		else if ( _small < 0 ) _small = now + _gap;
		return due;
	}

	/// <summary>How long that save took. Each one reads the whole table's checksum: three seconds apart, up to nine when the table is large.</summary>
	public void SmallTook( double seconds ) => _gap = Math.Clamp( seconds * 500, 3, 9 );

	public bool Maintenance( double now, bool large )
	{
		if ( now < _compact && (!large || now < _maintain) ) return false;
		_maintain = now + 45;
		_compact = now + 300;
		return true;
	}
}
