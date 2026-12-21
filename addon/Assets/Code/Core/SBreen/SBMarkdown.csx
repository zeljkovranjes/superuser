/// <summary>Bounded, display-only Markdown. Definitions are resolved by the inline reader after all blocks are known.</summary>
public sealed class SBMarkdown
{
	public List<SBMarkdownBlock> Blocks = new List<SBMarkdownBlock>();
	public Dictionary<string, string> References = new Dictionary<string, string>();
	public bool Limited;

	const int MaximumDepth = 8;
	const int MaximumBlocks = 256;
	const int MaximumCells = 512;
	int _cells;
	int _details;
	List<SBMarkdownBlock> _notes = new List<SBMarkdownBlock>();

	public static SBMarkdown Read( string source )
	{
		var doc = new SBMarkdown();
		if ( string.IsNullOrEmpty( source ) ) return doc;
		// Never truncate in the middle of a destination, code fence or surrogate pair.
		if ( source.Length > SBVm.MaximumText ) { doc.Limited = true; return doc; }
		var lines = source.Replace( "\r\n", "\n" ).Replace( '\r', '\n' ).Split( '\n' );
		doc.Parse( lines, 0, lines.Length, 0, false, null );
		foreach ( var note in doc._notes ) doc.Emit( note );
		doc._notes.Clear();
		return doc;
	}

	public static string Label( string value )
	{
		value = value.Trim().ToLowerInvariant();
		StringBuilder folded = null;
		var start = 0;
		for ( var i = 0; i < value.Length; i++ )
		{
			if ( !char.IsWhiteSpace( value[i] ) ) continue;
			if ( value[i] == ' ' && !char.IsWhiteSpace( value[i + 1] ) ) continue;
			folded ??= new StringBuilder();
			folded.Append( value, start, i - start ).Append( ' ' );
			while ( i + 1 < value.Length && char.IsWhiteSpace( value[i + 1] ) ) i++;
			start = i + 1;
		}
		return folded is null ? value : folded.Append( value, start, value.Length - start ).ToString();
	}

	void Emit( SBMarkdownBlock block )
	{
		// Reserve each disclosure's closing block, even when the body hits a budget.
		if ( Limited ) return;
		if ( block.Kind == "tr" ) _cells += block.Cells.Count;
		if ( Blocks.Count + _details >= MaximumBlocks || _cells > MaximumCells ) { Limited = true; return; }
		Blocks.Add( block );
	}

	void CloseDetails()
	{
		_details--;
		Blocks.Add( new SBMarkdownBlock { Kind = "end" } );
	}

	// A container owns a contiguous range. Strip its prefix in place so siblings, lazy continuation
	// lines, and code indentation are parsed relative to that container, not the whole document.
	void Parse( string[] lines, int at, int end, int depth, bool quote, SBMarkdownBlock item )
	{
		var surrounding = _details;
		if ( item is not null ) Emit( item );
		var first = Blocks.Count;
		var ordered = '\0';
		var number = 0;
		while ( at < end && !Limited )
		{
			var raw = lines[at];
			var line = raw.TrimStart();
			if ( line == "" ) { at++; continue; }
			var indent = Indent( raw );
			var marker = indent < 4 ? Marker( line ) : 0;
			if ( marker < 2 ) ordered = '\0';
			if ( indent >= 4 )
			{
				at = Indented( lines, at, end, depth );
				continue;
			}
			if ( line[0] == '<' )
			{
				var start = SBMarkdownBlockMarkup.DetailsStart( line );
				if ( start > 0 )
				{
					if ( depth + _details >= MaximumDepth || Blocks.Count + _details + 2 > MaximumBlocks ) { Limited = true; break; }
					var detail = new SBMarkdownBlock { Kind = "details" };
					at = SBMarkdownBlockMarkup.Summary( lines, at, end, start, detail );
					Emit( detail );
					_details++;
					continue;
				}
				if ( line.StartsWith( "<!--" ) )
				{
					var next = at;
					while ( next < end && !lines[next].Contains( "-->" ) ) next++;
					if ( next < end && lines[next].TrimEnd().EndsWith( "-->" ) ) { at = next + 1; continue; }
				}
				var root = SBMarkdownBlockMarkup.Root( line );
				if ( root != "" )
				{
					var next = SBMarkdownBlockMarkup.Html( lines, at, end, root );
					if ( next > at )
					{
						Emit( new SBMarkdownBlock { Kind = "html", Text = string.Join( "\n", lines, at, next - at ) } );
						at = next;
						continue;
					}
				}
			}
			if ( _details > surrounding && line.TrimEnd().EndsWith( "</details>", System.StringComparison.OrdinalIgnoreCase ) )
			{
				line = line.TrimEnd();
				if ( line.Length > 10 )
				{
					lines[at] = line.Substring( 0, line.Length - 10 );
					Parse( lines, at, at + 1, depth, quote, null );
				}
				CloseDetails();
				at++;
				continue;
			}
			var fence = Fence( line );
			if ( fence > 0 )
			{
				at = Fenced( lines, at, end, depth, indent, line, fence );
				continue;
			}
			var heading = Heading( line );
			if ( heading > 0 )
			{
				var title = line.Substring( heading ).Trim();
				var stop = title.Length;
				while ( stop > 0 && title[stop - 1] == '#' ) stop--;
				if ( stop == 0 || char.IsWhiteSpace( title[stop - 1] ) ) title = title.Substring( 0, stop ).TrimEnd();
				Emit( new SBMarkdownBlock { Kind = "h", Level = heading, Text = title } );
				at++;
				continue;
			}
			if ( Rule( line ) )
			{
				Emit( new SBMarkdownBlock { Kind = "hr", Level = depth } );
				at++;
				continue;
			}
			if ( line[0] == '>' || marker > 0 )
			{
				if ( depth + _details >= MaximumDepth ) { Limited = true; break; }
				var quoted = line[0] == '>';
				var margin = 0;
				SBMarkdownBlock child = null;
				if ( quoted )
				{
					lines[at] = Unquote( line );
					var alert = Alert( lines[at] );
					if ( alert != "" )
					{
						child = new SBMarkdownBlock { Kind = "alert", Info = alert, Level = depth + 1 };
						lines[at] = lines[at].Substring( alert.Length + 3 ).TrimStart();
					}
				}
				else
				{
					var prefix = line.Substring( 0, marker );
					if ( marker > 1 )
					{
						if ( ordered != line[marker - 1] ) number = int.Parse( line.Substring( 0, marker - 1 ) );
						ordered = line[marker - 1];
						prefix = number.ToString() + ".";
						number++;
					}
					var rest = line.Substring( marker );
					var padding = Indent( rest );
					if ( padding == 0 || padding > 4 ) padding = 1;
					margin = indent + marker + padding;
					lines[at] = Dedent( rest, padding );
					child = new SBMarkdownBlock { Kind = "li", Info = prefix, Level = depth + 1 };
					if ( TaskMarker( lines[at] ) )
					{
						child.Kind = "task";
						child.Info = lines[at][1] == ' ' ? "unchecked" : "checked";
						lines[at] = lines[at].Substring( 3 ).TrimStart();
					}
				}
				var next = ContainerEnd( lines, at, end, quoted, margin );
				Parse( lines, at, next, depth + 1, quoted, child );
				at = next;
				continue;
			}
			if ( line[0] == '[' )
			{
				var next = SBMarkdownBlockDefinition.Read( lines, at, end, References, _notes );
				if ( next > at ) { at = next; continue; }
			}
			if ( at + 1 < end && Indent( lines[at + 1] ) < 4 )
			{
				var header = SBMarkdownBlockTable.Header( line, lines[at + 1] );
				if ( header is not null )
				{
					header.Level = depth;
					Emit( header );
					at += 2;
					while ( !Limited && at < end && !string.IsNullOrWhiteSpace( lines[at] ) && !Interrupt( lines[at].TrimStart(), false ) )
					{
						var row = SBMarkdownBlockTable.Row( lines[at++], header.Align );
						row.Level = depth;
						Emit( row );
					}
					continue;
				}
			}
			StringBuilder paragraph = null;
			at++;
			while ( at < end )
			{
				var more = lines[at].TrimStart();
				if ( more == "" ) break;
				if ( Indent( lines[at] ) < 4 )
				{
					heading = Setext( more );
					if ( heading > 0 ) { at++; break; }
					if ( Interrupt( more, true ) ) break;
				}
				// Leave trailing spaces and backslashes on interior lines for the inline hard-break rule.
				paragraph ??= new StringBuilder( line );
				paragraph.Append( '\n' ).Append( more );
				at++;
			}
			var text = (paragraph is null ? line : paragraph.ToString()).TrimEnd();
			if ( heading > 0 ) Emit( new SBMarkdownBlock { Kind = "h", Text = text, Level = heading } );
			else if ( item is not null && Blocks.Count == first && item.Text == "" ) item.Text = text;
			else Emit( new SBMarkdownBlock { Kind = quote ? "quote" : "p", Text = text, Level = depth } );
		}
		while ( _details > surrounding ) CloseDetails();
	}

	static int ContainerEnd( string[] lines, int at, int end, bool quote, int margin )
	{
		var lazy = false;
		var fence = 0;
		var tick = '\0';
		for ( var i = at; i < end; i++ )
		{
			var line = lines[i].TrimStart();
			if ( i != at )
			{
				var indent = Indent( lines[i] );
				if ( quote && indent < 4 && line.StartsWith( ">" ) ) lines[i] = Unquote( line );
				else if ( !quote && (indent >= margin || line == "") ) lines[i] = Dedent( lines[i], margin );
				else if ( !lazy || line == "" || Interrupt( line, false ) ) return i;
				line = lines[i].TrimStart();
			}
			lazy = false;
			if ( line == "" || Indent( lines[i] ) >= 4 ) continue;
			if ( fence > 0 )
			{
				if ( Closes( line, tick, fence ) ) fence = 0;
				continue;
			}
			fence = Fence( line );
			if ( fence > 0 ) tick = line[0];
			else lazy = !Interrupt( line, false );
		}
		return end;
	}

	static int Indent( string line )
	{
		var width = 0;
		foreach ( var c in line )
		{
			if ( c == ' ' ) width++;
			else if ( c == '\t' ) width += 4 - width % 4;
			else break;
		}
		return width;
	}

	static string Dedent( string line, int width )
	{
		var at = 0;
		var columns = 0;
		while ( at < line.Length && columns < width )
		{
			if ( line[at] == ' ' ) columns++;
			else if ( line[at] == '\t' ) columns += 4 - columns % 4;
			else break;
			at++;
		}
		if ( columns > width ) return new string( ' ', columns - width ) + line.Substring( at );
		return line.Substring( at );
	}

	static bool Interrupt( string line, bool paragraph )
	{
		if ( line == "" || line[0] == '>' || Heading( line ) > 0 || Rule( line ) || Fence( line ) > 0 ) return true;
		if ( line[0] == '<' ) return SBMarkdownBlockMarkup.DetailsStart( line ) > 0 || line.StartsWith( "</details>", System.StringComparison.OrdinalIgnoreCase )
			|| line.StartsWith( "<!--" ) || SBMarkdownBlockMarkup.Root( line ) != "";
		if ( line[0] == '[' && line.Contains( "]:" ) ) return true;
		var length = Marker( line );
		if ( length == 0 ) return false;
		if ( !paragraph ) return true;
		return (length == 1 || length == 2 && line[0] == '1') && length < line.TrimEnd().Length;
	}

	static int Marker( string line )
	{
		var at = 0;
		if ( line[0] == '-' || line[0] == '*' || line[0] == '+' ) at = 1;
		else
		{
			while ( at < line.Length && at < 9 && char.IsAsciiDigit( line[at] ) ) at++;
			if ( at == 0 || at == line.Length || line[at] != '.' && line[at] != ')' ) return 0;
			at++;
		}
		return at == line.Length || char.IsWhiteSpace( line[at] ) ? at : 0;
	}

	static bool TaskMarker( string line ) => line.Length >= 3 && line[0] == '[' && line[2] == ']'
		&& (line[1] == ' ' || line[1] == 'x' || line[1] == 'X') && (line.Length == 3 || char.IsWhiteSpace( line[3] ));

	static string Unquote( string line ) => line.Substring( line.Length > 1 && (line[1] == ' ' || line[1] == '\t') ? 2 : 1 );

	static string Alert( string line )
	{
		if ( !line.StartsWith( "[!" ) ) return "";
		var close = line.IndexOf( ']' );
		if ( close < 3 || close > 11 || close + 1 < line.Length && !char.IsWhiteSpace( line[close + 1] ) ) return "";
		var type = line.Substring( 2, close - 2 ).ToUpperInvariant();
		return type == "NOTE" || type == "TIP" || type == "IMPORTANT" || type == "WARNING" || type == "CAUTION" ? type : "";
	}

	static int Heading( string line )
	{
		var at = 0;
		while ( at < line.Length && line[at] == '#' ) at++;
		return at <= 6 && (at == line.Length || char.IsWhiteSpace( line[at] )) ? at : 0;
	}

	static int Setext( string line )
	{
		if ( line[0] != '=' && line[0] != '-' ) return 0;
		line = line.TrimEnd();
		foreach ( var c in line ) if ( c != line[0] ) return 0;
		return line[0] == '=' ? 1 : 2;
	}

	static bool Rule( string line )
	{
		if ( line[0] == '<' )
		{
			var tag = line.TrimEnd().ToLowerInvariant();
			return tag == "<hr>" || tag == "<hr/>" || tag == "<hr />";
		}
		if ( line[0] != '-' && line[0] != '*' && line[0] != '_' ) return false;
		var count = 0;
		foreach ( var c in line )
		{
			if ( c == line[0] ) count++;
			else if ( c != ' ' && c != '\t' ) return false;
		}
		return count >= 3;
	}

	static int Fence( string line )
	{
		if ( line.Length < 3 || line[0] != '`' && line[0] != '~' ) return 0;
		var at = 1;
		while ( at < line.Length && line[at] == line[0] ) at++;
		if ( at < 3 || line[0] == '`' && line.IndexOf( '`', at ) >= 0 ) return 0;
		return at;
	}

	static bool Closes( string line, char tick, int length )
	{
		if ( line.Length < length || line[0] != tick ) return false;
		var at = 1;
		while ( at < line.Length && line[at] == tick ) at++;
		return at >= length && at == line.TrimEnd().Length;
	}

	int Fenced( string[] lines, int at, int end, int depth, int indent, string line, int fence )
	{
		var info = line.Substring( fence ).Trim();
		var length = 0;
		while ( length < info.Length && !char.IsWhiteSpace( info[length] ) ) length++;
		var start = ++at;
		while ( at < end )
		{
			if ( Indent( lines[at] ) < 4 && Closes( lines[at].TrimStart(), line[0], fence ) ) break;
			if ( indent > 0 ) lines[at] = Dedent( lines[at], indent );
			at++;
		}
		Emit( new SBMarkdownBlock { Kind = "code", Info = info.Substring( 0, length ), Level = depth, Text = string.Join( "\n", lines, start, at - start ) } );
		return at < end ? at + 1 : end;
	}

	int Indented( string[] lines, int at, int end, int depth )
	{
		var start = at;
		var stop = at;
		while ( at < end )
		{
			if ( !string.IsNullOrWhiteSpace( lines[at] ) )
			{
				if ( Indent( lines[at] ) < 4 ) break;
				stop = at + 1;
			}
			lines[at] = Dedent( lines[at], 4 );
			at++;
		}
		Emit( new SBMarkdownBlock { Kind = "code", Level = depth, Text = string.Join( "\n", lines, start, stop - start ) } );
		return at;
	}
}
