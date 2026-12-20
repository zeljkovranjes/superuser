public static class SBWebPolicyTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var rejected = new List<string> { "javascript:alert(1)", "data:text/html,hello", "file:///tmp/index", "http://example.com", "https://localhost/", "https://service.local", "https://[::1]", "https://127.1", "https://10.0.0.1:443", "https://0x7f.0x1/", "https://0177.0.0.1", "https://2130706433/", "https://site.org@localhost/", "https://www.org\\@127.0.0.1/", "https://%31%32%37.0.0.1/", "https://10.0.0.1.nip.io/", "https://bad..com/", "https://a.org:80" };
		rejected.Add( "https://service.localhost.direct/" );
		rejected.Add( "https://lvh.me/" );
		rejected.Add( "https://example.traefik.me/" );
		rejected.Add( "https://xip.io/" );
		rejected.Add( "https://abc.local.gd/" );
		rejected.Add( "https://admin.intranet/" );
		rejected.Add( "https://Key.example.org/" );
		rejected.Add( "https://example.org/" + (char)8238 + "moc.rehto" );
		rejected.Add( "https://example.org/%0d%0a" );
		rejected.Add( "https://example.org/%5c" );
		rejected.Add( "https://example.org/%xy" );
		rejected.Add( "https://example.org/%" );
		rejected.Add( "https://" + new string( 'a', 64 ) + ".org/" );
		rejected.Add( "https://example.org/" + new string( 'a', 2029 ) );
		foreach ( var url in rejected ) if ( SBWebPolicy.Host( url ) != "" ) failures.Add( "Webview allowed " + url );
		if ( SBWebPolicy.Host( "https://Sbox.Game:443/rules?from=admin#list" ) != "sbox.game" ) failures.Add( "Wrong origin for webview chrome" );
		if ( SBWebPolicy.Host( "https://example.org/maps%20and%20games?lang=%C3%B1" ) != "example.org" ) failures.Add( "Valid encoded path or query rejected." );
		return failures;
	}
}
