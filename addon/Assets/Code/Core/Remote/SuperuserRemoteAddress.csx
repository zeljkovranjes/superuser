/// <summary>
/// The address and access key an owner gives for remote storage. An address is <c>https://&lt;host name&gt;[:port][/path]</c>
/// or <c>http://localhost[:port][/path]</c>: no IP address, no user name, no query or fragment, at most 200 characters,
/// the trailing <c>/</c> trimmed. A key is 32 to 128 characters from <c>A-Z a-z 0-9 - . _ ~ + / =</c> (so the command
/// tokenizer never splits or quotes one). Nothing here ever repeats a key back.
/// </summary>
public static class SuperuserRemoteAddress
{
	public static readonly int MaximumLength = 200;
	public static readonly int ShortestKey = 32;
	public static readonly int LongestKey = 128;
	const string KeySentence = "The access key must be 32 to 128 letters, digits and - . _ ~ + / =";

	/// <summary>The address as kept (scheme and host lower case, no trailing slash), or "" when it isn't one.</summary>
	public static string Tidy( string url )
	{
		var text = (url ?? "").Trim();
		while ( text.EndsWith( "/" ) ) text = text.Substring( 0, text.Length - 1 );
		if ( text == "" || text.Length > 200 ) return "";
		var lower = text.ToLowerInvariant();
		var secure = lower.StartsWith( "https://" );
		if ( !secure && !lower.StartsWith( "http://" ) ) return "";
		var start = secure ? 8 : 7;
		var slash = text.IndexOf( '/', start );
		var authority = (slash < 0 ? text.Substring( start ) : text.Substring( start, slash - start )).ToLowerInvariant();
		var path = slash < 0 ? "" : text.Substring( slash );
		var colon = authority.IndexOf( ':' );
		var host = colon < 0 ? authority : authority.Substring( 0, colon );
		if ( colon >= 0 && !IsPort( authority.Substring( colon + 1 ) ) ) return "";
		if ( !secure && host != "localhost" ) return "";
		if ( host != "localhost" && !IsHostName( host ) ) return "";
		if ( !IsPath( path ) ) return "";
		return (secure ? "https://" : "http://") + authority + path;
	}

	/// <summary>Why an address can't be used, in a sentence; null when it can.</summary>
	public static string Problem( string url )
	{
		if ( Tidy( url ) != "" ) return null;
		return "The address must be https:// and a host name, or http://localhost, with no IP address, query or user name, at most 200 characters.";
	}

	/// <summary>Why an access key can't be used, in a sentence; null when it can. Never names the key.</summary>
	public static string KeyProblem( string key )
	{
		var sentence = KeySentence;
		if ( key is null || key.Length < 32 || key.Length > 128 ) return sentence;
		for ( var i = 0; i < key.Length; i++ )
		{
			var c = key[i];
			var plain = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
			if ( !plain && c != '-' && c != '.' && c != '_' && c != '~' && c != '+' && c != '/' && c != '=' ) return sentence;
		}
		return null;
	}

	/// <summary>Scheme and host (with its port) of a kept address, "" when it isn't one: what the audit names.</summary>
	public static string Origin( string url )
	{
		var tidy = Tidy( url );
		if ( tidy == "" ) return "";
		var start = tidy.StartsWith( "https://" ) ? 8 : 7;
		var slash = tidy.IndexOf( '/', start );
		return slash < 0 ? tidy : tidy.Substring( 0, slash );
	}

	/// <summary>
	/// What the audit and journal keep of a storage command's arguments: the action, and for connect the address's
	/// origin. Everything else is left out, so a key typed in any position never reaches them.
	/// </summary>
	public static string AuditArguments( string arguments )
	{
		var text = (arguments ?? "").Trim();
		var space = text.IndexOf( ' ' );
		var action = (space < 0 ? text : text.Substring( 0, space )).ToLowerInvariant();
		// Only a known action is kept: a key typed in its place must not reach the audit
		if ( ",status,convert,flush,backup,remote,test,connect,upload,restore,disconnect,retry,".IndexOf( "," + action + "," ) < 0 ) return "";
		if ( action != "connect" || space < 0 ) return action;
		var rest = text.Substring( space + 1 ).Trim();
		var end = rest.IndexOf( ' ' );
		var origin = Origin( end < 0 ? rest : rest.Substring( 0, end ) );
		return origin == "" ? "connect" : "connect " + origin;
	}

	static bool IsPort( string port )
	{
		if ( port == "" || port.Length > 5 ) return false;
		var value = 0;
		for ( var i = 0; i < port.Length; i++ )
		{
			if ( port[i] < '0' || port[i] > '9' ) return false;
			value = value * 10 + (port[i] - '0');
		}
		return value >= 1 && value <= 65535;
	}

	// Labels of letters, digits and hyphens, at least two of them, the last not starting with a digit (so never an IP
	// address, also not a hex or octal form such as 0x7f.0x1)
	static bool IsHostName( string host )
	{
		if ( host == "" || host.Length > 253 ) return false;
		var labels = host.Split( '.' );
		if ( labels.Length < 2 || labels.Length > 127 ) return false;
		for ( var i = 0; i < labels.Length; i++ )
		{
			var label = labels[i];
			if ( label == "" || label.Length > 63 || label.StartsWith( "-" ) || label.EndsWith( "-" ) ) return false;
			for ( var j = 0; j < label.Length; j++ )
			{
				var c = label[j];
				if ( !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-' ) return false;
			}
		}
		var last = labels[labels.Length - 1];
		return last[0] < '0' || last[0] > '9';
	}

	static bool IsPath( string path )
	{
		for ( var i = 0; i < path.Length; i++ )
		{
			var c = path[i];
			var plain = (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9');
			if ( !plain && c != '/' && c != '-' && c != '_' && c != '.' && c != '~' ) return false;
		}
		return path.IndexOf( "//" ) < 0;
	}
}
