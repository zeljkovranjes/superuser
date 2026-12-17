/// <summary>
/// A staged remote restore, applied at start before the store loads (<see cref="SuperuserStorage.Open"/>): the current
/// superuser/store.db text is copied to store.db.before-restore, the local mirrored records the service could carry go,
/// the staged ones come in, the table is saved, and the staged and pending files are deleted. A restore never stops the
/// server from starting:
/// - a staged file that can't be read is kept as remote.restore.corrupt and the server starts from its local data;
/// - a merged table the loader couldn't hold is never written, and one the loader refuses anyway is replaced by the
///   table from before; either way the staged table is kept as remote.restore.rejected and remote storage starts
///   paused, saying why (<see cref="SuperuserBufferedStore.RestoreRefused"/>).
/// </summary>
public static class SuperuserRemoteRestore
{
	public const string Rejected = "superuser/private/remote.restore.rejected";

	/// <summary>Null when nothing was applied, "" when the restore was applied, else why it was refused.</summary>
	public static string Apply()
	{
		if ( !FileSystem.Data.FileExists( SuperuserRemotePaths.Restore ) ) return null;
		var disk = new SuperuserRemoteDisk();
		var staged = disk.Read( SuperuserRemotePaths.Restore );
		// Emptied by Drop when it couldn't be deleted: nothing is staged
		if ( staged == "" )
		{
			disk.Delete( SuperuserRemotePaths.Restore );
			return null;
		}
		var stagedKeys = new List<string>();
		var stagedValues = new List<string>();
		try
		{
			SuperuserRemoteMerge.ReadStaged( staged, stagedKeys, stagedValues );
		}
		catch ( Exception e )
		{
			Keep( disk, e.Message );
			return null;
		}
		var keys = new List<string>();
		var values = new List<string>();
		var current = Current( keys, values );
		if ( current is null )
		{
			Log.Warning( "Superuser: the staged remote restore waits: superuser/store.db couldn't be read. Starting from what can be read." );
			return null;
		}
		var removed = SuperuserRemoteMerge.Apply( keys, values, stagedKeys, stagedValues, new SuperuserRemoteNativeText() );
		var problem = SuperuserRemoteMerge.Problem( keys, values );
		// The staged table stays until the store has loaded what it made (kept for good when refused)
		var held = disk.Write( Rejected, staged );
		if ( held is not null )
		{
			Log.Warning( "Superuser: the staged remote restore waits for the next start: " + held );
			return null;
		}
		if ( problem is not null )
		{
			Drop( disk );
			Log.Warning( "Superuser: the staged remote restore was refused: " + problem + " It was kept as " + Rejected + "; this server starts from its local data." );
			return problem;
		}
		return Replace( disk, current, keys, values, stagedKeys.Count, removed );
	}

	// The staged table is done with (applied, or kept as rejected). One that can't be deleted is emptied instead, so it
	// is never applied again over what the server saved since
	static void Drop( SuperuserRemoteDisk disk )
	{
		if ( !disk.Delete( SuperuserRemotePaths.Restore ) ) disk.Write( SuperuserRemotePaths.Restore, "" );
	}

	static string Replace( SuperuserRemoteDisk disk, string current, List<string> keys, List<string> values, int staged, int removed )
	{
		// With no table before it, an older restore's copy must not be what an undo puts back
		var saved = current == "" ? (disk.Delete( SuperuserRemotePaths.BeforeRestore ) ? null : "couldn't remove an old " + SuperuserRemotePaths.BeforeRestore)
			: disk.Write( SuperuserRemotePaths.BeforeRestore, current );
		if ( saved is not null )
		{
			// The staged table is still in place: it is tried again at the next start
			Log.Warning( "Superuser: the staged remote restore waits for the next start: " + saved );
			return null;
		}
		var text = SuperuserDatabase.Write( keys, values );
		var failed = disk.Write( SuperuserRecordFile.Temporary, text ) ?? disk.Write( SuperuserRecordFile.Path, text );
		if ( failed is not null ) throw new Exception( "The remote restore stopped part way (" + failed + "). superuser/store.db.before-restore holds the table from before it." );
		// Only now that store.db holds it: a crash before this line applies the restore again at the next start
		Drop( disk );
		disk.Delete( SuperuserRecordFile.Temporary );
		SuperuserRemoteCopies.Remove( disk, SuperuserRemotePaths.Pending );
		Log.Info( $"Superuser: applied the remote restore: {staged} records replaced {removed} local ones. The previous table is kept in superuser/store.db.before-restore." );
		return "";
	}

	/// <summary>
	/// Loads the store after <see cref="Apply"/> (its answer in <paramref name="applied"/>). When the table a restore
	/// just made doesn't load, the table from before it goes back and loads instead.
	/// </summary>
	public static SuperuserBufferedStore Load( SuperuserDataStore disk, string applied )
	{
		var refused = string.IsNullOrEmpty( applied ) ? null : applied;
		var buffered = new SuperuserBufferedStore( disk );
		try
		{
			buffered.Load();
		}
		catch ( Exception e )
		{
			if ( applied != "" ) throw new Exception( e.Message );
			refused = Undo( e.Message );
			buffered = new SuperuserBufferedStore( new SuperuserDataStore() );
			buffered.Load();
		}
		if ( applied == "" && refused is null ) new SuperuserRemoteDisk().Delete( Rejected );
		buffered.RestoreRefused = refused;
		return buffered;
	}

	// Puts the table from before the restore back as store.db; the staged table stays in remote.restore.rejected
	static string Undo( string reason )
	{
		var disk = new SuperuserRemoteDisk();
		var before = disk.Read( SuperuserRemotePaths.BeforeRestore ) ?? "";
		var failed = before == "" ? (disk.Delete( SuperuserRecordFile.Path ) ? null : "couldn't remove it")
			: disk.Write( SuperuserRecordFile.Temporary, before ) ?? disk.Write( SuperuserRecordFile.Path, before );
		if ( failed is not null ) throw new Exception( "The restored data couldn't be loaded (" + reason + ") and the table from before it couldn't be put back: " + failed );
		disk.Delete( SuperuserRecordFile.Temporary );
		Log.Warning( "Superuser: the restored data couldn't be loaded (" + reason + "). The data from before the restore was put back, and the restore was kept as " + Rejected + "." );
		return "Superuser couldn't load it (" + reason + ").";
	}

	// The current table's text and records: store.db, else its backup; "" when there is neither; null when neither reads
	static string Current( List<string> keys, List<string> values )
	{
		var disk = new SuperuserRemoteDisk();
		foreach ( var path in new string[] { SuperuserRecordFile.Path, SuperuserRecordFile.Backup } )
		{
			var text = disk.Read( path );
			if ( text is null ) continue;
			try
			{
				SuperuserDatabase.Read( text, keys, values );
				return text;
			}
			catch ( Exception )
			{
				keys.Clear();
				values.Clear();
			}
		}
		return disk.Read( SuperuserRecordFile.Path ) is null && disk.Read( SuperuserRecordFile.Backup ) is null ? "" : null;
	}

	static void Keep( SuperuserRemoteDisk disk, string reason )
	{
		var text = disk.Read( SuperuserRemotePaths.Restore ) ?? "";
		var kept = disk.Write( SuperuserRemotePaths.Restore + ".corrupt", text );
		if ( kept is null ) disk.Delete( SuperuserRemotePaths.Restore );
		Log.Warning( "Superuser: the staged remote restore couldn't be read (" + reason + "). It was kept as superuser/private/remote.restore.corrupt and this server starts from its local data." );
	}
}
