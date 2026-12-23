/// <summary>Logical A/B files stay in RAM for the existing readers, journal and host handoff. Checkpoint changed records before their manifests. Operational files (exports, screenshots, backups) are not gameplay state.</summary>
public sealed class SuperuserBufferedStore : SuperuserStore
{
	public const string Marker = "superuser/storage.json";
	public const string Version = "{\"v\":1,\"mode\":\"sharded\"}";
	const string Root = "superuser/";
	const string Records = "superuser/records/";
	const string Kinds = "owners,ranks,moderation,punishment,modules,reports,evasion-identities,journal-mark,logs";
	const string Shards = "ranks,moderation,evasion-identities";
	SuperuserDataStore _disk;
	SuperuserSessionStore _memory = new SuperuserSessionStore();
	SuperuserStorageConfig _settings = new SuperuserStorageConfig();
	HashSet<string> _dirty = new HashSet<string>();
	// Changed module files up to this size in all are saved before the checkpoint (about 1 ms to write)
	const int SmallChars = 16384;
	bool _modulesDirty;
	bool _removeImport;
	SuperuserJournalBuffer _commands = new SuperuserJournalBuffer();
	public bool CommandsPending => _commands.Pending;

	/// <summary>
	/// Module files or audit lines wait for the checkpoint, and may be small enough to go sooner. An audit line saved
	/// while its command is still in the journal would be logged a second time by a replay, so those wait.
	/// </summary>
	public bool SmallPending => _modulesDirty || Logs.Pending && !_commands.Replays;
	public bool DocumentsRequired => _commands.Overflow;

	public SuperuserStorageService Players { get; private set; }
	public SuperuserDataStore Disk => _disk;
	/// <summary>Why a staged remote restore was refused at this start (null when none was).</summary>
	public string RestoreRefused { get; set; }
	public SuperuserDailyLog Logs { get; private set; }

	public SuperuserBufferedStore( SuperuserDataStore disk )
	{
		_disk = disk;
		disk.Records.Scheduled = true;
		Players = new SuperuserStorageService( disk, SuperuserStoragePaths.Root );
		Logs = new SuperuserDailyLog( disk );
	}

	public void Load()
	{
		var problem = Players.Load();
		if ( problem is not null ) throw new Exception( problem );
		_settings.Load( _disk, Root + "config.json", _memory );
		Documents( false );
		_commands.Load( _memory, _disk, _disk.ListRequired( SuperuserJournalBuffer.Folder, false ) );
		if ( _commands.Aside is not null ) Log.Warning( "Superuser: another version changed the journal mark. Unrelated pending commands were set aside in " + _commands.Aside );
		problem = _disk.MigrateRecords();
		if ( problem is not null ) throw new Exception( problem );
	}

	public void Import( SuperuserSeenBook book, long now )
	{
		Documents( true );
		var problem = Flush( book, now );
		if ( problem is not null ) throw new Exception( problem );
	}

	void Documents( bool legacy )
	{
		foreach ( var kind in Kinds.Split( ',' ) )
		{
			Fetch( Root + kind + ".a.json", legacy );
			Fetch( Root + kind + ".b.json", legacy );
		}
		foreach ( var shard in Shards.Split( ',' ) ) Folder( shard, legacy );
		var folders = _disk.ListRequired( (legacy ? Root : Records) + "modules", true );
		if ( folders.Count > SuperuserBackups.MaximumListed ) throw new Exception( "Too many module folders to load safely." );
		foreach ( var id in folders )
			if ( SuperuserKey.IsValid( id ) ) Folder( "modules/" + id, legacy );
	}

	void Folder( string name, bool legacy )
	{
		var names = _disk.ListRequired( (legacy ? Root : Records) + name, false );
		if ( names.Count > SuperuserSessionStore.MaximumFiles ) throw new Exception( $"Too many files in {name}." );
		foreach ( var file in names )
		{
			if ( !Copy( file ) ) continue;
			var path = Root + name + "/" + file;
			if ( Setting( path ) && !legacy ) continue;
			Fetch( path, legacy );
		}
	}

	static bool Copy( string path ) => path.EndsWith( ".a.json" ) || path.EndsWith( ".b.json" );
	static bool Setting( string path ) => path.StartsWith( "superuser/modules/" ) && (path.EndsWith( "/settings.a.json" ) || path.EndsWith( "/settings.b.json" ));
	static bool IsIndex( string path ) => path.LastIndexOf( '/' ) == Root.Length - 1 && Copy( path );
	static bool Cached( string path ) => IsIndex( path ) || path.StartsWith( "superuser/modules/" ) || path.StartsWith( "superuser/journal/" )
		|| path.StartsWith( "superuser/ranks/" ) || path.StartsWith( "superuser/moderation/" ) || path.StartsWith( "superuser/evasion-identities/" );

	static string Physical( string path )
	{
		var name = path.Substring( Root.Length );
		if ( !IsIndex( path ) ) return Records + name;
		return Root + "index_" + (name.EndsWith( ".a.json" ) ? name.Substring( 0, name.Length - 7 ) + ".json" : name);
	}

	void Fetch( string key, bool legacy )
	{
		var path = legacy ? key : Physical( key );
		var text = _disk.Read( path );
		if ( text is null ) return;
		if ( !legacy ) text = Decode( path, text );
		else if ( text == "" ) throw new Exception( $"Cannot convert unreadable {path}." );
		var problem = legacy ? Write( key, text ) : _memory.Write( key, text );
		if ( problem is not null ) throw new Exception( $"{path}: {problem}" );
	}

	string Decode( string path, string text )
	{
		try
		{
			var json = SuperuserJson.Parse( text );
			if ( SuperuserJson.Long( json, "v", path ) != 1 ) throw new Exception( "Unsupported storage version: " + path );
			json.Remove( "v" );
			SuperuserJson.Fields( json, "kind,schema,generation,data", path );
			return json.ToJsonString();
		}
		catch ( Exception e )
		{
			if ( e.Message.StartsWith( "Unsupported" ) ) throw new Exception( e.Message );
			Quarantine( _disk, path, text, e.Message );
			// Let the existing A/B reader recover from the twin or a daily backup, not an apparent missing file.
			return "";
		}
	}

	public static void Quarantine( SuperuserStore disk, string path, string text, string error )
	{
		Log.Warning( $"Superuser: damaged {path}: {error}" );
		if ( text == "" && disk.Size( path ) > 0 ) throw new Exception( $"Couldn't read {path}." );
		var backup = path + ".corrupt";
		var previous = disk.Read( backup );
		if ( previous == text ) return;
		if ( previous is not null ) backup = path + "." + Guid.NewGuid().ToString() + ".corrupt";
		var failed = Verified( disk, backup, text );
		if ( failed is not null ) throw new Exception( failed );
	}

	public static string Verified( SuperuserStore disk, string path, string text )
	{
		var problem = disk.Write( path, text );
		if ( problem is not null ) return $"{path}: {problem}";
		return disk.Read( path ) == text ? null : $"{path} failed verification.";
	}

	public override int JournalLimit() => SuperuserJournal.MaximumReplay;

	public override string Journaled( string path, string text, bool claim )
	{
		if ( claim )
		{
			if ( DocumentsRequired ) return "Save the earlier changes before claiming ownership.";
			var failed = FlushCommands( false ) ?? _disk.Records.Claim( SuperuserJournalBuffer.Physical( path ), text, SuperuserJournalBuffer.Stamp( _disk ) );
			if ( failed is not null ) return failed;
		}
		_commands.Queue( path, text );
		return null;
	}

	/// <summary>Saves the waiting commands, with <paramref name="small"/> also what <see cref="SmallPending"/> says.</summary>
	public string FlushCommands( bool small )
	{
		var audit = small && !_commands.Replays ? Logs.Flush() : null;
		var files = small && _modulesDirty ? SmallModules() : null;
		if ( !_commands.Pending && files is null ) return audit;
		_disk.BeginBatch();
		string staged = null;
		string commit = null;
		try
		{
			staged = _commands.Stage( _disk, false );
			for ( var i = 0; staged is null && files is not null && i < files.Count; i++ ) staged = Document( files[i] );
		}
		catch ( Exception e ) { staged = e.Message; }
		finally { commit = _disk.EndBatch(); }
		if ( staged is not null || commit is not null ) return staged ?? commit;
		_commands.Saved( false );
		if ( files is null ) return audit;
		foreach ( var file in files ) _dirty.Remove( file );
		_modulesDirty = false;
		return audit;
	}

	// Every changed module file, or null when they are too large together: a killed server never keeps only some of them
	List<string> SmallModules()
	{
		var files = new List<string>();
		var chars = 0L;
		foreach ( var key in _dirty )
		{
			if ( !Module( key ) ) continue;
			chars += _memory.Size( key );
			if ( chars > SmallChars ) return null;
			files.Add( key );
		}
		return files;
	}

	static bool Module( string path ) => path.StartsWith( "superuser/modules/" );

	void Changed( string path )
	{
		_dirty.Add( path );
		if ( Module( path ) ) _modulesDirty = true;
	}

	public override bool ModuleRoom( int characters ) => _memory.ModuleRoom( characters );
	public override bool UsesDailyAudit() => true;
	public override string AppendDailyAudit( SuperuserAuditEntry entry ) => Logs.Append( entry );

	public override string Read( string path ) => Cached( path ) ? _memory.Read( path ) : _disk.Read( path );
	public override long Size( string path ) => Cached( path ) ? _memory.Size( path ) : _disk.Size( path );
	public override List<string> Files( string folder ) => Cached( folder + "/" ) ? _memory.Files( folder ) : _disk.Files( folder );
	public override List<string> Folders( string folder ) => Cached( folder + "/" ) ? _memory.Folders( folder ) : _disk.Folders( folder );
	public override bool DeleteFolder( string folder ) => !Cached( folder + "/" ) && _disk.DeleteFolder( folder );

	public override string Write( string path, string text )
	{
		if ( !Cached( path ) ) return _disk.Write( path, text );
		var failed = _memory.Write( path, text );
		if ( failed is not null || path.StartsWith( "superuser/journal/" ) ) return failed;
		if ( Setting( path ) )
		{
			var folder = path.Substring( 0, path.LastIndexOf( '/' ) );
			_settings.Put( folder.Substring( SuperuserSettingsFiles.Folder.Length + 1 ), text );
		}
		else Changed( path );
		return null;
	}

	public override bool Delete( string path )
	{
		if ( path == SuperuserStoragePaths.OwnersImport )
		{
			_removeImport = true;
			return true;
		}
		if ( !Cached( path ) ) return _disk.Delete( path );
		if ( path.StartsWith( "superuser/journal/" ) ) _commands.Retire( path );
		else Changed( path );
		return _memory.Delete( path );
	}

	public string FlushDirty( long now ) => Flush( null, now );

	string Flush( SuperuserSeenBook import, long now )
	{
		// Only retire a command when both its audit day and its documents have landed.
		// If the daily log is locked, retain the entries but still save owners, ranks and bans.
		var audit = Logs.Flush();
		_disk.BeginBatch();
		string problem = null;
		string failed = null;
		try
		{
			if ( import is not null ) problem = Players.Convert( import, now ) ?? Stage( audit is null );
			else
			{
				var playerError = Players.FlushDirty( now );
				problem = Stage( audit is null ) ?? playerError;
			}
		}
		finally
		{
			// If a document could not be staged, the acknowledged command still gets this slot.
			if ( problem is not null && _commands.Pending ) _commands.Stage( _disk, false );
			failed = _disk.EndBatch();
		}
		if ( failed is not null || problem is not null ) return failed ?? problem;
		_commands.Saved( audit is null );
		if ( audit is not null ) return audit;
		_dirty.Clear();
		_modulesDirty = false;
		if ( _removeImport && !_disk.Delete( SuperuserStoragePaths.OwnersImport ) ) return "Failed to retire the owners import.";
		_removeImport = false;
		return null;
	}

	string Stage( bool retire )
	{
		try
		{
			// Never advance a journal mark past an unstaged document.
			foreach ( var key in _dirty )
			{
				if ( key.StartsWith( "superuser/journal-mark." ) ) continue;
				var error = Document( key );
				if ( error is not null ) return error;
			}
			var failed = _settings.Save( _disk, Root + "config.json" );
			if ( failed is not null ) return failed;
			if ( !retire ) return _commands.Stage( _disk, false );
			foreach ( var key in _dirty )
			{
				if ( !key.StartsWith( "superuser/journal-mark." ) ) continue;
				var error = Document( key );
				if ( error is not null ) return error;
			}
			return _commands.Stage( _disk, true );
		}
		catch ( Exception e ) { return e.Message; }
	}

	string Document( string key )
	{
		var physical = Physical( key );
		var text = _memory.Read( key );
		if ( text is null ) return _disk.Delete( physical ) ? null : "Could not delete " + physical;
		var json = SuperuserJson.Parse( text );
		json["v"] = JsonValue.Create( 1 );
		var encoded = json.ToJsonString();
		if ( encoded.Length > SuperuserJson.MaximumLength ) return physical + " exceeds the file size limit.";
		return Verified( _disk, physical, encoded );
	}
}
