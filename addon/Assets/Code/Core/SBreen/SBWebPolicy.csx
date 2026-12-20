/// <summary>Only literal HTTPS DNS names. This validates the address, not the network route: the
/// engine URL policy still decides whether a WebSurface may load a destination.</summary>
public static class SBWebPolicy
{
	public static string Host( string url )
	{
		if ( string.IsNullOrEmpty( url ) || url.Length > 2048 || !url.StartsWith( "https://", System.StringComparison.OrdinalIgnoreCase ) ) return "";
		foreach ( var c in url ) if ( char.IsWhiteSpace( c ) || char.IsControl( c ) || "<>\"'\\`".IndexOf( c ) >= 0 ) return "";
		var end = 8;
		while ( end < url.Length && url[end] != '/' && url[end] != '?' && url[end] != '#' ) end++;
		var host = url.Substring( 8, end - 8 ).ToLowerInvariant();
		if ( host.EndsWith( ":443" ) ) host = host.Substring( 0, host.Length - 4 );
		if ( host.Length > 253 || host.Contains( ':' ) || host.EndsWith( "." ) ) return "";
		foreach ( var c in host ) if ( !char.IsAsciiLetterOrDigit( c ) && c != '-' && c != '.' ) return "";
		var names = host.Split( '.' );
		if ( names.Length < 2 ) return "";
		foreach ( var part in names )
			if ( part.Length < 1 || part.Length > 63 || part[0] == '-' || part[part.Length - 1] == '-' || part == "localhost" ) return "";
		var tld = names[names.Length - 1];
		if ( tld.Length < 2 || tld == "internal" || tld == "lan" || tld == "local" || tld == "home" || tld == "invalid" || tld == "test" || tld == "arpa" || tld == "onion" ) return "";
		// Reject decimal, octal and hexadecimal IP aliases as well as dotted IPv4 and IPv6.
		foreach ( var c in tld ) if ( c < 'a' || c > 'z' ) return "";
		if ( host.EndsWith( ".nip.io" ) || host.EndsWith( ".sslip.io" ) || host.EndsWith( ".localtest.me" ) || host == "localtest.me" ) return "";
		return host;
	}
}
