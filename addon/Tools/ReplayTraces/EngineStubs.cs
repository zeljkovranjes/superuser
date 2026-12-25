// The one engine text helper the shared storage code uses.
static class EngineStubs
{
	public static string Md5( this string text ) => Convert.ToHexString( System.Security.Cryptography.MD5.HashData( Encoding.UTF8.GetBytes( text ) ) ).ToLowerInvariant();
}
