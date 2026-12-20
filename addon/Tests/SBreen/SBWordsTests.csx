public static class SBWordsTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var pair = "\ud801\udc00";
		var message = T( "  /vote\t north   west " );
		Check( failures, "words.count", I( 3 ), message );
		Check( failures, "words.at", T( "north" ), message, I( 1 ) );
		Check( failures, "words.at", T( "" ), message, I( 4294967296L ) );
		Check( failures, "words.start", I( 9 ), message, I( 1 ) );
		Check( failures, "words.start", I( -1 ), message, I( -1 ) );
		Check( failures, "words.rest", T( "north   west " ), message, I( 1 ) );
		Check( failures, "words.replace", T( "  /vote\t south   west " ), message, I( 1 ), T( "south" ) );
		var lines = T( "first\r\n\rthird\n" );
		Check( failures, "words.line_count", I( 4 ), lines );
		Check( failures, "words.line", T( "third" ), lines, I( 2 ) );
		Check( failures, "words.replace_line", T( "first\r\nsecond\rthird\n" ), lines, I( 1 ), T( "second" ) );
		Check( failures, "words.replace_line", T( "first\r\n\rthird\nlast" ), lines, I( 3 ), T( "last" ) );
		Check( failures, "words.normalize", T( "go now" ), T( "\tgo\r\n\u202e  now\u200b " ) );
		Check( failures, "words.longest_run", I( 3 ), T( "AA" + pair + pair + pair + "a" ) );
		Check( failures, "words.limit_runs", T( "Yo" + pair + "!" ), T( "Yooo" + pair + pair + "!!" ), I( 1 ) );
		Check( failures, "words.caps_percent", I( 67 ), T( "GG! a99" ) );
		Check( failures, "words.caps_percent", I( 0 ), T( "..." ) );
		Check( failures, "words.wrap", T( "in 10\nseconds\ngo" ), T( "  in  10 \tseconds go" ), I( 5 ) );

		var yes = SBDataValue.Bool( true );
		var no = SBDataValue.Bool( false );
		Check( failures, "match.prefix", yes, T( "/Vote x" ), T( "/vote" ), yes );
		Check( failures, "match.suffix", no, T( "arena.VMAP" ), T( ".vmap" ) );
		Check( failures, "match.equal", yes, T( "FLAG" ), T( "flag" ) );
		Check( failures, "match.find", I( 4 ), T( "a.*b.*" ), T( ".*" ), I( 2 ) );
		Check( failures, "match.find", I( -1 ), T( "start" ), T( "s" ), I( 4294967296L ) );
		Check( failures, "match.count", I( 2 ), T( "AaAAa" ), T( "aa" ), yes );
		Check( failures, "match.count", I( 0 ), T( "abc" ), T( "" ) );
		Check( failures, "match.word", I( 10 ), T( "bot_ botx Bot!" ), T( "bot" ) );
		Check( failures, "match.word", I( -1 ), T( pair + "bot" ), T( "bot" ) );
		Check( failures, "match.redact", T( "*** robot ***!" ), T( "Bot robot BOT!" ), T( "bot" ) );
		Reject( failures, "match.redact", "surrogate", T( pair ), T( "\ud801" ) );
		Check( failures, "match.between", T( "one" ), T( "a<one><two>" ), T( "<" ), T( ">" ) );
		Check( failures, "match.between", T( "" ), T( "a<one" ), T( "<" ), T( ">" ) );

		var player = T( " [A-1]  lee\tvan-rock " );
		Check( failures, "names.display", T( "Player" ), T( "\u202e  \t\ud800" ) );
		Check( failures, "names.initials", T( "LVR" ), player );
		Check( failures, "names.tag", T( "A-1" ), player );
		Check( failures, "names.tag", T( "" ), T( "[not a tag] Kim" ) );
		Check( failures, "names.untagged", T( "lee van-rock" ), player );
		Check( failures, "names.key", T( "boby" ), T( "B0bby_" ) );
		Check( failures, "names.similar", yes, T( "B0bby_" ), T( "Ｂｏｂｂｙ" ) );
		Check( failures, "names.similar", no, T( "x" ), T( "X" ) );

		Check( failures, "fmt.fixed", T( "-1.01" ), N( "-1.005" ), I( 2 ) );
		Check( failures, "fmt.fixed", T( "1000000000000000.000000" ), I( 1000000000000000L ), I( 6 ) );
		Check( failures, "fmt.grouped", T( "1,000,000.00" ), N( "999999.995" ), I( 2 ) );
		Check( failures, "fmt.signed", T( "+4" ), I( 4 ) );
		Check( failures, "fmt.signed", T( "0.0" ), N( "-0.01" ), I( 1 ) );
		Check( failures, "fmt.percent", T( "12.5%" ), N( ".125" ), I( 1 ) );
		Check( failures, "fmt.compact", T( "-1.5K" ), I( -1500 ) );
		Check( failures, "fmt.compact", T( "1M" ), I( 999999 ) );
		Check( failures, "fmt.bytes", T( "1.5 KiB" ), I( 1536 ) );
		Check( failures, "fmt.ordinal", T( "111th" ), I( 111 ) );
		Check( failures, "fmt.ordinal", T( "123rd" ), I( 123 ) );
		Check( failures, "fmt.plural", T( "-1 life" ), I( -1 ), T( "life" ), T( "lives" ) );
		Check( failures, "fmt.template", T( "{7} {1} 7" ), T( "{{{1}}} {0} {1}" ), T( "{1}" ), I( 7 ) );
		Check( failures, "fmt.bar", T( "###--" ), N( "0.5" ), I( 5 ) );
		Check( failures, "fmt.ellipsis", T( "a…" ), T( "a" + pair + "bc" ), I( 3 ) );
		Check( failures, "fmt.align", T( " hp  " ), T( "hp" ), I( 5 ), T( "center" ) );
		Check( failures, "fmt.chat_clip", T( "a" ), T( "\n\u202ea" + pair + "z" ), I( 2 ) );

		var half = new string( 'x', 2048 );
		Check( failures, "fmt.template", T( half + half ), T( "{0}{0}" ), T( half ) );
		Reject( failures, "fmt.template", "4096", T( "{0}-{0}" ), T( half ) );
		Reject( failures, "fmt.template", "Missing", T( "{2}" ), T( "x" ) );
		Reject( failures, "fmt.template", "{0}", T( "{player.name}" ), T( "x" ) );
		Reject( failures, "words.replace", "4096", T( "a " + half ), I( 0 ), T( half ) );
		Reject( failures, "match.redact", "128", T( "text" ), T( new string( 'a', 129 ) ) );
		Reject( failures, "fmt.chat_clip", "range", T( "x" ), I( 1025 ) );
		Reject( failures, "fmt.fixed", "range", I( 1 ), I( 4294967296L ) );
		Reject( failures, "fmt.percent", "range", I( 1000000000000000L ) );
		Reject( failures, "fmt.compact", "number", N( "NaN" ) );
		Reject( failures, "fmt.bar", "number", N( "Infinity" ), I( 10 ) );
		Reject( failures, "fmt.bytes", "nonnegative", I( -1 ) );
		Reject( failures, "words.unknown", "Unknown", T( "x" ) );
		return failures;
	}

	static SBValue T( string text ) => SBDataValue.Text( text );
	static SBValue I( long value ) => SBDataValue.Int( value );
	static SBValue N( string value ) => new SBValue( "number", value );

	static SBValue Call( string name, SBValue a, SBValue b, SBValue c, SBValue d )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		return SBWords.Call( name, args );
	}

	static void Check( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		var result = Call( name, a, b, c, d );
		if ( expected.Kind != result.Kind || expected.Text != result.Text ) failures.Add( name + " expected " + expected.Kind + ": " + expected.Text + ", got " + result.Kind + ": " + result.Text );
	}

	static void Reject( List<string> failures, string name, string reason, SBValue a, SBValue b = null, SBValue c = null )
	{
		try { Call( name, a, b, c, null ); failures.Add( name + " accepted invalid input." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( reason ) ) failures.Add( name + ": " + e.Message ); }
	}
}
