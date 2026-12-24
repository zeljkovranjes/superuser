/// <summary>
/// The backend's address. <c>https://</c> and a host name always; <c>http://</c>, localhost and private network addresses
/// only when the owner allowed them, because nothing there is encrypted. The engine has the last word on the latter: it
/// needs <c>-allowlocalhttp</c> for everything but localhost.
/// </summary>
public static class SUNetAddress
{
	public const string EngineNote = "s&box itself only lets a server reach your own network when it was started with -allowlocalhttp.";

	/// <summary>The address as kept, "" when it can't be used.</summary>
	public static string Tidy( string url, bool local )
	{
		var tidy = SuperuserRemoteAddress.Tidy( url );
		if ( tidy.StartsWith( "https://" ) && !IsLocal( Host( tidy ) ) ) return tidy;
		if ( !local ) return "";
		return tidy != "" ? tidy : Private( url );
	}

	public static string Problem( string url, bool local )
	{
		if ( Tidy( url, local ) != "" ) return null;
		if ( Tidy( url, true ) != "" ) return "This address is on your own machine or network. Turn on Allow Local/LAN Network Host to use it.";
		return "The address must be https:// and a host name, like https://network.example.com.";
	}

	/// <summary>Whether the engine refuses this address without -allowlocalhttp.</summary>
	public static bool NeedsLaunchOption( string url )
	{
		var host = Host( url );
		return IsLocal( host ) && host != "localhost";
	}

	static string Host( string url )
	{
		var start = url.IndexOf( "://" );
		var rest = start < 0 ? url : url.Substring( start + 3 );
		var slash = rest.IndexOf( '/' );
		if ( slash >= 0 ) rest = rest.Substring( 0, slash );
		var colon = rest.IndexOf( ':' );
		return colon < 0 ? rest : rest.Substring( 0, colon );
	}

	static bool IsLocal( string host ) => host == "localhost" || IsPrivate( host );

	// 127.x, 10.x, 192.168.x and 172.16.x to 172.31.x, as plain decimal numbers
	static bool IsPrivate( string host )
	{
		var parts = host.Split( '.' );
		if ( parts.Length != 4 ) return false;
		var numbers = new int[4];
		for ( var i = 0; i < 4; i++ )
		{
			if ( parts[i].Length < 1 || parts[i].Length > 3 || !SuperuserSteamId.IsDigits( parts[i] ) || parts[i].Length > 1 && parts[i][0] == '0' ) return false;
			foreach ( var digit in parts[i] ) numbers[i] = numbers[i] * 10 + (digit - '0');
			if ( numbers[i] > 255 ) return false;
		}
		return numbers[0] == 127 || numbers[0] == 10 || numbers[0] == 192 && numbers[1] == 168 || numbers[0] == 172 && numbers[1] >= 16 && numbers[1] <= 31;
	}

	// The same shape SuperuserRemoteAddress takes, with a private address in place of the host name
	static string Private( string url )
	{
		var text = (url ?? "").Trim();
		while ( text.EndsWith( "/" ) ) text = text.Substring( 0, text.Length - 1 );
		var host = Host( text );
		if ( !IsPrivate( host ) ) return "";
		var named = text.Replace( "://" + host, "://a.example" );
		if ( named.StartsWith( "http://" ) ) named = "https://" + named.Substring( 7 );
		return SuperuserRemoteAddress.Tidy( named ) == "" ? "" : text;
	}
}
