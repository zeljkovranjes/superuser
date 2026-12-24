/// <summary>
/// Where a punishment counts, as staff type it: the whole network by default, this server only with <c>--here</c> before or
/// after the reason.
/// </summary>
public static class SUNetScope
{
	public const string HereFlag = "--here";

	public static bool Here( string reason )
	{
		var text = (reason ?? "").Trim();
		return text == HereFlag || text.StartsWith( HereFlag + " " ) || text.EndsWith( " " + HereFlag );
	}

	/// <summary>The reason without the flag.</summary>
	public static string Strip( string reason )
	{
		var text = (reason ?? "").Trim();
		if ( !Here( text ) ) return text;
		return text.StartsWith( HereFlag ) ? text.Substring( HereFlag.Length ).Trim() : text.Substring( 0, text.Length - HereFlag.Length ).Trim();
	}
}
