public sealed class SuCalConstructor
{
	public object Hidden( Action a ) => new Task( a ); // expect SCR_MEMBER
	public object Wrong() => new Exception( 42 ); // expect SCR_MEMBER
	public object Ok() => new Exception( "ok" );
}
