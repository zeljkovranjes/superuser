/// <summary>
/// A block's text as rich text for a label: **bold**, *italic* and [#ff6040]colour[/] become spans, the placeholders
/// {player} and {players} are filled in, and everything else is escaped (no markup of the writer's own gets through).
/// A marker left open runs to the end. Engine-free.
/// </summary>
public static class SuperuserMotdMarkup
{
	const int MostColours = 16;

	public static string Rich( string text, string player, string players, string hostname, string map )
	{
		var source = Tokens( text, player, players, hostname, map );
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

	// The module store accepts JSON objects, not raw HTML.
	public static string PackPage( string html )
	{
		var json = new JsonObject();
		json["html"] = JsonValue.Create( html );
		return json.ToJsonString();
	}

	public static string ReadPage( string text )
	{
		if ( string.IsNullOrEmpty( text ) ) return "";
		return SuperuserJson.Text( SuperuserJson.Parse( text ), "html", 24000, "MOTD" );
	}

	// Only the template supplies markup. Do not turn a player's name into HTML or part of the URL syntax.
	public static string Page( string text, string player, string players, string hostname, string map, bool url )
	{
		if ( url ) return Tokens( text, Encode( player ), players, Encode( hostname ), Encode( map ) );
		return Tokens( text, Escape( player ), players, Escape( hostname ), Escape( map ) );
	}

	static string Encode( string value ) => value.UrlEncode().Replace( "+", "%20" );

	// The game web surface takes HTTPS addresses only. Render local HTML as inert formatted text.
	public static string RichPage( string html )
	{
		var output = new StringBuilder();
		var i = 0;
		while ( i < html.Length )
		{
			var start = html.IndexOf( '<', i );
			if ( start < 0 ) { output.Append( html.Substring( i ) ); break; }
			output.Append( html.Substring( i, start - i ) );
			var end = html.IndexOf( '>', start + 1 );
			if ( end < 0 ) { output.Append( Escape( html.Substring( start ) ) ); break; }
			var tag = html.Substring( start + 1, end - start - 1 ).Trim().ToLowerInvariant();
			var space = tag.IndexOf( ' ' );
			if ( space >= 0 ) tag = tag.Substring( 0, space );
			i = end + 1;
			if ( tag == "script" || tag == "style" || tag == "head" )
			{
				var close = "</" + tag + ">";
				var stop = html.IndexOf( close, i, System.StringComparison.OrdinalIgnoreCase );
				if ( stop < 0 ) break;
				i = stop + close.Length;
			}
			else if ( tag == "h1" || tag == "h2" || tag == "h3" ) output.Append( "<span style=\"font-size: 22px; font-weight: bold;\">" );
			else if ( tag == "/h1" || tag == "/h2" || tag == "/h3" ) output.Append( "</span>\n" );
			else if ( tag == "strong" || tag == "b" ) output.Append( "<span style=\"font-weight: bold;\">" );
			else if ( tag == "em" || tag == "i" ) output.Append( "<span style=\"font-style: italic;\">" );
			else if ( tag == "/strong" || tag == "/b" || tag == "/em" || tag == "/i" ) output.Append( "</span>" );
			else if ( tag == "li" ) output.Append( "• " );
			else if ( tag == "/p" || tag == "/div" || tag == "/li" || tag == "br" || tag == "br/" ) output.Append( '\n' );
		}
		return output.ToString().Trim();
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
