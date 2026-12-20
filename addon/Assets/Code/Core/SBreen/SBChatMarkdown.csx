/// <summary>Inline chat Markdown. Never creates markup, author-supplied styles or actions. Null means render literally.</summary>
public sealed class SBChatMarkdown
{
	public string Text;
	public string Url = "";
	public bool Bold;
	public bool Italic;
	public bool Strike;
	public bool Underline;
	public bool Code;
	public bool Quote;

	const int Strong = 1;
	const int Emphasis = 2;
	const int Deleted = 4;
	const int Underlined = 8;
	const int Literal = 16;
	const int Quoted = 32;
	const int MaxParts = 32;
	const string Special = "*_~`[>\\";

	public static List<SBChatMarkdown> Parse( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > SBChatText.MaxText ) return null;
		var start = 0;
		while ( start < text.Length && Special.IndexOf( text[start] ) < 0 ) start++;
		if ( start == text.Length ) return null;
		var parts = new List<SBChatMarkdown>();
		if ( !Read( parts, text, 0, text.Length, 0, 0 ) ) return null;
		return parts.Count == 1 && parts[0].Text == text ? null : parts;
	}

	static void Add( List<SBChatMarkdown> parts, string value, int style, string url )
	{
		if ( value.Length == 0 ) return;
		parts.Add( new SBChatMarkdown { Text = value, Url = url, Bold = (style & Strong) != 0, Italic = (style & Emphasis) != 0,
			Strike = (style & Deleted) != 0, Underline = (style & Underlined) != 0, Code = (style & Literal) != 0, Quote = (style & Quoted) != 0 } );
	}

	static int End( string text, int at, int limit, char symbol, int width )
	{
		for ( var i = at; i + width <= limit; i++ )
		{
			if ( text[i] == '\n' && !(symbol == '`' && width == 3) ) return -1;
			if ( text[i] == '\\' && symbol != '`' ) { i++; continue; }
			if ( text[i] != symbol ) continue;
			var same = 1;
			while ( same < width && text[i + same] == symbol ) same++;
			if ( same == width && i > at && (symbol == '`' || !char.IsWhiteSpace( text[i - 1] )) ) return i;
		}
		return -1;
	}

	static bool Read( List<SBChatMarkdown> parts, string text, int start, int limit, int style, int depth )
	{
		if ( depth > 4 ) return false;
		var plain = start;
		for ( var i = start; i < limit; )
		{
			if ( parts.Count >= MaxParts ) return false;
			var c = text[i];
			// Asterisks and underscores inside bare URLs are data, not delimiters.
			if ( c == 'h' || c == 'H' )
			{
				var href = SBMediaPolicy.Link( text, i );
				if ( href != "" ) { i += href.Length; continue; }
			}
			if ( Special.IndexOf( c ) < 0 || i + 1 >= limit ) { i++; continue; }
			int from, end, next, mode;
			var url = "";
			if ( c == '\\' )
			{
				if ( Special.IndexOf( text[i + 1] ) < 0 ) { i++; continue; }
				from = i + 1; end = i + 2; next = end; mode = 0;
			}
			else if ( c == '>' )
			{
				if ( (i != 0 && text[i - 1] != '\n') || text[i + 1] != ' ' ) { i++; continue; }
				from = i + 2; end = text.IndexOf( '\n', from );
				if ( end < 0 || end > limit ) end = limit;
				if ( end == from ) { i++; continue; }
				next = end; mode = Quoted;
			}
			else if ( c == '[' )
			{
				from = i + 1; end = text.IndexOf( ']', from );
				if ( end <= from || end + 2 >= limit || text[end + 1] != '(' ) { i++; continue; }
				var close = text.IndexOf( ')', end + 2 );
				if ( close < 0 || close >= limit ) { i++; continue; }
				url = text.Substring( end + 2, close - end - 2 );
				if ( SBWebPolicy.Host( url ) == "" ) { i++; continue; }
				next = close + 1; mode = 0;
			}
			else
			{
				var width = text[i + 1] == c ? 2 : 1;
				if ( width == 2 && (c == '*' || c == '`') && i + 2 < limit && text[i + 2] == c ) width = 3;
				from = i + width;
				if ( from >= limit || c == '~' && width == 1 || c == '_' && i > start && char.IsLetterOrDigit( text[i - 1] )
					|| c != '`' && char.IsWhiteSpace( text[from] ) ) { i += width; continue; }
				end = End( text, from, limit, c, width );
				if ( end < 0 ) { i += width; continue; }
				next = end + width;
				mode = c == '`' ? Literal : c == '~' ? Deleted : width == 1 ? Emphasis : c == '_' ? Underlined : width == 3 ? Strong | Emphasis : Strong;
			}
			if ( i > plain ) Add( parts, text.Substring( plain, i - plain ), style, "" );
			if ( mode == 0 || mode == Literal ) Add( parts, text.Substring( from, end - from ), style | mode, url );
			else if ( !Read( parts, text, from, end, style | mode, depth + 1 ) ) return false;
			i = next;
			plain = next;
		}
		if ( plain < limit ) Add( parts, text.Substring( plain, limit - plain ), style, "" );
		return parts.Count <= MaxParts;
	}
}
