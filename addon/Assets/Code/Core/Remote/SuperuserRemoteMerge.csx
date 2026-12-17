/// <summary>
/// A restore, engine-free: the staged file is a record table (SUTR1, <see cref="SuperuserDatabase"/>) of the records
/// pulled from the service. Applying it to the local table removes every local mirrored record, then puts the staged
/// ones; records remote storage doesn't mirror (backups, .bak copies, …) stay as they are.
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
	public static int Apply( List<string> keys, List<string> values, List<string> stagedKeys, List<string> stagedValues )
	{
		if ( keys.Count != values.Count || stagedKeys.Count != stagedValues.Count ) throw new Exception( "The record table is mismatched." );
		var keptKeys = new List<string>();
		var keptValues = new List<string>();
		var removed = 0;
		for ( var i = 0; i < keys.Count; i++ )
		{
			if ( SuperuserRemotePaths.IsMirrored( keys[i] ) )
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
}
