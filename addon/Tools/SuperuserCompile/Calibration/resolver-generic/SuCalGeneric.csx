public sealed class SuCalGeneric
{
	public object Wrong( string path ) => FileSystem.Data.ReadAllText<int>( path ); // expect SCR_MEMBER
	public object Valid( List<int> xs ) => xs.First<int>();
}
