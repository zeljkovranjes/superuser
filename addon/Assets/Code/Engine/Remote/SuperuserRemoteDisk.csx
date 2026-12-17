/// <summary>
/// Remote storage's host-only files in FileSystem.Data (superuser/private/): plain files, never records of store.db.
/// Writes are read back. Failures come back as sentences, never exceptions.
/// </summary>
public sealed class SuperuserRemoteDisk : SuperuserStore
{
	public override string Read( string path )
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

	public override string Write( string path, string text )
	{
		return Put( path, text );
	}

	public override bool Delete( string path )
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

	/// <summary>Writes a file (its folder made) and reads it back. Null on success, else why not.</summary>
	public static string Put( string path, string text )
	{
		try
		{
			var slash = path.LastIndexOf( '/' );
			if ( slash > 0 ) FileSystem.Data.CreateDirectory( path.Substring( 0, slash ) );
			FileSystem.Data.WriteAllText( path, text );
			return FileSystem.Data.ReadAllText( path ) == text ? null : path + " didn't read back as written.";
		}
		catch ( Exception e )
		{
			return path + ": " + e.Message;
		}
	}
}
