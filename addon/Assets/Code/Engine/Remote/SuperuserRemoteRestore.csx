/// <summary>
/// A staged remote restore, applied at start before the store loads (<see cref="SuperuserStorage.Open"/>): the current
/// superuser/store.db text is copied to store.db.before-restore, every local mirrored record goes, the staged ones come
/// in, the table is saved, and the staged and pending files are deleted. A staged file that can't be read is kept as
/// remote.restore.corrupt and the server starts from its local data.
/// </summary>
public static class SuperuserRemoteRestore
{
	public static void Apply()
	{
		if ( !FileSystem.Data.FileExists( SuperuserRemotePaths.Restore ) ) return;
		var disk = new SuperuserRemoteDisk();
		var stagedKeys = new List<string>();
		var stagedValues = new List<string>();
		try
		{
			SuperuserRemoteMerge.ReadStaged( disk.Read( SuperuserRemotePaths.Restore ), stagedKeys, stagedValues );
		}
		catch ( Exception e )
		{
			Keep( disk, e.Message );
			return;
		}
		var keys = new List<string>();
		var values = new List<string>();
		var current = Current( keys, values );
		if ( current is null )
		{
			Log.Warning( "Superuser: the staged remote restore waits: superuser/store.db couldn't be read. Starting from what can be read." );
			return;
		}
		var saved = current == "" ? null : disk.Write( SuperuserRemotePaths.BeforeRestore, current );
		if ( saved is not null )
		{
			Log.Warning( "Superuser: the staged remote restore waits for the next start: " + saved );
			return;
		}
		var removed = SuperuserRemoteMerge.Apply( keys, values, stagedKeys, stagedValues );
		var text = SuperuserDatabase.Write( keys, values );
		var failed = disk.Write( SuperuserRecordFile.Temporary, text ) ?? disk.Write( SuperuserRecordFile.Path, text );
		if ( failed is not null ) throw new Exception( "The remote restore stopped part way (" + failed + "). superuser/store.db.before-restore holds the table from before it." );
		disk.Delete( SuperuserRecordFile.Temporary );
		disk.Delete( SuperuserRemotePaths.Restore );
		disk.Delete( SuperuserRemotePaths.Pending );
		Log.Info( $"Superuser: applied the remote restore: {stagedKeys.Count} records replaced {removed} local ones. The previous table is kept in superuser/store.db.before-restore." );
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
