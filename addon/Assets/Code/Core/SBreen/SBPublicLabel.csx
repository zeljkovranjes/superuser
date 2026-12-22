/// <summary>Usernames are literal content, never style commands.</summary>
public static class SBPublicLabel
{
	public const int MaxStyled = SBStyleBook.Limit + 1 + 2 * 64;

	public static string Title( string source, string saved )
	{
		if ( string.IsNullOrEmpty( source ) ) return "";
		if ( !string.IsNullOrEmpty( saved ) ) return SBChatText.Clean( saved, 48 );
		var letters = new SBTextLine( source.Replace( "%name%", "" ), "" ).Glyphs;
		var plain = new StringBuilder();
		foreach ( var glyph in letters ) plain.Append( glyph.Original );
		return SBChatText.Clean( plain.ToString().Trim(), 48 );
	}

	public static string Escape( string name ) => name.Replace( "[", "[[" ).Replace( "^", "^^" );

	public static string Styled( string source, string name, bool full )
	{
		var literal = Escape( name );
		if ( string.IsNullOrEmpty( source ) ) return literal;
		var at = source.IndexOf( "%name%" );
		if ( at < 0 ) return full ? source + " " + literal : literal;
		if ( full ) return source.Replace( "%name%", literal );
		// Keep the effect stack at the name placeholder, not the literal prefix or suffix.
		var stack = new List<string>();
		for ( int i = 0; i < at; i++ )
		{
			if ( source[i] != '[' ) continue;
			if ( source[i + 1] == '[' ) { i++; continue; }
			var end = source.IndexOf( ']', i + 1 );
			if ( end < 0 || end >= at ) break;
			if ( source[i + 1] == '/' )
			{
				if ( stack.Count > 0 ) stack.RemoveAt( stack.Count - 1 );
			}
			else stack.Add( source.Substring( i, end - i + 1 ) );
			i = end;
		}
		if ( stack.Count == 0 ) return literal;
		var result = new StringBuilder();
		foreach ( var tag in stack ) result.Append( tag );
		result.Append( literal );
		for ( int i = 0; i < stack.Count; i++ ) result.Append( "[/]" );
		return result.ToString();
	}

	public static long Minutes( long seconds ) => seconds / 60 * 60;
}
