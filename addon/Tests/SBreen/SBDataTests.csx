public static class SBDataTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var players = new List<string> { "42", "73" };
		var target = SBDataValue.At( players, SBDataValue.Int( 1 ) );
		var key = SBDataValue.PlayerKey( "round.voted", target );
		if ( target.Kind != "player" || target.Text != "73" || key.Kind != "string" || key.Text != "round.voted_73" || !SuperuserKey.IsValid( key.Text ) )
			failures.Add( "Roster selection lost the real handle or failed to make a usable per-player key." );
		try { SBDataValue.At( players, SBDataValue.Int( 4294967296L ) ); failures.Add( "An oversized roster index wrapped to player zero." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "index" ) ) failures.Add( e.Message ); }
		try { SBDataValue.PlayerKey( "poll", SBDataValue.Text( "73" ) ); failures.Add( "Storage text passed as a player handle." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "handle" ) ) failures.Add( e.Message ); }

		var seen = new SuperuserSeenBook();
		var record = seen.Join( "42", "Lee", "", 100 );
		seen.Leave( "42", 170 );
		seen.Join( "42", "Lee", "", 190 );
		if ( SBDataValue.TimePlayed( record, 195, false ) != 5 || SBDataValue.TimePlayed( record, 195, true ) != 75
			|| SBDataValue.TimePlayed( record, 185, true ) != 70 ) failures.Add( "Playtime lost history, double counted, or ran backwards." );
		seen.Leave( "42", 195 );
		if ( SBDataValue.TimePlayed( record, 210, true ) != 75 || SBDataValue.TimePlayed( record, 210, false ) != 0 )
			failures.Add( "A finished session kept accumulating playtime." );
		if ( SBDataValue.Label( "  Test\n\u202e Server " ).Text != "Test Server" || SBDataValue.Label( "maps/local.scene" ).Text != ""
			|| SBDataValue.Label( "https://invalid.example" ).Text != "" || SBDataValue.Label( "<b>Title</b>" ).Text != ""
			|| SBDataValue.Label( "Server: 192.0.2.2" ).Text != "" || SBDataValue.Label( "Server: North" ).Text != "Server: North" )
			failures.Add( "A public label leaked a path, link, control or markup." );

		if ( SBDataText.Call( "text.locale", new List<SBValue> { SBDataValue.Text( " PT_BR " ) } ).Text != "pt-br"
			|| SBDataText.Call( "text.languageName", new List<SBValue> { SBDataValue.Text( "xx" ) } ).Text != "" )
			failures.Add( "Language aliases or unsupported language handling differ from the server." );
		var counter = SBDataText.Call( "text.integer", new List<SBValue> { SBDataValue.Text( "+0034" ) } );
		var decimalValue = SBDataText.Call( "text.number", new List<SBValue> { SBDataValue.Text( "-.125" ) } );
		if ( counter.Kind != "int" || counter.Text != "34" || decimalValue.Kind != "number" || decimalValue.Text != "-0.125" )
			failures.Add( "Stored counters and plain decimals must round-trip as VM numbers." );
		foreach ( var text in new List<string> { "", "5.5", "1000000000000001", "1e4", "NaN" } )
			if ( SBDataText.Call( "text.integer", new List<SBValue> { SBDataValue.Text( text ), SBDataValue.Int( -1 ) } ).Text != "-1" )
				failures.Add( "Invalid or out-of-range counters must use the supplied fallback." );
		if ( SBDataText.Call( "text.seconds", new List<SBValue> { SBDataValue.Text( "3h" ) } ).Text != "10800"
			|| SBDataText.Call( "text.duration", new List<SBValue> { SBDataValue.Int( 3900 ) } ).Text != "1h 5m" )
			failures.Add( "Duration conversion did not use host units." );
		var pair = SBDataValue.Text( "a\ud801\udc00b" );
		if ( SBDataText.Call( "text.slice", new List<SBValue> { pair, SBDataValue.Int( 0 ), SBDataValue.Int( 2 ) } ).Text != "a"
			|| SBDataText.Call( "text.slice", new List<SBValue> { pair, SBDataValue.Int( 2 ), SBDataValue.Int( 4294967296L ) } ).Text != "b"
			|| SBDataText.Call( "text.index", new List<SBValue> { pair, SBDataValue.Text( "b" ) } ).Text != "3" )
			failures.Add( "Text ranges split a surrogate pair or used inconsistent offsets." );
		if ( Replace( "aaabbbaaa", "aa", "X" ) != "XabbbXa" || Replace( "hello", "", "!" ) != "hello"
			|| Replace( new string( 'x', 4095 ) + "!", "?", "yy" ).Length != 4096 ) failures.Add( "Replacement is not literal and non-overlapping." );
		try { Replace( new string( 'x', 129 ), "x", new string( 'y', 32 ) ); failures.Add( "Unbounded replacement accepted." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "4096" ) ) failures.Add( e.Message ); }
		try { Replace( new string( '7', 8 ) + "_" + new string( '1', 9 ), "_", "" ); failures.Add( "A replacement manufactured an identity." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "Steam" ) ) failures.Add( e.Message ); }

		var program = SBCompiler.Compile( "module \"check\" {} command \"read\"(p:player) { perm:\"check.read\"; if (people.mayAct(p, \"check.review\")) { print(people.hasPerm(p, \"check.allow\")); } }" );
		if ( !SBDataValue.LocalPermission( program, "check.allow" ) || !SBDataValue.LocalPermission( program, "check.review" ) || SBDataValue.LocalPermission( program, "check.hidden" ) )
			failures.Add( "Player access must be limited to declared local permissions." );
		program.Permissions.Add( "admin.kick" );
		if ( SBDataValue.LocalPermission( program, "admin.kick" ) ) failures.Add( "External permission exposed to player queries." );
		foreach ( var expression in new List<string> { "people.at(kv.get(\"id\"))", "people.sessions(p.id)", "people.hasPerm(p, kv.get(\"perm\"))", "people.mayAct(p, \"check.review\")" } )
		{
			try { SBCompiler.Compile( "module \"check\" {} on(\"join\")(p) { " + expression + "; }" ); failures.Add( "Accepted unsafe query: " + expression ); }
			catch ( Exception e ) { if ( !e.Message.StartsWith( "1:" ) ) failures.Add( e.Message ); }
		}
		return failures;
	}

	static string Replace( string text, string find, string replacement ) => SBDataText.Call( "text.replace", new List<SBValue> {
		SBDataValue.Text( text ), SBDataValue.Text( find ), SBDataValue.Text( replacement ) } ).Text;
}
