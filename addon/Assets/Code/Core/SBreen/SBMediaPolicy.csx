/// <summary>Shared by chat delivery, history and saved links. Never pass the supplied URL to a decoder.</summary>
public static class SBMediaPolicy
{
	public const int QueryLimit = 64;
	public const int MaxUrl = 1024;
	const string Hex = "0123456789ABCDEF";

	public static bool Allowed( string url, SBChatLayout layout ) => Source( url, layout ) != "";

	static string Source( string url, SBChatLayout layout )
	{
		if ( layout is null || !layout.Media || string.IsNullOrEmpty( url ) || url.Length > MaxUrl ) return "";
		var host = SBWebPolicy.Host( url );
		if ( host == "" || url.Length <= 8 + host.Length || url[8 + host.Length] != '/' || url.Contains( '#' ) ) return "";
		// GIPHY's copy button rotates CDN numbers and can include a tracking path.
		// Only extract a GIF id. Neither an alias nor its parameters ever reach the gateway.
		if ( host == "media.giphy.com" || host == "i.giphy.com" || host == "media0.giphy.com" || host == "media1.giphy.com"
			|| host == "media2.giphy.com" || host == "media3.giphy.com" || host == "media4.giphy.com" )
		{
			var path = url.Substring( 8 + host.Length );
			var query = path.IndexOf( '?' );
			if ( query >= 0 ) path = path.Substring( 0, query );
			var parts = path.Split( '/' );
			if ( (parts.Length == 4 || parts.Length == 5 && parts[2].StartsWith( "v1." )) && parts[1] == "media"
				&& (parts[parts.Length - 1] == "giphy.gif" || parts[parts.Length - 1] == "200w.gif") )
			{
				var id = parts[parts.Length - 2];
				if ( id.Length < 4 || id.Length > 64 ) return "";
				foreach ( var c in id ) if ( !char.IsAsciiLetterOrDigit( c ) ) return "";
				host = "media.giphy.com";
				url = "https://media.giphy.com/media/" + id + "/200w.gif";
			}
		}
		if ( !layout.Surface.Images || !layout.Surface.Gifs )
		{
			var lower = url.ToLowerInvariant();
			var gif = lower.Contains( ".gif" ) || lower.Contains( "giphy.com/" );
			if ( gif ? !layout.Surface.Gifs : !layout.Surface.Images ) return "";
		}
		foreach ( var domain in layout.MediaHosts.Split( ',' ) )
			if ( host == domain.Trim() ) return url;
		return "";
	}

	// Percent-encode the entire nested URL, including any query and signature. No secondary parameters may escape.
	public static string Path( string url, SBChatLayout layout, SuperuserRemoteText text )
	{
		var source = Source( url, layout );
		return source == "" ? "" : Proxy( source, layout.MediaMB, text );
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
			if ( SBChatText.Field( segment, "type" ) != "span" || SBChatText.Field( segment, "clickCopy" ) != "" || SBChatText.Field( segment, "hover" ) != "" ) continue;
			var parts = layout.Rich ? SBChatMarkdown.Parse( segment.Text ) : null;
			if ( parts is null )
			{
				if ( InlineMedia( segment.Text, layout ) ) return true;
				continue;
			}
			foreach ( var part in parts )
			{
				if ( part.Code || part.Quote ) continue;
				if ( part.Url != "" ? Allowed( part.Url, layout ) : InlineMedia( part.Text, layout ) ) return true;
			}
		}
		return false;
	}

	static bool InlineMedia( string text, SBChatLayout layout )
	{
		for ( var i = 0; i < text.Length; i++ )
		{
			if ( text[i] != 'h' && text[i] != 'H' ) continue;
			var link = Link( text, i );
			if ( link == "" ) continue;
			if ( Allowed( link, layout ) ) return true;
			// A mention can consume only the first URL. Look for nested destinations as well.
		}
		return false;
	}
}
