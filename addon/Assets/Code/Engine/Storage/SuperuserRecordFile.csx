/// <summary>
/// The host's embedded record table at superuser/store.db. Documents live here instead of one JSON file each.
/// A backup is kept at store.db.bak. Client layout, the storage marker, owners import, and append-only logs stay files.
/// </summary>
public sealed class SuperuserRecordFile
{
	public const string Path = "superuser/store.db";
	public const string Backup = "superuser/store.db.bak";
	public const string Temporary = "superuser/store.db.new";

	List<string> _keys = new List<string>();
	List<string> _values = new List<string>();
	Dictionary<string, int> _positions = new Dictionary<string, int>();
	HashSet<string> _removed = new HashSet<string>();
	string _verified;
	bool _recovering;
	bool _open;
	bool _dirty;
	bool _legacy;

	public int Count => _keys.Count;

	/// <summary>While remote storage tracks changes: the list each changed mirrored path joins. Written before the table is saved.</summary>
	public SuperuserRemotePending Remote { get; set; }

	/// <summary>Goes up with every put or removal (remote storage caches its totals until it changes).</summary>
	public int Version { get; private set; }

	/// <summary>Adds every record name, in table order.</summary>
	public void CopyKeys( List<string> into )
	{
		Open();
		into.AddRange( _keys );
	}

	/// <summary>The file that was opened was the previous table. The next save writes the current one.</summary>
	public bool Legacy => _legacy;

	public void Open()
	{
		if ( _open ) return;
		if ( FileSystem.Data.FileExists( Path ) )
		{
			try { Load( Path ); }
			catch ( Exception e )
			{
				Log.Warning( "Superuser: " + Path + " could not be read (" + e.Message + "). Trying the backup." );
				Load( Backup );
			}
		}
		else if ( FileSystem.Data.FileExists( Backup ) ) Load( Backup );
		_open = true;
	}

	void Load( string path )
	{
		var text = FileSystem.Data.ReadAllText( path ) ?? "";
		SuperuserDatabase.Read( text, _keys, _values );
		_legacy = SuperuserDatabase.IsPrevious( text );
		_recovering = path == Backup;
		_verified = text;
		_dirty = _legacy || _recovering;
	}

	/// <summary>Copies records this table does not already have. Returns how many were added.</summary>
	public int ImportMissing( string text )
	{
		Open();
		if ( string.IsNullOrEmpty( text ) ) return 0;
		if ( SuperuserDatabase.IsPrevious( text ) ) _legacy = true;
		var keys = new List<string>();
		var values = new List<string>();
		SuperuserDatabase.Read( text, keys, values );
		var added = 0;
		for ( var i = 0; i < keys.Count; i++ )
		{
			if ( keys[i].StartsWith( "superuser/private/" ) || _removed.Contains( keys[i] ) || Index( keys[i] ) >= 0 ) continue;
			Put( keys[i], values[i] );
			added++;
		}
		return added;
	}

	/// <summary>Writes the current table in the new format over the backup.</summary>
	public string WriteSnapshot()
	{
		Open();
		return WriteChecked( Backup, SuperuserDatabase.Write( _keys, _values ) );
	}

	/// <summary>Export the checkpoint, not the data directory: credentials, sidecars and recovery files stay on the host.</summary>
	public string Export( string path )
	{
		Open();
		if ( _dirty ) return "The database still has unsaved changes.";
		for ( int i = 0; i < _keys.Count; i++ )
			if ( _keys[i].StartsWith( "superuser/private/" ) ) return "The database contains private files. Backup refused.";
		return SuperuserRemoteDisk.Put( path, _verified ?? SuperuserDatabase.Write( _keys, _values ) );
	}

	public bool Contains( string key )
	{
		Open();
		return Index( key ) >= 0;
	}

	public string Get( string key )
	{
		Open();
		var at = Index( key );
		return at < 0 ? null : _values[at];
	}

	public void Put( string key, string value )
	{
		Open();
		var at = Index( key );
		if ( at < 0 )
		{
			_removed.Remove( key );
			_positions[key] = _keys.Count;
			_keys.Add( key );
			_values.Add( value ?? "" );
			if ( Remote is not null && SuperuserRemotePaths.IsMirrored( key ) ) Remote.Mark( key );
		}
		else
		{
			if ( Remote is not null && _values[at] != (value ?? "") && SuperuserRemotePaths.IsMirrored( key ) ) Remote.Mark( key );
			_values[at] = value ?? "";
		}
		_dirty = true;
		Version++;
	}

	public void Remove( string key )
	{
		Open();
		var at = Index( key );
		if ( at < 0 ) return;
		_removed.Add( key );
		_positions.Clear();
		_keys.RemoveAt( at );
		_values.RemoveAt( at );
		_dirty = true;
		Version++;
		if ( Remote is not null && SuperuserRemotePaths.IsMirrored( key ) ) Remote.Mark( key );
	}

	public void RemovePrefix( string prefix )
	{
		Open();
		for ( var i = _keys.Count - 1; i >= 0; i-- )
		{
			if ( !_keys[i].StartsWith( prefix ) ) continue;
			_removed.Add( _keys[i] );
			if ( Remote is not null && SuperuserRemotePaths.IsMirrored( _keys[i] ) ) Remote.Mark( _keys[i] );
			Version++;
			_positions.Clear();
			_keys.RemoveAt( i );
			_values.RemoveAt( i );
			_dirty = true;
		}
	}

	public List<string> Names( string folder )
	{
		Open();
		var names = new List<string>();
		var prefix = folder + "/";
		for ( var i = 0; i < _keys.Count; i++ )
		{
			if ( !_keys[i].StartsWith( prefix ) ) continue;
			var rest = _keys[i].Substring( prefix.Length );
			if ( rest.IndexOf( '/' ) >= 0 ) continue;
			names.Add( rest );
		}
		return names;
	}

	public List<string> Folders( string folder )
	{
		Open();
		var names = new List<string>();
		var prefix = folder + "/";
		for ( var i = 0; i < _keys.Count; i++ )
		{
			if ( !_keys[i].StartsWith( prefix ) ) continue;
			var rest = _keys[i].Substring( prefix.Length );
			var slash = rest.IndexOf( '/' );
			if ( slash <= 0 ) continue;
			var name = rest.Substring( 0, slash );
			if ( !names.Contains( name ) ) names.Add( name );
		}
		return names;
	}

	public string Save()
	{
		Open();
		if ( !_dirty ) return null;
		// Read once for backup. Only parse again when another session added rows.
		string previous = null;
		if ( !_recovering && FileSystem.Data.FileExists( Path ) )
		{
			try
			{
				previous = FileSystem.Data.ReadAllText( Path );
				if ( previous != _verified ) ImportMissing( previous );
			}
			catch ( Exception e ) { return Path + ": " + e.Message; }
		}
		var text = SuperuserDatabase.Write( _keys, _values );
		// Remote storage's change list first (once a save, both copies): a crash may send a record again, never lose one
		if ( Remote is not null && Remote.IsDirty )
		{
			var unsaved = SuperuserRemoteCopies.Write( new SuperuserRemoteDisk(), SuperuserRemotePaths.Pending, Remote.Text() );
			if ( unsaved is not null ) return unsaved;
			Remote.Saved();
		}
		var problem = WriteChecked( Temporary, text );
		if ( problem is not null ) return problem;
		if ( previous is not null )
		{
			problem = WriteChecked( Backup, previous );
			if ( problem is not null ) return problem;
		}
		// A failed primary write must not replace the known-good backup on retry.
		_recovering = true;
		problem = WriteChecked( Path, text );
		if ( problem is not null ) return problem;
		_recovering = false;
		_verified = text;
		_removed.Clear();
		try { if ( FileSystem.Data.FileExists( Temporary ) ) FileSystem.Data.DeleteFile( Temporary ); }
		catch ( Exception ) { }
		_dirty = false;
		return null;
	}

	static string WriteChecked( string path, string text )
	{
		try
		{
			FileSystem.Data.CreateDirectory( "superuser" );
			FileSystem.Data.WriteAllText( path, text );
			return FileSystem.Data.ReadAllText( path ) == text ? null : path + " failed verification.";
		}
		catch ( Exception e )
		{
			return path + ": " + e.Message;
		}
	}

	int Index( string key )
	{
		// Positions shift after deletion; rebuild once on the next lookup, not per removed row.
		if ( _positions.Count != _keys.Count )
		{
			_positions.Clear();
			for ( var i = 0; i < _keys.Count; i++ ) _positions[_keys[i]] = i;
		}
		return _positions.ContainsKey( key ) ? _positions[key] : -1;
	}
}
