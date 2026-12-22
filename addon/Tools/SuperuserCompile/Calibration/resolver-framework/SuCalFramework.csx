public sealed class SuCalFramework
{
	public bool Same( string a, string b ) => string.Equals( a, b, StringComparison.Ordinal );
	public string[] Parse( string text ) => text.Split( ',', ';' );
	public int Bad( int[] a ) => a["bad"]; // expect SCR_MEMBER // expect SCR_BIND
	public int Good( int[] a ) => a[0];
}
