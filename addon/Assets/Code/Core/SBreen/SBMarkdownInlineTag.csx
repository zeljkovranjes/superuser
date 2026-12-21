/// <summary>Only names and literal values needed by the inline renderer. No raw attributes leave this scanner.</summary>
public sealed class SBMarkdownInlineTag
{
	public string Name = "";
	public bool Closing;
	public int End;
	public string Url = "";
	public string Alt = "";
	public string Title = "";

	public static SBMarkdownInlineTag Read( string source, int start )
	{
		var at = start + 1;
		if ( at == source.Length ) return null;
		if ( start + 4 <= source.Length && string.CompareOrdinal( source, start, "<!--", 0, 4 ) == 0 )
		{
			var stop = source.IndexOf( "-->", start + 4, System.StringComparison.Ordinal );
			return new SBMarkdownInlineTag { Name = "comment", End = stop < 0 ? source.Length : stop + 3 };
		}
		var closing = source[at] == '/';
		if ( closing ) at++;
		if ( at == source.Length || !char.IsAsciiLetter( source[at] ) ) return null;
		var name = at;
		while ( at < source.Length && char.IsAsciiLetterOrDigit( source[at] ) ) at++;
		var quote = '\0';
		var end = at;
		while ( end < source.Length )
		{
			var c = source[end];
			if ( quote != '\0' ) { if ( quote == c ) quote = '\0'; }
			else if ( c == '\'' || c == '"' ) quote = c;
			else if ( c == '>' || c == '<' ) break;
			end++;
		}
		// Even a malformed tag is one literal token, not a source of autolinks or nested images.
		var tag = new SBMarkdownInlineTag { End = end, Closing = closing };
		if ( end == source.Length || source[end] != '>' ) return tag;
		tag.End++;
		if ( at < end && source[at] != '/' && !char.IsWhiteSpace( source[at] ) ) return tag;
		var kind = source.Substring( name, at - name ).ToLowerInvariant();
		if ( !closing && (kind == "script" || kind == "style" || kind == "iframe" || kind == "textarea" || kind == "object"
			|| kind == "svg" || kind == "math" || kind == "template" || kind == "title" || kind == "code") )
		{
			var close = "</" + kind + ">";
			var stop = source.IndexOf( close, tag.End, System.StringComparison.OrdinalIgnoreCase );
			if ( kind == "code" && stop >= 0 )
			{
				tag.Name = "code";
				tag.Alt = SBHtmlEntities.Decode( source.Substring( tag.End, stop - tag.End ) );
			}
			tag.End = stop < 0 ? source.Length : stop + close.Length;
			return tag;
		}
		if ( kind != "a" && kind != "img" && kind != "br" && kind != "kbd" && kind != "sup" && kind != "sub"
			&& kind != "em" && kind != "i" && kind != "strong" && kind != "b" && kind != "del" && kind != "s" && kind != "strike" ) return tag;
		if ( at < end && source[end - 1] == '/' && kind != "br" && kind != "img"
			&& (at == end - 1 || char.IsWhiteSpace( source[end - 2] ) || source[end - 2] == '"' || source[end - 2] == '\'') ) return tag;
		tag.Name = kind;
		if ( !closing && (kind == "a" || kind == "img") && !tag.Attributes( source, at, end ) ) tag.Url = "";
		return tag;
	}

	bool Attributes( string source, int at, int end )
	{
		var target = Name == "a" ? "href" : "src";
		var found = false;
		while ( at < end )
		{
			while ( at < end && char.IsWhiteSpace( source[at] ) ) at++;
			if ( at == end || at == end - 1 && source[at] == '/' ) break;
			var start = at;
			while ( at < end && (char.IsAsciiLetterOrDigit( source[at] ) || "-:_.".IndexOf( source[at] ) >= 0) ) at++;
			if ( at == start ) return false;
			var key = source.Substring( start, at - start ).ToLowerInvariant();
			if ( key == target )
			{
				if ( found ) return false;
				found = true;
			}
			if ( at < end && source[at] != '=' && !char.IsWhiteSpace( source[at] ) ) return false;
			while ( at < end && char.IsWhiteSpace( source[at] ) ) at++;
			if ( at == end || source[at] != '=' ) continue;
			at++;
			while ( at < end && char.IsWhiteSpace( source[at] ) ) at++;
			if ( at == end ) return false;
			var quote = source[at];
			start = at;
			if ( quote == '"' || quote == '\'' )
			{
				start = ++at;
				while ( at < end && source[at] != quote ) at++;
				if ( at == end ) return false;
			}
			else
			{
				while ( at < end && !char.IsWhiteSpace( source[at] ) )
				{
					if ( "\"'`<=>".IndexOf( source[at] ) >= 0 ) return false;
					at++;
				}
			}
			if ( key == target ) Url = SBHtmlEntities.Decode( source.Substring( start, at - start ) );
			if ( key == "alt" ) Alt = SBHtmlEntities.Decode( source.Substring( start, at - start ) );
			if ( key == "title" ) Title = SBHtmlEntities.Decode( source.Substring( start, at - start ) );
			if ( quote == '"' || quote == '\'' )
			{
				at++;
				if ( at < end && !char.IsWhiteSpace( source[at] ) && source[at] != '/' ) return false;
			}
		}
		return true;
	}
}
