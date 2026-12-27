/// <summary>Syntax only, not DNS resolution, consent or authorization. Never follow a redirect on this basis.</summary>
public static class SBWebPolicy
{
	public static string Host( string url )
	{
		if ( string.IsNullOrEmpty( url ) || url.Length > 2048 || !url.StartsWith( "https://", System.StringComparison.OrdinalIgnoreCase ) ) return "";
		if ( SBChatText.Clean( url, 2048 ) != url ) return "";
		var end = 8;
		while ( end < url.Length && url[end] != '/' && url[end] != '?' && url[end] != '#' ) end++;
		for ( var i = end; i < url.Length; i++ )
		{
			var c = url[i];
			if ( char.IsWhiteSpace( c ) || "<>\"'\\`".IndexOf( c ) >= 0 ) return "";
			if ( c != '%' ) continue;
			if ( i + 2 >= url.Length ) return "";
			var high = Hex( url[i + 1] );
			var low = Hex( url[i + 2] );
			if ( high < 2 || low < 0 || high * 16 + low == 127 || high * 16 + low == 92 ) return "";
			i += 2;
		}
		if ( end >= 12 && string.CompareOrdinal( url, end - 4, ":443", 0, 4 ) == 0 ) end -= 4;
		if ( end - 8 > 253 ) return "";
		// Validate before case folding: a Unicode look-alike must never become an allowed DNS label.
		var start = 8;
		for ( var i = 8; i <= end; i++ )
		{
			if ( i != end && url[i] != '.' )
			{
				if ( !char.IsAsciiLetterOrDigit( url[i] ) && url[i] != '-' ) return "";
				continue;
			}
			if ( i == start || i - start > 63 || url[start] == '-' || url[i - 1] == '-' ) return "";
			if ( i - start == 9 && url.Substring( start, 9 ).ToLowerInvariant() == "localhost" ) return "";
			if ( i != end ) start = i + 1;
		}
		if ( start == 8 ) return "";
		var host = url.Substring( 8, end - 8 ).ToLowerInvariant();
		var tld = host.Substring( start - 8 );
		if ( tld.Length < 2 || tld == "internal" || tld == "lan" || tld == "local" || tld == "home" || tld == "invalid" || tld == "test" || tld == "arpa" || tld == "onion"
			|| tld == "alt" || tld == "corp" || tld == "example" || tld == "intranet" || tld == "localdomain" || tld == "private" ) return "";
		// Reject decimal, octal and hexadecimal IP aliases as well as dotted IPv4 and IPv6.
		foreach ( var c in tld ) if ( c < 'a' || c > 'z' ) return "";
		if ( Within( host, "nip.io" ) || Within( host, "sslip.io" ) || Within( host, "xip.io" ) || Within( host, "localtest.me" )
			|| Within( host, "lvh.me" ) || Within( host, "localhost.direct" ) || Within( host, "local.gd" ) || Within( host, "traefik.me" ) ) return "";
		return host;
	}

	/// <summary>Whether a browser showing this address is still on the site it was opened for. With or without "www." is the same site.</summary>
	public static bool Stays( string url, string host )
	{
		if ( string.IsNullOrEmpty( url ) || !url.StartsWith( "https://", System.StringComparison.OrdinalIgnoreCase ) ) return false;
		var end = 8;
		while ( end < url.Length && url[end] != '/' && url[end] != '?' && url[end] != '#' ) end++;
		return Bare( url.Substring( 8, end - 8 ).ToLowerInvariant() ) == Bare( host );
	}

	static string Bare( string host ) => host.StartsWith( "www.", System.StringComparison.Ordinal ) ? host.Substring( 4 ) : host;

	static bool Within( string host, string domain ) => host == domain || (host.Length > domain.Length && host[host.Length - domain.Length - 1] == '.' && host.EndsWith( domain, System.StringComparison.Ordinal ));

	// Server reads are stricter than user-confirmed browser links. Keep this in sync with the relay.
	public static string DocumentHost( string url )
	{
		if ( string.IsNullOrEmpty( url ) || url.Length > 512 || url.Contains( '?' ) || url.Contains( '#' ) || SBCompiler.Bytes( url ) > 512
			|| url.IndexOf( "%3f", System.StringComparison.OrdinalIgnoreCase ) >= 0 || url.Contains( "%23" ) ) return "";
		return Host( url );
	}

	static int Hex( char c )
	{
		if ( c >= '0' && c <= '9' ) return c - '0';
		if ( c >= 'a' && c <= 'f' ) return c - 'a' + 10;
		if ( c >= 'A' && c <= 'F' ) return c - 'A' + 10;
		return -1;
	}
}
