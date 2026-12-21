/// <summary>Disclosures are Markdown containers. Only isolated reader blocks go to SBHtmlDocument.</summary>
public static class SBMarkdownBlockMarkup
{
	public static int DetailsStart( string line )
	{
		if ( !line.StartsWith( "<details", System.StringComparison.OrdinalIgnoreCase ) ) return 0;
		var end = line.IndexOf( '>' );
		if ( end < 8 ) return 0;
		if ( end == 8 ) return 9;
		if ( !char.IsWhiteSpace( line[8] ) ) return 0;
		var flag = line.Substring( 8, end - 8 ).Trim().ToLowerInvariant();
		return flag == "" || flag == "open" || flag == "open=\"\"" || flag == "open=\"open\"" || flag == "open='open'" ? end + 1 : 0;
	}

	// Leave the body for normal block parsing, including text on the same line as </summary>.
	public static int Summary( string[] lines, int at, int end, int start, SBMarkdownBlock block )
	{
		var line = lines[at].TrimStart();
		block.Text = "Details";
		if ( start > 9 && line.Substring( 8, start - 9 ).Trim() != "" ) block.Info = "open";
		lines[at] = line.Substring( start );
		while ( at < end && string.IsNullOrWhiteSpace( lines[at] ) ) at++;
		if ( at == end ) return at;
		line = lines[at].TrimStart();
		if ( !line.StartsWith( "<summary>", System.StringComparison.OrdinalIgnoreCase ) ) return at;
		var summary = new StringBuilder();
		line = line.Substring( 9 );
		for ( var i = at; i < end; i++ )
		{
			if ( i != at ) line = lines[i];
			var close = line.IndexOf( "</summary>", System.StringComparison.OrdinalIgnoreCase );
			if ( close >= 0 )
			{
				block.Text = summary.Append( line, 0, close ).ToString().Trim();
				lines[i] = line.Substring( close + 10 );
				return i;
			}
			if ( line.IndexOf( "</details>", System.StringComparison.OrdinalIgnoreCase ) >= 0 ) break;
			summary.Append( line ).Append( '\n' );
		}
		return at;
	}

	public static string Root( string line )
	{
		if ( line.Length < 3 || line[0] != '<' ) return "";
		var end = line.IndexOf( '>' );
		if ( end < 2 || end > 11 ) return "";
		var tag = line.Substring( 1, end - 1 ).ToLowerInvariant();
		if ( tag == "p" || tag == "div" || tag == "ul" || tag == "ol" || tag == "pre" || tag == "blockquote" || tag == "table"
			|| tag == "section" || tag == "article" || tag.Length == 2 && tag[0] == 'h' && tag[1] >= '1' && tag[1] <= '6' ) return tag;
		return "";
	}

	public static int Html( string[] lines, int at, int end, string tag )
	{
		var close = "</" + tag + ">";
		for ( var i = at; i < end; i++ )
		{
			var line = lines[i].Trim();
			if ( line == "" || i > at && Root( line ) == tag ) break;
			for ( var j = 0; j < line.Length; j++ )
			{
				if ( line[j] != '<' )
				{
					if ( tag != "pre" && "*_[]~`".IndexOf( line[j] ) >= 0 ) return at;
					continue;
				}
				var stop = line.IndexOf( '>', j + 1 );
				if ( stop < 0 ) return at;
				var token = line.Substring( j + 1, stop - j - 1 ).ToLowerInvariant();
				if ( token.StartsWith( "/" ) ) token = token.Substring( 1 );
				if ( token != tag && token != "b" && token != "strong" && token != "em" && token != "i" && token != "code" && token != "kbd"
					&& token != "li" && token != "p" && token != "td" && token != "th" && token != "tr" && token != "thead" && token != "tbody"
					&& token != "br" && token != "br/" && token != "a" && !token.StartsWith( "a href=" ) ) return at;
				j = stop;
			}
			if ( line.EndsWith( close, System.StringComparison.OrdinalIgnoreCase ) ) return i + 1;
		}
		return at;
	}
}
