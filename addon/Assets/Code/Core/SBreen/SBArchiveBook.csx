/// <summary>One host-local index per module and trust domain, independent of script version. Private files never enter the mirrored record table.</summary>
public sealed class SBArchiveBook
{
	const int MiB = 1048576;
	const int MaximumEntries = 128;
	const string Suffix = ".stream";
	SuperuserStore _store;
	SuperuserDocumentFile _index;
	string _folder;
	string _a;
	string _b;
	int _limit;
	int _days;
	int _megabytes;
	List<string> _pending = new List<string>();
	public List<SBArchiveEntry> Rows { get; private set; } = new List<SBArchiveEntry>();
	bool _repair;
	public bool Pending => _repair || _pending.Count > 0;
	public int Capacity => _megabytes * MiB;
	public bool Current( SBArchiveEntry row, long now ) => row.Created + _days * 86400L > now;
	string Path( string id ) => _folder + "/" + id + Suffix;

	static bool Limits( long count, long days, long megabytes ) => count > 0 && count <= MaximumEntries && days > 0 && days <= 365 && megabytes > 0 && megabytes <= 64;

	public SBArchiveBook( SuperuserStore store, string module, bool registry, long now )
	{
		if ( !SBParser.IsId( module ) ) throw new Exception( "Invalid archive module." );
		_store = store;
		_folder = "superuser/private/archives/" + (registry ? "registry/" : "local/") + module;
		_index = new SuperuserDocumentFile( "sbreen-archive", 1, _folder + "/index" );
		_index.Open( store, now );
		if ( !_index.CanWrite || _index.IsNewer ) throw new Exception( _index.Error ?? "Unsupported archive index." );
		Remember();
		var known = new HashSet<string>();
		var names = store.Files( _folder );
		if ( _index.Document is not null )
		{
			var data = _index.Document.Data;
			SuperuserJson.Fields( data, "count,days,megabytes,rows", "Archive index" );
			_limit = data["count"].GetValue<int>();
			_days = data["days"].GetValue<int>();
			_megabytes = data["megabytes"].GetValue<int>();
			if ( !Limits( _limit, _days, _megabytes ) ) throw new Exception( "Invalid archive limits." );
			var rows = SuperuserJson.Array( data, "rows", _limit, "Archive index" );
			int bytes = 0;
			for ( int i = 0; i < rows.Count; i++ )
			{
				var row = SBArchiveEntry.Read( SuperuserJson.Item( rows, i, "Archive index" ) );
				bytes += row.Bytes;
				if ( !known.Add( row.Id ) || bytes > _megabytes * MiB ) throw new Exception( "Invalid archive index." );
				// A fallback copy can mention an already retired payload. A partial directory listing alone isn't sufficient evidence.
				if ( names.Contains( row.Id + Suffix ) || store.Read( Path( row.Id ) ) is not null ) Rows.Add( row );
			}
			// An interruption between the two index writes must not retain old titles, subjects or links forever.
			_repair = Rows.Count != rows.Count;
			var backup = _index.LoadedFrom == SuperuserDocumentCopies.CopyA ? _b : _a;
			if ( backup is not null )
			{
				var prior = SuperuserDocumentFormat.Read( backup, "sbreen-archive", 1 ).Document;
				if ( prior is not null && prior.Data["rows"] is JsonArray history )
					for ( int i = 0; i < history.Count && i < MaximumEntries; i++ )
						if ( history[i] is JsonObject old && !known.Contains( old["id"]?.ToString() ) ) { _repair = true; break; }
			}
		}
		Collect( names, known );
	}

	// A crash before the verified index switch leaves a new blob, one after it leaves retired blobs.
	// Only sweep generated file names, and only after validating the complete index.
	void Collect( List<string> names, HashSet<string> known )
	{
		foreach ( var name in names )
		{
			if ( name.Length != 33 + Suffix.Length || !name.EndsWith( Suffix ) ) continue;
			var id = name.Substring( 0, 33 );
			if ( SBArchiveEntry.ValidId( id ) && (known is null || !known.Contains( id )) && !_pending.Contains( id ) ) _pending.Add( id );
		}
	}

	// Host mutations are synchronous. Also reject a retired writer after another VM has replaced either copy.
	string Copy( string copy ) => _store.Read( _index.PathOf( copy ) );
	void Remember()
	{
		_a = Copy( SuperuserDocumentCopies.CopyA );
		_b = Copy( SuperuserDocumentCopies.CopyB );
	}
	bool Fresh() => _a == Copy( SuperuserDocumentCopies.CopyA ) && _b == Copy( SuperuserDocumentCopies.CopyB );

	void Retire( string id )
	{
		if ( !_store.Delete( Path( id ) ) ) _pending.Add( id );
	}

	public bool Sweep( long now )
	{
		if ( _pending.Count != 0 && Fresh() )
			for ( int i = _pending.Count - 1; i >= 0; i-- ) if ( _store.Delete( Path( _pending[i] ) ) ) _pending.RemoveAt( i );
		if ( _repair ) return Commit( now, _limit, _days, _megabytes, null, "" ) && !Pending;
		foreach ( var row in Rows ) if ( !Current( row, now ) ) return Commit( now, _limit, _days, _megabytes, null, "" ) && !Pending;
		return !Pending;
	}

	public bool Limit( long now, long count, long days, long megabytes )
	{
		if ( !Limits( count, days, megabytes ) ) return false;
		if ( _limit == count && _days == days && _megabytes == megabytes ) return Sweep( now );
		return Commit( now, (int)count, (int)days, (int)megabytes, null, "" );
	}

	public string Save( long now, SBBuffers buffers, string title, string related, string target, double start, double end, string keys, string badge,
		string group = "", string fields = "", string events = "", string map = "" )
	{
		if ( _limit == 0 || Pending ) return "";
		var row = new SBArchiveEntry { Id = "a" + Guid.NewGuid().ToString().Replace( "-", "" ), Title = title, Event = related,
			Target = target, Start = start, End = end, Created = now, Badge = badge, Map = SBArchiveEntry.ValidMap( map ) ? map : "" };
		if ( !row.Describe( group, fields, events ) ) return "";
		var text = SBArchiveSnapshot.Encode( buffers, row, keys );
		if ( text is null || text.Length > _megabytes * MiB ) return "";
		row.Bytes = text.Length;
		var path = Path( row.Id );
		if ( _store.Write( path, text ) is null && _store.Read( path ) == text && Commit( now, _limit, _days, _megabytes, row, "" ) ) return row.Id;
		Retire( row.Id );
		return "";
	}

	public string Payload( SBArchiveEntry row, long now )
	{
		if ( !Rows.Contains( row ) || !Current( row, now ) ) return null;
		var text = _store.Read( Path( row.Id ) );
		return text is not null && text.Length == row.Bytes ? text : null;
	}

	public bool Delete( SBArchiveEntry row, long now ) => Rows.Contains( row ) && Commit( now, _limit, _days, _megabytes, null, row.Id );

	public int Purge( long now )
	{
		var count = Rows.Count;
		if ( count > 0 && !Commit( now, _limit, _days, _megabytes, null, "*" ) ) return -1;
		if ( !Fresh() ) return -1;
		Collect( _store.Files( _folder ), null );
		return Sweep( now ) ? count : -1;
	}

	// Stage the whole replacement before publishing anything. Keep a FIFO suffix, never skip an oversized older row to keep an even older one.
	bool Commit( long now, int count, int days, int megabytes, SBArchiveEntry add, string remove )
	{
		if ( !Fresh() ) return false;
		var keep = new List<SBArchiveEntry>();
		var bytes = megabytes * MiB;
		if ( add is not null ) { keep.Add( add ); bytes -= add.Bytes; }
		if ( remove != "*" ) for ( int i = Rows.Count - 1; i >= 0 && keep.Count < count; i-- )
		{
			var row = Rows[i];
			if ( row.Id == remove || row.Created + days * 86400L <= now ) continue;
			if ( row.Bytes > bytes ) break;
			bytes -= row.Bytes;
			keep.Add( row );
		}
		keep.Reverse();
		var rows = new JsonArray();
		foreach ( var row in keep ) rows.Add( row.Write() );
		var data = new JsonObject();
		data["count"] = JsonValue.Create( count );
		data["days"] = JsonValue.Create( days );
		data["megabytes"] = JsonValue.Create( megabytes );
		data["rows"] = rows;
		if ( _index.Save( _store, data ) is not null ) { Remember(); return false; }
		// The first verified write is the commit point. Scrub the previous copy as well on removal.
		var retired = keep.Count < Rows.Count + (add is null ? 0 : 1);
		_repair = (retired || _repair) && _index.Save( _store, data ) is not null;
		Remember();
		_limit = count;
		_days = days;
		_megabytes = megabytes;
		var old = Rows;
		Rows = keep;
		if ( retired ) foreach ( var row in old ) if ( !keep.Contains( row ) ) Retire( row.Id );
		return true;
	}
}
