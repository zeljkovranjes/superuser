// Populated only by the batch build, never by declarations or catalog lookups.
public static class SBCaseTrace
{
	public static readonly HashSet<string> Names = new HashSet<string>();
	public static void Hit( string name ) => Names.Add( name );
}
