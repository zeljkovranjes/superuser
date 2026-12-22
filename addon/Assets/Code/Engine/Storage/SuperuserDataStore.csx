/// <summary>
/// Superuser's files in FileSystem.Data (the game's data folder on the host, shared with Sandbox and other addons, so
/// everything stays under superuser/). Engine failures become results, never exceptions.
/// </summary>
public sealed class SuperuserDataStore : SuperuserStore
{
	SuperuserRecordFile _records = new SuperuserRecordFile( new SuperuserNativeTableIO() );
	Dictionary<string, string> _pending = new Dictionary<string, string>();
	int _depth;
	List<string> _retire = new List<string>();

	/// <summary>The record table (superuser/store.db), for remote storage.</summary>
	public SuperuserRecordFile Records => _records;

	public override string Read( string path )
	{
		if ( _pending.ContainsKey( path ) ) return _pending[path];
		if ( IsRecord( path ) ) return _records.Get( path ) ?? ReadText( path );
		// Early store.db versions moved daily backups into the table. Prefer the independent file.
		var text = ReadText( path );
		if ( text is null && path.StartsWith( "superuser/backups/" ) ) return _records.Get( path );
		return text;
	}

	public override string Write( string path, string text )
	{
		if ( !IsRecord( path ) ) return WriteText( path, text );
		_pending[path] = text ?? "";
		return _depth > 0 ? null : Commit();
	}

	// Nested player and document flushes share one durability boundary. Keep pending changes on failure.
	public void BeginBatch() { _depth++; }
	public string EndBatch() => --_depth > 0 ? null : Commit();

	string Commit()
	{
		for ( var phase = 0; phase < 3; phase++ )
			foreach ( var key in _pending.Keys )
			{
				var text = _pending[key];
				var order = text is null ? 2 : key.StartsWith( "superuser/index_" ) ? 1 : 0;
				if ( order != phase ) continue;
				if ( text is null ) _records.Remove( key );
				else _records.Put( key, text );
			}
		var problem = _records.Save();
		if ( problem is not null ) return problem;
		Dictionary<string, string> retry = null;
		foreach ( var key in _pending.Keys )
		{
			if ( DeleteFile( key ) && DeleteFile( key + ".rec" ) ) continue;
			problem ??= "Could not retire " + key;
			retry ??= new Dictionary<string, string>();
			retry.Add( key, _pending[key] );
		}
		if ( retry is null ) _pending.Clear();
		else _pending = retry;
		return problem;
	}

	/// <summary>
	/// Import loose documents and sidecars once. Daily backups remain independent files.
	/// A valid primary table is authoritative: merging its previous snapshot would revive deleted rows.
	/// </summary>
	public string MigrateRecords()
	{
		_records.Open();
		if ( _records.Warning is not null ) Log.Warning( "Superuser: " + _records.Warning );
		Absorb( "superuser" );
		if ( !_records.Legacy && _retire.Count == 0 ) return null;
		var problem = _records.Compact();
		if ( problem is not null ) return problem;
		for ( var i = 0; i < _retire.Count; i++ ) DeleteFile( _retire[i] );
		Log.Info( "Superuser: migration complete. " + _records.Count + " records in superuser/store.db." );
		_retire.Clear();
		return null;
	}

	string ReadText( string path )
	{
		try
		{
			return FileSystem.Data.FileExists( path ) ? FileSystem.Data.ReadAllText( path ) ?? "" : null;
		}
		catch ( Exception )
		{
			return "";
		}
	}

	string WriteText( string path, string text )
	{
		try
		{
			var slash = path.LastIndexOf( '/' );
			if ( slash > 0 ) FileSystem.Data.CreateDirectory( path.Substring( 0, slash ) );
			FileSystem.Data.WriteAllText( path, text );
			return null;
		}
		catch ( Exception e )
		{
			return e.Message;
		}
	}

	/// <summary>Retry only the unwritten suffix of a batch. Never truncate an earlier day's entries.</summary>
	public string Append( string path, string text, long expected ) => AppendBytes( path, text, expected );

	public static string AppendBytes( string path, string text, long expected )
	{
		try
		{
			var bytes = Encoding.UTF8.GetBytes( text );
			var slash = path.LastIndexOf( '/' );
			if ( slash > 0 ) FileSystem.Data.CreateDirectory( path.Substring( 0, slash ) );
			var present = FileSystem.Data.FileExists( path ) ? FileSystem.Data.FileSize( path ) : 0L;
			if ( present < expected || present > expected + bytes.Length ) return $"Unexpected size for {path}.";
			var written = (int)(present - expected);
			if ( written > 0 )
			{
				var current = new byte[Math.Min( 8192, written )];
				var reader = FileSystem.Data.OpenRead( path, FileMode.Open );
				try
				{
					reader.Seek( expected, System.IO.SeekOrigin.Begin );
					for ( var at = 0; at < written; at += current.Length )
					{
						var take = Math.Min( current.Length, written - at );
						reader.ReadExactly( current, 0, take );
						for ( var i = 0; i < take; i++ )
							if ( current[i] != bytes[at + i] ) return $"Unrecognized partial write in {path}.";
					}
				}
				finally { reader.Dispose(); }
			}
			if ( written < bytes.Length )
			{
				var stream = FileSystem.Data.OpenWrite( path, FileMode.Append );
				try { stream.Write( bytes, written, bytes.Length - written ); }
				finally { stream.Dispose(); }
			}
			return FileSystem.Data.FileSize( path ) == expected + bytes.Length ? null : $"Append failed for {path}.";
		}
		catch ( Exception e ) { return path + ": " + e.Message; }
	}

	public override long Size( string path )
	{
		if ( IsRecord( path ) || (path.StartsWith( "superuser/backups/" ) && !FileSystem.Data.FileExists( path )) )
		{
			var text = _records.Get( path );
			if ( text is not null ) return Encoding.UTF8.GetByteCount( text );
		}
		try
		{
			return FileSystem.Data.FileExists( path ) ? FileSystem.Data.FileSize( path ) : 0;
		}
		catch ( Exception )
		{
			return 0;
		}
	}

	public override bool Delete( string path )
	{
		if ( path.StartsWith( "superuser/backups/" ) )
		{
			// Pruning an independent daily backup must not poison the pending document batch.
			if ( !DeleteFile( path ) || !DeleteFile( path + ".rec" ) ) return false;
			if ( !_records.Contains( path ) ) return true;
			_records.Remove( path );
			return _depth > 0 || _records.Save() is null;
		}
		if ( IsRecord( path ) )
		{
			_pending[path] = null;
			return _depth > 0 || Commit() is null;
		}
		return DeleteFile( path ) && DeleteFile( path + ".rec" );
	}

	// During import and startup a failed listing must not look like an empty data set.
	public List<string> ListRequired( string folder, bool directories )
	{
		var names = DiskList( folder, directories );
		var extra = directories ? _records.Folders( folder ) : _records.Names( folder );
		if ( names.Count == 0 ) return extra;
		var known = new HashSet<string>( names );
		for ( var i = 0; i < extra.Count; i++ )
			if ( known.Add( extra[i] ) ) names.Add( extra[i] );
		return names;
	}

	public override List<string> Files( string folder )
	{
		try
		{
			return ListRequired( folder, false );
		}
		catch ( Exception )
		{
			return new List<string>();
		}
	}

	public override List<string> Folders( string folder )
	{
		try
		{
			return ListRequired( folder, true );
		}
		catch ( Exception )
		{
			return new List<string>();
		}
	}

	public override bool DeleteFolder( string folder )
	{
		try
		{
			if ( folder is not null ) _records.RemovePrefix( folder + "/" );
			if ( _records.Save() is not null ) return false;
			if ( FileSystem.Data.DirectoryExists( folder ) ) FileSystem.Data.DeleteDirectory( folder, true );
			return !FileSystem.Data.DirectoryExists( folder );
		}
		catch ( Exception )
		{
			return false;
		}
	}

	static bool IsRecord( string path ) => SuperuserRemotePaths.IsRecord( path );

	void Absorb( string folder )
	{
		if ( SkipFolder( folder ) ) return;
		var files = DiskList( folder, false );
		for ( var i = 0; i < files.Count; i++ )
		{
			var path = folder + "/" + files[i];
			if ( files[i].EndsWith( ".rec" ) )
			{
				RememberSidecar( path );
				continue;
			}
			if ( !IsRecord( path ) || _records.Contains( path ) ) continue;
			var text = ReadText( path );
			if ( string.IsNullOrEmpty( text ) ) continue;
			_records.Put( path, text );
			Remember( path );
		}
		var folders = DiskList( folder, true );
		for ( var i = 0; i < folders.Count; i++ ) Absorb( folder + "/" + folders[i] );
	}

	void RememberSidecar( string path )
	{
		var json = path.Substring( 0, path.Length - 4 );
		if ( !_records.Contains( json ) && string.IsNullOrEmpty( ReadText( json ) ) )
		{
			var packed = ReadText( path );
			if ( !string.IsNullOrEmpty( packed ) )
			{
				try
				{
					var records = SuperuserRecordStore.Read( Convert.FromBase64String( packed ) );
					if ( records.Count > 0 ) _records.Put( json, records[0] );
				}
				catch ( Exception )
				{
				}
			}
		}
		if ( _records.Contains( json ) ) Remember( path );
	}

	void Remember( string path )
	{
		if ( !_retire.Contains( path ) ) _retire.Add( path );
		var sidecar = path.EndsWith( ".rec" ) ? null : path + ".rec";
		if ( sidecar is not null && !_retire.Contains( sidecar ) ) _retire.Add( sidecar );
	}

	// Do not even scan private sidecars: legacy .rec import runs before the record path check.
	static bool SkipFolder( string folder ) =>
		folder == "superuser/private" || folder == "superuser/windows" || folder == "superuser/logs" || folder == "superuser/audit" || folder == "superuser/chat"
		|| folder == "superuser/backups" || folder == "superuser/damaged" || folder == "superuser/screenshots";

	static List<string> DiskList( string folder, bool directories )
	{
		if ( !FileSystem.Data.DirectoryExists( folder ) ) return new List<string>();
		var found = directories ? FileSystem.Data.FindDirectory( folder, "*", false ) : FileSystem.Data.FindFile( folder, "*", false );
		var names = new List<string>();
		foreach ( var name in found )
		{
			if ( name == "store.db" || name == "store.db.bak" || name == "store.db.new" || name == "store.db.log" || name == "store.db.damaged" ) continue;
			names.Add( name );
		}
		return names;
	}

	static bool DeleteFile( string path )
	{
		try
		{
			if ( FileSystem.Data.FileExists( path ) ) FileSystem.Data.DeleteFile( path );
			return !FileSystem.Data.FileExists( path );
		}
		catch ( Exception )
		{
			return false;
		}
	}
}
