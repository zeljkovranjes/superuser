public static class SBDatasetsTests
{
	static SBValue T( string text ) => SBDataValue.Text( text );
	static SBValue I( long n ) => SBDataValue.Int( n );
	static SBValue B( bool yes ) => SBDataValue.Bool( yes );

	static SBValue Call( string name, SBValue a, SBValue b, SBValue c )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		return SBDatasets.Call( name, args );
	}

	static void Check( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null )
	{
		try
		{
			var actual = Call( name, a, b, c );
			if ( actual.Kind != expected.Kind || actual.Text != expected.Text ) failures.Add( name + " returned " + actual.Kind + ": " + actual.Text + " instead of " + expected.Text );
		}
		catch ( Exception error ) { failures.Add( name + ": " + error.Message ); }
	}

	static void Reject( List<string> failures, string name, string reason, SBValue a, SBValue b = null, SBValue c = null )
	{
		try { Call( name, a, b, c ); failures.Add( name + " accepted invalid data: " + reason ); }
		catch ( Exception error ) { if ( !error.Message.Contains( reason ) ) failures.Add( name + " unexpected error: " + error.Message ); }
	}

	public static List<string> Run()
	{
		var f = new List<string>();
		var row = T( "1:b;1:a;1:b;" );
		var other = T( "1:b;1:c;" );
		Check( f, "list.index", I( 1 ), row, T( "a" ) );
		Check( f, "list.index", I( -1 ), row, T( "A" ) );
		Check( f, "list.occurrences", I( 2 ), row, T( "b" ) );
		Check( f, "list.set", T( "1:b;3:a;:;1:b;" ), row, I( 1 ), T( "a;:" ) );
		Check( f, "list.insert", T( "1:b;0:;1:c;" ), other, I( 1 ), T( "" ) );
		Check( f, "list.remove", T( "1:b;1:b;" ), row, I( 1 ) );
		Check( f, "list.slice", T( "1:a;1:b;" ), row, I( 1 ), I( 2 ) );
		Check( f, "list.concat", T( row.Text + other.Text ), row, other );
		Check( f, "list.reverse", T( "1:c;1:b;" ), other );
		Check( f, "list.sort", T( "1:a;1:b;1:b;" ), row );
		Check( f, "list.unique", T( "1:b;1:a;" ), row );
		Check( f, "list.union", T( "1:b;1:a;1:c;" ), row, other );
		Check( f, "list.intersection", T( "1:b;" ), row, other );
		Check( f, "list.difference", T( "1:a;" ), row, other );
		Check( f, "list.join", T( "b::a::b" ), row, T( "::" ) );
		Check( f, "list.split", T( "0:;2:;:;0:;" ), T( "|;:|" ), T( "|" ) );
		Reject( f, "list.index", "Invalid packed", T( "1:x;9999:;" ), T( "x" ) );
		Reject( f, "list.remove", "index", row, I( 4294967296L ) );
		Reject( f, "list.slice", "index", row, I( -1 ), I( 2 ) );
		Reject( f, "list.split", "32", T( new string( ',', 32 ) ), T( "," ) );
		Reject( f, "list.join", "4096", row, T( new string( 'x', 2048 ) ) );
		Reject( f, "list.set", "4096", row, I( 0 ), T( new string( 'x', 4096 ) ) );
		Reject( f, "list.set", "scalars", row, I( 0 ), new SBValue( "player", "42" ) );
		var pair = "\ud801\udc00";
		var broken = new string( (char)55296, 1 );
		Check( f, "list.split", T( "2:" + pair + ";0:;" ), T( pair + "," ), T( "," ) );
		Reject( f, "list.sort", "Unicode", T( "1:" + broken + ";" ) );

		var dict = T( "{\"team\":\"red\",\"score\":\"2\"}" );
		Check( f, "dict.valid", B( false ), T( "{\"score\":2}" ) );
		Check( f, "dict.valid", B( true ), dict );
		Check( f, "dict.get", T( "red" ), dict, T( "team" ), T( "none" ) );
		Check( f, "dict.get", T( "none" ), dict, T( "Team" ), T( "none" ) );
		Check( f, "dict.values", T( "3:red;1:2;" ), dict );
		Check( f, "dict.set", T( "{\"a\\\"b\":\"42\"}" ), T( "{}" ), T( "a\"b" ), I( 42 ) );
		Check( f, "dict.zip", dict, T( "4:team;5:score;" ), T( "3:red;1:2;" ) );
		Check( f, "dict.select", T( "{\"score\":\"2\"}" ), dict, T( "5:score;" ) );
		Check( f, "dict.merge", T( "{\"team\":\"blue\",\"score\":\"2\",\"tag\":\"\"}" ), dict, T( "{\"team\":\"blue\",\"tag\":\"\"}" ) );
		Check( f, "dict.rename", T( "{\"side\":\"red\",\"score\":\"2\"}" ), dict, T( "team" ), T( "side" ) );
		Check( f, "dict.increment", T( "{\"team\":\"red\",\"score\":\"1.5\"}" ), dict, T( "score" ), SBDataValue.Number( -0.5 ) );
		Reject( f, "dict.rename", "unused", dict, T( "team" ), T( "score" ) );
		Reject( f, "dict.increment", "range", dict, T( "score" ), I( 1000000000000000L ) );
		Reject( f, "dict.increment", "decimal", dict, T( "team" ), I( 1 ) );
		Reject( f, "dict.zip", "Duplicate", row, row );
		Reject( f, "dict.get", "dictionary", T( "{\"a\":\"ok\",\"b\":{}}" ), T( "a" ) );

		var json = T( " {\"a/b\": [null, {\"~\":true}], \"zero\":0} " );
		Check( f, "json.valid", B( true ), json );
		Check( f, "json.kind", T( "null" ), T( " null " ) );
		Check( f, "json.count", I( 2 ), json );
		Check( f, "json.keys", T( "3:a/b;4:zero;" ), json );
		Check( f, "json.has", B( true ), json, T( "zero" ) );
		Check( f, "json.get", T( "[null, {\"~\":true}]" ), json, T( "a/b" ) );
		Check( f, "json.get", T( "" ), json, T( "missing" ) );
		Check( f, "json.at", T( "null" ), T( "[false, null]" ), I( 1 ) );
		Check( f, "json.pointer", T( "true" ), json, T( "/a~1b/1/~0" ) );
		Check( f, "json.pointer", T( "" ), json, T( "/zero/x" ) );
		Check( f, "json.text", T( "\n" + pair ), T( "\"\\n\\ud801\\uDC00\"" ) );
		Check( f, "json.number", SBDataValue.Number( -0.125 ), T( "-1.25e-1" ) );
		Check( f, "json.boolean", B( false ), T( "false" ) );
		Check( f, "json.encode", T( "\"\\u000a\\\"\\\\\"" ), T( "\n\"\\" ) );
		Check( f, "json.encode", T( "-2" ), I( -2 ) );
		Check( f, "json.encode", T( "true" ), B( true ) );
		Check( f, "json.array", T( "[\"b\",\"c\"]" ), other );
		Check( f, "json.list", other, T( "[\"b\",\"c\"]" ) );
		Check( f, "json.set", T( "{\"x\":[1],\"y\":false}" ), T( "{\"x\":[1]}" ), T( "y" ), T( " false " ) );
		Check( f, "json.set", T( "{\"x\":[1]}" ), T( "{\"x\":true}" ), T( "x" ), T( "[1]" ) );
		Check( f, "json.remove", T( " {\"zero\":0} " ), json, T( "a/b" ) );
		Check( f, "json.append", T( "[1,{}]" ), T( "[1]" ), T( "{}" ) );
		Check( f, "json.replace_at", T( "[1,null]" ), T( "[1,2]" ), I( 1 ), T( "null" ) );
		Check( f, "json.remove_at", T( "[1,3]" ), T( "[1,2,3]" ), I( 1 ) );
		var deep = new string( '[', 8 ) + "0" + new string( ']', 8 );
		Check( f, "json.valid", B( true ), T( deep ) );
		foreach ( var bad in new List<string> { "", "{", "[1,]", "{\"x\":0,}", "[{}", "[1 2]", "true false", "\"\\q\"", "\"\\udc00\"", "\"\\ud800A\"", "\"" + broken + "\"",
			"\"x\ny\"", "{\"a\":0,\"\\u0061\":1}", "[" + deep + "]", "1e", "1E+", "NaN", "Infinity", "00", "-.5", "1.", "1e309", "1e16", "1000000000000000.001", new string( ' ', 4096 ) + "1" } )
			Check( f, "json.valid", B( false ), T( bad ) );
		var full = "[0";
		for ( var i = 1; i < 32; i++ ) full += ",0";
		full += "]";
		Check( f, "json.valid", B( true ), T( full ) );
		Check( f, "json.valid", B( false ), T( "[" + full + "]" ) );
		Reject( f, "json.append", "32", T( full ), T( "0" ) );
		Reject( f, "json.replace_at", "32", T( full ), I( 1 ), T( "[0]" ) );
		Reject( f, "json.append", "nesting", T( "[]" ), T( deep ) );
		Reject( f, "json.set", "Invalid JSON", T( "{}" ), T( "key" ), T( "true,\"extra\":false" ) );
		Reject( f, "json.encode", "4096", T( new string( '\n', 683 ) ) );
		Reject( f, "json.encode", "decimal", new SBValue( "number", "NaN" ) );
		Reject( f, "json.boolean", "boolean", T( "\"true\"" ) );
		Reject( f, "json.pointer", "escape", json, T( "/~2" ) );
		Reject( f, "json.at", "index", T( "[1]" ), I( 4294967296L ) );

		var table = T( "team,score\r\nred,2\r\n\"b,b\",\"a\"\"b\nx\"\n" );
		Check( f, "csv.valid", B( true ), table );
		Check( f, "csv.rows", I( 3 ), table );
		Check( f, "csv.columns", I( 2 ), table );
		Check( f, "csv.cell", T( "a\"b\nx" ), table, I( 2 ), I( 1 ) );
		Check( f, "csv.row", T( "3:red;1:2;" ), table, I( 1 ) );
		Check( f, "csv.column", T( "4:team;3:red;3:b,b;" ), table, I( 0 ) );
		Check( f, "csv.find", I( 2 ), table, I( 0 ), T( "b,b" ) );
		Check( f, "csv.record", dict, table, I( 1 ) );
		Check( f, "csv.format", T( "\"b,b\",\"a\"\"b\nx\"" ), T( "3:b,b;5:a\"b\nx;" ) );
		Check( f, "csv.format", T( "\"\"" ), T( "0:;" ) );
		Check( f, "csv.append", T( "a,b\r\nb,c" ), T( "a,b" ), other );
		Check( f, "csv.append", T( "a,b\nb,c" ), T( "a,b\n" ), other );
		Check( f, "csv.rows", I( 0 ), T( "" ) );
		Check( f, "csv.columns", I( 3 ), T( ",," ) );
		foreach ( var bad in new List<string> { "a,\"b", "a\"", "\"a\"x", "a\rb", "a,b\nc", new string( ',', 32 ), broken } ) Check( f, "csv.valid", B( false ), T( bad ) );
		Reject( f, "csv.record", "Duplicate", T( "a,a\nx,y" ), I( 1 ) );
		Reject( f, "csv.append", "column", T( "a" ), other );
		Reject( f, "csv.row", "4096", T( new string( 'r', 4096 ) ), I( 0 ) );
		Reject( f, "csv.cell", "rectangular", T( "a,b\nc" ), I( 0 ), I( 1 ) );
		return f;
	}
}
