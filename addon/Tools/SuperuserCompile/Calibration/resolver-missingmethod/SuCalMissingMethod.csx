public sealed class SuCalMissingMethod
{
	public void Run( string path )
	{
		FileSystem.Data.NoSuchMethodHere( path ); // expect SCR_MEMBER
		FileSystem.Data.ReadAllBytesArray( path ); // expect SCR_MEMBER
		FileSystem.Data.ReadAllBytes( path );
	}
}
