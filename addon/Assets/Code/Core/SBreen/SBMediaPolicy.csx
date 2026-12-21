/// <summary>Shared by chat delivery, history and saved links. Never pass the supplied URL to a decoder.</summary>
public static class SBMediaPolicy
{
	public const int QueryLimit = 64;
	public const int MaxUrl = 1024;
	const string Hex = "0123456789ABCDEF";

	public static bool Allowed( string url, SBChatLayout layout )
	{
		if ( layout is null || !layout.Media || string.IsNullOrEmpty( url ) || url.Length > MaxUrl ) return false;
		var host = SBWebPolicy.Host( url );
		if ( host == "" || url.Length <= 8 + host.Length || url[8 + host.Length] != '/' || url.Contains( '#' ) ) return false;
		foreach ( var domain in layout.MediaHosts.Split( ',' ) )
			if ( host == domain.Trim().ToLowerInvariant() ) return true;
		return false;
	}

	// Percent-encode the entire nested URL, including any query and signature. No secondary parameters may escape.
	public static string Path( string url, SBChatLayout layout, SuperuserRemoteText text )
	{
		return Allowed( url, layout ) ? Proxy( url, layout.MediaMB, text ) : "";
	}

	public static string DocumentPath( string url, List<string> approved, SuperuserRemoteText text )
	{
		if ( approved is null || !approved.Contains( url ) || SBWebPolicy.DocumentHost( url ) == "" ) return "";
		return Proxy( url, 2, text );
	}

	static string Proxy( string url, int megabytes, SuperuserRemoteText text )
	{
		var path = new StringBuilder( "/media/v1/image?url=" );
		foreach ( var octet in text.Utf8( url ) )
		{
			var c = (char)octet;
			if ( char.IsAsciiLetterOrDigit( c ) || c == '-' || c == '.' || c == '_' || c == '~' ) path.Append( c );
			else path.Append( '%' ).Append( Hex[octet >> 4] ).Append( Hex[octet & 15] );
		}
		return path.Append( "&mb=" ).Append( megabytes ).ToString();
	}

	public static string Link( string text, int start )
	{
		if ( text is null || start < 0 || start + 8 >= text.Length || text[start + 5] != ':' ) return "";
		var end = start;
		while ( end < text.Length && !char.IsWhiteSpace( text[end] ) && "<>\"".IndexOf( text[end] ) < 0 ) end++;
		while ( end > start && ".,!?:;)]}'".IndexOf( text[end - 1] ) >= 0 ) end--;
		if ( end - start <= 8 || end - start > MaxUrl ) return "";
		var url = text.Substring( start, end - start );
		return SBWebPolicy.Host( url ) == "" ? "" : url;
	}

	public static bool HasMedia( SBValue segments, SBChatLayout layout )
	{
		if ( layout is null || !layout.Media ) return false;
		foreach ( var segment in segments.Items )
		{
			var text = segment.Text;
			for ( var i = 0; i < text.Length; i++ )
			{
				if ( text[i] != 'h' && text[i] != 'H' ) continue;
				var link = Link( text, i );
				if ( link == "" ) continue;
				if ( Allowed( link, layout ) ) return true;
				i += link.Length - 1;
			}
		}
		return false;
	}
}
