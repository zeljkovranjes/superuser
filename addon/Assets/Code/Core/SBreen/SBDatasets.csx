/// <summary>Pure scalar codecs. Packed fields are compatible with text.pack; no parsed state survives a call.</summary>
public static class SBDatasets
{
	public static SBValue Call( string name, List<SBValue> args )
	{
		foreach ( var arg in args )
		{
			if ( !SBChecker.Matches( "scalar", arg.Kind ) ) throw new Exception( "Dataset values must be scalars." );
			if ( !ValidText( arg.Text ) )
			{
				if ( name == "json.valid" || name == "dict.valid" || name == "csv.valid" ) return SBDataValue.Bool( false );
				throw new Exception( "Expected well-formed Unicode within 4096 characters." );
			}
		}
		if ( name.StartsWith( "list." ) ) return Packed( name, args );
		if ( name.StartsWith( "json." ) ) return SBDatasetJson.Call( name, args );
		if ( name.StartsWith( "dict." ) ) return SBDatasetDict.Call( name, args );
		if ( name.StartsWith( "csv." ) ) return SBDatasetCsv.Call( name, args );
		throw new Exception( "Unknown dataset operation." );
	}

	public static bool ValidText( string value )
	{
		if ( value.Length > SBVm.MaximumText ) return false;
		for ( var i = 0; i < value.Length; i++ )
		{
			if ( char.IsLowSurrogate( value[i] ) ) return false;
			if ( char.IsHighSurrogate( value[i] ) && (++i >= value.Length || !char.IsLowSurrogate( value[i] )) ) return false;
		}
		return true;
	}

	public static int Index( SBValue arg, int count )
	{
		if ( arg.Kind != "int" || !SuperuserArgumentParser.IsInteger( arg.Text ) ) throw new Exception( "Expected an integer index." );
		var index = SuperuserArgumentParser.ReadInteger( arg.Text );
		if ( index < 0 || index >= count ) throw new Exception( "Dataset index out of range." );
		return (int)index;
	}

	public static double DecimalValue( string text )
	{
		if ( !SuperuserArgumentParser.IsNumber( text ) ) throw new Exception( "Expected a plain decimal." );
		var n = SuperuserArgumentParser.ReadNumber( text );
		if ( !double.IsFinite( n ) || Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Number out of range." );
		return n;
	}

	public static void CheckSize( int size )
	{
		if ( size > SBVm.MaximumText ) throw new Exception( "Dataset exceeds 4096 characters." );
	}

	public static void CheckCount( int count )
	{
		if ( count > SBVm.MaximumItems ) throw new Exception( "Dataset exceeds 32 items." );
	}

	// Parse the entire row before using any field. An empty row is a valid zero-item list.
	public static List<string> Unpack( string row, int maximumField )
	{
		if ( !ValidText( row ) ) return null;
		var fields = new List<string>();
		var at = 0;
		while ( at < row.Length )
		{
			var first = at;
			var size = 0;
			while ( at < row.Length && row[at] >= '0' && row[at] <= '9' && at - first < 4 ) size = size * 10 + (row[at++] - '0');
			if ( at == first || fields.Count == SBVm.MaximumItems || size > maximumField || at + size + 1 >= row.Length
				|| row[at] != ':' || row[at + size + 1] != ';' ) return null;
			fields.Add( row.Substring( at + 1, size ) );
			at += size + 2;
		}
		return fields;
	}

	public static List<string> Fields( string row )
	{
		var fields = Unpack( row, SBVm.MaximumText );
		if ( fields is null ) throw new Exception( "Invalid packed list." );
		return fields;
	}

	public static string Pack( List<string> fields )
	{
		CheckCount( fields.Count );
		var size = 0;
		foreach ( var field in fields )
		{
			var n = field.Length;
			size += n + (n < 10 ? 3 : n < 100 ? 4 : n < 1000 ? 5 : 6);
			CheckSize( size );
		}
		var row = new StringBuilder();
		foreach ( var field in fields ) row.Append( SuperuserArgumentParser.Whole( field.Length ) ).Append( ':' ).Append( field ).Append( ';' );
		return row.ToString();
	}

	static string Split( string text, string separator )
	{
		if ( separator.Length != 1 ) throw new Exception( "Use a single UTF-16 delimiter." );
		var values = new List<string>();
		var start = 0;
		for ( var i = 0; i <= text.Length; i++ )
		{
			if ( i != text.Length && text[i] != separator[0] ) continue;
			CheckCount( values.Count + 1 );
			values.Add( text.Substring( start, i - start ) );
			start = i + 1;
		}
		return Pack( values );
	}

	static List<string> Set( string name, List<string> left, List<string> right )
	{
		var result = new List<string>();
		var seen = new HashSet<string>();
		var filter = name == "list.intersection" || name == "list.difference";
		if ( filter ) foreach ( var item in right ) seen.Add( item );
		foreach ( var item in left )
		{
			if ( name == "list.intersection" ? seen.Remove( item ) : seen.Add( item ) ) result.Add( item );
		}
		if ( name == "list.union" ) foreach ( var item in right )
		{
			if ( !seen.Add( item ) ) continue;
			CheckCount( result.Count + 1 );
			result.Add( item );
		}
		return result;
	}

	static SBValue Packed( string name, List<SBValue> args )
	{
		if ( name == "list.split" ) return SBDataValue.Text( Split( args[0].Text, args[1].Text ) );
		var values = Fields( args[0].Text );
		switch ( name )
		{
			case "list.index": return SBDataValue.Int( values.IndexOf( args[1].Text ) );
			case "list.occurrences":
				var hits = 0;
				foreach ( var value in values ) if ( value == args[1].Text ) hits++;
				return SBDataValue.Int( hits );
			case "list.set": values[Index( args[1], values.Count )] = args[2].Text; break;
			case "list.insert":
				CheckCount( values.Count + 1 );
				values.Insert( Index( args[1], values.Count + 1 ), args[2].Text );
				break;
			case "list.remove": values.RemoveAt( Index( args[1], values.Count ) ); break;
			case "list.slice":
				var start = Index( args[1], values.Count + 1 );
				var length = Index( args[2], values.Count - start + 1 );
				values.RemoveRange( start + length, values.Count - start - length );
				values.RemoveRange( 0, start );
				break;
			case "list.concat":
				var tail = Fields( args[1].Text );
				CheckCount( values.Count + tail.Count );
				values.AddRange( tail );
				break;
			case "list.reverse": values.Reverse(); break;
			case "list.sort": values.Sort( ( a, b ) => string.CompareOrdinal( a, b ) ); break;
			case "list.unique": values = Set( name, values, null ); break;
			case "list.union":
			case "list.intersection":
			case "list.difference": values = Set( name, values, Fields( args[1].Text ) ); break;
			case "list.join":
				var size = Math.Max( 0, values.Count - 1 ) * args[1].Text.Length;
				foreach ( var value in values ) size += value.Length;
				CheckSize( size );
				return SBDataValue.Text( string.Join( args[1].Text, values ) );
			default: throw new Exception( "Unknown packed list operation." );
		}
		return SBDataValue.Text( Pack( values ) );
	}
}
