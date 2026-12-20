/// <summary>Literal text operations with the same value limits and decimal grammar as the VM.</summary>
public static class SBDataText
{
	public static SBValue Call( string name, List<SBValue> args )
	{
		var value = args[0].Text;
		switch ( name )
		{
			case "text.hash": return SBDataValue.Text( SBRegistryWire.Hash( new SuperuserRemoteText(), value ) );
			case "text.lower": return SBDataValue.Text( value.ToLowerInvariant() );
			case "text.upper": return SBDataValue.Text( value.ToUpperInvariant() );
			case "text.trim": return SBDataValue.Text( value.Trim() );
			case "text.length": return SBDataValue.Int( value.Length );
			case "text.code":
			case "text.is":
				var index = SuperuserArgumentParser.ReadInteger( args[1].Text );
				var valid = index >= 0 && index < value.Length;
				if ( name == "text.code" ) return SBDataValue.Int( valid ? (int)value[(int)index] : -1 );
				return SBDataValue.Bool( valid && Is( value[(int)index], args[2].Text ) );
			case "text.pack":
			case "text.parts":
			case "text.part": return Row( name, value, args );
			case "text.slice": return SBDataValue.Text( Slice( value, SuperuserArgumentParser.ReadInteger( args[1].Text ), SuperuserArgumentParser.ReadInteger( args[2].Text ) ) );
			case "text.contains": return SBDataValue.Bool( value.Contains( args[1].Text ) );
			case "text.index": return SBDataValue.Int( value.IndexOf( args[1].Text, System.StringComparison.Ordinal ) );
			case "text.lastIndex": return SBDataValue.Int( value.LastIndexOf( args[1].Text, System.StringComparison.Ordinal ) );
			case "text.compare": return SBDataValue.Int( Math.Sign( string.CompareOrdinal( value, args[1].Text ) ) );
			case "text.replace": return SBDataValue.Text( Replace( value, args[1].Text, args[2].Text ) );
			case "text.duration": return SBDataValue.Text( SuperuserDuration.Span( (long)SuperuserArgumentParser.ReadNumber( value ) ) );
			case "text.seconds":
				var duration = SuperuserDuration.Parse( value );
				return SBDataValue.Int( duration is null || duration.Seconds > SuperuserArgumentParser.MaximumMagnitude ? -1L : duration.Seconds );
			case "text.number":
				if ( SuperuserArgumentParser.IsNumber( value ) )
				{
					var number = SuperuserArgumentParser.ReadNumber( value );
					if ( Math.Abs( number ) <= SuperuserArgumentParser.MaximumMagnitude ) return SBDataValue.Number( number );
				}
				return args.Count > 1 ? args[1] : SBDataValue.Number( 0 );
			case "text.integer":
				if ( SuperuserArgumentParser.IsInteger( value ) )
				{
					var integer = SuperuserArgumentParser.ReadInteger( value );
					if ( Math.Abs( integer ) <= SuperuserArgumentParser.MaximumMagnitude ) return SBDataValue.Int( integer );
				}
				return args.Count > 1 ? args[1] : SBDataValue.Int( 0 );
			case "text.string": return args[0].Kind == "string" ? args[0] : SBDataValue.Text( value );
			case "text.locale": return SBDataValue.Text( SuperuserLocale.Normalize( value ) );
			case "text.languageName": return SBDataValue.Text( SuperuserLocale.NativeName( value ) );
			case "text.validKey": return SBDataValue.Bool( value.Length <= 48 && SuperuserKey.IsValid( value ) );
		}
		throw new Exception( "Unknown text operation." );
	}

	static bool Is( char c, string kind )
	{
		if ( kind == "upper" ) return char.IsUpper( c );
		if ( kind == "lower" ) return char.IsLower( c );
		if ( kind == "space" ) return char.IsWhiteSpace( c );
		if ( kind == "control" ) return char.IsControl( c );
		if ( kind == "highSurrogate" ) return char.IsHighSurrogate( c );
		if ( kind == "lowSurrogate" ) return char.IsLowSurrogate( c );
		throw new Exception( "Unknown character class." );
	}

	// Validate external rows completely. Chained packs already know their prefix is
	// valid; rescanning that prefix on every append makes a sample quadratic.
	static SBValue Row( string name, string row, List<SBValue> args )
	{
		var index = name == "text.part" ? SuperuserArgumentParser.ReadInteger( args[1].Text ) : -1L;
		var start = 0;
		var length = 0;
		var count = args[0].PackedCount;
		if ( name == "text.part" || count < 0 ) count = 0;
		var cursor = count > 0 ? row.Length : 0;
		while ( cursor < row.Length )
		{
			var first = cursor;
			var size = 0;
			while ( cursor < row.Length && row[cursor] >= '0' && row[cursor] <= '9' && size <= SBVm.MaximumText )
			{
				size = size * 10 + (row[cursor] - '0');
				cursor++;
			}
			if ( count >= SBVm.MaximumItems || cursor == first || cursor - first > 4 || cursor >= row.Length || row[cursor] != ':'
				|| cursor + size + 1 >= row.Length || row[cursor + size + 1] != ';' )
			{
				count = -1;
				break;
			}
			if ( count == index ) { start = cursor + 1; length = size; }
			cursor += size + 2;
			count++;
		}
		if ( name == "text.parts" ) return SBDataValue.Int( count );
		if ( name == "text.part" ) return SBDataValue.Text( count < 0 || length == 0 ? "" : row.Substring( start, length ) );
		if ( count < 0 || count >= SBVm.MaximumItems ) throw new Exception( "Invalid or full packed row." );
		var text = args[1].Text;
		var prefix = SuperuserArgumentParser.Whole( text.Length );
		if ( row.Length + prefix.Length + text.Length + 2 > SBVm.MaximumText ) throw new Exception( "Packed row exceeds the text limit." );
		return new SBValue( "string", row + prefix + ":" + text + ";" ) { PackedCount = count + 1 };
	}

	static string Slice( string text, long start, long length )
	{
		if ( start < 0 || start >= text.Length || length <= 0 ) return "";
		var first = (int)start;
		var end = first + (int)Math.Min( length, text.Length - first );
		if ( char.IsLowSurrogate( text[first] ) ) first++;
		if ( char.IsHighSurrogate( text[end - 1] ) ) end--;
		return end <= first ? "" : text.Substring( first, end - first );
	}

	static string Replace( string text, string find, string replacement )
	{
		if ( find == "" || find == replacement || text.Length < find.Length ) return text;
		// Check expansion before allocating. Non-overlapping ordinal matches are exactly those string.Replace uses.
		var growth = replacement.Length - find.Length;
		if ( growth > 0 && growth * (text.Length / find.Length) > SBVm.MaximumText - text.Length )
		{
			var room = SBVm.MaximumText - text.Length;
			var next = 0;
			while ( next <= text.Length - find.Length )
			{
				var match = text.IndexOf( find, next, System.StringComparison.Ordinal );
				if ( match < 0 ) break;
				room -= growth;
				if ( room < 0 ) throw new Exception( "A replacement cannot exceed 4096 characters." );
				next = match + find.Length;
			}
		}
		var result = text.Replace( find, replacement );
		if ( result != text && SBLexer.HasIdentity( result ) && !SBLexer.HasIdentity( text ) && !SBLexer.HasIdentity( replacement ) )
			throw new Exception( "Constructed Steam IDs are not permitted." );
		return result;
	}
}
