public sealed class SuCalCatch
{
	public void Run()
	{
		try { throw new Exception(); }
		catch ( Exception error ) { var trace = error.StackTrace; } // expect SCR_MEMBER
	}
}
