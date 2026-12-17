/// <summary>
/// The wire text of <see cref="SuperuserRemoteText"/> with the engine's own encoders: a 200 KB batch costs no script
/// loop. Same bytes as the script versions (the tests' vectors), checked in the editor.
/// </summary>
public sealed class SuperuserRemoteNativeText : SuperuserRemoteText
{
	public override byte[] Utf8( string text )
	{
		return Encoding.UTF8.GetBytes( text ?? "" );
	}

	public override long ByteCount( string text )
	{
		return Encoding.UTF8.GetByteCount( text ?? "" );
	}

	public override string FromUtf8( byte[] bytes, int start, int count )
	{
		if ( bytes is null || start < 0 || count < 0 || start + count > bytes.Length ) return null;
		return Encoding.UTF8.GetString( bytes, start, count );
	}

	public override string Base64Url( byte[] bytes )
	{
		return Convert.ToBase64String( bytes ).TrimEnd( '=' ).Replace( '+', '-' ).Replace( '/', '_' );
	}
}
