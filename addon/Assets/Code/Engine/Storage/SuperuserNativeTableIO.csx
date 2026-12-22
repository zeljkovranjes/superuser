/// <summary>Use native CRC64 to detect a replaced checkpoint without allocating or parsing its text each flush.</summary>
public sealed class SuperuserNativeTableIO : SuperuserTableIO
{
	SuperuserRemoteDisk _files = new SuperuserRemoteDisk();
	// Do not translate a failed read into empty text. A transient I/O failure must never trigger repair.
	public override string Read( string path )
	{
		if ( !FileSystem.Data.FileExists( path ) ) return null;
		return FileSystem.Data.ReadAllText( path ) ?? throw new Exception( "Could not read " + path + "." );
	}
	public override string Write( string path, string text ) => _files.Write( path, text );
	public override bool Delete( string path ) => _files.Delete( path );
	public override long Length( string path ) => FileSystem.Data.FileExists( path ) ? FileSystem.Data.FileSize( path ) : 0L;
	public override long SizeOf( string text ) => Encoding.UTF8.GetByteCount( text );
	public override string Stamp( string path ) => FileSystem.Data.FileExists( path ) ? FileSystem.Data.GetCrc( path ).ToString() : null;
	public override string Append( string path, string text, long expected ) => SuperuserDataStore.AppendBytes( path, text, expected );
}
