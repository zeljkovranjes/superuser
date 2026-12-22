public sealed class SuCalIndexer
{
	public object Read( Exception error ) => error[0]; // expect SCR_MEMBER
	public void Write( string value ) { value[0] = 's'; } // expect SCR_MEMBER // expect SCR_BIND
	public object Wrong( List<int> list ) => list["x"]; // expect SCR_MEMBER
	public object Ok( List<int> list ) => list[0];
}
