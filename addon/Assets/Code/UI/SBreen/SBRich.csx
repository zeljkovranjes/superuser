/// <summary>A bounded line grammar. Source is always plain text, never HTML or a style declaration.</summary>
public static class SBRich
{
	public static void Copy( Sandbox.UI.Panel parent, string label, string value, bool preview )
	{
		SuperuserButton chip = null;
		System.Action copy = () => { if ( !preview ) SuperuserPlayerMenu.CopyBeside( chip, label, value ); };
		chip = TagPill.Add( parent, label, "config", copy );
		SuperuserIcons.Add( chip, "copy" );
	}

	public static void Render( Sandbox.UI.Panel parent, string source, bool preview, bool document = false, System.Action<string> link = null )
	{
		var left = document ? 2 * SBVm.MaximumItems : 256;
		source = source.Replace( "\r\n", "\n" ).Replace( '\r', '\n' );
		var next = 0;
		while ( next <= source.Length )
		{
			if ( left < 2 ) { SBRegistryRow.Plain( parent, "sb-copy", "Formatting limit reached." ); break; }
			var newline = source.IndexOf( '\n', next );
			if ( newline < 0 ) newline = source.Length;
			var text = source.Substring( next, newline - next );
			next = newline + 1;
			left--;
			if ( text == "---" ) { parent.AddChild<Sandbox.UI.Panel>( "sb-divider" ); continue; }
			var row = parent.AddChild<Sandbox.UI.Panel>( "sb-paragraph" );
			if ( text.StartsWith( "# " ) ) { row.AddClass( "sb-h1" ); text = text.Substring( 2 ); }
			else if ( text.StartsWith( "## " ) ) { row.AddClass( "sb-h2" ); text = text.Substring( 3 ); }
			else if ( text.StartsWith( "### " ) ) { row.AddClass( "sb-h3" ); text = text.Substring( 4 ); }
			else if ( text.StartsWith( "> " ) ) { row.AddClass( "sb-note" ); text = text.Substring( 2 ); }
			else if ( text.StartsWith( "- " ) || text.StartsWith( "* " ) ) text = "– " + text.Substring( 2 );
			else if ( text.Length > 2 && char.IsAsciiDigit( text[0] ) && text.Contains( ". " ) ) row.AddClass( "sb-ordered" );
			var bold = false;
			var italic = false;
			var tone = "";
			var start = 0;
			var at = 0;
			while ( at < text.Length && left > 1 )
			{
				var c = text[at];
				if ( c != '*' && c != '`' && c != '[' ) { at++; continue; }
				var end = c == '[' ? text.IndexOf( ']', at + 1 ) : c == '`' ? text.IndexOf( '`', at + 1 ) : at;
				if ( end < 0 ) { at++; continue; }
				var open = c == '[' && end + 1 < text.Length && text[end + 1] == '(';
				var close = open ? text.IndexOf( ')', end + 2 ) : -1;
				var color = !document && c == '[' && end == at + 8 && text[at + 1] == '#';
				var stop = !document && c == '[' && end == at + 2 && text[at + 1] == '/';
				if ( c == '[' && close < 0 && !color && !stop ) { at++; continue; }
				if ( at != start ) { Run( row, text.Substring( start, at - start ), bold, italic, tone ); left--; }
				if ( c == '*' )
				{
					if ( at + 1 < text.Length && text[at + 1] == '*' ) { bold = !bold; end++; }
					else italic = !italic;
				}
				else if ( c == '`' ) { SBRegistryRow.Plain( row, "sb-code", text.Substring( at + 1, end - at - 1 ) ); left--; }
				else if ( close >= 0 )
				{
					var caption = text.Substring( at + 1, end - at - 1 );
					var url = text.Substring( end + 2, close - end - 2 );
					if ( document )
					{
						var label = SBRegistryRow.Plain( row, "sb-copy", caption );
						if ( at == 0 || text[at - 1] != '!' ) SBHtmlRender.Anchor( label, url, link );
					}
					else Copy( row, caption, url, preview );
					left--;
					end = close;
				}
				else tone = stop ? "" : text.Substring( at + 1, 7 );
				at = end + 1;
				start = at;
			}
			if ( start < text.Length ) { Run( row, text.Substring( start ), bold, italic, tone ); left--; }
		}
	}

	static void Run( Sandbox.UI.Panel parent, string content, bool bold, bool italic, string tone )
	{
		var label = SBRegistryRow.Plain( parent, "sb-copy", content );
		if ( bold ) label.AddClass( "sb-bold" );
		if ( italic ) label.AddClass( "sb-italic" );
		if ( tone != "" ) label.Style.FontColor = SBTint.Ink( tone );
	}
}
