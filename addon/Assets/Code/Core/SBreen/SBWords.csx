/// <summary>Scalar text tools. Scan spans rather than splitting user text into unbounded collections.</summary>
public static class SBWords
{
	public static SBValue Call( string name, List<SBValue> args )
	{
		foreach ( var arg in args )
			if ( arg.Text.Length > SBVm.MaximumText ) throw new Exception( "Text exceeds 4096 characters." );
		var text = args[0].Text;
		switch ( name )
		{
			case "words.count": case "words.at": case "words.start": case "words.rest": case "words.replace":
				return Span( name, args, false );
			case "words.line_count": case "words.line": case "words.replace_line":
				return Span( name, args, true );
			case "words.normalize": return SBDataValue.Text( Normalize( text ) );
			case "words.longest_run": return Runs( text, 0 );
			case "words.limit_runs": return Runs( text, Size( args[1], 1, SBVm.MaximumText ) );
			case "words.caps_percent":
				var upper = 0;
				var lower = 0;
				foreach ( var c in text )
				{
					if ( char.IsUpper( c ) ) upper++;
					if ( char.IsLower( c ) ) lower++;
				}
				var letters = upper + lower;
				return SBDataValue.Int( letters == 0 ? 0 : (upper * 100 + letters / 2) / letters );
			case "words.wrap": return SBDataValue.Text( Reflow( text, Size( args[1], 1, SBVm.MaximumText ) ) );

			case "match.prefix": case "match.suffix": case "match.equal": case "match.find":
			case "match.count": case "match.word": case "match.redact": case "match.between":
				return Match( name, args );

			case "names.display":
				var display = Clip( Normalize( text ), 48, false );
				return SBDataValue.Text( display == "" ? "Player" : display );
			case "names.tag": case "names.untagged": case "names.initials":
				return SBDataValue.Text( Name( name, Normalize( text ) ) );
			case "names.key": return SBDataValue.Text( SuperuserNameSimilarity.Normalize( text ) );
			case "names.similar":
				var a = SuperuserNameSimilarity.Normalize( text );
				var b = SuperuserNameSimilarity.Normalize( args[1].Text );
				return SBDataValue.Bool( SuperuserNameSimilarity.Describe( a, b, true ) is not null );

			case "fmt.fixed": case "fmt.grouped": case "fmt.signed": case "fmt.percent":
				return SBDataValue.Text( DecimalText( name, args ) );
			case "fmt.compact": return SBDataValue.Text( Compact( Number( args[0] ), false ) );
			case "fmt.bytes": return SBDataValue.Text( Compact( Integer( args[0] ), true ) );
			case "fmt.ordinal":
				var position = Integer( args[0] );
				if ( position < 0 ) throw new Exception( "Expected a nonnegative position." );
				var last = position % 10;
				var teens = position % 100 >= 11 && position % 100 <= 13;
				var suffix = teens ? "th" : last == 1 ? "st" : last == 2 ? "nd" : last == 3 ? "rd" : "th";
				return SBDataValue.Text( SuperuserArgumentParser.Whole( position ) + suffix );
			case "fmt.plural":
				var count = Integer( args[0] );
				var prefix = SuperuserArgumentParser.Whole( count ) + " ";
				var noun = args[Math.Abs( count ) == 1 ? 1 : 2].Text;
				CheckLength( prefix.Length + noun.Length );
				return SBDataValue.Text( prefix + noun );
			case "fmt.template":
				var length = Template( args, null );
				var builder = new StringBuilder( length );
				Template( args, builder );
				return SBDataValue.Text( builder.ToString() );
			case "fmt.bar":
				var cells = Size( args[1], 1, 64 );
				var fill = (int)Math.Floor( Math.Clamp( Number( args[0] ), 0.0, 1.0 ) * cells + 0.5 );
				return SBDataValue.Text( new string( '#', fill ) + new string( '-', cells - fill ) );
			case "fmt.ellipsis": return SBDataValue.Text( Clip( text, Size( args[1], 0, SBVm.MaximumText ), true ) );
			case "fmt.align":
				var space = Math.Max( 0, Size( args[1], 0, SBVm.MaximumText ) - text.Length );
				var side = args[2].Text;
				if ( side != "left" && side != "center" && side != "right" ) throw new Exception( "Use left, center or right." );
				var before = side == "left" ? 0 : side == "right" ? space : space / 2;
				return SBDataValue.Text( new string( ' ', before ) + text + new string( ' ', space - before ) );
			case "fmt.chat_clip":
				var limit = Size( args[1], 0, SBChatText.MaxText );
				return SBDataValue.Text( Clip( Normalize( text ), limit, false ) );
		}
		throw new Exception( "Unknown text tool." );
	}

	static void CheckLength( int length )
	{
		if ( length > SBVm.MaximumText ) throw new Exception( "Text cannot exceed 4096 characters." );
	}

	static long Integer( SBValue value )
	{
		if ( value.Kind != "int" || !SuperuserArgumentParser.IsInteger( value.Text ) ) throw new Exception( "Expected an integer." );
		var number = SuperuserArgumentParser.ReadInteger( value.Text );
		if ( Math.Abs( number ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Integer out of range." );
		return number;
	}

	static int Size( SBValue value, int min, int max )
	{
		var size = Integer( value );
		if ( size < min || size > max ) throw new Exception( "Text size or precision out of range." );
		return (int)size;
	}

	static double Number( SBValue value )
	{
		if ( !SBChecker.Number( value.Kind ) || !SuperuserArgumentParser.IsNumber( value.Text ) ) throw new Exception( "Expected a number." );
		var number = SuperuserArgumentParser.ReadNumber( value.Text );
		if ( !double.IsFinite( number ) || Math.Abs( number ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Number out of range." );
		return number;
	}

	// A line can be empty, including after the final delimiter. A token never is.
	static SBValue Span( string name, List<SBValue> args, bool lines )
	{
		var text = args[0].Text;
		var counting = name == "words.count" || name == "words.line_count";
		var editing = name == "words.replace" || name == "words.replace_line";
		var wanted = counting ? -1L : Integer( args[1] );
		var count = 0;
		var at = 0;
		while ( at <= text.Length )
		{
			if ( !lines )
			{
				while ( at < text.Length && char.IsWhiteSpace( text[at] ) ) at++;
				if ( at == text.Length ) break;
			}
			var start = at;
			while ( at < text.Length && (lines ? text[at] != '\r' && text[at] != '\n' : !char.IsWhiteSpace( text[at] )) ) at++;
			if ( count == wanted )
			{
				if ( name == "words.start" ) return SBDataValue.Int( start );
				if ( name == "words.rest" ) return SBDataValue.Text( text.Substring( start ) );
				if ( !editing ) return SBDataValue.Text( text.Substring( start, at - start ) );
				var replacement = args[2].Text;
				CheckLength( text.Length - (at - start) + replacement.Length );
				return SBDataValue.Text( text.Substring( 0, start ) + replacement + text.Substring( at ) );
			}
			count++;
			if ( at == text.Length ) break;
			if ( lines && text[at] == '\r' && at + 1 < text.Length && text[at + 1] == '\n' ) at++;
			at++;
		}
		if ( counting ) return SBDataValue.Int( count );
		if ( name == "words.start" ) return SBDataValue.Int( -1 );
		return SBDataValue.Text( editing ? text : "" );
	}

	static string Reflow( string text, int width )
	{
		// Copy only when a separator changes. Every new separator replaces at least one space.
		StringBuilder output = null;
		var column = 0;
		var copied = 0;
		var end = 0;
		var at = 0;
		while ( at < text.Length )
		{
			while ( at < text.Length && char.IsWhiteSpace( text[at] ) ) at++;
			if ( at == text.Length ) break;
			var start = at;
			while ( at < text.Length && !char.IsWhiteSpace( text[at] ) ) at++;
			var size = at - start;
			var wrap = column + 1 + size > width;
			var separator = wrap ? '\n' : ' ';
			if ( end == 0 ? start != 0 : start - end != 1 || text[end] != separator )
			{
				output ??= new StringBuilder( text.Length );
				output.Append( text, copied, end - copied );
				if ( end > 0 ) output.Append( separator );
				copied = start;
			}
			column = end == 0 || wrap ? size : column + 1 + size;
			end = at;
		}
		if ( output is null ) return end == text.Length ? text : text.Substring( 0, end );
		output.Append( text, copied, end - copied );
		return output.ToString();
	}

	static string Normalize( string text )
	{
		// Preserve word boundaries when chat cleanup removes tabs and line breaks.
		var single = Reflow( text, SBVm.MaximumText );
		var clean = SBChatText.Clean( single, SBVm.MaximumText );
		return single.Length == clean.Length ? single : Reflow( clean, SBVm.MaximumText );
	}

	static SBValue Runs( string text, int limit )
	{
		var longest = 0;
		var run = 0;
		var previous = -1;
		var kept = 0;
		StringBuilder output = null;
		for ( var at = 0; at < text.Length; at++ )
		{
			var start = at;
			var code = (int)text[at];
			if ( at + 1 < text.Length && char.IsSurrogatePair( text[at], text[at + 1] ) )
				code = 65536 + (code - 55296) * 1024 + (text[++at] - 56320);
			run = previous == code ? run + 1 : 1;
			previous = code;
			longest = Math.Max( longest, run );
			if ( limit == 0 || run <= limit ) continue;
			output ??= new StringBuilder();
			output.Append( text, kept, start - kept );
			kept = at + 1;
		}
		if ( limit == 0 ) return SBDataValue.Int( longest );
		if ( output is null ) return SBDataValue.Text( text );
		output.Append( text, kept, text.Length - kept );
		return SBDataValue.Text( output.ToString() );
	}

	static bool Word( string text, int at )
	{
		if ( at < 0 || at >= text.Length ) return false;
		if ( at > 0 && char.IsSurrogatePair( text[at - 1], text[at] ) ) at--;
		return text[at] == '_' || char.IsLetterOrDigit( text, at );
	}

	static SBValue Match( string name, List<SBValue> args )
	{
		var text = args[0].Text;
		var part = args[1].Text;
		// A marker ending inside a pair must not leave an orphan in an excerpt or mask.
		if ( (name == "match.redact" || name == "match.between") && part.Length > 0
			&& (char.IsLowSurrogate( part[0] ) || char.IsHighSurrogate( part[part.Length - 1] )) )
			throw new Exception( "A search marker cannot split a surrogate pair." );
		var whole = name == "match.word" || name == "match.redact";
		var flag = name == "match.find" ? 3 : 2;
		var ignore = whole || (args.Count > flag && args[flag].Text == "true");
		var comparison = ignore ? System.StringComparison.OrdinalIgnoreCase : System.StringComparison.Ordinal;
		if ( name == "match.equal" ) return SBDataValue.Bool( string.Compare( text, part, System.StringComparison.OrdinalIgnoreCase ) == 0 );
		if ( name == "match.prefix" ) return SBDataValue.Bool( part != "" && text.StartsWith( part, comparison ) );
		if ( name == "match.suffix" ) return SBDataValue.Bool( part != "" && text.EndsWith( part, comparison ) );
		if ( name == "match.find" )
		{
			var from = Integer( args[2] );
			return SBDataValue.Int( part == "" || from < 0 || from >= text.Length ? -1 : text.IndexOf( part, (int)from, comparison ) );
		}
		if ( name == "match.between" )
		{
			var end = args[2].Text;
			if ( end.Length > 0 && char.IsLowSurrogate( end[0] ) ) throw new Exception( "A search marker cannot split a surrogate pair." );
			var open = part == "" || end == "" ? -1 : text.IndexOf( part, System.StringComparison.Ordinal );
			if ( open < 0 ) return SBDataValue.Text( "" );
			var first = open + part.Length;
			var close = text.IndexOf( end, first, System.StringComparison.Ordinal );
			return SBDataValue.Text( close < 0 ? "" : text.Substring( first, close - first ) );
		}
		if ( part.Length > 128 ) throw new Exception( "Search phrase exceeds 128 characters." );
		var count = 0;
		var copied = 0;
		StringBuilder output = null;
		var next = 0;
		while ( part.Length > 0 && next <= text.Length - part.Length )
		{
			var at = text.IndexOf( part, next, comparison );
			if ( at < 0 ) break;
			if ( whole && (Word( text, at - 1 ) || Word( text, at + part.Length )) ) { next = at + 1; continue; }
			if ( name == "match.word" ) return SBDataValue.Int( at );
			next = at + part.Length;
			count++;
			if ( !whole ) continue;
			output ??= new StringBuilder();
			output.Append( text, copied, at - copied );
			output.Append( '*', part.Length );
			copied = next;
		}
		if ( name == "match.word" ) return SBDataValue.Int( -1 );
		if ( name == "match.count" ) return SBDataValue.Int( count );
		if ( output is null ) return SBDataValue.Text( text );
		output.Append( text, copied, text.Length - copied );
		return SBDataValue.Text( output.ToString() );
	}

	static string Name( string name, string text )
	{
		var start = 0;
		if ( text.Length >= 3 && text[0] == '[' )
		{
			var end = 1;
			while ( end < text.Length && end <= 16 && (char.IsLetterOrDigit( text[end] ) || text[end] == '-' || text[end] == '_') ) end++;
			if ( end > 1 && end < text.Length && text[end] == ']' ) start = end + 1;
		}
		if ( name == "names.tag" ) return start == 0 ? "" : text.Substring( 1, start - 2 );
		if ( start < text.Length && text[start] == ' ' ) start++;
		if ( name == "names.untagged" ) return text.Substring( start );
		var initials = new StringBuilder();
		var inside = false;
		var count = 0;
		for ( var i = start; i < text.Length && count < 3; i++ )
		{
			var letter = char.IsLetterOrDigit( text, i );
			var pair = char.IsHighSurrogate( text[i] );
			if ( !inside && letter )
			{
				if ( pair ) initials.Append( text, i, 2 );
				else initials.Append( text[i] );
				count++;
			}
			inside = letter;
			if ( pair ) i++;
		}
		return initials.ToString().ToUpperInvariant();
	}

	static string Clip( string text, int width, bool ellipsis )
	{
		if ( text.Length <= width ) return text;
		if ( width == 0 ) return "";
		var end = ellipsis ? width - 1 : width;
		if ( end > 0 && char.IsHighSurrogate( text[end - 1] ) ) end--;
		while ( end > 0 && char.IsWhiteSpace( text[end - 1] ) ) end--;
		var cut = text.Substring( 0, end );
		return ellipsis ? cut + "…" : cut;
	}

	// Round the validated decimal digits directly: 1.005 should not fall below a tie
	// because of binary floating point. Keep the two parts separate even at 10^15.
	static string DecimalText( string name, List<SBValue> args )
	{
		var places = args.Count > 1 ? Size( args[1], 0, 6 ) : 0;
		var number = Number( args[0] );
		var percent = name == "fmt.percent";
		if ( percent && Math.Abs( number ) > SuperuserArgumentParser.MaximumMagnitude / 100 ) throw new Exception( "Percentage out of range." );
		var raw = args[0].Text;
		var digits = raw.Replace( ".", "" );
		var point = raw.IndexOf( '.' );
		if ( point < 0 ) point = digits.Length;
		if ( percent ) point += 2;
		var start = raw[0] == '-' || raw[0] == '+' ? 1 : 0;
		long whole = 0;
		for ( int i = start; i < point; i++ ) whole = whole * 10 + (i < digits.Length ? digits[i] - '0' : 0);
		var scale = 1;
		var fraction = 0;
		for ( int i = point; i < point + places; i++ )
		{
			scale *= 10;
			fraction = fraction * 10 + (i < digits.Length ? digits[i] - '0' : 0);
		}
		if ( point + places < digits.Length && digits[point + places] >= '5' ) fraction++;
		if ( fraction == scale ) { whole++; fraction = 0; }
		if ( whole > SuperuserArgumentParser.MaximumMagnitude || whole == SuperuserArgumentParser.MaximumMagnitude && fraction > 0 )
			throw new Exception( "Formatted number out of range." );
		var integer = SuperuserArgumentParser.Whole( whole );
		var result = new StringBuilder();
		if ( whole != 0 || fraction != 0 )
		{
			if ( number < 0 ) result.Append( '-' );
			else if ( name == "fmt.signed" ) result.Append( '+' );
		}
		for ( int i = 0; i < integer.Length; i++ )
		{
			if ( name == "fmt.grouped" && i > 0 && (integer.Length - i) % 3 == 0 ) result.Append( ',' );
			result.Append( integer[i] );
		}
		if ( places > 0 ) result.Append( '.' ).Append( SuperuserArgumentParser.Whole( fraction ).PadLeft( places, '0' ) );
		if ( percent ) result.Append( '%' );
		return result.ToString();
	}

	static string Compact( double number, bool bytes )
	{
		if ( bytes && number < 0 ) throw new Exception( "Expected a nonnegative byte count." );
		var unit = bytes ? 1024 : 1000;
		var amount = Math.Abs( number );
		var index = 0;
		while ( amount >= unit && index < (bytes ? 4 : 5) ) { amount /= unit; index++; }
		var tenths = (int)Math.Floor( amount * 10 + 0.5 );
		if ( tenths == unit * 10 ) { tenths = 10; index++; }
		var result = (number < 0 && tenths > 0 ? "-" : "") + SuperuserArgumentParser.Format( tenths / 10.0 );
		if ( bytes ) return index == 0 ? result + " B" : result + " " + " KMGT"[index] + "iB";
		return index == 0 ? result : result + " KMBTQ"[index];
	}

	// The first pass checks the full expansion before allocating; inserted text is never scanned.
	static int Template( List<SBValue> args, StringBuilder output )
	{
		var pattern = args[0].Text;
		var size = 0;
		for ( var i = 0; i < pattern.Length; i++ )
		{
			var c = pattern[i];
			if ( c == '{' || c == '}' )
			{
				if ( i + 1 < pattern.Length && pattern[i + 1] == c ) i++;
				else
				{
					if ( c != '{' || i + 2 >= pattern.Length || pattern[i + 2] != '}' || pattern[i + 1] < '0' || pattern[i + 1] > '3' )
						throw new Exception( "Use {0} to {3}, {{ or }} in templates." );
					var slot = 1 + (pattern[i + 1] - '0');
					if ( slot >= args.Count ) throw new Exception( "Missing template value." );
					var value = args[slot].Text;
					size += value.Length;
					CheckLength( size );
					if ( output is not null ) output.Append( value );
					i += 2;
					continue;
				}
			}
			size++;
			if ( output is not null ) output.Append( c );
		}
		CheckLength( size );
		return size;
	}
}
