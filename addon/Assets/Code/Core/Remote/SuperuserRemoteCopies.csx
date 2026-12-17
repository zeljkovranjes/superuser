/// <summary>
/// remote.cfg and remote.pending kept so a write cut short (a crash, a kill) never loses them: the new text goes to
/// <c>&lt;file&gt;.bak</c> first, then to the file, each read back. A reader tries the file, then the .bak when the file is
/// missing or doesn't parse. FileSystem.Data has no rename, hence two copies rather than a swap.
/// </summary>
public static class SuperuserRemoteCopies
{
	/// <summary>Writes both copies. Null on success, else why not.</summary>
	public static string Write( SuperuserStore files, string path, string text )
	{
		return Put( files, path + ".bak", text ) ?? Put( files, path, text );
	}

	/// <summary>The texts to try, in order: the file, then its .bak (missing ones left out).</summary>
	public static List<string> Read( SuperuserStore files, string path )
	{
		var texts = new List<string>();
		var main = files.Read( path );
		if ( main is not null ) texts.Add( main );
		var backup = files.Read( path + ".bak" );
		if ( backup is not null ) texts.Add( backup );
		return texts;
	}

	/// <summary>Removes both copies. Null on success, else why not.</summary>
	public static string Remove( SuperuserStore files, string path )
	{
		// Both are tried, whatever the first did
		var backup = files.Delete( path + ".bak" );
		var removed = files.Delete( path ) && backup;
		return removed ? null : "Couldn't delete " + path + ".";
	}

	static string Put( SuperuserStore files, string path, string text )
	{
		var failed = files.Write( path, text );
		if ( failed is not null ) return failed;
		return files.Read( path ) == text ? null : path + " didn't read back as written.";
	}
}
