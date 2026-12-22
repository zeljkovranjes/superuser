/// <summary>Record-file operations in memory. The game supplies native disk, byte-count and append operations.</summary>
public class SuperuserTableIO
{
	public Dictionary<string, string> Memory { get; private set; }

	public virtual string Read( string path ) => Memory is not null && Memory.ContainsKey( path ) ? Memory[path] : null;

	public virtual string Write( string path, string text )
	{
		Memory ??= new Dictionary<string, string>();
		Memory[path] = text;
		return null;
	}

	public virtual bool Delete( string path ) => Memory is null || !Memory.ContainsKey( path ) || Memory.Remove( path );
	public virtual long Length( string path ) => (Read( path ) ?? "").Length;
	public virtual long SizeOf( string text ) => text.Length;
	public virtual string Stamp( string path )
	{
		var text = Read( path );
		return text is null ? null : Checksum( text );
	}
	public virtual string Checksum( string text ) => text.Md5();

	public virtual string Append( string path, string text, long expected )
	{
		var current = Read( path ) ?? "";
		if ( current.Length < expected || current.Length > expected + text.Length || !text.StartsWith( current.Substring( (int)expected ), System.StringComparison.Ordinal ) )
			return "Another writer changed " + path + ".";
		return Write( path, current.Substring( 0, (int)expected ) + text );
	}
}
