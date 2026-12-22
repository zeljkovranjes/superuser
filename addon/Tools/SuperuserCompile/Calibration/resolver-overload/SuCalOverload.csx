public sealed class SuCalOverload
{
	public void Wrong( List<string> xs ) { xs.Add( 42 ); } // expect SCR_MEMBER
	public object Common( Exception error ) => error.ToString( 1 ); // expect SCR_MEMBER
	public object Ok( Exception error ) => error.ToString();
}
