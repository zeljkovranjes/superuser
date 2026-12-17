/// <summary>A new access key for a storage service: 64 lowercase hex characters from two random GUIDs.</summary>
public static class SuperuserRemoteKey
{
	public static string Generate()
	{
		return System.Guid.NewGuid().ToString( "N" ) + System.Guid.NewGuid().ToString( "N" );
	}
}
