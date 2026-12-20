public static class SBCalendarTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Dates( failures );
		Durations( failures );
		Schedules( failures );
		return failures;
	}

	static SBValue I( long n ) => SBDataValue.Int( n );
	static SBValue S( string value ) => SBDataValue.Text( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );

	static void Check( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		var result = SBCalendar.Call( name, args );
		if ( result.Kind != expected.Kind || result.Text != expected.Text )
			failures.Add( name + " on " + a.Text + ": expected " + expected.Kind + " " + expected.Text + ", got " + result.Kind + " " + result.Text );
	}

	static void Reject( List<string> failures, string name, List<SBValue> args )
	{
		try { SBCalendar.Call( name, args ); }
		catch ( Exception ) { return; }
		failures.Add( name + " accepted invalid arguments starting with " + args[0].Text );
	}

	static void Dates( List<string> failures )
	{
		var leap = I( 1709248023 );
		var local = new List<SBValue> { I( 2024 ), I( 2 ), I( 29 ), I( 23 ), I( 7 ), I( 3 ), I( 345 ) };
		if ( SBCalendar.Call( "date.unix", local ).Text != "1709227323" ) failures.Add( "Building a leap date with a positive offset lost time." );
		Check( failures, "date.unix", I( -62135596800L ), I( 1 ), I( 1 ), I( 1 ) );
		Check( failures, "date.unix", I( -2203891200L ), I( 1900 ), I( 3 ), I( 1 ) );
		Check( failures, "date.unix", I( 4107542400L ), I( 2100 ), I( 3 ), I( 1 ) );
		Check( failures, "date.iso", S( "0001-01-01T00:00:00Z" ), I( -62135596800L ) );
		Check( failures, "date.iso", S( "9999-12-31T23:59:59Z" ), I( 253402300799L ) );
		Check( failures, "date.iso", S( "1969-12-31T20:30:00-03:30" ), I( 0 ), I( -210 ) );
		Check( failures, "date.iso", S( "2024-02-29T23:07:03+05:45" ), I( 1709227323 ), I( 345 ) );
		Check( failures, "date.valid_iso", B( true ), S( "2000-02-29" ) );
		Check( failures, "date.parse_iso", I( -1 ), S( "1969-12-31T23:59:59Z" ) );
		Check( failures, "date.parse_iso", I( 0 ), S( "1969-12-31T10:00:00-14:00" ) );
		Check( failures, "date.parse_iso", I( 1709164800 ), S( "2024-02-29" ) );
		Check( failures, "date.parse_iso", I( 1709227323 ), S( "2024-02-29T23:07:03+05:45" ) );
		foreach ( var bad in new[] { "", "0000-01-01", "2024-13-01", "2024-04-31", "1900-02-29", "2100-02-29", "2024-02-00", "2024-2-29", "2024-01-01T00:00:00", "2024-01-01T24:00:00Z", "2024-01-01T00:00:60Z", "2024-01-01T00:00:00+01:60", "2024-01-01T00:00:00-14:01", "2024-01-01T00:00:0xZ", "2024-01-01T00:00:00Z!", "0001-01-01T00:00:00+00:01", "9999-12-31T23:59:59-00:01" } )
			Check( failures, "date.valid_iso", B( false ), S( bad ) );
		Check( failures, "date.offset", S( "-00:30" ), I( -30 ) );
		Check( failures, "date.parse_offset", I( -210 ), S( "-03:30" ) );
		Check( failures, "date.parse_offset", I( 840 ), S( "+14:00" ) );
		Check( failures, "date.parse_offset", I( 0 ), S( "Z" ) );
		Check( failures, "date.ymd", S( "2000-12-31" ), I( 978220800 ) );
		Check( failures, "date.clock", S( "00:07:03" ), leap, I( 60 ) );
		Check( failures, "date.year", I( 1969 ), I( 0 ), I( -1 ) );
		Check( failures, "date.month", I( 3 ), leap, I( 60 ) );
		Check( failures, "date.day", I( 29 ), leap );
		Check( failures, "date.hour", I( 23 ), leap );
		Check( failures, "date.minute", I( 7 ), leap );
		Check( failures, "date.second", I( 3 ), leap );
		Check( failures, "date.second_of_day", I( 86399 ), I( -1 ) );
		Check( failures, "date.weekday", I( 4 ), leap );
		Check( failures, "date.day_of_year", I( 60 ), leap );
		Check( failures, "date.iso_week", I( 53 ), I( 1609459200 ) );
		Check( failures, "date.iso_year", I( 2020 ), I( 1609459200 ) );
		Check( failures, "date.iso_week", I( 1 ), I( 1577664000 ) );
		Check( failures, "date.iso_year", I( 2020 ), I( 1577664000 ) );
		Check( failures, "date.is_leap", B( true ), I( 2000 ) );
		Check( failures, "date.is_leap", B( false ), I( 2100 ) );
		Check( failures, "date.days_in_month", I( 28 ), I( 1900 ), I( 2 ) );
		Check( failures, "date.days_in_month", I( 29 ), I( 2024 ), I( 2 ) );
		Check( failures, "date.start_of_day", I( -82800 ), I( 0 ), I( -60 ) );
		Check( failures, "date.start_of_week", I( 1708905600 ), leap );
		Check( failures, "date.start_of_month", I( 1706745600 ), leap );
		Check( failures, "date.start_of_year", I( 1704067200 ), leap );
		Check( failures, "date.at_time", I( 1709193600 ), leap, I( 28800 ) );
		Check( failures, "date.add_months", I( 1709193600 ), I( 1706688000 ), I( 1 ) );
		Check( failures, "date.add_months", I( 1709193600 ), I( 1711872000 ), I( -1 ) );
		Check( failures, "date.days_between", I( -1 ), I( 0 ), I( -1 ) );
		Check( failures, "date.days_between", I( 0 ), I( 0 ), I( -1 ), I( 1 ) );
		Reject( failures, "date.unix", new List<SBValue> { I( 2023 ), I( 2 ), I( 29 ) } );
		Reject( failures, "date.parse_iso", new List<SBValue> { S( "2024-01-01T00:00:00.1Z" ) } );
		Reject( failures, "date.parse_offset", new List<SBValue> { S( "-14:01" ) } );
		Reject( failures, "date.iso", new List<SBValue> { I( 253402300799L ), I( 1 ) } );
		Reject( failures, "date.iso", new List<SBValue> { I( -62135596801L ) } );
		Reject( failures, "date.start_of_day", new List<SBValue> { I( -62135596800L ), I( 1 ) } );
		Reject( failures, "date.add_months", new List<SBValue> { I( 0 ), I( 4294967296L ) } );
		Reject( failures, "date.unlisted", new List<SBValue> { I( 0 ) } );
	}

	static void Durations( List<string> failures )
	{
		Check( failures, "duration.clock", S( "25:01:05" ), I( 90065 ) );
		Check( failures, "duration.parse_clock", I( 90065 ), S( "25:01:05" ) );
		Check( failures, "duration.parse_clock", I( 3661 ), S( "61:01" ) );
		Check( failures, "duration.parse_clock", I( 1000000000000000L ), S( "277777777777:46:40" ) );
		foreach ( var bad in new[] { "1:1", ":00", "1:60", "1:00-30", "1:60:59", "277777777777:46:41", "9999999999999999:00:00", "1:0٠" } )
			Check( failures, "duration.parse_clock", I( -1 ), S( bad ) );
		Check( failures, "duration.parse_compound", I( 788645 ), S( "1w2d3h4m5s" ) );
		Check( failures, "duration.parse_compound", I( 1000000000000000L ), S( "1000000000000000s" ) );
		foreach ( var bad in new[] { "", "perm", "1s1h", "1d1d", "1m0s", "01s", "h", "3m1", "1m 20s", "9999999999999999w", "1000000000000000m", "16666666666666m41s", new string( '9', 4096 ) } )
			Check( failures, "duration.parse_compound", I( -1 ), S( bad ) );
		Check( failures, "duration.countdown", S( "1:00" ), SBDataValue.Number( 59.01 ) );
		Check( failures, "duration.countdown", S( "0:00" ), I( -1 ) );
		Check( failures, "duration.stopwatch", S( "61:01.005" ), I( 3661005 ) );
		Check( failures, "duration.progress", SBDataValue.Number( 0.25 ), I( 10 ), I( 4 ), I( 11 ) );
		Check( failures, "duration.progress", SBDataValue.Number( 1 ), I( 10 ), I( 4 ), I( 15 ) );
		Reject( failures, "duration.progress", new List<SBValue> { I( 1 ), I( 0 ), I( 2 ) } );
		Reject( failures, "duration.clock", new List<SBValue> { I( -1 ) } );
		Reject( failures, "duration.countdown", new List<SBValue> { new SBValue( "number", "NaN" ) } );
		Reject( failures, "duration.countdown", new List<SBValue> { new SBValue( "number", "Infinity" ) } );
		Reject( failures, "duration.stopwatch", new List<SBValue> { I( 1000000000000001L ) } );
	}

	static void Schedules( List<string> failures )
	{
		Check( failures, "schedule.period_start", I( -7 ), I( 0 ), I( 10 ), I( 3 ) );
		Check( failures, "schedule.next_period", I( 13 ), I( 3 ), I( 10 ), I( 3 ) );
		Check( failures, "schedule.crossings", I( 2 ), I( -7 ), I( 13 ), I( 10 ), I( 3 ) );
		Check( failures, "schedule.crossings", I( 0 ), I( 15 ), I( -15 ), I( 10 ) );
		Check( failures, "schedule.crossings", I( 1000000000000000L ), I( 0 ), I( 1000000000000000L ), I( 1 ) );
		Check( failures, "schedule.next_daily", I( 86400 ), I( 0 ), I( 0 ) );
		Check( failures, "schedule.next_daily", I( 3600 ), I( 0 ), I( 0 ), I( -60 ) );
		Check( failures, "schedule.next_weekly", I( 388800 ), I( 0 ), S( "31" ), I( 43200 ) );
		Check( failures, "schedule.next_weekly", I( 561600 ), I( 388800 ), S( "135" ), I( 43200 ) );
		Check( failures, "schedule.next_weekly", I( 604800 ), I( 0 ), S( "4" ), I( 0 ) );
		Check( failures, "schedule.next_monthly", I( 1709193600 ), I( 1706688000 ), I( 31 ), I( 28800 ) );
		Check( failures, "schedule.next_monthly", I( 1711872000 ), I( 1709193600 ), I( 31 ), I( 28800 ) );
		Check( failures, "schedule.in_hours", B( true ), I( 0 ), I( 82800 ), I( 3600 ), I( -60 ) );
		Check( failures, "schedule.in_hours", B( false ), I( 3600 ), I( 82800 ), I( 3600 ) );
		Check( failures, "schedule.in_hours", B( false ), I( 0 ), I( 0 ), I( 0 ) );
		Check( failures, "schedule.in_hours", B( true ), I( -1 ), I( 0 ), I( 86400 ) );
		Reject( failures, "schedule.next_period", new List<SBValue> { I( 1000000000000000L ), I( 1 ) } );
		Reject( failures, "schedule.period_start", new List<SBValue> { I( 0 ), I( 0 ) } );
		Reject( failures, "schedule.crossings", new List<SBValue> { I( -1000000000000000L ), I( 1000000000000000L ), I( 1 ) } );
		Reject( failures, "schedule.next_weekly", new List<SBValue> { I( 0 ), S( "10" ), I( 0 ) } );
		Reject( failures, "schedule.next_daily", new List<SBValue> { I( 0 ), I( 86400 ) } );
		Reject( failures, "schedule.next_monthly", new List<SBValue> { I( 253402300799L ), I( 1 ), I( 0 ) } );
	}
}
