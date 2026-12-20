/// <summary>
/// A block's text as rich text for a label: **bold**, *italic* and [#ff6040]colour[/] become spans, the placeholders
/// {player} and {players} are filled in, and everything else is escaped (no markup of the writer's own gets through).
/// A marker left open runs to the end. Engine-free.
/// </summary>
public static class SuperuserMotdMarkup
{
	const int MostColours = 16;
	// Worst case 192 KiB in UTF-8 on the wire and 384 KiB escaped in JSON, below the RPC and module file limits.
	public static readonly int MostHtml = SuperuserUiLimits.MostCodeLength;
	const int MostTags = 4096;
	const int MostLines = 4096;
	const int MostUrl = 2048;

	public static string Rich( string text, string player, string players, string hostname, string map )
	{
		// Find links in the author's text, not in player names or other substitutions.
		var source = text ?? "";
		if ( !source.Contains( "://" ) ) return Formatted( Tokens( source, player, players, hostname, map ) );
		var output = new StringBuilder();
		var from = 0;
		var i = 0;
		while ( i < source.Length && i < SuperuserMotdBlock.MostText )
		{
			var colon = source.IndexOf( "://", i, System.StringComparison.Ordinal );
			if ( colon < 0 ) break;
			i = colon + 3;
			var start = colon - 4;
			if ( colon > 0 && (source[colon - 1] == 's' || source[colon - 1] == 'S') ) start--;
			if ( start < from || (start > 0 && char.IsAsciiLetterOrDigit( source[start - 1] )) ) continue;
			while ( i < source.Length && !char.IsWhiteSpace( source[i] ) && "<>\"'()[]".IndexOf( source[i] ) < 0 ) i++;
			var end = i;
			while ( end > colon + 3 && ".,!;:*".IndexOf( source[end - 1] ) >= 0 ) end--;
			var url = source.Substring( start, end - start );
			if ( !IsAddress( url, false ) ) continue;
			var label = url;
			if ( start >= from + 3 && source[start - 1] == '(' && source[start - 2] == ']' && end < source.Length && source[end] == ')' )
			{
				var left = source.LastIndexOf( '[', start - 3 );
				if ( left >= from && left < start - 3 )
				{
					label = source.Substring( left + 1, start - left - 3 );
					start = left;
					end++;
				}
			}
			output.Append( Formatted( Tokens( source.Substring( from, start - from ), player, players, hostname, map ) ) );
			var filled = Page( url, player, players, hostname, map, true );
			var link = LinkStart( filled );
			output.Append( link ).Append( Page( label, player, players, hostname, map, false ) );
			if ( link != "" ) output.Append( "</a>" );
			from = end;
		}
		output.Append( Formatted( Tokens( source.Substring( from ), player, players, hostname, map ) ) );
		return output.ToString();
	}

	static string Formatted( string source )
	{
		var output = new StringBuilder();
		var run = new StringBuilder();
		var bold = false;
		var italic = false;
		var colours = new List<string>();
		var i = 0;
		while ( i < source.Length && i < SuperuserMotdBlock.MostText * 4 )
		{
			var c = source[i];
			var bracket = c == '[' ? Colour( source, i ) : "";
			var closes = c == '[' && i + 2 < source.Length && source[i + 1] == '/' && source[i + 2] == ']';
			if ( c == '*' || bracket != "" || closes )
			{
				Flush( output, run, bold, italic, colours );
				if ( c == '*' && i + 1 < source.Length && source[i + 1] == '*' )
				{
					bold = !bold;
					i += 2;
					continue;
				}

				if ( c == '*' ) italic = !italic;
				else if ( closes )
				{
					if ( colours.Count > 0 ) colours.RemoveAt( colours.Count - 1 );
					i += 3;
					continue;
				}
				else
				{
					if ( colours.Count < MostColours ) colours.Add( bracket );
					i += bracket.Length + 2;
					continue;
				}

				i++;
				continue;
			}

			run.Append( c );
			i++;
		}

		Flush( output, run, bold, italic, colours );
		return output.ToString();
	}

	/// <summary>The text with its placeholders filled in and its markers taken out (for a tooltip or a list).</summary>
	public static string Plain( string text, string player, string players, string hostname, string map )
	{
		return Tokens( text, player, players, hostname, map ).Replace( "**", "" ).Replace( "[/]", "" );
	}

	/// <summary>Fills {player}, {name}, {players}, {hostname} and {map}. The same tokens work in the visual message, a page address and HTML.</summary>
	public static string Tokens( string text, string player, string players, string hostname, string map )
	{
		return (text ?? "").Replace( "{player}", player ?? "" ).Replace( "{name}", player ?? "" ).Replace( "{players}", players ?? "" )
			.Replace( "{hostname}", hostname ?? "" ).Replace( "{map}", map ?? "" );
	}

	/// <summary>Bounds both the stored page and the number of tags a client has to interpret.</summary>
	public static string PageProblem( string html )
	{
		if ( html.Length > MostHtml ) return $"HTML is limited to {MostHtml} characters.";
		if ( html.Length - html.Replace( "<", "" ).Length > MostTags ) return $"Use at most {MostTags} HTML tags.";
		if ( html.Length - html.Replace( "\n", "" ).Length >= MostLines ) return $"Use at most {MostLines} lines.";
		return null;
	}

	// The module store accepts JSON objects, not raw HTML.
	public static string PackPage( string html )
	{
		var problem = PageProblem( html );
		if ( problem is not null ) throw new Exception( problem );
		var json = new JsonObject();
		json["html"] = JsonValue.Create( html );
		return json.ToJsonString();
	}

	public static string ReadPage( string text )
	{
		if ( string.IsNullOrEmpty( text ) ) return "";
		var html = SuperuserJson.Text( SuperuserJson.Parse( text ), "html", MostHtml, "MOTD" );
		var problem = PageProblem( html );
		if ( problem is not null ) throw new Exception( problem );
		return html;
	}

	// Only the template supplies markup. Do not turn a player's name into HTML or part of the URL syntax.
	public static string Page( string text, string player, string players, string hostname, string map, bool url )
	{
		if ( !text.Contains( '{' ) ) return text;
		if ( url ) return Tokens( text, Encode( player ), players, Encode( hostname ), Encode( map ) );
		// Inserted names are terminal values, never additional placeholders.
		return Tokens( text, Literal( player ), players, Literal( hostname ), Literal( map ) );
	}

	static string Encode( string value ) => value.UrlEncode().Replace( "+", "%20" );
	static string Literal( string value ) => Escape( value ).Replace( "{", "&#123;" );

	/// <summary>Only absolute web links with a host and no credentials, whitespace or markup.</summary>
	public static bool IsAddress( string url, bool httpsOnly )
	{
		if ( string.IsNullOrEmpty( url ) || url.Length > MostUrl ) return false;
		var start = url.StartsWith( "https://", System.StringComparison.OrdinalIgnoreCase ) ? 8
			: !httpsOnly && url.StartsWith( "http://", System.StringComparison.OrdinalIgnoreCase ) ? 7 : 0;
		if ( start == 0 || start >= url.Length || !char.IsAsciiLetterOrDigit( url[start] ) ) return false;
		var authority = true;
		var port = -1;
		for ( var i = start; i < url.Length; i++ )
		{
			var c = url[i];
			if ( char.IsWhiteSpace( c ) || char.IsControl( c ) || "<>\"'\\`".IndexOf( c ) >= 0 ) return false;
			if ( c == '/' || c == '?' || c == '#' ) authority = false;
			if ( !authority ) continue;
			if ( port >= 0 )
			{
				if ( c < '0' || c > '9' ) return false;
				port = port * 10 + (c - '0');
				if ( port > 65535 ) return false;
			}
			else if ( c == ':' ) port = 0;
			else if ( !char.IsAsciiLetterOrDigit( c ) && c != '-' && c != '.' ) return false;
		}
		return port != 0;
	}

	/// <summary>The native label asks before opening an anchor externally. Empty for invalid URLs.</summary>
	public static string LinkStart( string url )
	{
		if ( !IsAddress( url, false ) ) return "";
		return "<a style=\"color: #8cbcff; text-decoration: underline;\" href=\"" + Escape( url ) + "\">";
	}

	// The colour of a [#rrggbb] at <paramref name="at"/>, or ""
	static string Colour( string text, int at )
	{
		var end = text.IndexOf( ']', at );
		if ( end < 0 || end - at - 1 > 9 ) return "";
		var inside = text.Substring( at + 1, end - at - 1 );
		return SuperuserMotdDocument.IsColour( inside ) ? inside : "";
	}

	static void Flush( StringBuilder output, StringBuilder run, bool bold, bool italic, List<string> colours )
	{
		if ( run.Length == 0 ) return;
		var text = Escape( run.ToString() );
		run.Clear();
		var style = "";
		if ( colours.Count > 0 ) style += "color: " + colours[colours.Count - 1] + "; ";
		if ( bold ) style += "font-weight: bold; ";
		if ( italic ) style += "font-style: italic; ";
		if ( style == "" ) output.Append( text );
		else output.Append( "<span style=\"" ).Append( style.Trim() ).Append( "\">" ).Append( text ).Append( "</span>" );
	}

	static string Escape( string text ) =>
		text.Replace( "&", "&amp;" ).Replace( "<", "&lt;" ).Replace( ">", "&gt;" ).Replace( "\"", "&quot;" ).Replace( "'", "&#39;" );
}
