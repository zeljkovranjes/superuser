public sealed class SuCalExtension
{
	public object Hidden( string text ) => text.AsSpan(); // expect SCR_MEMBER // expect SCR_BIND
	public int Visible( byte[] bytes ) => bytes.AsSpan( 0, 1 ).Length;
	public int WrongElement( char[] chars ) => chars.AsSpan( 0, 1 ).Length; // expect SCR_MEMBER // expect SCR_BIND
	public int Valid( List<int> xs ) => xs.First();
}
