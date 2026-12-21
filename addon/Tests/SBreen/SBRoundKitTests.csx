public static class SBRoundKitTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Round( failures );
		Teams( failures );
		Ballot( failures );
		Bracket( failures );
		Limits( failures );
		return failures;
	}

	static SBValue I( long value ) => SBDataValue.Int( value );
	static SBValue N( double value ) => SBDataValue.Number( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );
	static SBValue T( string value ) => SBDataValue.Text( value );

	static SBValue Row( string csv )
	{
		if ( csv == "" ) return T( "" );
		var args = new List<SBValue> { T( "" ), T( "" ) };
		foreach ( var field in csv.Split( ',' ) )
		{
			args[1] = T( field );
			args[0] = SBDataText.Call( "text.pack", args );
		}
		return args[0];
	}

	static SBValue PackPipe( string piped )
	{
		if ( piped == "" ) return T( "" );
		var args = new List<SBValue> { T( "" ), T( "" ) };
		foreach ( var field in piped.Split( '|' ) )
		{
			args[1] = T( field );
			args[0] = SBDataText.Call( "text.pack", args );
		}
		return args[0];
	}

	static List<SBValue> Args( SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null )
	{
		var list = new List<SBValue> { a };
		if ( b is not null ) list.Add( b );
		if ( c is not null ) list.Add( c );
		if ( d is not null ) list.Add( d );
		if ( e is not null ) list.Add( e );
		return list;
	}

	static void Expect( List<string> f, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null )
	{
		var actual = SBRoundKit.Call( name, Args( a, b, c, d, e ) );
		if ( expected.Kind == actual.Kind )
		{
			if ( actual.Text == expected.Text ) return;
			if ( expected.Kind == "number" && SuperuserArgumentParser.IsNumber( actual.Text )
				&& Math.Abs( SuperuserArgumentParser.ReadNumber( actual.Text ) - SuperuserArgumentParser.ReadNumber( expected.Text ) ) < 1e-10 ) return;
		}
		f.Add( name + " expected " + expected.Kind + ":" + expected.Text + ", got " + actual.Kind + ":" + actual.Text );
	}

	static void Reject( List<string> f, string name, string reason, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null )
	{
		try { SBRoundKit.Call( name, Args( a, b, c, d, e ) ); f.Add( name + " accepted invalid input: " + reason ); }
		catch ( Exception err ) { if ( !err.Message.Contains( reason ) ) f.Add( name + ": " + err.Message ); }
	}

	static void Round( List<string> f )
	{
		Expect( f, "round.match_winner", I( 0 ), I( 15 ), I( 14 ), I( 16 ) );
		Expect( f, "round.match_winner", I( 1 ), I( 16 ), I( 14 ), I( 16 ) );
		Expect( f, "round.match_winner", I( 0 ), I( 11 ), I( 10 ), I( 11 ), I( 2 ) );
		Expect( f, "round.match_winner", I( 2 ), I( 10 ), I( 12 ), I( 11 ), I( 2 ) );
		Expect( f, "round.match_point", I( 1 ), I( 15 ), I( 14 ), I( 16 ) );
		Expect( f, "round.match_point", I( 3 ), I( 15 ), I( 15 ), I( 16 ) );
		Expect( f, "round.match_point", I( 0 ), I( 10 ), I( 10 ), I( 11 ), I( 2 ) );
		Expect( f, "round.match_point", I( 0 ), I( 16 ), I( 14 ), I( 16 ) );

		Expect( f, "round.overtime_period", I( 0 ), I( 24 ), I( 24 ), I( 6 ) );
		Expect( f, "round.overtime_period", I( 2 ), I( 31 ), I( 24 ), I( 6 ) );
		Expect( f, "round.overtime_round", I( 0 ), I( 24 ), I( 24 ), I( 6 ) );
		Expect( f, "round.overtime_round", I( 6 ), I( 30 ), I( 24 ), I( 6 ) );
		Expect( f, "round.overtime_round", I( 1 ), I( 31 ), I( 24 ), I( 6 ) );

		Expect( f, "round.side_swapped", B( false ), I( 12 ), I( 12 ) );
		Expect( f, "round.side_swapped", B( true ), I( 13 ), I( 12 ) );
		Expect( f, "round.side_swapped", B( false ), I( 25 ), I( 12 ), I( 3 ) );
		Expect( f, "round.side_swapped", B( true ), I( 28 ), I( 12 ), I( 3 ) );

		Expect( f, "round.mercy_triggered", B( false ), I( 7 ), I( 7 ), I( 0 ), I( 8 ), I( 6 ) );
		Expect( f, "round.mercy_triggered", B( true ), I( 8 ), I( 7 ), I( 1 ), I( 8 ), I( 6 ) );

		Expect( f, "round.role_count", I( 2 ), I( 10 ), N( 0.25 ), I( 1 ), I( 8 ) );
		Expect( f, "round.role_count", I( 0 ), I( 7 ), N( 0.13 ), I( 8 ), I( 4 ) );
		Expect( f, "round.role_count", I( 1 ), I( 8 ), N( 0.13 ), I( 8 ), I( 4 ) );
		Expect( f, "round.role_count", I( 1 ), I( 4 ), I( 0 ), I( 2 ), I( 1 ) );

		Expect( f, "round.ready_to_start", B( true ), I( 10 ), I( 4 ), I( 3 ), N( 0.3 ) );
		Expect( f, "round.ready_to_start", B( false ), I( 3 ), I( 4 ), I( 3 ), N( 0.5 ) );
		Expect( f, "round.handicap", N( 7.5 ), I( 20 ), I( 15 ), N( 1.5 ), I( 10 ) );
		Expect( f, "round.handicap", N( 0 ), I( 10 ), I( 12 ), N( 1.5 ), I( 10 ) );
		Expect( f, "round.handicap", N( 10 ), N( 1e15 ), N( -1e15 ), I( 1 ), I( 10 ) );

		var pool = Row( "dm_lockdown,gm_construct,ttt_clue,de_dust" );
		var recent = Row( "de_dust,gm_construct" );
		Expect( f, "round.eligible_maps", Row( "dm_lockdown,ttt_clue" ), pool, recent, I( 2 ) );
		Expect( f, "round.eligible_maps", Row( "dm_lockdown,ttt_clue,de_dust" ), pool, recent, I( 1 ) );
		Expect( f, "round.next_rotation", T( "de_dust" ), pool, T( "gm_construct" ), Row( "ttt_clue" ) );
		Expect( f, "round.next_rotation", T( "dm_lockdown" ), pool, T( "de_dust" ) );
		Expect( f, "round.next_rotation", T( "" ), Row( "a,b" ), T( "a" ), Row( "a,b" ) );

		var pick = SBRoundKit.Call( "round.rotate_pick", Args( pool, Row( "dm_lockdown,gm_construct,ttt_clue,de_dust" ), I( 4 ), I( 42 ), I( 1 ) ) );
		if ( pick.Kind != "string" || pick.Text != "dm_lockdown" ) f.Add( "round.rotate_pick oldest fallback expected dm_lockdown, got " + pick.Text );
		Expect( f, "round.rotate_pick", SBRoundKit.Call( "round.rotate_pick", Args( pool, recent, I( 2 ), I( 7 ), I( 3 ) ) ), pool, recent, I( 2 ), I( 7 ), I( 3 ) );

		var shuffled = SBRoundKit.Call( "round.fair_order", Args( pool, I( 99 ) ) );
		var sortedBack = SBDatasets.Call( "list.sort", new List<SBValue> { shuffled } );
		var sortedPool = SBDatasets.Call( "list.sort", new List<SBValue> { pool } );
		if ( sortedBack.Text != sortedPool.Text ) f.Add( "round.fair_order lost items." );
		Expect( f, "round.fair_order", T( "" ), T( "" ), I( 1 ) );
	}

	static void Teams( List<string> f )
	{
		Expect( f, "teams.best_join", I( 1 ), Row( "5,3,3" ) );
		Expect( f, "teams.best_join", I( -1 ), Row( "4,4" ), I( 4 ) );
		Expect( f, "teams.join_allowed", B( false ), Row( "4,2" ), I( 0 ), I( 1 ) );
		Expect( f, "teams.join_allowed", B( true ), Row( "4,2" ), I( 1 ), I( 1 ), I( 4 ) );
		Expect( f, "teams.join_allowed", B( false ), Row( "4" ), I( 0 ), I( 1 ), I( 4 ) );
		Expect( f, "teams.imbalance", I( 4 ), Row( "2,6,3" ) );
		Expect( f, "teams.needs_balance", B( true ), Row( "5,2" ), I( 1 ) );
		Expect( f, "teams.needs_balance", B( false ), Row( "1,0" ), I( 0 ), I( 2 ) );

		Expect( f, "teams.swap_count", I( 6 ), Row( "10,0,0" ), I( 1 ) );
		Expect( f, "teams.swap_count", I( 3 ), Row( "6,0,0" ), I( 2 ) );
		Expect( f, "teams.swap_count", I( 2 ), Row( "4,0" ), I( 0 ) );
		Expect( f, "teams.swap_count", I( -1 ), Row( "3,2" ), I( 0 ) );
		Expect( f, "teams.balance_move", Row( "1,0" ), Row( "2,5,3" ), I( 1 ) );
		Expect( f, "teams.balance_move", T( "" ), Row( "3,2" ), I( 1 ) );
		Expect( f, "teams.even_sizes", Row( "4,3,3" ), I( 10 ), I( 3 ) );

		Expect( f, "teams.snake_draft", Row( "0,0,1,1" ), Row( "10,40,30,20" ), I( 2 ) );
		var greedy = SBRoundKit.Call( "teams.greedy_split", Args( Row( "10,9,5,4,2" ), I( 2 ) ) );
		Expect( f, "teams.team_counts", Row( "3,2" ), greedy, I( 2 ) );
		Expect( f, "teams.team_totals", Row( "16,14" ), Row( "10,9,5,4,2" ), greedy, I( 2 ) );
		Expect( f, "teams.greedy_split", Row( "0,1,1,1,0" ), Row( "100,10,10,10,10" ), I( 2 ) );
		Expect( f, "teams.best_swap", Row( "0,2" ), Row( "10,6,8,4" ), Row( "0,0,1,1" ) );
		Expect( f, "teams.best_swap", T( "" ), Row( "10,5,10,5" ), Row( "0,0,1,1" ) );
		Expect( f, "teams.auto_pick", I( 1 ), Row( "100,80" ), Row( "3,3" ), N( 15 ), I( 1 ), I( 5 ) );
		Expect( f, "teams.auto_pick", I( -1 ), Row( "100,80" ), Row( "5,5" ), N( 15 ), I( 1 ), I( 5 ) );
	}

	static void Ballot( List<string> f )
	{
		Expect( f, "ballot.quorum_met", B( true ), I( 5 ), I( 10 ), N( 0.5 ) );
		Expect( f, "ballot.quorum_met", B( false ), I( 1 ), I( 10 ), N( 0.1 ), I( 2 ) );
		Expect( f, "ballot.passed", B( false ), I( 2 ), I( 2 ), N( 0.5 ) );
		Expect( f, "ballot.passed", B( true ), I( 2 ), I( 2 ), N( 0.5 ), B( true ) );
		Expect( f, "ballot.passed", B( true ), I( 3 ), I( 2 ), N( 0.6 ) );
		Expect( f, "ballot.rtv_needed", I( 4 ), I( 7 ), N( 0.5 ) );
		Expect( f, "ballot.rtv_needed", I( 0 ), I( 0 ), N( 0.6 ) );

		Expect( f, "ballot.plurality", I( 1 ), Row( "2,5,3" ) );
		Expect( f, "ballot.plurality", I( -1 ), Row( "5,5,2" ) );
		Expect( f, "ballot.plurality", I( -1 ), Row( "0,0" ) );
		Expect( f, "ballot.tied_leaders", Row( "0,2" ), Row( "4,1,4" ) );
		Expect( f, "ballot.tied_leaders", T( "" ), Row( "0,0" ) );
		Expect( f, "ballot.break_tie", SBRoundKit.Call( "ballot.break_tie", Args( Row( "4,1,4" ), I( 13 ) ) ), Row( "4,1,4" ), I( 13 ) );
		Expect( f, "ballot.top_k", Row( "2,0" ), Row( "4,2,7,4" ), I( 2 ) );
		Expect( f, "ballot.margin", N( 2 ), Row( "3,7,5" ) );
		Expect( f, "ballot.margin", N( 0 ), Row( "5,5,1" ) );
		Expect( f, "ballot.runoff_needed", B( true ), Row( "4,3,3" ), N( 0.5 ) );
		Expect( f, "ballot.runoff_needed", B( false ), Row( "6,3,1" ), N( 0.5 ) );

		Expect( f, "ballot.weighted_tally", Row( "2.5,2,0" ), Row( "0,1,-1,0" ), Row( "1,2,5,1.5" ), I( 3 ) );
		var ballots = PackPipe( "0,1,2|1,2|2,1|2,0" );
		Expect( f, "ballot.borda", Row( "3,4,5" ), ballots, I( 3 ) );
		Expect( f, "ballot.irv_winner", I( 2 ), PackPipe( "0,2|0,2|1,2|2|2" ), I( 3 ) );
		Expect( f, "ballot.irv_winner", I( 1 ), PackPipe( "0|0|1|1|1" ), I( 4 ) );
		Expect( f, "ballot.irv_winner", I( 1 ), PackPipe( "0,2|0,2|1|1|2,1" ), I( 3 ) );
		Expect( f, "ballot.irv_winner", I( -1 ), PackPipe( "0,1|1,0" ), I( 2 ) );
		Expect( f, "ballot.irv_winner", I( -1 ), T( "" ), I( 2 ) );
		Expect( f, "ballot.approval", Row( "3,2,1" ), PackPipe( "0,1|0,2|0,1|" ), I( 3 ) );
	}

	static void Bracket( List<string> f )
	{
		Expect( f, "bracket.size", I( 8 ), I( 6 ) );
		Expect( f, "bracket.rounds", I( 3 ), I( 6 ) );
		Expect( f, "bracket.matches", I( 5 ), I( 6 ), T( "single" ) );
		Expect( f, "bracket.matches", I( 10 ), I( 6 ), T( "double" ) );
		Expect( f, "bracket.matches", I( 15 ), I( 6 ), T( "round_robin" ) );
		Expect( f, "bracket.seed_order", Row( "1,8,4,5,2,7,3,6" ), I( 8 ) );
		Expect( f, "bracket.seed_matchup", Row( "1,0" ), I( 6 ), I( 0 ) );
		Expect( f, "bracket.seed_matchup", Row( "4,5" ), I( 6 ), I( 1 ) );
		Expect( f, "bracket.advance_target", Row( "1,0,1" ), I( 6 ), I( 0 ), I( 1 ) );
		Expect( f, "bracket.advance_target", T( "" ), I( 6 ), I( 2 ), I( 0 ) );
		Expect( f, "bracket.double_elim_drop", Row( "0,1,1" ), I( 8 ), I( 0 ), I( 3 ) );
		Expect( f, "bracket.double_elim_drop", Row( "1,1,1" ), I( 8 ), I( 1 ), I( 0 ) );
		Expect( f, "bracket.double_elim_drop", T( "" ), I( 2 ), I( 0 ), I( 0 ) );

		Expect( f, "bracket.round_robin_pair", Row( "1,0" ), I( 3 ), I( 0 ), I( 0 ) );
		Expect( f, "bracket.round_robin_pair", Row( "2,3" ), I( 3 ), I( 0 ), I( 1 ) );
		Expect( f, "bracket.round_robin_pair", Row( "1,4" ), I( 4 ), I( 0 ), I( 0 ) );

		Expect( f, "bracket.swiss_pairings", PackPipe( "0,2|1,3" ), Row( "3,3,2,1" ), PackPipe( "1|0|3|2" ) );
		Expect( f, "bracket.swiss_pairings", PackPipe( "0,3|1,2" ), Row( "3,3,2,1" ), PackPipe( "1,2|0,3|0,3|1,2" ) );
		Expect( f, "bracket.swiss_pairings", PackPipe( "0,1|2,3" ), Row( "3,3,2,1" ), PackPipe( "1,2,3|0,2,3|0,1,3|0,1,2" ) );
		Expect( f, "bracket.swiss_pairings", PackPipe( "0,1" ), Row( "3,1" ), PackPipe( "1|0" ) );
		Expect( f, "bracket.standings_order", Row( "2,0,1,3" ), Row( "3,3,3,1" ), Row( "2,1,2,0" ), Row( "4,9,8,1" ) );
		Expect( f, "bracket.buchholz", Row( "3,5,3,2" ), Row( "3,2,1,2" ), PackPipe( "1,2|0,3|0|1" ) );
	}

	static void Limits( List<string> f )
	{
		Reject( f, "round.match_winner", "below minimum", I( 0 ), I( 0 ), I( 0 ) );
		Reject( f, "round.overtime_period", "below minimum", I( 1 ), I( 0 ), I( 3 ) );
		Reject( f, "round.mercy_triggered", "below trailer", I( 5 ), I( 2 ), I( 4 ), I( 3 ), I( 2 ) );
		Reject( f, "round.role_count", "ratio", I( 10 ), N( 1.1 ), I( 1 ), I( 5 ) );
		Reject( f, "round.ready_to_start", "exceed", I( 4 ), I( 2 ), I( 5 ), N( 0.5 ) );
		Reject( f, "round.eligible_maps", "out of range", Row( "a" ), Row( "a" ), I( 4294967296L ) );
		Reject( f, "round.next_rotation", "text.pack", T( "" ), T( "a" ) );

		Reject( f, "teams.best_join", "integer", Row( "a" ) );
		Reject( f, "teams.join_allowed", "out of range", Row( "1,2" ), I( 4294967296L ), I( 1 ) );
		Reject( f, "teams.greedy_split", "out of range", Row( "1,2,3" ), I( 33 ) );
		Reject( f, "teams.team_totals", "same length", Row( "1,2" ), Row( "0" ), I( 2 ) );
		Reject( f, "teams.best_swap", "text.pack", Row( "1" ), Row( "0" ) );
		Reject( f, "teams.auto_pick", "same length", Row( "1,2" ), Row( "1" ), I( 5 ), I( 1 ) );

		Reject( f, "ballot.quorum_met", "exceed", I( 5 ), I( 4 ), N( 0.5 ) );
		Reject( f, "ballot.passed", "ratio", I( 1 ), I( 1 ), I( 0 ) );
		Reject( f, "ballot.top_k", "out of range", Row( "1,2" ), I( 3 ) );
		Reject( f, "ballot.weighted_tally", "same length", Row( "0,1" ), Row( "1" ), I( 2 ) );
		Reject( f, "ballot.borda", "Duplicate", PackPipe( "0,0" ), I( 2 ) );
		Reject( f, "ballot.irv_winner", "Malformed", PackPipe( "0," ), I( 2 ) );
		Reject( f, "ballot.approval", "Invalid candidate", PackPipe( "0,2" ), I( 2 ) );

		Reject( f, "bracket.size", "out of range", I( 1 ) );
		Reject( f, "bracket.matches", "Format", I( 4 ), T( "ladder" ) );
		Reject( f, "bracket.seed_order", "power of two", I( 6 ) );
		Reject( f, "bracket.swiss_pairings", "even", Row( "1,2,3" ), PackPipe( "||" ) );
		Reject( f, "bracket.standings_order", "same length", Row( "1,2" ), Row( "1" ) );
		Reject( f, "bracket.buchholz", "Invalid candidate", Row( "1,2" ), PackPipe( "0|0" ) );

		Reject( f, "round.unknown", "Unknown", I( 1 ) );
		Reject( f, "round.handicap", "number", new SBValue( "number", "NaN" ), I( 0 ), I( 1 ), I( 1 ) );
		Reject( f, "round.match_winner", "out of range", I( 1000000000000001L ), I( 0 ), I( 1 ) );
	}
}
