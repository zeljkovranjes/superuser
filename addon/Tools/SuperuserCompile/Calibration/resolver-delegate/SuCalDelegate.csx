public sealed class SuCalDelegate
{
	public void Call( Action<int> a ) { a( "wrong" ); } // expect SCR_MEMBER // expect SCR_BIND
	public void Ok( Action<int> a ) { a( 1 ); }
	public void Indexed( List<Action> callbacks ) { callbacks[0](); }
	public void BadIndexed( List<Action> callbacks ) { callbacks[0]( 1 ); } // expect SCR_MEMBER
}
