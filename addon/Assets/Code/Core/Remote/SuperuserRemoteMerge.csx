/// <summary>
/// A restore, engine-free: the staged file is a record table (SUTR1, <see cref="SuperuserDatabase"/>) of the records
/// pulled from the service. Applying it to the local table removes the local mirrored records, then puts the staged
/// ones. Records remote storage doesn't mirror (backups, .bak copies, …) stay, and so do local records the protocol
/// can't carry (too large, or holding U+0000): they were never sent, so the remote copy has nothing to replace them.
/// </summary>
public static class SuperuserRemoteMerge
{
	/// <summary>The staged file's text for these records.</summary>
	public static string Staged( List<string> keys, List<string> values ) => SuperuserDatabase.Write( keys, values );

	/// <summary>Reads a staged file. Throws in plain words when it isn't one or holds a path remote storage doesn't mirror.</summary>
	public static void ReadStaged( string text, List<string> keys, List<string> values )
	{
		SuperuserDatabase.Read( text, keys, values );
		for ( var i = 0; i < keys.Count; i++ )
			if ( !SuperuserRemotePaths.IsSafe( keys[i] ) ) throw new Exception( "The staged restore holds a record it may not." );
	}

	/// <summary>Replaces the mirrored records of <paramref name="keys"/>/<paramref name="values"/> with the staged ones. Returns how many local ones went.</summary>
	public static int Apply( List<string> keys, List<string> values, List<string> stagedKeys, List<string> stagedValues, SuperuserRemoteText text )
	{
		if ( keys.Count != values.Count || stagedKeys.Count != stagedValues.Count ) throw new Exception( "The record table is mismatched." );
		var staged = new HashSet<string>( stagedKeys );
		var keptKeys = new List<string>();
		var keptValues = new List<string>();
		var removed = 0;
		for ( var i = 0; i < keys.Count; i++ )
		{
			// Local transactions awaiting document retirement belong to the replaced timeline.
			if ( keys[i].StartsWith( SuperuserJournalBuffer.Folder + "/" ) ||
				SuperuserRemotePaths.IsMirrored( keys[i] ) && (staged.Contains( keys[i] ) || Carried( keys[i], values[i], text )) )
			{
				removed++;
				continue;
			}
			keptKeys.Add( keys[i] );
			keptValues.Add( values[i] );
		}
		var seen = new HashSet<string>( keptKeys );
		for ( var i = 0; i < stagedKeys.Count; i++ )
		{
			if ( !SuperuserRemotePaths.IsMirrored( stagedKeys[i] ) || !seen.Add( stagedKeys[i] ) ) continue;
			keptKeys.Add( stagedKeys[i] );
			keptValues.Add( stagedValues[i] );
		}
		keys.Clear();
		values.Clear();
		keys.AddRange( keptKeys );
		values.AddRange( keptValues );
		return removed;
	}

	// UTF-8 bytes counted only for bodies that could be over the limit (3 bytes a character at most)
	static bool Carried( string path, string body, SuperuserRemoteText text )
	{
		var size = (long)body.Length * 3 <= SuperuserRemotePaths.MaximumBody ? body.Length : text.ByteCount( body );
		return SuperuserRemoteTable.Carried( path, body, size );
	}

	/// <summary>
	/// Why the store couldn't load this table, checked before it replaces store.db; null when it can. The limits the
	/// loader enforces: at most <see cref="SuperuserBackups.MaximumListed"/> module folders, and the documents it keeps
	/// in memory within <see cref="SuperuserSessionStore.MaximumFiles"/> files and
	/// <see cref="SuperuserSessionStore.MaximumChars"/> characters. (Anything else the loader refuses is caught when it
	/// loads: the old table is put back.)
	/// </summary>
	public static string Problem( List<string> keys, List<string> values )
	{
		var modules = new HashSet<string>();
		var files = 0;
		long chars = 0;
		for ( var i = 0; i < keys.Count; i++ )
		{
			var key = keys[i];
			if ( key.StartsWith( "superuser/records/modules/" ) )
			{
				var rest = key.Substring( 26 );
				var slash = rest.IndexOf( '/' );
				if ( slash > 0 ) modules.Add( rest.Substring( 0, slash ) );
			}
			if ( !key.StartsWith( "superuser/records/" ) && !key.StartsWith( "superuser/index_" ) ) continue;
			files++;
			chars += values[i].Length;
		}
		if ( modules.Count > SuperuserBackups.MaximumListed ) return $"it has {modules.Count} module folders, more than the {SuperuserBackups.MaximumListed} Superuser loads.";
		if ( files > SuperuserSessionStore.MaximumFiles || chars > SuperuserSessionStore.MaximumChars )
			return "it holds more documents than Superuser keeps in memory.";
		return null;
	}
}
