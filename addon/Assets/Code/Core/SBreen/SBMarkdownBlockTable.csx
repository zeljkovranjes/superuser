/// <summary>Segment rows before inline parsing. A table escape also applies inside a code span.</summary>
public static class SBMarkdownBlockTable
{
	const int MaximumColumns = 32;

	public static SBMarkdownBlock Header( string heading, string divider )
	{
		if ( !divider.Contains( '|' ) && !(divider.Contains( ':' ) && heading.Contains( '|' )) ) return null;
		foreach ( var c in divider ) if ( c != '|' && c != ':' && c != '-' && c != ' ' && c != '\t' ) return null;
		var align = Split( divider, MaximumColumns + 1 );
		if ( align.Count == 0 || align.Count > MaximumColumns ) return null;
		for ( var i = 0; i < align.Count; i++ )
		{
			var cell = align[i];
			var left = cell.StartsWith( ":" );
			var right = cell.EndsWith( ":" );
			var start = left ? 1 : 0;
			var end = right ? cell.Length - 1 : cell.Length;
			if ( start >= end ) return null;
			for ( var j = start; j < end; j++ ) if ( cell[j] != '-' ) return null;
			align[i] = left && right ? "center" : left ? "left" : right ? "right" : "";
		}
		var cells = Split( heading, align.Count + 1 );
		if ( cells.Count != align.Count ) return null;
		return new SBMarkdownBlock { Kind = "tr", Header = true, Cells = cells, Align = align };
	}

	public static SBMarkdownBlock Row( string line, List<string> align )
	{
		var cells = Split( line, align.Count );
		while ( cells.Count < align.Count ) cells.Add( "" );
		return new SBMarkdownBlock { Kind = "tr", Cells = cells, Align = align };
	}

	static List<string> Split( string line, int limit )
	{
		var cells = new List<string>();
		line = line.Trim();
		var start = line.StartsWith( "|" ) ? 1 : 0;
		var at = start;
		while ( at < line.Length )
		{
			var c = line[at++];
			if ( c == '\\' && at < line.Length ) { at++; continue; }
			if ( c == '`' )
			{
				var open = at - 1;
				while ( at < line.Length && line[at] == '`' ) at++;
				at = AfterCode( line, at, at - open );
				continue;
			}
			if ( c != '|' ) continue;
			cells.Add( Cell( line, start, at - 1 ) );
			if ( cells.Count == limit ) return cells;
			start = at;
		}
		if ( start < line.Length ) cells.Add( Cell( line, start, line.Length ) );
		return cells;
	}

	// An unmatched opener is text; it must not swallow the rest of the row.
	static int AfterCode( string line, int start, int length )
	{
		var at = start;
		while ( at < line.Length )
		{
			var tick = line.IndexOf( '`', at );
			if ( tick < 0 ) break;
			at = tick + 1;
			while ( at < line.Length && line[at] == '`' ) at++;
			if ( at - tick == length ) return at;
		}
		return start;
	}

	static string Cell( string line, int start, int end )
	{
		var value = line.Substring( start, end - start ).Trim();
		return value.Replace( "\\|", "|" );
	}
}
