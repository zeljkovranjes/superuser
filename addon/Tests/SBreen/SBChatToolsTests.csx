public static class SBChatToolsTests
{
	public static List<string> Run()
	{
		var f = new List<string>();
		ChatTests( f );
		CmdTests( f );
		WrapTests( f );
		LimitTests( f );
		return f;
	}

	static SBValue T( string value ) => SBDataValue.Text( value );
	static SBValue I( long value ) => SBDataValue.Int( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );

	static SBValue Row( string a, string b = null, string c = null, string d = null, string e = null, string f = null, string g = null )
	{
		var row = T( "" );
		var items = new List<string> { a };
		if ( b is not null ) items.Add( b );
		if ( c is not null ) items.Add( c );
		if ( d is not null ) items.Add( d );
		if ( e is not null ) items.Add( e );
		if ( f is not null ) items.Add( f );
		if ( g is not null ) items.Add( g );
		foreach ( var item in items )
			row = SBDataText.Call( "text.pack", new List<SBValue> { row, T( item ) } );
		return row;
	}

	static SBValue Call( string name, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		return SBChatTools.Call( name, args );
	}

	static void Check( List<string> f, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		var actual = Call( name, a, b, c, d );
		if ( expected.Kind != actual.Kind || expected.Text != actual.Text )
			f.Add( name + " expected " + expected.Kind + ": " + expected.Text + ", got " + actual.Kind + ": " + actual.Text );
	}

	static void Reject( List<string> f, string name, string reason, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		try { Call( name, a, b, c, d ); f.Add( name + " accepted invalid input: " + reason ); }
		catch ( Exception e ) { if ( !e.Message.Contains( reason ) ) f.Add( name + ": " + e.Message ); }
	}

	static void ChatTests( List<string> f )
	{
		var pair = "\ud801\udc00";
		Check( f, "chattext.clean", T( "hi  there" ), T( "hi  there\n\u202e\ud800" ) );
		Check( f, "chattext.clean", T( "a" ), T( "a" + pair + "b" ), I( 2 ) );
		Check( f, "chattext.sanitize_lines", T( "a\nb c" ), T( "a\r\nb\nc\u200b" ), I( 1 ) );
		Check( f, "chattext.is_command", B( true ), T( "  /kick Alex" ) );
		Check( f, "chattext.is_command", B( false ), T( "  / " ) );
		Check( f, "chattext.is_command", B( true ), T( ".slap" ), T( "." ) );
		Check( f, "chattext.is_whisper_like", B( true ), T( " !admin.pm Alex hi" ) );
		Check( f, "chattext.is_whisper_like", B( false ), T( "/help" ) );
		Check( f, "chattext.channel_prefix", T( "@" ), T( "  @staff help" ) );
		Check( f, "chattext.channel_prefix", T( "" ), T( "@ " ) );
		Check( f, "chattext.strip_prefix", T( "help me" ), T( "  @   help me  " ) );
		Check( f, "chattext.strip_prefix", T( "plain" ), T( "plain" ), T( "!/" ) );

		var msg = T( "hi @Alex, (@sam_2) and @alex! not email@host.com" );
		Check( f, "chattext.mentions", Row( "Alex", "sam_2" ), msg );
		Check( f, "chattext.mention_count", I( 3 ), msg );
		Check( f, "chattext.has_mention", B( true ), msg, T( "@SAM_2" ) );
		Check( f, "chattext.has_mention", B( false ), msg, T( "host" ) );

		Check( f, "chattext.emote_count", I( 3 ), T( "yo :smile: :unknown: \ud83d\udd25!" ) );
		Check( f, "chattext.expand_emotes", T( "yo \ud83d\ude04 :unknown:!" ), T( "yo :smile: :unknown:!" ) );
		Check( f, "chattext.strip_tags", T( "[ok] ^hi" ), T( "[[ok] ^^[red]h[/red]^1i" ) );
		Check( f, "chattext.visible_length", I( 3 ), T( "a" + pair + "\u202e\ud800b" ) );
		Check( f, "chattext.is_shouting", B( true ), T( "STOP NOW!!" ) );
		Check( f, "chattext.is_shouting", B( false ), T( "GG" ) );
		Check( f, "chattext.repeated_words", I( 2 ), T( "go GO go now" ) );
		Check( f, "chattext.quote_line", T( "Alex: hello world more..." ), T( " Alex\n" ), T( "hello world more text" ), I( 16 ) );
		Check( f, "chattext.quote_line", T( "" ), T( "Alex" ), T( "  \n\t " ) );
		Check( f, "chattext.me_action", T( "* Alex waves" ), T( "Alex" ), T( " / waves\n" ) );
		Check( f, "chattext.me_action", T( "" ), T( "Alex" ), T( " / * " ) );
		Check( f, "chattext.say_split", Row( "0123456789abcdefghij", "klmnopqrstuv wxyz" ), T( "0123456789abcdefghij klmnopqrstuv wxyz" ), I( 32 ) );
	}

	static void CmdTests( List<string> f )
	{
		var line = T( "  /ban \"Alex Doe\" 1d --reason=\"too loud\" --silent " );
		Check( f, "cmdtext.valid", B( false ), line );
		var validLine = T( "  /ban \"Alex Doe\" 1d \"--reason=too loud\" --silent -- -keep " );
		Check( f, "cmdtext.valid", B( true ), validLine );
		Check( f, "cmdtext.valid", B( false ), T( "unclosed \"quote" ) );
		Check( f, "cmdtext.split", Row( "/ban", "Alex Doe", "1d", "--reason=too loud", "--silent", "--", "-keep" ), validLine );
		Check( f, "cmdtext.count", I( 7 ), validLine );
		Check( f, "cmdtext.arg", T( "Alex Doe" ), validLine, I( 1 ) );
		Check( f, "cmdtext.arg", T( "" ), validLine, I( 99 ) );
		Check( f, "cmdtext.rest", T( "1d \"--reason=too loud\" --silent -- -keep " ), validLine, I( 2 ) );
		Check( f, "cmdtext.name", T( "admin.ban" ), T( "  !Admin.Ban Alex 1d" ) );
		Check( f, "cmdtext.name", T( "" ), T( " / " ) );
		Check( f, "cmdtext.args_line", T( "Alex  1d" ), T( "  !Admin.Ban   Alex  1d" ) );
		Check( f, "cmdtext.quote", T( "\"a \\\"b\\\"\\\\c\"" ), T( "a \"b\"\\c" ) );
		Check( f, "cmdtext.unquote", T( "a 'b'\\c" ), T( "  'a \\'b\\'\\\\c'  " ) );
		Check( f, "cmdtext.join", T( "Alex \"two words\" \"\"" ), Row( "skip", "Alex", "two words", "" ), I( 1 ) );
		Check( f, "cmdtext.has_flag", B( true ), validLine, T( "--SILENT" ), B( true ) );
		Check( f, "cmdtext.has_flag", B( false ), validLine, T( "-keep" ) );
		Check( f, "cmdtext.flag_value", T( "too loud" ), validLine, T( "--reason" ) );
		Check( f, "cmdtext.flag_value", T( "none" ), T( "/kick Alex --silent" ), T( "--reason" ), T( "none" ) );
		Check( f, "cmdtext.flag_value", T( "10m" ), T( "/mute Alex --time 10m" ), T( "--time" ) );
		Check( f, "cmdtext.strip_flags", T( "/ban \"Alex Doe\" 1d -keep" ), validLine );

		var choices = Row( "slay", "slap", "spectate" );
		Check( f, "cmdtext.match_choice", T( "spectate" ), T( "SP" ), choices );
		Check( f, "cmdtext.match_choice", T( "" ), T( "sl" ), choices );
		Check( f, "cmdtext.match_score", I( 100 ), T( "ban" ), T( "ban" ) );
		Check( f, "cmdtext.match_score", I( 90 ), T( "BAN" ), T( "ban" ) );
		Check( f, "cmdtext.match_score", I( 75 ), T( "ba" ), T( "ban" ) );
		Check( f, "cmdtext.match_score", I( 50 ), T( "ban" ), T( "players.ban" ) );
		Check( f, "cmdtext.match_score", I( 25 ), T( "yer" ), T( "players.ban" ) );
		Check( f, "cmdtext.match_score", I( 0 ), T( "xyz" ), T( "players.ban" ) );
		Check( f, "cmdtext.suggest", T( "players.ban" ), T( "ban" ), Row( "players.banner", "players.ban", "help" ) );
		Check( f, "cmdtext.parse_kv", T( "{\"reason\":\"too loud\",\"time\":\"10m\"}" ), T( "/warn Alex reason=\"first\" reason=\"too loud\" time=10m" ) );
	}

	static void WrapTests( List<string> f )
	{
		var pair = "\ud801\udc00";
		Check( f, "wrap.lines", Row( "one two", "three…" ), T( "one two three four" ), I( 8 ), I( 2 ) );
		Check( f, "wrap.paragraph", T( "  ab\n  cd\n\n  ef" ), T( "abcd\n\nef" ), I( 2 ), I( 2 ) );
		Check( f, "wrap.hanging", T( "- alpha\n  beta" ), T( "- " ), T( "alpha beta" ), I( 8 ) );
		Check( f, "wrap.bullet_list", T( "* one\n  two\n* three" ), Row( "one two", "three" ), I( 7 ), T( "* " ) );
		Check( f, "wrap.numbered_list", T( " 9. alpha\n    beta\n10. gamma" ), Row( "alpha beta", "gamma" ), I( 10 ), I( 9 ) );
		Check( f, "wrap.box", T( "+- Hi -+\n| ab   |\n| cd   |\n+------+" ), T( "ab cd" ), I( 8 ), T( "Hi" ) );
		Check( f, "wrap.rule", T( "--- Info ----" ), I( 13 ), T( "Info" ), T( "-" ) );
		Check( f, "wrap.key_value", T( "Health .... 100" ), T( "Health" ), T( "100" ), I( 15 ), T( "." ) );
		Check( f, "wrap.columns", T( "left   right\ncol    side" ), T( "left col" ), T( "right side" ), I( 12 ), I( 2 ) );
		Check( f, "wrap.table_row", T( "Ale… |    42" ), Row( "Alexander", "42" ), Row( "4", "-5" ) );
		Check( f, "wrap.indent", T( "  a\n\n  b" ), T( "a\r\n\r\nb" ), I( 2 ) );
		Check( f, "wrap.dedent", T( "a\n  b\n\nc" ), T( "  a\r\n    b\n   \n  c" ) );
		Check( f, "wrap.center_lines", T( "  hi\nthere" ), T( "hi\nthere" ), I( 6 ) );
		Check( f, "wrap.join_human", T( "Alex, Sam, and Lee" ), Row( "Alex", "Sam", "Lee" ) );
		Check( f, "wrap.join_human", T( "Alex or Sam" ), Row( "Alex", "Sam" ), T( "or" ) );
		Check( f, "wrap.truncate_middle", T( "ab…yz" ), T( "ab" + pair + "wxyz" ), I( 5 ) );
	}

	static void LimitTests( List<string> f )
	{
		var big = new string( 'a', 4097 );
		Reject( f, "chattext.clean", "4096", T( big ) );
		Reject( f, "chattext.clean", "range", T( "x" ), I( 1025 ) );
		Reject( f, "chattext.sanitize_lines", "range", T( "x" ), I( 17 ) );
		Reject( f, "chattext.is_command", "Prefix", T( "x" ), T( "" ) );
		Reject( f, "chattext.is_shouting", "range", T( "x" ), I( 0 ) );
		Reject( f, "chattext.quote_line", "range", T( "a" ), T( "b" ), I( 10 ) );
		Reject( f, "chattext.say_split", "range", T( "x" ), I( 31 ) );
		Reject( f, "chattext.say_split", "32", T( string.Join( " ", EnumerableRepeat( new string( 'w', 32 ), 33 ) ) ), I( 32 ) );

		Reject( f, "cmdtext.split", "Unterminated", T( "\"abc" ) );
		Reject( f, "cmdtext.split", "32", T( string.Join( " ", EnumerableRepeat( "x", 33 ) ) ) );
		Reject( f, "cmdtext.arg", "integer", T( "a b" ), new SBValue( "number", "1.5" ) );
		Reject( f, "cmdtext.unquote", "escape", T( "\"a\\xb\"" ) );
		Reject( f, "cmdtext.join", "negative", Row( "a" ), I( -1 ) );
		Reject( f, "cmdtext.has_flag", "Flag", T( "a" ), T( " " ) );
		Reject( f, "cmdtext.parse_kv", "Unterminated", T( "a=\"1" ) );

		Reject( f, "wrap.lines", "range", T( "a" ), I( 4294967296L ) );
		Reject( f, "wrap.lines", "surrogate", T( "\ud801\udc00" ), I( 1 ) );
		Reject( f, "wrap.hanging", "exceed", T( "prefix:" ), T( "text" ), I( 7 ) );
		Reject( f, "wrap.box", "range", T( "a" ), I( 7 ) );
		Reject( f, "wrap.rule", "Fill", I( 10 ), T( "x" ), T( "--" ) );
		Reject( f, "wrap.table_row", "matching", Row( "a", "b" ), Row( "4" ) );
		Reject( f, "wrap.indent", "4096", T( new string( 'x', 2048 ) + "\n" + new string( 'y', 2047 ) ), I( 2 ) );
		Reject( f, "wrap.truncate_middle", "Marker", T( "abc" ), I( 2 ), T( "" ) );
		Reject( f, "chattext.unknown", "Unknown", T( "x" ) );
	}

	static List<string> EnumerableRepeat( string value, int count )
	{
		var list = new List<string>( count );
		for ( var i = 0; i < count; i++ ) list.Add( value );
		return list;
	}
}
