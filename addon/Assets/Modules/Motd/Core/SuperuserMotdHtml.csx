/// <summary>
/// Turns a local MOTD into scrollable rich-label paragraphs, never a browser document. Only generated spans and
/// validated links reach the label. Each run is self-contained: a long page can cross label texture boundaries,
/// and nested formatting never steals an anchor's click (the engine checks the text's immediate parent).
/// </summary>
public sealed class SuperuserMotdHtml
{
	const int ChunkLength = 2000;
	const int ChunkLines = 48;
	const int MostParts = 256;
	const int MostTagLength = 4096;
	const int MostAttributes = 64;
	const string Skipped = ",head,style,script,iframe,template,noscript,object,svg,";
	const string Breaks = ",/p,/div,/li,/section,/article,/header,/footer,/blockquote,/tr,br,hr,";
	const string Headings = ",h1,h2,h3,h4,h5,h6,";

	List<string> _parts = new List<string>();
	StringBuilder _part = new StringBuilder();
	int _lines;
	bool _heading;
	bool _bold;
	bool _italic;
	bool _code;
	int _number;
	string _link = "";
	string _player;
	string _players;
	string _hostname;
	string _map;

	/// <summary>Render one checked page. Parse the template before filling names, even in link destinations.</summary>
	public static List<string> Render( string html, string player, string players, string hostname, string map )
	{
		var page = new SuperuserMotdHtml();
		page._player = player;
		page._players = players;
		page._hostname = hostname;
		page._map = map;
		page.Read( html );
		page.FinishPart();
		return page._parts;
	}

	void Read( string html )
	{
		var i = 0;
		while ( i < html.Length && i < SuperuserMotdMarkup.MostHtml && _parts.Count < MostParts )
		{
			var start = html.IndexOf( '<', i );
			if ( start < 0 ) { Text( html.Substring( i ) ); break; }
			if ( start > i ) Text( html.Substring( i, start - i ) );
			if ( string.CompareOrdinal( html, start, "<!--", 0, 4 ) == 0 )
			{
				var stop = html.IndexOf( "-->", start + 4, System.StringComparison.Ordinal );
				if ( stop < 0 ) break;
				i = stop + 3;
				continue;
			}

			var end = EndOfTag( html, start + 1 );
			if ( end < 0 ) { Text( "&lt;" ); i = start + 1; continue; }
			var tag = html.Substring( start + 1, end - start - 1 ).Trim();
			i = end + 1;
			var length = 0;
			while ( length < tag.Length && !char.IsWhiteSpace( tag[length] ) ) length++;
			var name = tag.Substring( 0, length ).TrimEnd( '/' ).ToLowerInvariant();
			if ( name == "" || name.Contains( ',' ) ) continue;
			if ( Skipped.Contains( "," + name + "," ) )
			{
				var close = html.IndexOf( "</" + name, i, System.StringComparison.OrdinalIgnoreCase );
				if ( close < 0 ) break;
				var stop = html.IndexOf( '>', close );
				if ( stop < 0 ) break;
				i = stop + 1;
			}
			else Tag( name, tag );
		}
	}

	// A '>' in a quoted attribute is not the end of a tag. Don't read through the next tag on malformed input.
	static int EndOfTag( string html, int first )
	{
		var last = Math.Min( html.Length, first + MostTagLength );
		var quote = ' ';
		for ( var i = first; i < last; i++ )
		{
			var c = html[i];
			if ( c == '<' ) return -1;
			if ( quote != ' ' ) { if ( c == quote ) quote = ' '; continue; }
			if ( c == '>' ) return i;
			if ( c == '"' || c == '\'' ) quote = c;
		}
		return -1;
	}

	void Tag( string name, string tag )
	{
		var open = name[0] != '/';
		var kind = open ? name : name.Substring( 1 );
		if ( kind == "a" )
		{
			_link = "";
			if ( !open ) return;
			var url = Href( tag );
			if ( !SuperuserMotdMarkup.IsAddress( url, false ) ) return;
			var filled = SuperuserMotdMarkup.Page( url, _player, _players, _hostname, _map, true );
			_link = SuperuserMotdMarkup.LinkStart( filled );
		}
		else if ( Headings.Contains( "," + kind + "," ) )
		{
			_heading = open;
			if ( !open ) NewLine();
		}
		else if ( kind == "strong" || kind == "b" ) _bold = open;
		else if ( kind == "em" || kind == "i" ) _italic = open;
		else if ( kind == "code" || kind == "pre" )
		{
			_code = open;
			if ( name == "/pre" ) NewLine();
		}
		else if ( kind == "ol" ) _number = open ? 1 : 0;
		else if ( name == "li" )
		{
			_part.Append( _number == 0 ? "• " : _number + ". " );
			if ( _number > 0 ) _number++;
		}
		else if ( Breaks.Contains( "," + name + "," ) ) NewLine();
	}

	// Parse complete attributes, never a substring such as data-href or an href inside another quoted value.
	static string Href( string tag )
	{
		var i = 1;
		for ( var n = 0; n < MostAttributes && i < tag.Length; n++ )
		{
			while ( i < tag.Length && char.IsWhiteSpace( tag[i] ) ) i++;
			var start = i;
			while ( i < tag.Length && tag[i] != '=' && !char.IsWhiteSpace( tag[i] ) ) i++;
			if ( i == start ) return "";
			var name = tag.Substring( start, i - start ).ToLowerInvariant();
			while ( i < tag.Length && char.IsWhiteSpace( tag[i] ) ) i++;
			if ( i == tag.Length || tag[i] != '=' ) continue;
			i++;
			while ( i < tag.Length && char.IsWhiteSpace( tag[i] ) ) i++;
			if ( i == tag.Length ) return "";
			var quote = tag[i];
			var quoted = quote == '"' || quote == '\'';
			if ( quoted ) i++;
			start = i;
			while ( i < tag.Length && (quoted ? tag[i] != quote : !char.IsWhiteSpace( tag[i] )) ) i++;
			if ( name == "href" ) return tag.Substring( start, i - start ).Replace( "&amp;", "&" );
			if ( quoted ) i++;
		}
		return "";
	}

	void Text( string source )
	{
		var text = SuperuserMotdMarkup.Page( source, _player, _players, _hostname, _map, false );
		if ( text.Length == 0 ) return;
		var style = _heading ? "font-size: 22px; font-weight: bold;" : _bold ? "font-weight: bold;" : "";
		if ( _italic ) style += "font-style: italic;";
		if ( _code ) style += "font-family: Roboto Mono;";
		var i = 0;
		while ( i < text.Length && _parts.Count < MostParts )
		{
			var end = Math.Min( text.Length, i + ChunkLength );
			var scan = i;
			while ( scan < end && _lines < ChunkLines )
			{
				var line = text.IndexOf( '\n', scan, end - scan );
				if ( line < 0 ) break;
				scan = line + 1;
				_lines++;
			}
			if ( _lines == ChunkLines ) end = scan - 1;
			else if ( end < text.Length )
			{
				if ( char.IsHighSurrogate( text[end - 1] ) ) end--;
				// Do not split an escaped character between two independently parsed labels.
				var entity = text.LastIndexOf( '&', end - 1, Math.Min( 12, end - i ) );
				if ( entity > i && text.IndexOf( ';', entity, end - entity ) < 0 ) end = entity;
			}
			var run = text.Substring( i, end - i );
			if ( _link != "" ) _part.Append( _link ).Append( run ).Append( "</a>" );
			else if ( style != "" ) _part.Append( "<span style=\"" ).Append( style ).Append( "\">" ).Append( run ).Append( "</span>" );
			else _part.Append( run );
			i = _lines == ChunkLines ? end + 1 : end;
			if ( _lines == ChunkLines || _part.Length >= ChunkLength ) FinishPart();
		}
	}

	void NewLine()
	{
		_lines++;
		if ( _lines >= ChunkLines || _part.Length >= ChunkLength ) FinishPart();
		else _part.Append( '\n' );
	}

	void FinishPart()
	{
		if ( _parts.Count == MostParts ) _parts.Add( "This page is too large after formatting." );
		else if ( _part.Length > 0 ) _parts.Add( _part.ToString() );
		_part.Clear();
		_lines = 0;
	}
}
