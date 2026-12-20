/// <summary>
/// What remote storage mirrors: record-table paths under superuser/ except backups, exports, private and damaged files
/// and anything ending .bak or .corrupt. Also the host-only files it keeps under superuser/private/, which are never
/// records, never sent to players and never written to the audit or the log.
/// </summary>
public static class SuperuserRemotePaths
{
	/// <summary>The address, access key, server id, on/off and last change number (JSON).</summary>
	public const string Config = "superuser/private/remote.cfg";

	/// <summary>The mirrored paths changed here and not yet applied remotely, oldest first.</summary>
	public const string Pending = "superuser/private/remote.pending";

	/// <summary>A restore waiting for the next start (a record table, SUTR1).</summary>
	public const string Restore = "superuser/private/remote.restore";

	/// <summary>The owner's own file to connect at boot (line 1 address, line 2 key). Never deleted by disconnect.</summary>
	public const string Seed = "superuser/private/remote.txt";

	/// <summary>The record table as it was before a restore replaced its mirrored records.</summary>
	public const string BeforeRestore = "superuser/store.db.before-restore";

	/// <summary>The largest body the protocol carries, in UTF-8 bytes. Larger records stay local.</summary>
	public static readonly int MaximumBody = 1000000;

	/// <summary>The longest path the protocol carries.</summary>
	public static readonly int MaximumPath = 512;

	/// <summary>True for a record-table path that remote storage mirrors.</summary>
	public static bool IsMirrored( string path )
	{
		if ( string.IsNullOrEmpty( path ) || path.Length > 512 || !path.StartsWith( "superuser/" ) ) return false;
		if ( path.StartsWith( "superuser/backups/" ) || path.StartsWith( "superuser/exports/" ) ) return false;
		if ( path.StartsWith( "superuser/private/" ) || path.StartsWith( "superuser/damaged/" ) ) return false;
		if ( path.EndsWith( ".bak" ) || path.EndsWith( ".corrupt" ) || path.EndsWith( "/" ) || path.EndsWith( "/." ) || path.EndsWith( "/.." ) ) return false;
		return path.IndexOf( "//" ) < 0 && path.IndexOf( "/../" ) < 0 && path.IndexOf( "/./" ) < 0 && path.IndexOf( '\\' ) < 0
			&& path.IndexOf( '\n' ) < 0 && path.IndexOf( '\r' ) < 0;
	}

	/// <summary>
	/// True for a path superuser/store.db keeps as a record instead of a file of its own (the one rule: the engine's
	/// data store asks this too). Documents (.json, .json.bak) and player rows (.row) under superuser/, except the
	/// storage marker, the owners import, UI memory, windows, logs, audit and chat days, backups, damaged copies and
	/// screenshots and the host's private files (including installed sBreen source and its A/B catalog).
	/// </summary>
	public static bool IsRecord( string path )
	{
		if ( string.IsNullOrEmpty( path ) || !path.StartsWith( "superuser/" ) ) return false;
		if ( path == "superuser/storage.json" || path == "superuser/owners.json" || path == "superuser/ui.json" ) return false;
		if ( path.StartsWith( "superuser/windows/" ) || path.StartsWith( "superuser/logs/" ) || path.StartsWith( "superuser/audit/" ) ) return false;
		if ( path.StartsWith( "superuser/chat/" ) || path.StartsWith( "superuser/backups/" ) || path.StartsWith( "superuser/damaged/" ) ) return false;
		if ( path.StartsWith( "superuser/screenshots/" ) || path.StartsWith( "superuser/private/" ) ) return false;
		if ( path.EndsWith( ".corrupt" ) || path.EndsWith( ".ndjson" ) || path.EndsWith( ".rec" ) ) return false;
		return path.EndsWith( ".json" ) || path.EndsWith( ".json.bak" ) || path.EndsWith( ".row" );
	}

	/// <summary>
	/// <see cref="IsMirrored"/>, a path the record table holds (<see cref="IsRecord"/>), and printable ASCII only: what a
	/// path that came from the service must be before it may become a record here. (A character loop, so only for those
	/// paths, never the whole local table.)
	/// </summary>
	public static bool IsSafe( string path )
	{
		if ( !IsMirrored( path ) || !IsRecord( path ) ) return false;
		for ( var i = 0; i < path.Length; i++ )
			if ( path[i] < ' ' || path[i] > '~' ) return false;
		return true;
	}
}
