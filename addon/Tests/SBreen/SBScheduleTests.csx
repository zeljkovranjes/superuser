public static class SBScheduleTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Ticks( failures );
		Schedules( failures );
		Cooldowns( failures );
		Stopwatches( failures );
		Boundaries( failures );
		return failures;
	}

	static SBValue I( long n ) => SBDataValue.Int( n );
	static SBValue N( double n ) => SBDataValue.Number( n );
	static SBValue S( string value ) => SBDataValue.Text( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );

	static SBValue Pack( string[] values )
	{
		var list = new List<string>( values.Length );
		for ( var i = 0; i < values.Length; i++ ) list.Add( values[i] );
		return S( SBDatasets.Pack( list ) );
	}

	static List<SBValue> ListOf( SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		if ( e is not null ) args.Add( e );
		if ( f is not null ) args.Add( f );
		return args;
	}

	static void Check( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null )
	{
		var result = SBSchedule.Call( name, ListOf( a, b, c, d, e, f ) );
		if ( result.Kind != expected.Kind || result.Text != expected.Text )
			failures.Add( name + " on " + a.Text + ": expected " + expected.Kind + " " + expected.Text + ", got " + result.Kind + " " + result.Text );
	}

	static void Near( List<string> failures, string name, double expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null )
	{
		var result = SBSchedule.Call( name, ListOf( a, b, c, d, e, f ) );
		if ( result.Kind != "number" || !SuperuserArgumentParser.IsNumber( result.Text ) || Math.Abs( SuperuserArgumentParser.ReadNumber( result.Text ) - expected ) > 1e-9 )
			failures.Add( name + " on " + a.Text + ": expected ~" + SuperuserArgumentParser.Format( expected ) + ", got " + result.Kind + " " + result.Text );
	}

	static void Reject( List<string> failures, string name, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null )
	{
		try { SBSchedule.Call( name, ListOf( a, b, c, d, e, f ) ); }
		catch ( Exception ex )
		{
			if ( ex.Message == "" ) failures.Add( name + " threw an empty error." );
			return;
		}
		failures.Add( name + " accepted invalid arguments starting with " + a.Text );
	}

	static void Ticks( List<string> failures )
	{
		Check( failures, "tick.interval", N( 0.015625 ), I( 64 ) );
		Near( failures, "tick.interval", 0.015, N( 66.666666666667 ) );
		Check( failures, "tick.from_seconds", I( 32 ), N( 0.5 ), I( 64 ) );
		Check( failures, "tick.from_seconds", I( 1 ), N( 0.025 ), I( 20 ) );
		Check( failures, "tick.from_seconds", I( 0 ), N( 0 ), I( 64 ) );
		Check( failures, "tick.to_seconds", N( 0.5 ), I( 32 ), I( 64 ) );
		Check( failures, "tick.to_seconds", N( -0.5 ), I( -10 ), I( 20 ) );
		Check( failures, "tick.step_count", I( 3 ), N( 0.01 ), N( 0.05 ), I( 50 ) );
		Check( failures, "tick.step_count", I( 8 ), N( 0 ), N( 1 ), I( 50 ) );
		Check( failures, "tick.step_count", I( 4 ), N( 0 ), N( 1 ), I( 50 ), I( 4 ) );
		Near( failures, "tick.step_remainder", 0.015625, N( 0.015625 ), N( 0.03125 ), I( 32 ) );
		Check( failures, "tick.step_remainder", N( 0 ), N( 0 ), N( 1 ), I( 50 ), I( 4 ) );
		Check( failures, "tick.frame_alpha", N( 0.5 ), N( 0.015625 ), I( 32 ) );
		Check( failures, "tick.frame_alpha", N( 1 ), N( 0.1 ), I( 32 ) );
		Check( failures, "tick.snap_time", N( 0.1 ), N( 0.09 ), I( 20 ) );
		Check( failures, "tick.snap_time", N( -0.1 ), N( -0.09 ), I( 20 ) );
		Check( failures, "tick.every_n", B( true ), I( 15 ), I( 5 ) );
		Check( failures, "tick.every_n", B( false ), I( 16 ), I( 5 ) );
		Check( failures, "tick.every_n", B( true ), I( 17 ), I( 5 ), I( 2 ) );
		Check( failures, "tick.every_n", B( true ), I( -8 ), I( 5 ), I( 2 ) );
		Check( failures, "tick.delta_clamped", N( 0.05 ), N( 0.25 ), N( 0.1 ), N( 0.5 ) );
		Check( failures, "tick.delta_clamped", N( 0.02 ), N( 0.02 ), N( 0.1 ) );
		Check( failures, "tick.fps_from_ms", N( 62.5 ), I( 16 ) );
		Check( failures, "tick.budget_ratio", N( 0.5 ), N( 10 ), I( 50 ) );
		Check( failures, "tick.budget_ratio", N( 1.25 ), N( 25 ), I( 50 ) );
		Check( failures, "tick.interp_delay", N( 0.03125 ), I( 64 ), I( 2 ) );
		Check( failures, "tick.rewind_tick", I( 990 ), I( 1000 ), I( 100 ), I( 100 ) );
		Check( failures, "tick.rewind_tick", I( 987 ), I( 1000 ), I( 100 ), I( 100 ), N( 0.03 ) );
		Check( failures, "tick.rewind_tick", I( 995 ), I( 1000 ), I( 100 ), I( 100 ), N( 0.03 ), I( 5 ) );
	}

	static void Schedules( List<string> failures )
	{
		Check( failures, "schedule.reps_done", I( 0 ), N( 10 ), N( 2 ), I( 5 ), N( 11.5 ) );
		Check( failures, "schedule.reps_done", I( 2 ), N( 10 ), N( 2 ), I( 5 ), N( 14 ) );
		Check( failures, "schedule.reps_done", I( 5 ), N( 10 ), N( 2 ), I( 5 ), N( 99 ) );
		Check( failures, "schedule.reps_left", I( 3 ), N( 10 ), N( 2 ), I( 5 ), N( 14 ) );
		Check( failures, "schedule.reps_left", I( 0 ), N( 10 ), N( 2 ), I( 5 ), N( 25 ) );
		Check( failures, "schedule.time_left", N( 2.5 ), N( 10 ), N( 2 ), I( 5 ), N( 9.5 ) );
		Check( failures, "schedule.time_left", N( 2 ), N( 10 ), N( 2 ), I( 5 ), N( 14 ) );
		Check( failures, "schedule.time_left", N( -1 ), N( 10 ), N( 2 ), I( 5 ), N( 20 ) );
		Check( failures, "schedule.next_fire", N( 12 ), N( 10 ), N( 2 ), I( 5 ), N( 9.5 ) );
		Check( failures, "schedule.next_fire", N( 16 ), N( 10 ), N( 2 ), I( 5 ), N( 14 ) );
		Check( failures, "schedule.next_fire", N( -1 ), N( 10 ), N( 2 ), I( 5 ), N( 20 ) );
		Check( failures, "schedule.in_window", B( true ), N( 10 ), N( 10 ), N( 5 ) );
		Check( failures, "schedule.in_window", B( false ), N( 15 ), N( 10 ), N( 5 ) );
		Check( failures, "schedule.in_window", B( false ), N( 10 ), N( 10 ), N( 0 ) );
		Check( failures, "schedule.window_remaining", N( 3.5 ), N( 11.5 ), N( 10 ), N( 5 ) );
		Check( failures, "schedule.window_remaining", N( 0 ), N( 9 ), N( 10 ), N( 5 ) );
		Check( failures, "schedule.window_remaining", N( 0 ), N( 15 ), N( 10 ), N( 5 ) );
		Check( failures, "schedule.in_cycle_window", B( true ), N( 62 ), N( 10 ), N( 4 ), N( 50 ) );
		Check( failures, "schedule.in_cycle_window", B( false ), N( 64 ), N( 10 ), N( 4 ), N( 50 ) );
		Check( failures, "schedule.in_cycle_window", B( true ), N( -8 ), N( 10 ), N( 4 ) );
		Check( failures, "schedule.backoff", N( 2 ), N( 2 ), I( 0 ), N( 3 ), N( 60 ) );
		Check( failures, "schedule.backoff", N( 18 ), N( 2 ), I( 2 ), N( 3 ), N( 60 ) );
		Check( failures, "schedule.backoff", N( 60 ), N( 2 ), I( 1000 ), N( 3 ), N( 60 ) );

		var j0 = SBSchedule.Call( "schedule.jitter", ListOf( N( 10 ), N( 0.2 ), I( 42 ), I( 0 ) ) );
		var j1 = SBSchedule.Call( "schedule.jitter", ListOf( N( 10 ), N( 0.2 ), I( 42 ), I( 1 ) ) );
		var j0Repeat = SBSchedule.Call( "schedule.jitter", ListOf( N( 10 ), N( 0.2 ), I( 42 ), I( 0 ) ) );
		var v0 = SuperuserArgumentParser.ReadNumber( j0.Text );
		var v1 = SuperuserArgumentParser.ReadNumber( j1.Text );
		if ( j0.Text != j0Repeat.Text || v0 < 8 || v0 > 12 || v1 < 8 || v1 > 12 || v0 == v1 )
			failures.Add( "schedule.jitter did not produce bounded distinct deterministic samples." );
		Check( failures, "schedule.jitter", N( 10 ), N( 10 ), N( 0 ), I( 42 ), I( 7 ) );

		Check( failures, "schedule.stagger_at", N( 107.5 ), N( 100 ), N( 2.5 ), I( 3 ) );
		var phases = Pack( new[] { "10", "30", "5" } );
		Check( failures, "schedule.phase_index", I( 0 ), N( 0 ), phases );
		Check( failures, "schedule.phase_index", I( 1 ), N( 10 ), phases );
		Check( failures, "schedule.phase_index", I( 2 ), N( 42 ), phases );
		Check( failures, "schedule.phase_index", I( -1 ), N( 45 ), phases );
		Check( failures, "schedule.phase_remaining", N( 10 ), N( 0 ), phases );
		Check( failures, "schedule.phase_remaining", N( 25 ), N( 15 ), phases );
		Check( failures, "schedule.phase_remaining", N( 0 ), N( 45 ), phases );
		Check( failures, "schedule.overlap", N( 5 ), N( 10 ), N( 20 ), N( 15 ), N( 25 ) );
		Check( failures, "schedule.overlap", N( 0 ), N( 10 ), N( 15 ), N( 20 ), N( 25 ) );
	}

	static void Cooldowns( List<string> failures )
	{
		Check( failures, "cooldown.ready", B( false ), N( 15 ), N( 14.5 ) );
		Check( failures, "cooldown.ready", B( true ), N( 15 ), N( 15 ) );
		Check( failures, "cooldown.remaining", N( 2.5 ), N( 15 ), N( 12.5 ) );
		Check( failures, "cooldown.remaining", N( 0 ), N( 15 ), N( 18 ) );
		Check( failures, "cooldown.until", N( 17.5 ), N( 12.5 ), N( 5 ) );
		Check( failures, "cooldown.trigger", N( 20 ), N( 20 ), N( 15 ), N( 5 ) );
		Check( failures, "cooldown.trigger", N( 25 ), N( 15 ), N( 20 ), N( 5 ) );
		Check( failures, "cooldown.extend", N( 18 ), N( 15 ), N( 10 ), N( 3 ) );
		Check( failures, "cooldown.extend", N( 16 ), N( 15 ), N( 10 ), N( 3 ), N( 6 ) );
		Check( failures, "cooldown.extend", N( 14 ), N( 8 ), N( 10 ), N( 4 ) );
		Check( failures, "cooldown.reduce", N( 16 ), N( 20 ), N( 10 ), N( 4 ) );
		Check( failures, "cooldown.reduce", N( 10 ), N( 12 ), N( 10 ), N( 5 ) );
		Check( failures, "cooldown.gcd", N( 3 ), N( 12 ), N( 13 ), N( 10 ) );
		Check( failures, "cooldown.gcd", N( 0 ), N( 8 ), N( 9 ), N( 10 ) );
		Check( failures, "cooldown.tokens", N( 3.5 ), N( 1 ), N( 10 ), N( 15 ), N( 0.5 ), I( 5 ) );
		Check( failures, "cooldown.tokens", N( 5 ), N( 1 ), N( 10 ), N( 30 ), N( 0.5 ), I( 5 ) );
		Check( failures, "cooldown.token_wait", N( 0 ), N( 1 ), N( 10 ), N( 15 ), N( 0.5 ), I( 5 ), N( 3 ) );
		Check( failures, "cooldown.token_wait", N( 2 ), N( 1 ), N( 10 ), N( 12 ), N( 0.5 ), I( 5 ), N( 3 ) );
		Check( failures, "cooldown.token_wait", N( 0 ), N( 0.5 ), N( 10 ), N( 11 ), N( 0.5 ), I( 5 ) );

		var hits = Pack( new[] { "10", "14", "18", "20" } );
		Check( failures, "cooldown.window_count", I( 0 ), S( "" ), N( 20 ), N( 10 ) );
		Check( failures, "cooldown.window_count", I( 3 ), hits, N( 20 ), N( 10 ) );
		Check( failures, "cooldown.window_wait", N( 0 ), S( "" ), N( 20 ), N( 10 ), I( 3 ) );
		Check( failures, "cooldown.window_wait", N( 0 ), hits, N( 20 ), N( 10 ), I( 4 ) );
		Check( failures, "cooldown.window_wait", N( 4 ), hits, N( 20 ), N( 10 ), I( 3 ) );
		Check( failures, "cooldown.window_wait", N( 8 ), hits, N( 20 ), N( 10 ), I( 2 ) );
		Check( failures, "cooldown.escalate", N( 0 ), N( 5 ), I( 0 ), N( 2 ), N( 60 ) );
		Check( failures, "cooldown.escalate", N( 5 ), N( 5 ), I( 1 ), N( 2 ), N( 60 ) );
		Check( failures, "cooldown.escalate", N( 20 ), N( 5 ), I( 3 ), N( 2 ), N( 60 ) );
		Check( failures, "cooldown.escalate", N( 60 ), N( 5 ), I( 999 ), N( 2 ), N( 60 ) );
	}

	static void Stopwatches( List<string> failures )
	{
		Check( failures, "stopwatch.elapsed", N( 12.5 ), N( 100 ), N( 112.5 ) );
		Check( failures, "stopwatch.elapsed", N( 9.5 ), N( 100 ), N( 112.5 ), N( 3 ) );
		Check( failures, "stopwatch.elapsed", N( 0 ), N( 100 ), N( 95 ) );
		Check( failures, "stopwatch.pause_add", N( 7.5 ), N( 4 ), N( 20 ), N( 23.5 ) );
		Check( failures, "stopwatch.pause_add", N( 4 ), N( 4 ), N( 25 ), N( 20 ) );

		Check( failures, "stopwatch.lap_durations", S( "" ), S( "" ) );
		var splits = Pack( new[] { "12.5", "25", "36.25" } );
		var expectedLaps = Pack( new[] { "12.5", "12.5", "11.25" } );
		Check( failures, "stopwatch.lap_durations", expectedLaps, splits );

		var laps = Pack( new[] { "14.5", "11.25", "11.25", "15" } );
		Check( failures, "stopwatch.best_lap_index", I( 1 ), laps );
		Check( failures, "stopwatch.split_delta", N( -1.5 ), N( 23.5 ), splits, I( 1 ) );
		Check( failures, "stopwatch.split_delta", N( 2 ), N( 14.5 ), splits, I( 0 ) );

		Check( failures, "stopwatch.pace_eta", N( 30 ), N( 10 ), N( 0.25 ) );
		Check( failures, "stopwatch.pace_eta", N( 40 ), N( 20 ), N( 5 ), N( 15 ) );
		Check( failures, "stopwatch.pace_eta", N( 0 ), N( 20 ), N( 15 ), N( 15 ) );
		Check( failures, "stopwatch.pace_eta", N( -1 ), N( 10 ), N( 0 ), N( 5 ) );
		Check( failures, "stopwatch.playtime_total", I( 3645 ), I( 3600 ), I( 100 ), I( 145 ) );
		Check( failures, "stopwatch.playtime_total", I( 3600 ), I( 3600 ), I( 200 ), I( 145 ) );
		Check( failures, "stopwatch.active_playtime", N( 85 ), N( 100 ), N( 15 ) );
		Check( failures, "stopwatch.active_playtime", N( 0 ), N( 10 ), N( 25 ) );
		Check( failures, "stopwatch.active_ratio", N( 0.75 ), N( 100 ), N( 25 ) );
		Check( failures, "stopwatch.active_ratio", N( 0 ), N( 0 ), N( 5 ) );
		Check( failures, "stopwatch.milestone_remaining", N( 45 ), N( 55 ), N( 100 ) );
		Check( failures, "stopwatch.milestone_remaining", N( 0 ), N( 120 ), N( 100 ) );
		Check( failures, "stopwatch.format_hms_ms", S( "01:02:03.045" ), N( 3723.045 ) );
		Check( failures, "stopwatch.format_hms_ms", S( "00:00:01.000" ), N( 0.9999 ) );
		Check( failures, "stopwatch.format_nice", S( "0s" ), I( 0 ) );
		Check( failures, "stopwatch.format_nice", S( "1w 2d 3h 4m 5s" ), I( 788645 ) );
		Check( failures, "stopwatch.format_nice", S( "2h 5s" ), I( 7205 ) );
	}

	static void Boundaries( List<string> failures )
	{
		Reject( failures, "tick.interval", I( 0 ) );
		Reject( failures, "tick.interval", N( -64 ) );
		Reject( failures, "tick.from_seconds", N( -0.1 ), I( 64 ) );
		Reject( failures, "tick.from_seconds", N( 1000000000000000.0 ), I( 2 ) );
		Reject( failures, "tick.step_count", N( 0 ), N( 0.1 ), I( 50 ), I( 0 ) );
		Reject( failures, "tick.step_count", N( 0 ), N( 0.1 ), I( 50 ), I( 1000001 ) );
		Reject( failures, "tick.every_n", I( 10 ), I( 0 ) );
		Reject( failures, "tick.delta_clamped", N( 0.1 ), I( 0 ) );
		Reject( failures, "tick.fps_from_ms", I( 0 ) );
		Reject( failures, "tick.interp_delay", I( 64 ), N( -1 ) );
		Reject( failures, "tick.rewind_tick", I( 100 ), N( -1 ), I( 64 ) );
		Reject( failures, "tick.rewind_tick", I( 100 ), I( 50 ), I( 64 ), I( 0 ), I( -1 ) );

		Reject( failures, "schedule.reps_done", N( 0 ), I( 0 ), I( 1 ), N( 1 ) );
		Reject( failures, "schedule.reps_left", N( 0 ), I( 1 ), I( 0 ), N( 1 ) );
		Reject( failures, "schedule.in_window", N( 1 ), N( 0 ), N( -1 ) );
		Reject( failures, "schedule.in_cycle_window", N( 1 ), N( 10 ), N( 11 ) );
		Reject( failures, "schedule.backoff", N( 1 ), I( -1 ), N( 2 ), N( 10 ) );
		Reject( failures, "schedule.backoff", N( 1 ), I( 0 ), N( 0.5 ), N( 10 ) );
		Reject( failures, "schedule.backoff", N( 5 ), I( 0 ), N( 2 ), N( 4 ) );
		Reject( failures, "schedule.jitter", N( 5 ), N( 1.1 ), I( 1 ), I( 1 ) );
		Reject( failures, "schedule.jitter", N( 1000000000000000.0 ), N( 1 ), I( 0 ), I( 0 ) );
		Reject( failures, "schedule.phase_index", N( 0 ), S( "" ) );
		Reject( failures, "schedule.phase_index", N( 0 ), Pack( new[] { "10", "0" } ) );
		Reject( failures, "schedule.overlap", N( 10 ), N( 5 ), N( 0 ), N( 10 ) );

		Reject( failures, "cooldown.until", N( 0 ), N( -1 ) );
		Reject( failures, "cooldown.extend", N( 0 ), N( 0 ), N( -1 ) );
		Reject( failures, "cooldown.reduce", N( 0 ), N( 0 ), N( -1 ) );
		Reject( failures, "cooldown.tokens", N( -1 ), N( 0 ), N( 1 ), N( 1 ), N( 5 ) );
		Reject( failures, "cooldown.token_wait", N( 0 ), N( 0 ), N( 1 ), N( 1 ), N( 5 ), N( 6 ) );
		Reject( failures, "cooldown.token_wait", N( 0 ), N( 0 ), N( 1 ), N( 1 ), N( 5 ), N( 0 ) );
		Reject( failures, "cooldown.window_count", S( "bad" ), N( 1 ), N( 5 ) );
		Reject( failures, "cooldown.window_wait", S( "" ), N( 1 ), N( 5 ), I( 33 ) );
		Reject( failures, "cooldown.escalate", N( 5 ), I( -1 ), N( 2 ), N( 10 ) );

		Reject( failures, "stopwatch.elapsed", N( 0 ), N( 1 ), N( -1 ) );
		Reject( failures, "stopwatch.lap_durations", Pack( new[] { "10", "9" } ) );
		Reject( failures, "stopwatch.best_lap_index", S( "" ) );
		Reject( failures, "stopwatch.best_lap_index", Pack( new[] { "-1" } ) );
		Reject( failures, "stopwatch.split_delta", N( 5 ), Pack( new[] { "10" } ), I( 1 ) );
		Reject( failures, "stopwatch.pace_eta", N( 5 ), N( 1 ), I( 0 ) );
		Reject( failures, "stopwatch.playtime_total", I( 1000000000000000L ), I( 0 ), I( 1 ) );
		Reject( failures, "stopwatch.format_hms_ms", N( -0.1 ) );
		Reject( failures, "stopwatch.format_hms_ms", N( 1000000000001.0 ) );
		Reject( failures, "stopwatch.format_nice", I( -1 ) );
		Reject( failures, "schedule.unknown", I( 0 ) );

		foreach ( var text in new[] { "NaN", "-Infinity", "1000000000000001", new string( '9', 4096 ) } )
		{
			Reject( failures, "tick.interval", new SBValue( "number", text ) );
			Reject( failures, "cooldown.until", N( 0 ), new SBValue( "number", text ) );
		}
	}
}
