/// <summary>Collect definitions only at block boundaries, never from code or table cells.</summary>
public static class SBMarkdownBlockDefinition
{
	// Return the first unconsumed line. The inline reader, not a definition, authorizes destinations.
	public static int Read( string[] lines, int at, int end, Dictionary<string, string> references, List<SBMarkdownBlock> notes )
	{
		var line = lines[at].TrimStart();
		if ( line == "" || line[0] != '[' ) return at;
		var next = at + 1;
		var start = 1;
		var close = 1;
		StringBuilder label = null;
		while ( true )
		{
			while ( close < line.Length && line[close] != ']' )
			{
				if ( line[close] == '[' ) return at;
				if ( line[close] == '\\' && close + 1 < line.Length ) close++;
				close++;
			}
			if ( close < line.Length ) break;
			if ( next == end || string.IsNullOrWhiteSpace( lines[next] ) ) return at;
			label ??= new StringBuilder();
			label.Append( line, start, line.Length - start ).Append( '\n' );
			if ( label.Length > 999 ) return at;
			line = lines[next++];
			start = 0;
			close = 0;
		}
		if ( close + 1 >= line.Length || line[close + 1] != ':' ) return at;
		var raw = label is null ? line.Substring( start, close - start ) : label.Append( line, start, close - start ).ToString();
		if ( raw.Length > 999 ) return at;
		var key = SBMarkdown.Label( raw );
		if ( key == "" ) return at;
		var value = line.Substring( close + 2 ).TrimStart();
		if ( key[0] == '^' && key.Length > 1 && !key.Contains( ' ' ) )
		{
			var content = new StringBuilder( value );
			var blank = false;
			while ( next < end )
			{
				var more = lines[next];
				if ( string.IsNullOrWhiteSpace( more ) ) { blank = true; next++; continue; }
				if ( !more.StartsWith( "  " ) && !more.StartsWith( "\t" ) ) break;
				if ( content.Length != 0 ) content.Append( blank ? "\n\n" : "\n" );
				content.Append( more.TrimStart() );
				blank = false;
				next++;
			}
			if ( content.Length == 0 ) return at;
			if ( !references.ContainsKey( key ) )
			{
				var id = key.Substring( 1 );
				references[key] = "#fn-" + id;
				notes.Add( new SBMarkdownBlock { Kind = "footnote", Text = content.ToString(), Info = id } );
			}
			return next;
		}
		value = value.TrimEnd();
		if ( value == "" && next < end ) value = lines[next++].Trim();
		if ( value == "" ) return at;
		var angle = value[0] == '<';
		var stop = DestinationEnd( value, angle );
		if ( stop < 0 ) return at;
		if ( stop < value.Length )
		{
			if ( !char.IsWhiteSpace( value[stop] ) ) return at;
			next = AfterTitle( value.Substring( stop ).TrimStart(), lines, next, end );
			if ( next < 0 ) return at;
		}
		else if ( next < end )
		{
			var after = AfterTitle( lines[next].Trim(), lines, next + 1, end );
			if ( after > 0 ) next = after;
		}
		if ( !references.ContainsKey( key ) ) references[key] = angle ? value.Substring( 1, stop - 2 ) : value.Substring( 0, stop );
		return next;
	}

	static int DestinationEnd( string value, bool angle )
	{
		var depth = 0;
		for ( var i = angle ? 1 : 0; i < value.Length; i++ )
		{
			var c = value[i];
			if ( c == '\\' && i + 1 < value.Length && !char.IsWhiteSpace( value[i + 1] ) ) { i++; continue; }
			if ( angle )
			{
				if ( c == '<' ) return -1;
				if ( c == '>' ) return i + 1;
			}
			else if ( char.IsWhiteSpace( c ) ) return depth == 0 ? i : -1;
			else if ( c == '(' ) depth++;
			else if ( c == ')' && --depth < 0 ) return -1;
		}
		return !angle && depth == 0 ? value.Length : -1;
	}

	static int AfterTitle( string text, string[] lines, int next, int end )
	{
		if ( text == "" || text[0] != '"' && text[0] != '\'' && text[0] != '(' ) return -1;
		var closing = text[0] == '(' ? ')' : text[0];
		var start = 1;
		while ( true )
		{
			for ( var i = start; i < text.Length; i++ )
			{
				if ( text[i] == '\\' ) i++;
				else if ( text[i] == closing ) return i == text.Length - 1 ? next : -1;
				else if ( closing == ')' && text[i] == '(' ) return -1;
			}
			if ( next == end || string.IsNullOrWhiteSpace( lines[next] ) ) return -1;
			text = lines[next++].TrimEnd();
			start = 0;
		}
	}
}
