/// <summary>Recognize link syntax separately from deciding whether a destination is usable.</summary>
public sealed class SBMarkdownInlineTarget
{
	public int End;
	public string Url = "";
	public string Title = "";

	public static bool Escape( string source, int at )
	{
		if ( source[at] != '\\' || at + 1 == source.Length ) return false;
		var c = source[at + 1];
		return c >= '!' && c <= '~' && !char.IsAsciiLetterOrDigit( c );
	}

	// Never turn an escaped ampersand into the start of a character reference.
	public static string Decode( string value )
	{
		if ( !value.Contains( '\\' ) ) return SBHtmlEntities.Decode( value );
		StringBuilder result = null;
		var start = 0;
		for ( int i = 0; i < value.Length; i++ )
		{
			if ( !Escape( value, i ) ) continue;
			result ??= new StringBuilder();
			result.Append( SBHtmlEntities.Decode( value.Substring( start, i - start ) ) ).Append( value[i + 1] );
			start = i + 2;
			i++;
		}
		return result is null ? SBHtmlEntities.Decode( value ) : result.Append( SBHtmlEntities.Decode( value.Substring( start ) ) ).ToString();
	}

	public static string Safe( string url, bool image )
	{
		if ( string.IsNullOrEmpty( url ) ) return "";
		if ( !image && url.Length > 1 && url[0] == '#' )
		{
			if ( SBChatText.Clean( url, 2048 ) != url ) return "";
			foreach ( var c in url ) if ( char.IsWhiteSpace( c ) || "<>\"'\\`".IndexOf( c ) >= 0 ) return "";
			return url;
		}
		return SBWebPolicy.Host( url ) == "" ? "" : url;
	}

	static int Space( string source, int at )
	{
		while ( at < source.Length && (source[at] == ' ' || source[at] == '\t' || source[at] == '\n') ) at++;
		return at;
	}

	public static SBMarkdownInlineTarget Direct( string source, int open )
	{
		var start = Space( source, open + 1 );
		if ( start == source.Length ) return null;
		var angle = source[start] == '<';
		if ( angle ) start++;
		var at = start;
		int depth = 0;
		while ( at < source.Length )
		{
			if ( Escape( source, at ) ) { at += 2; continue; }
			var c = source[at];
			if ( angle )
			{
				if ( c == '>' ) break;
				if ( c == '<' || c == '\n' ) return null;
			}
			else
			{
				if ( char.IsWhiteSpace( c ) || c == ')' && depth == 0 ) break;
				if ( c == '(' && ++depth > 32 ) return null;
				if ( c == ')' ) depth--;
			}
			at++;
		}
		if ( at == source.Length || depth != 0 ) return null;
		var end = at;
		if ( angle ) at++;
		var next = Space( source, at );
		var title = "";
		if ( next > at && next < source.Length && (source[next] == '"' || source[next] == '\'' || source[next] == '(') )
		{
			var quote = source[next] == '(' ? ')' : source[next];
			at = next + 1;
			while ( at < source.Length && source[at] != quote )
			{
				if ( quote == ')' && source[at] == '(' ) return null;
				at += Escape( source, at ) ? 2 : 1;
			}
			if ( at == source.Length ) return null;
			title = Decode( source.Substring( next + 1, at - next - 1 ) );
			next = Space( source, at + 1 );
		}
		if ( next == source.Length || source[next] != ')' ) return null;
		return new SBMarkdownInlineTarget { End = next + 1, Url = Decode( source.Substring( start, end - start ) ), Title = title };
	}
}
