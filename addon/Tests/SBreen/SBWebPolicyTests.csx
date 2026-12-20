public static class SBWebPolicyTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var rejected = new List<string> { "javascript:alert(1)", "data:text/html,hello", "file:///tmp/index", "http://example.com", "https://localhost/", "https://service.local", "https://[::1]", "https://127.1", "https://10.0.0.1:443", "https://0x7f.0x1/", "https://0177.0.0.1", "https://2130706433/", "https://site.org@localhost/", "https://www.org\\@127.0.0.1/", "https://%31%32%37.0.0.1/", "https://10.0.0.1.nip.io/", "https://bad..com/", "https://a.org:80" };
		foreach ( var url in rejected ) if ( SBWebPolicy.Host( url ) != "" ) failures.Add( "Webview allowed " + url );
		if ( SBWebPolicy.Host( "https://Sbox.Game:443/rules?from=admin#list" ) != "sbox.game" ) failures.Add( "Wrong origin for webview chrome" );
		return failures;
	}
}
