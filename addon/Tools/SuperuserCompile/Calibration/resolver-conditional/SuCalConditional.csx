public sealed class SuCalConditional
{
	public object Missing( Exception error ) => error?.InnerException?.NoSuchProperty; // expect SCR_MEMBER
	public object Wrong( Exception error ) => error?[0]; // expect SCR_MEMBER
	public object Ok( Exception error ) => error?.InnerException?.Message;
}
