public sealed class SuCalLambda
{
	public void Run( List<Exception> errors )
	{
		errors.ForEach( error => { var value = error.StackTrace; } ); // expect SCR_MEMBER
	}
}
