/// <summary>A SUTR1 checkpoint plus a redo log. Each frame contains only final puts/deletes, never relative changes:
/// replaying it on the new checkpoint after a crash between replacement and log removal is idempotent.</summary>
public sealed class SuperuserRecordFile
{
	public const string Path = "superuser/store.db";
	public const string Backup = "superuser/store.db.bak";
	public const string Temporary = "superuser/store.db.new";
	SuperuserTableIO _disk;
	SuperuserTableLog _log;
	SuperuserRecordIndex _index = new SuperuserRecordIndex();
	Dictionary<string, string> _rows;
	Dictionary<string, string> _changed = new Dictionary<string, string>();
	string _damaged;
	string _stamp;
	string _checkpoint;
	bool _recovering;
	bool _fromTemporary;
	bool _retryCompact;
	bool _checkBackup;
	bool _compact;
	// During a /claim only, a complete but unconfirmed frame must not grant ownership after a crash.
	const string ClaimGuard = "superuser/store.db.claiming";
	string _claimBase;
	string _claimFrame;
	bool _open;

	public SuperuserRecordFile( SuperuserTableIO disk ) { _disk = disk; }
	public int Count => _rows is null ? 0 : _rows.Count;
	public bool Scheduled { get; set; }
	public bool Large => _log is not null && (_log.Offset >= SuperuserTableLog.Threshold || _log.Frames >= SuperuserTableLog.MaximumFrames);
	public SuperuserRemotePending Remote { get; set; }
	public int Version { get; private set; }
	public bool Legacy { get; private set; }
	public string Warning { get; private set; }

	public void Open()
	{
		if ( _open ) return;
		var primary = _disk.Read( Path );
		if ( string.IsNullOrEmpty( primary ) && _disk.Length( Path ) > 0 ) throw new Exception( "Could not read " + Path + ". Check disk access and retry." );
		var text = primary;
		var keys = new List<string>();
		var values = new List<string>();
		_recovering = primary is null;
		if ( primary is not null )
		{
			try { SuperuserDatabase.Read( primary, keys, values ); }
			catch ( Exception e )
			{
				Warning = Path + ": " + e.Message + " Trying the backup.";
				_damaged = primary;
				_recovering = true;
			}
		}
		if ( _recovering ) text = Recover( primary, keys, values );
		_rows = new Dictionary<string, string>();
		for ( var i = 0; i < keys.Count; i++ ) _rows.Add( keys[i], values[i] );
		_log = new SuperuserTableLog();
		_log.Replay( _disk, _rows );
		_stamp = _disk.Stamp( Path );
		if ( _log.Frames > 0 && _log.BaseStamp != (_recovering ? _disk.Stamp( Backup ) : _stamp) && !AlreadyApplied( keys, values ) )
			IsolateLog( keys, values );
		var guard = _disk.Read( ClaimGuard );
		var guarded = false;
		if ( !string.IsNullOrEmpty( guard ) )
		{
			var at = guard.IndexOf( '\n' );
			if ( at > 0 )
			{
				var key = guard.Substring( 0, at );
				if ( key.StartsWith( SuperuserJournalBuffer.Folder + "/" ) && _rows.ContainsKey( key ) && _disk.Checksum( _rows[key] ) == guard.Substring( at + 1 ) )
					guarded = _rows.Remove( key );
			}
		}
		_index.Load( guarded || _log.Frames > 0 ? _rows.Keys.ToList() : keys );
		Legacy = SuperuserDatabase.IsPrevious( text );
		if ( guarded ) _log.Torn = true;
		_compact = guarded || Legacy || (_recovering && text is not null) || _log.Offset > 0;
		_checkBackup = !_compact && primary is not null;
		if ( _log.Torn ) Warning = "Ignored an unfinished final store.db.log transaction.";
		// Seal the recovered prefix before accepting new operations (especially after a torn append).
		if ( _compact )
		{
			var error = Checkpoint();
			if ( error is not null ) Warning = (Warning ?? "") + " Could not checkpoint recovered records; saves pending: " + error;
		}
		if ( guard is not null && !_compact ) _disk.Delete( ClaimGuard );
		_open = true;
	}

	string Recover( string primary, List<string> keys, List<string> values )
	{
		var backup = _disk.Read( Backup );
		if ( backup is not null )
		{
			if ( backup == "" && _disk.Length( Backup ) > 0 ) throw new Exception( "Could not read " + Backup + "." );
			try
			{
				SuperuserDatabase.Read( backup, keys, values );
				return backup;
			}
			catch ( Exception e )
			{
				if ( primary is not null ) throw new Exception( "Both store.db copies are damaged: " + e.Message );
				_damaged = backup;
			}
		}
		if ( _disk.Length( SuperuserTableLog.Path ) > 0 ) throw new Exception( "No readable store.db checkpoint or backup." );
		if ( primary is null && backup is null ) return null;
		// The first verified .new may be the sole complete copy if either first write
		// was interrupted. Never rewrite this file until both replacements are verified.
		var temporary = _disk.Read( Temporary );
		if ( temporary is null ) throw new Exception( "No readable store.db checkpoint or backup." );
		SuperuserDatabase.Read( temporary, keys, values );
		_fromTemporary = true;
		Warning = "Recovered the interrupted initial save from " + Temporary + ".";
		return temporary;
	}

	// After replacement but before log deletion the base stamp differs, yet every operation
	// is already reflected in the checkpoint. Never apply a foreign log that would change it.
	bool AlreadyApplied( List<string> keys, List<string> values )
	{
		if ( _rows.Count != keys.Count ) return false;
		for ( var i = 0; i < keys.Count; i++ )
			if ( !_rows.ContainsKey( keys[i] ) || _rows[keys[i]] != values[i] ) return false;
		return true;
	}

	void IsolateLog( List<string> keys, List<string> values )
	{
		var path = SuperuserTableLog.Path;
		var text = _disk.Read( path );
		var saved = path + "." + _disk.Stamp( path ) + ".orphan";
		if ( string.IsNullOrEmpty( text ) || _log.Replaced( _disk ) || _disk.Write( saved, text ) is not null || _disk.Read( saved ) != text )
			throw new Exception( "Could not preserve the unrelated " + path + ". Keep it with the original database." );
		if ( _log.Replaced( _disk ) || !_disk.Delete( path ) ) throw new Exception( "Could not retire unrelated " + path + "." );
		Warning = "A change log did not match store.db. Its changes were not applied. The log was kept as " + saved + ".";
		_rows.Clear();
		for ( var i = 0; i < keys.Count; i++ ) _rows.Add( keys[i], values[i] );
		_log = new SuperuserTableLog();
	}

	public void CopyKeys( List<string> into ) { Open(); into.AddRange( _rows.Keys ); }
	public bool Contains( string key ) { Open(); return _rows.ContainsKey( key ); }
	public string Get( string key ) => Contains( key ) ? _rows[key] : null;
	public List<string> Names( string folder ) { Open(); return _index.List( folder, false ); }
	public List<string> Folders( string folder ) { Open(); return _index.List( folder, true ); }

	public void Put( string key, string value )
	{
		Open();
		if ( string.IsNullOrEmpty( key ) || key.IndexOf( '\n' ) >= 0 || key.IndexOf( '\r' ) >= 0 ) throw new Exception( "Invalid record name." );
		value ??= "";
		var before = _rows.ContainsKey( key ) ? _rows[key] : null;
		if ( before is null ) _index.Add( key );
		else if ( before == value ) return;
		_rows[key] = value;
		Changed( key, before );
	}

	public void Remove( string key )
	{
		Open();
		if ( !_rows.ContainsKey( key ) ) return;
		Changed( key, _rows[key] );
		_rows.Remove( key );
		_index.Remove( key );
	}

	public void RemovePrefix( string prefix )
	{
		Open();
		foreach ( var key in _index.Take( prefix ) )
		{
			Changed( key, _rows[key] );
			_rows.Remove( key );
		}
	}

	void Changed( string key, string before )
	{
		if ( !_changed.ContainsKey( key ) ) _changed.Add( key, before );
		Version++;
		if ( Remote is not null && SuperuserRemotePaths.IsMirrored( key ) ) Remote.Mark( key );
	}

	/// <summary>Preserve additions from an older session, but never revive our pending deletes or import private files.</summary>
	public int ImportMissing( string text )
	{
		Open();
		var keys = new List<string>();
		var values = new List<string>();
		SuperuserDatabase.Read( text, keys, values );
		return Missing( keys, values );
	}

	int Missing( List<string> keys, List<string> values )
	{
		var added = 0;
		for ( var i = 0; i < keys.Count; i++ )
		{
			var key = keys[i];
			if ( key.StartsWith( "superuser/private/" ) || _changed.ContainsKey( key ) || _rows.ContainsKey( key ) ) continue;
			Put( key, values[i] );
			added++;
		}
		return added;
	}

	string Snapshot() => SuperuserDatabase.Write( _rows.Keys.ToList(), _rows.Values.ToList() );

	public string Export( string path )
	{
		Open();
		if ( _changed.Count != 0 || _log.Writing is not null || _checkpoint is not null ) return "The database still has unsaved changes.";
		foreach ( var key in _rows.Keys )
			if ( key.StartsWith( "superuser/private/" ) ) return "The database contains private files. Backup refused.";
		return _disk.Write( path, Snapshot() );
	}

	// Recheck the checkpoint as well as the append offset before writing. Never combine diverging logs.
	string Writers()
	{
		if ( _log.Replaced( _disk ) ) return "Another writer changed store.db.log. Restart with one writer.";
		var stamp = _disk.Stamp( Path );
		if ( stamp == _stamp ) return null;
		if ( _log.Offset != 0 || stamp is null ) return "Another writer replaced store.db. Restart with one writer.";
		var keys = new List<string>();
		var values = new List<string>();
		SuperuserDatabase.Read( _disk.Read( Path ), keys, values );
		// Only a strict superset of our original checkpoint is mergeable. Check previous
		// values too, so concurrent edits of even the same key cannot silently overwrite.
		var missing = _rows.Count;
		foreach ( var key in _changed.Keys )
		{
			if ( _changed[key] is null ) missing--;
			if ( !_rows.ContainsKey( key ) ) missing++;
		}
		for ( var i = 0; i < keys.Count; i++ )
		{
			var key = keys[i];
			if ( _changed.ContainsKey( key ) )
			{
				if ( _changed[key] != values[i] ) return "Another writer edited " + key + ". Restart with one writer.";
			}
			else if ( !_rows.ContainsKey( key ) ) continue;
			else if ( _rows[key] != values[i] ) return "Another writer edited " + key + ". Restart with one writer.";
			missing--;
		}
		if ( missing != 0 ) return "Another writer removed records. Restart with one writer.";
		Missing( keys, values );
		_stamp = stamp;
		_checkBackup = true;
		_compact = true;
		return null;
	}

	// An older host's .bak is one generation behind (or absent). Before the first append make sure
	// both bases hold *all* untouched rows. Do not rewrite or replace an older table simply by opening it.
	string MirrorBase()
	{
		if ( !_checkBackup ) return null;
		if ( _disk.Stamp( Backup ) != _stamp )
		{
			var primary = _disk.Read( Path );
			if ( string.IsNullOrEmpty( primary ) ) return "Cannot verify the checkpoint before appending.";
			var problem = _disk.Write( Backup, primary );
			if ( problem is not null ) return problem;
		}
		_checkBackup = false;
		return null;
	}

	string Pending()
	{
		if ( Remote is null || !Remote.IsDirty ) return null;
		var text = Remote.Text();
		var path = SuperuserRemotePaths.Pending;
		var failed = _disk.Write( path + ".bak", text ) ?? _disk.Write( path, text );
		if ( failed is null ) Remote.Saved();
		return failed;
	}

	public string Save()
	{
		Open();
		if ( !_compact && _changed.Count == 0 && _log.Writing is null && !_retryCompact && _claimFrame is null ) return null;
		try
		{
			if ( _claimFrame is not null )
			{
				var failedClaim = SettleRefusal();
				if ( failedClaim is not null ) return failedClaim;
			}
			// A retry must finish exactly the old bytes even if more records changed in the meantime.
			if ( _checkpoint is not null )
			{
				if ( _stamp != _disk.Stamp( Path ) || _log.Replaced( _disk ) )
					return "Another writer changed the pending checkpoint. Restart with one writer.";
				var seal = Checkpoint();
				if ( seal is not null || _changed.Count == 0 ) return seal;
			}
			if ( _log.Writing is not null )
			{
				if ( _stamp != _disk.Stamp( Path ) ) return "Another writer replaced store.db during an append. Restart with one writer.";
				var retry = _log.Commit( _disk );
				if ( retry is not null ) return retry;
			}
			if ( _retryCompact && _changed.Count == 0 ) _compact = true;
			var failed = Writers() ?? MirrorBase() ?? Pending();
			if ( failed is not null ) return failed;
			if ( _changed.Count > 0 && _stamp is not null )
			{
				_log.BaseStamp = _stamp;
				_log.Writing = Frame();
				_changed.Clear();
				failed = _log.Commit( _disk );
				if ( failed is not null ) return failed;
			}
			if ( _compact || _stamp is null || (!Scheduled && !_retryCompact && Large) ) return Checkpoint();
			return null;
		}
		catch ( Exception e ) { return Path + ": " + e.Message; }
	}

	/// <summary>A claim is never queued for later acceptance. Isolate its append so a refused partial
	/// frame can be abandoned and checkpointed away rather than completed on the next retry.</summary>
	public string Claim( string key, string text, string journalBase )
	{
		try
		{
			Open();
			if ( _stamp is null ) _compact = true;
			var problem = Save() ?? Writers() ?? MirrorBase();
			if ( problem is not null ) return problem;
			if ( _rows.ContainsKey( key ) ) return "Claim journal entry already exists.";
			var next = _log.Next();
			next.BaseStamp = _stamp;
			var anchor = SuperuserJournalBuffer.Base;
			next.Writing = next.Frame( _disk, new List<string> { "+" + key, "+" + anchor }, new List<string> { text, journalBase } );
			var previous = _disk.Read( SuperuserTableLog.Path ) ?? "";
			problem = _disk.Write( ClaimGuard, key + "\n" + _disk.Checksum( text ) );
			if ( problem is not null ) return problem;
			_claimBase = previous;
			_claimFrame = next.Writing;
			problem = next.Commit( _disk );
			if ( problem is not null ) return problem;
			if ( !_disk.Delete( ClaimGuard ) ) return "Could not confirm ownership.";
			_claimBase = null;
			_claimFrame = null;
			_log = next;
			if ( !_rows.ContainsKey( anchor ) ) _index.Add( anchor );
			_rows[anchor] = journalBase;
			_rows[key] = text;
			_index.Add( key );
			Version++;
			return null;
		}
		catch ( Exception e ) { return Path + ": " + e.Message; }
	}

	// Retry the inspection, not the refused claim. No other appends can start until the old log
	// plus a prefix of exactly our attempted frame has been sealed without that frame.
	string SettleRefusal()
	{
		var actual = _disk.Read( SuperuserTableLog.Path ) ?? "";
		if ( _stamp != _disk.Stamp( Path ) || !actual.StartsWith( _claimBase, System.StringComparison.Ordinal ) ||
			!_claimFrame.StartsWith( actual.Substring( _claimBase.Length ), System.StringComparison.Ordinal ) )
			return "Another writer changed store.db during a claim. Restart with one writer.";
		if ( actual.Length > _claimBase.Length )
		{
			var replacement = new SuperuserTableLog();
			replacement.Replay( _disk, new Dictionary<string, string>() );
			// This suffix must never be reused, even when all its bytes landed.
			replacement.Torn = true;
			_log = replacement;
			_compact = true;
			_checkpoint = Snapshot();
		}
		else _disk.Delete( ClaimGuard );
		_claimFrame = null;
		_claimBase = null;
		return null;
	}

	string Frame()
	{
		var keys = new List<string>( _changed.Count );
		var values = new List<string>( _changed.Count );
		for ( var phase = 0; phase < 3; phase++ )
			foreach ( var key in _changed.Keys )
			{
				var order = !_rows.ContainsKey( key ) ? 2 : key.StartsWith( "superuser/index_" ) ? 1 : 0;
				if ( phase != order ) continue;
				keys.Add( (phase == 2 ? "-" : "+") + key );
				values.Add( phase == 2 ? "" : _rows[key] );
			}
		return _log.Frame( _disk, keys, values );
	}

	public string Compact()
	{
		Open();
		if ( _log.Offset > 0 || _changed.Count > 0 || _log.Writing is not null ) _compact = true;
		return Save();
	}

	// Always retain a verified base for the redo log. Never overwrite the only good copy first.
	string Checkpoint()
	{
		_compact = true;
		if ( _checkpoint is null )
		{
			_checkpoint = Snapshot();
			_changed.Clear();
		}
		if ( _damaged is not null )
		{
			var saved = _disk.Write( Path + ".damaged", _damaged );
			if ( saved is not null ) return saved;
			_damaged = null;
		}
		var text = _checkpoint;
		var error = _fromTemporary ? null : _disk.Write( Temporary, text );
		if ( error is not null )
		{
			// A full disk may still have room for a small append. Only unfreeze the snapshot
			// before either base was touched, with a complete, appendable log on matching bases.
			if ( !_recovering && !_log.Torn && _log.Frames > 0 && _stamp == _log.BaseStamp && _disk.Stamp( Backup ) == _stamp )
			{
				_checkpoint = null;
				_compact = false;
				_retryCompact = true;
			}
			return error;
		}
		if ( !_recovering )
		{
			error = _disk.Write( Backup, text );
			if ( error is not null ) return error;
		}
		error = _disk.Write( Path, text );
		_stamp = _disk.Stamp( Path );
		if ( error is not null ) { _recovering = true; return error; }
		if ( _recovering )
		{
			error = _disk.Write( Backup, text );
			if ( error is not null ) return error;
		}
		_recovering = false;
		_fromTemporary = false;
		if ( _log.Offset > 0 && !_disk.Delete( SuperuserTableLog.Path ) ) return "Could not retire store.db.log.";
		_disk.Delete( Temporary );
		if ( _log.Torn ) _disk.Delete( ClaimGuard );
		_checkpoint = null;
		_log = new SuperuserTableLog();
		_retryCompact = false;
		_compact = false;
		return null;
	}
}
