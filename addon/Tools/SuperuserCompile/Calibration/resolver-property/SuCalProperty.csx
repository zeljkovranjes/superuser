public sealed class SuCalProperty
{
	public object Read( Exception error ) => error.StackTrace; // expect SCR_MEMBER
	public object Missing( Exception error ) => error.NoSuchProperty; // expect SCR_MEMBER
	public object Visible( Exception error ) => error.Message;
}
