/// <summary>Human-facing text wrapping, indentation, layout and list presentation.</summary>
public static class SBChatToolsWrap
{
	public static SBValue Call( string name, List<SBValue> args )
	{
		var text = args[0].Text;
		switch ( name )
		{
			case "wrap.lines":
				var lineW = SBChatTools.Range( args[1], 1, 256 );
				var maxLines = args.Count > 2 ? SBChatTools.Range( args[2], 1, SBVm.MaximumItems ) : SBVm.MaximumItems;
				return SBDataValue.Text( Lines( text, lineW, maxLines ) );
			case "wrap.paragraph":
				var paraW = SBChatTools.Range( args[1], 1, 256 );
				var paraIndent = args.Count > 2 ? SBChatTools.Range( args[2], 0, 16 ) : 0;
				return SBDataValue.Text( Paragraph( text, paraW, paraIndent ) );
			case "wrap.hanging":
				return SBDataValue.Text( Hanging( text, args[1].Text, SBChatTools.Range( args[2], 1, 256 ) ) );
			case "wrap.bullet_list":
				var marker = args.Count > 2 ? args[2].Text : "- ";
				return SBDataValue.Text( BulletList( SBDatasets.Fields( text ), SBChatTools.Range( args[1], 1, 256 ), marker ) );
			case "wrap.numbered_list":
				var start = args.Count > 2 ? SBChatTools.Range( args[2], 0, 9999 ) : 1;
				return SBDataValue.Text( NumberedList( SBDatasets.Fields( text ), SBChatTools.Range( args[1], 1, 256 ), start ) );
			case "wrap.box":
				var boxW = SBChatTools.Range( args[1], 8, 128 );
				var title = args.Count > 2 ? args[2].Text : "";
				return SBDataValue.Text( Box( text, boxW, title ) );
			case "wrap.rule":
				var ruleW = SBChatTools.Range( args[0], 1, 256 );
				var label = args.Count > 1 ? args[1].Text : "";
				var ruleFill = args.Count > 2 ? args[2].Text : "-";
				return SBDataValue.Text( Rule( ruleW, label, ruleFill ) );
			case "wrap.key_value":
				var kvW = SBChatTools.Range( args[2], 4, 256 );
				var kvFill = args.Count > 3 ? args[3].Text : ".";
				return SBDataValue.Text( KeyValue( text, args[1].Text, kvW, kvFill ) );
			case "wrap.columns":
				var colW = SBChatTools.Range( args[2], 10, 256 );
				var gap = args.Count > 3 ? SBChatTools.Range( args[3], 1, 8 ) : 2;
				return SBDataValue.Text( Columns( text, args[1].Text, colW, gap ) );
			case "wrap.table_row":
				return SBDataValue.Text( TableRow( SBDatasets.Fields( text ), SBDatasets.Fields( args[1].Text ) ) );
			case "wrap.indent":
				return SBDataValue.Text( Indent( text, SBChatTools.Range( args[1], 0, 32 ) ) );
			case "wrap.dedent":
				return SBDataValue.Text( Dedent( text ) );
			case "wrap.center_lines":
				return SBDataValue.Text( CenterLines( text, SBChatTools.Range( args[1], 1, 256 ) ) );
			case "wrap.join_human":
				var conj = args.Count > 1 ? args[1].Text : "and";
				return SBDataValue.Text( JoinHuman( SBDatasets.Fields( text ), conj ) );
			case "wrap.truncate_middle":
				var truncW = SBChatTools.Range( args[1], 0, SBVm.MaximumText );
				var truncMarker = args.Count > 2 ? args[2].Text : "…";
				return SBDataValue.Text( TruncateMiddle( text, truncW, truncMarker ) );
		}
		throw new Exception( "Unknown wrapping tool." );
	}

	static string NormalizeBreaks( string text ) => text.Replace( "\r\n", "\n" ).Replace( '\r', '\n' );

	static char SingleFill( string fill )
	{
		if ( fill.Length != 1 || char.IsControl( fill[0] ) || char.IsSurrogate( fill[0] ) )
			throw new Exception( "Fill must be a single printable character." );
		return fill[0];
	}

	static string RequireInlineMarker( string marker, int min, int max )
	{
		if ( marker.Length < min || marker.Length > max || !SBDatasets.ValidText( marker ) )
			throw new Exception( "Marker must be " + min + " to " + max + " valid characters." );
		foreach ( var c in marker )
			if ( char.IsControl( c ) ) throw new Exception( "Marker cannot contain control characters." );
		return marker;
	}

	static string ClipWithEllipsis( string text, int width )
	{
		if ( text.Length <= width ) return text;
		if ( width <= 1 ) return text.Length == 0 ? "" : "…";
		var cut = SBChatTools.ClipSafe( text, width - 1 ).TrimEnd();
		return cut + "…";
	}

	static List<string> WrapText( string text, int width, int limit, bool ellipsisOnTruncate )
	{
		var lines = new List<string>();
		var normalized = NormalizeBreaks( text );
		if ( normalized == "" ) return lines;
		var truncated = false;
		var pos = 0;
		while ( pos <= normalized.Length )
		{
			var nl = normalized.IndexOf( '\n', pos );
			var paraEnd = nl < 0 ? normalized.Length : nl;
			if ( pos == paraEnd )
			{
				if ( lines.Count >= limit ) { truncated = true; break; }
				lines.Add( "" );
			}
			else
			{
				var at = pos;
				var current = new StringBuilder();
				var hadWord = false;
				while ( at < paraEnd )
				{
					while ( at < paraEnd && (normalized[at] == ' ' || normalized[at] == '\t') ) at++;
					if ( at == paraEnd ) break;
					hadWord = true;
					var start = at;
					while ( at < paraEnd && normalized[at] != ' ' && normalized[at] != '\t' ) at++;
					var wordLen = at - start;
					if ( current.Length > 0 && current.Length + 1 + wordLen > width )
					{
						if ( lines.Count >= limit ) { truncated = true; break; }
						lines.Add( current.ToString() );
						current.Clear();
					}
					if ( wordLen > width )
					{
						if ( current.Length > 0 )
						{
							if ( lines.Count >= limit ) { truncated = true; break; }
							lines.Add( current.ToString() );
							current.Clear();
						}
						var wPos = start;
						while ( wPos < at )
						{
							var take = Math.Min( width, at - wPos );
							if ( wPos + take < at && char.IsHighSurrogate( normalized[wPos + take - 1] ) ) take--;
							if ( take == 0 ) throw new Exception( "Width too small for surrogate pair." );
							if ( wPos + take < at )
							{
								if ( lines.Count >= limit ) { truncated = true; break; }
								lines.Add( normalized.Substring( wPos, take ) );
							}
							else current.Append( normalized, wPos, take );
							wPos += take;
						}
						if ( truncated ) break;
						continue;
					}
					if ( current.Length > 0 ) current.Append( ' ' );
					current.Append( normalized, start, wordLen );
				}
				if ( truncated ) break;
				if ( !hadWord || current.Length > 0 )
				{
					if ( lines.Count >= limit ) { truncated = true; break; }
					lines.Add( current.ToString() );
				}
			}
			if ( nl < 0 ) break;
			pos = nl + 1;
		}
		if ( truncated && ellipsisOnTruncate && lines.Count > 0 )
		{
			var last = lines[lines.Count - 1];
			lines[lines.Count - 1] = last.Length + 1 <= width ? last + "…" : ClipWithEllipsis( last, width );
		}
		return lines;
	}

	static string Lines( string text, int width, int maxLines )
	{
		var wrapped = WrapText( text, width, maxLines, true );
		return SBDatasets.Pack( wrapped );
	}

	static string JoinLinesChecked( List<string> lines, string indent )
	{
		var total = 0;
		for ( var i = 0; i < lines.Count; i++ )
		{
			if ( i > 0 ) total++;
			if ( lines[i] != "" ) total += indent.Length + lines[i].Length;
			SBChatTools.CheckLength( total );
		}
		var output = new StringBuilder( total );
		for ( var i = 0; i < lines.Count; i++ )
		{
			if ( i > 0 ) output.Append( '\n' );
			if ( lines[i] != "" ) output.Append( indent ).Append( lines[i] );
		}
		return output.ToString();
	}

	static string Paragraph( string text, int width, int indent )
	{
		var wrapped = WrapText( text, width, SBVm.MaximumText, false );
		return JoinLinesChecked( wrapped, indent > 0 ? new string( ' ', indent ) : "" );
	}

	static string Hanging( string prefix, string text, int width )
	{
		RequireInlineMarker( prefix, 1, 64 );
		if ( width <= prefix.Length ) throw new Exception( "Width must exceed prefix length." );
		var wrapped = WrapText( text, width - prefix.Length, SBVm.MaximumText, false );
		if ( wrapped.Count == 0 )
		{
			SBChatTools.CheckLength( prefix.Length );
			return prefix;
		}
		var pad = new string( ' ', prefix.Length );
		var total = prefix.Length + wrapped[0].Length;
		for ( var i = 1; i < wrapped.Count; i++ ) total += 1 + pad.Length + wrapped[i].Length;
		SBChatTools.CheckLength( total );
		var output = new StringBuilder( total );
		output.Append( prefix ).Append( wrapped[0] );
		for ( var i = 1; i < wrapped.Count; i++ ) output.Append( '\n' ).Append( pad ).Append( wrapped[i] );
		return output.ToString();
	}

	static string BulletList( List<string> items, int width, string marker )
	{
		RequireInlineMarker( marker, 1, 8 );
		if ( items.Count == 0 ) return "";
		if ( width <= marker.Length ) throw new Exception( "Width must exceed marker length." );
		var output = new StringBuilder();
		for ( var i = 0; i < items.Count; i++ )
		{
			var block = Hanging( marker, items[i], width );
			var needed = (i > 0 ? 1 : 0) + block.Length;
			SBChatTools.CheckLength( output.Length + needed );
			if ( i > 0 ) output.Append( '\n' );
			output.Append( block );
		}
		return output.ToString();
	}

	static string NumberedList( List<string> items, int width, int start )
	{
		if ( items.Count == 0 ) return "";
		var maxNum = start + items.Count - 1;
		var digits = SuperuserArgumentParser.Whole( maxNum ).Length;
		var prefixLen = digits + 2;
		if ( width <= prefixLen ) throw new Exception( "Width must exceed number prefix length." );
		var output = new StringBuilder();
		for ( var i = 0; i < items.Count; i++ )
		{
			var prefix = SuperuserArgumentParser.Whole( start + i ).PadLeft( digits, ' ' ) + ". ";
			var block = Hanging( prefix, items[i], width );
			var needed = (i > 0 ? 1 : 0) + block.Length;
			SBChatTools.CheckLength( output.Length + needed );
			if ( i > 0 ) output.Append( '\n' );
			output.Append( block );
		}
		return output.ToString();
	}

	static string Box( string text, int width, string title )
	{
		var inner = width - 4;
		var cleanTitle = SBChatText.Clean( title, width - 6 ).Trim();
		var top = cleanTitle == ""
			? "+" + new string( '-', width - 2 ) + "+"
			: "+- " + cleanTitle + " " + new string( '-', width - 5 - cleanTitle.Length ) + "+";
		var bottom = "+" + new string( '-', width - 2 ) + "+";
		var wrapped = WrapText( text, inner, SBVm.MaximumText, false );
		if ( wrapped.Count == 0 ) wrapped.Add( "" );
		var total = top.Length + 1 + bottom.Length + wrapped.Count * (width + 1);
		SBChatTools.CheckLength( total );
		var output = new StringBuilder( total );
		output.Append( top );
		foreach ( var line in wrapped )
			output.Append( "\n| " ).Append( line ).Append( ' ', inner - line.Length ).Append( " |" );
		output.Append( '\n' ).Append( bottom );
		return output.ToString();
	}

	static string Rule( int width, string label, string fill )
	{
		var ch = SingleFill( fill );
		var clean = SBChatText.Clean( label, width ).Trim();
		if ( clean == "" ) return new string( ch, width );
		if ( clean.Length >= width ) return SBChatTools.ClipSafe( clean, width );
		if ( clean.Length + 1 == width ) return clean + ch;
		if ( clean.Length + 2 == width ) return ch + clean + ch;
		var mid = " " + clean + " ";
		var rem = width - mid.Length;
		var left = rem / 2;
		return new string( ch, left ) + mid + new string( ch, rem - left );
	}

	static string KeyValue( string key, string value, int width, string fill )
	{
		var ch = SingleFill( fill );
		var k = SBChatText.Clean( key, width ).Trim();
		var v = SBChatText.Clean( value, width ).Trim();
		if ( v.Length >= width ) return SBChatTools.ClipSafe( v, width );
		if ( k.Length + 1 + v.Length > width ) k = SBChatTools.ClipSafe( k, Math.Max( 0, width - 1 - v.Length ) ).TrimEnd();
		var gap = width - k.Length - v.Length;
		if ( gap >= 3 && k.Length > 0 && v.Length > 0 ) return k + " " + new string( ch, gap - 2 ) + " " + v;
		return k + new string( ' ', gap ) + v;
	}

	static string Columns( string left, string right, int width, int gap )
	{
		if ( width - gap < 2 ) throw new Exception( "Width too small for column gap." );
		var leftW = (width - gap) / 2;
		var rightW = (width - gap) - leftW;
		var leftLines = WrapText( left, leftW, SBVm.MaximumItems + 1, false );
		var rightLines = WrapText( right, rightW, SBVm.MaximumItems + 1, false );
		if ( leftLines.Count > SBVm.MaximumItems || rightLines.Count > SBVm.MaximumItems )
			throw new Exception( "Column text exceeds 32 rows." );
		var rows = Math.Max( leftLines.Count, rightLines.Count );
		if ( rows == 0 ) return "";
		SBChatTools.CheckLength( rows * (width + 1) );
		var output = new StringBuilder( rows * (width + 1) );
		var spacer = new string( ' ', gap );
		for ( var i = 0; i < rows; i++ )
		{
			if ( i > 0 ) output.Append( '\n' );
			var l = i < leftLines.Count ? leftLines[i] : "";
			var r = i < rightLines.Count ? rightLines[i] : "";
			output.Append( l ).Append( ' ', leftW - l.Length ).Append( spacer ).Append( r );
		}
		return output.ToString();
	}

	static string TableRow( List<string> cells, List<string> widths )
	{
		if ( cells.Count == 0 || cells.Count > 16 || cells.Count != widths.Count )
			throw new Exception( "Supply 1 to 16 cells matching the column widths count." );
		var parsed = new int[widths.Count];
		var total = (cells.Count - 1) * 3;
		for ( var i = 0; i < widths.Count; i++ )
		{
			if ( !SuperuserArgumentParser.IsInteger( widths[i] ) ) throw new Exception( "Column width must be an integer." );
			var w = SuperuserArgumentParser.ReadInteger( widths[i] );
			if ( w == 0 || Math.Abs( w ) > 64 ) throw new Exception( "Column width magnitude must be 1 to 64." );
			parsed[i] = (int)w;
			total += Math.Abs( parsed[i] );
		}
		SBChatTools.CheckLength( total );
		var output = new StringBuilder( total );
		for ( var i = 0; i < cells.Count; i++ )
		{
			if ( i > 0 ) output.Append( " | " );
			var right = parsed[i] < 0;
			var w = Math.Abs( parsed[i] );
			var cell = SBChatText.Clean( cells[i].Replace( '\t', ' ' ), 128 );
			if ( cell.Length > w ) cell = ClipWithEllipsis( cell, w );
			var pad = Math.Max( 0, w - cell.Length );
			if ( right ) output.Append( ' ', pad ).Append( cell );
			else output.Append( cell ).Append( ' ', pad );
		}
		return output.ToString();
	}

	static string Indent( string text, int spaces )
	{
		var normalized = NormalizeBreaks( text );
		if ( normalized == "" || spaces == 0 ) return normalized;
		var prefix = new string( ' ', spaces );
		var lines = normalized.Split( '\n' );
		var total = Math.Max( 0, lines.Length - 1 );
		foreach ( var line in lines )
		{
			total += line.Length + (line == "" ? 0 : spaces);
			SBChatTools.CheckLength( total );
		}
		var output = new StringBuilder( total );
		for ( var i = 0; i < lines.Length; i++ )
		{
			if ( i > 0 ) output.Append( '\n' );
			if ( lines[i] != "" ) output.Append( prefix ).Append( lines[i] );
		}
		return output.ToString();
	}

	static string Dedent( string text )
	{
		var normalized = NormalizeBreaks( text );
		if ( normalized == "" ) return "";
		var lines = normalized.Split( '\n' );
		string common = null;
		for ( var i = 0; i < lines.Length; i++ )
		{
			var line = lines[i];
			var ws = 0;
			while ( ws < line.Length && (line[ws] == ' ' || line[ws] == '\t') ) ws++;
			if ( ws == line.Length ) { lines[i] = ""; continue; }
			if ( common is null ) common = line.Substring( 0, ws );
			else
			{
				var shared = 0;
				var limit = Math.Min( common.Length, ws );
				while ( shared < limit && common[shared] == line[shared] ) shared++;
				if ( shared < common.Length ) common = common.Substring( 0, shared );
			}
		}
		var drop = common is null ? 0 : common.Length;
		var output = new StringBuilder( normalized.Length );
		for ( var i = 0; i < lines.Length; i++ )
		{
			if ( i > 0 ) output.Append( '\n' );
			if ( lines[i] != "" ) output.Append( lines[i], drop, lines[i].Length - drop );
		}
		return output.ToString();
	}

	static string CenterLines( string text, int width )
	{
		var wrapped = WrapText( text, width, SBVm.MaximumText, false );
		if ( wrapped.Count == 0 ) return "";
		var total = Math.Max( 0, wrapped.Count - 1 );
		foreach ( var line in wrapped )
		{
			total += line == "" ? 0 : (width - line.Length) / 2 + line.Length;
			SBChatTools.CheckLength( total );
		}
		var output = new StringBuilder( total );
		for ( var i = 0; i < wrapped.Count; i++ )
		{
			if ( i > 0 ) output.Append( '\n' );
			var line = wrapped[i];
			if ( line != "" ) output.Append( ' ', (width - line.Length) / 2 ).Append( line );
		}
		return output.ToString();
	}

	static string JoinHuman( List<string> items, string conjunction )
	{
		var conj = RequireInlineMarker( conjunction.Trim(), 1, 16 );
		if ( items.Count == 0 ) return "";
		if ( items.Count == 1 ) return items[0];
		if ( items.Count == 2 )
		{
			SBChatTools.CheckLength( items[0].Length + 2 + conj.Length + items[1].Length );
			return items[0] + " " + conj + " " + items[1];
		}
		var total = conj.Length + 3 + (items.Count - 1) * 2;
		foreach ( var item in items )
		{
			total += item.Length;
			SBChatTools.CheckLength( total );
		}
		var output = new StringBuilder( total );
		for ( var i = 0; i < items.Count; i++ )
		{
			if ( i > 0 ) output.Append( i == items.Count - 1 ? ", " + conj + " " : ", " );
			output.Append( items[i] );
		}
		return output.ToString();
	}

	static string TruncateMiddle( string text, int width, string marker )
	{
		RequireInlineMarker( marker, 1, 16 );
		if ( text.Length <= width ) return text;
		if ( width == 0 ) return "";
		if ( width <= marker.Length ) return SBChatTools.ClipSafe( marker, width );
		var avail = width - marker.Length;
		var head = (avail + 1) / 2;
		var tail = avail - head;
		if ( head > 0 && char.IsHighSurrogate( text[head - 1] ) ) head--;
		var tailStart = text.Length - tail;
		if ( tail > 0 && char.IsLowSurrogate( text[tailStart] ) ) tailStart++;
		return text.Substring( 0, head ) + marker + text.Substring( tailStart );
	}
}
