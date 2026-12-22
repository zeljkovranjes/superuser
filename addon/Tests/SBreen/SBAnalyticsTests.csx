public static class SBAnalyticsTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Samples( failures );
		Series( failures );
		Probability( failures );
		Rating( failures );
		Limits( failures );
		return failures;
	}

	static SBValue N( double value ) => SBDataValue.Number( value );
	static SBValue I( long value ) => SBDataValue.Int( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );

	// Exercise the same row builder addon authors use, including for individual invalid fields.
	static SBValue Row( string csv )
	{
		var args = new List<SBValue> { SBDataValue.Text( "" ), SBDataValue.Text( "" ) };
		foreach ( var field in csv.Split( ',' ) )
		{
			args[1] = SBDataValue.Text( field );
			args[0] = SBDataText.Call( "text.pack", args );
		}
		return args[0];
	}

	static List<SBValue> Args( SBValue a, SBValue b, SBValue c, SBValue d )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		return args;
	}

	static void Expect( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		var actual = SBAnalytics.Call( name, Args( a, b, c, d ) );
		if ( expected.Kind == actual.Kind )
		{
			if ( actual.Text == expected.Text ) return;
			if ( expected.Kind == "number" && SuperuserArgumentParser.IsNumber( actual.Text )
				&& Math.Abs( SuperuserArgumentParser.ReadNumber( actual.Text ) - SuperuserArgumentParser.ReadNumber( expected.Text ) ) < 1e-10 ) return;
		}
		failures.Add( name + " expected " + expected.Kind + ":" + expected.Text + ", got " + actual.Kind + ":" + actual.Text );
	}

	static void Reject( List<string> failures, string name, string reason, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		try { SBAnalytics.Call( name, Args( a, b, c, d ) ); failures.Add( name + " accepted invalid input: " + reason ); }
		catch ( Exception e ) { if ( !e.Message.Contains( reason ) ) failures.Add( name + ": " + e.Message ); }
	}

	static void Samples( List<string> f )
	{
		var row = Row( "8,-2,4,2" );
		Expect( f, "samples.valid", B( true ), Row( "-2,.125,+03,4." ) );
		Expect( f, "samples.sum", N( 0.025 ), Row( "1000000000000000,.025,-1000000000000000" ) );
		Expect( f, "samples.mean", N( 3 ), row );
		Expect( f, "samples.min", N( -2 ), row );
		Expect( f, "samples.max", N( 8 ), row );
		Expect( f, "samples.percentile", N( 1 ), row, I( 25 ) );
		Expect( f, "samples.percentile", N( 8 ), row, I( 100 ) );
		Expect( f, "samples.percentile_rank", N( 40 ), Row( "3,1,2,2,4" ), I( 2 ) );
		Expect( f, "samples.trimmed_mean", N( 4 ), Row( "0,3,100,5" ), I( 1 ) );
		Expect( f, "samples.weighted_mean", N( 6.8 ), Row( "4,10,0" ), Row( "1,3,1" ) );
		Expect( f, "samples.deviation", N( 1 ), Row( "999999999999998,999999999999999,1000000000000000" ) );
		Expect( f, "samples.mad", N( 1 ), Row( "1,2,2,3,100" ) );
		Expect( f, "samples.z_score", N( -2 ), Row( "1,2,3" ), I( 0 ) );
		Expect( f, "samples.outlier", B( true ), Row( "1,2,3,4,5" ), N( 7.01 ) );
		Expect( f, "samples.outlier", B( false ), Row( "1,2,3,4,5" ), I( 7 ) );
		Expect( f, "samples.rms", N( 3.535533905933 ), Row( "3,-4" ) );
		Expect( f, "samples.rmse", N( 5 ), Row( "3,-4" ), Row( "2,3" ) );
		Expect( f, "samples.correlation", N( 0.5 ), Row( "-1,0,1" ), Row( "1,3,2" ) );
		Expect( f, "samples.add", Row( "10,0,7,1" ), Row( "8,-2,4,2" ), Row( "2,2,3,-1" ) );
		Expect( f, "samples.add", Row( "3,4" ), SBDataValue.Text( "" ), Row( "3,4" ) );
		Expect( f, "samples.scale", Row( "4,1,2,0" ), Row( "9,3,4,1" ), N( 0.5 ), SBDataValue.Text( "floor" ) );
		Expect( f, "samples.scale", Row( "5,2,2,1" ), Row( "9,3,4,1" ), N( 0.5 ), SBDataValue.Text( "round" ) );
		Reject( f, "samples.add", "same length", Row( "1,2" ), Row( "1,2,3" ) );
		Reject( f, "samples.scale", "mode", Row( "1,2" ), N( 0.5 ), SBDataValue.Text( "ceil" ) );
		Reject( f, "samples.percentile", "Percentile", row, N( 100.01 ) );
		Reject( f, "samples.trimmed_mean", "count", row, I( 2 ) );
		Reject( f, "samples.weighted_mean", "negative", row, Row( "1,1,-1,1" ) );
		Reject( f, "samples.deviation", "two", Row( "1" ) );
		Reject( f, "samples.z_score", "spread", Row( "2,2" ), I( 3 ) );
		Reject( f, "samples.correlation", "varying", row, Row( "0,0,0,0" ) );
		Reject( f, "samples.rmse", "same length", row, Row( "1,2,3" ) );
	}

	static void Series( List<string> f )
	{
		var rates = Row( "1,2,5" );
		Expect( f, "series.trailing_mean", N( 3.5 ), rates, I( 2 ) );
		Expect( f, "series.ema", N( 3.25 ), rates, N( 0.5 ) );
		Expect( f, "series.slope", N( -2 ), Row( "8,6,4,2" ) );
		Expect( f, "series.forecast", N( 6.666666666667 ), rates, I( 1 ) );
		Expect( f, "series.jitter", N( 3.5 ), Row( "9,4,6" ) );
		Expect( f, "series.drawdown", N( 6 ), Row( "1,9,5,3,10" ) );
		var rounds = Row( "3,4,4,1,3" );
		Expect( f, "series.streak", I( 1 ), rounds, I( 3 ) );
		Expect( f, "series.longest_streak", I( 3 ), rounds, I( 3 ) );
		Expect( f, "series.crossings", I( 3 ), Row( "-1,0,0,-1,2" ), I( 0 ) );
		Expect( f, "series.sessions", I( 3 ), Row( "0,1,1,6,7,15" ), I( 5 ) );
		Expect( f, "series.sessions", I( 2 ), Row( "0.2,0.3,0.399999999999" ), N( 0.1 ) );
		Expect( f, "series.sessions", I( 2 ), Row( "999999999999999.2,999999999999999.3" ), N( 0.1 ) );
		Expect( f, "series.integral", N( 2.5 ), rates, N( 0.5 ) );
		Reject( f, "series.trailing_mean", "count", rates, I( 4 ) );
		Reject( f, "series.slope", "two", Row( "10" ) );
		Reject( f, "series.ema", "positive", rates, I( 0 ) );
		Reject( f, "series.sessions", "nondecreasing", Row( "2,1" ), I( 1 ) );
		Reject( f, "series.integral", "positive", rates, I( -1 ) );
	}

	static void Probability( List<string> f )
	{
		Expect( f, "probability.binomial", N( 0.2109375 ), N( 0.25 ), I( 4 ), I( 2 ) );
		Expect( f, "probability.binomial", N( 1 ), I( 0 ), I( 0 ), I( 0 ) );
		Expect( f, "probability.at_least", N( 0.26171875 ), N( 0.25 ), I( 4 ), I( 2 ) );
		Expect( f, "probability.at_least", N( 1 ), I( 1 ), I( 32 ), I( 32 ) );
		Expect( f, "probability.draw_chance", N( 0.7 ), I( 5 ), I( 2 ), I( 2 ) );
		Expect( f, "probability.draw_chance", N( 1 ), I( 5 ), I( 4 ), I( 2 ) );
		Expect( f, "probability.any", N( 0.64 ), Row( ".5,.2,.1" ) );
		Expect( f, "probability.bayes", N( 0.5 ), N( 0.1 ), N( 0.9 ), N( 0.1 ) );
		Expect( f, "probability.poisson", N( 0.180447044315 ), I( 2 ), I( 3 ) );
		Expect( f, "probability.wilson_lower", N( 0.722459831233 ), I( 10 ), I( 10 ) );
		Expect( f, "probability.entropy", N( 1.5 ), Row( "0,1,1,2" ) );
		Reject( f, "probability.any", "0 to 1", Row( "1,0,1.01" ) );
		Reject( f, "probability.binomial", "count", N( 0.5 ), I( 33 ), I( 1 ) );
		Reject( f, "probability.at_least", "count", N( 0.5 ), I( 2 ), I( 3 ) );
		Reject( f, "probability.draw_chance", "pool", I( 3 ), I( 2 ), I( 4 ) );
		Reject( f, "probability.bayes", "impossible", I( 1 ), I( 0 ), I( 1 ) );
		Reject( f, "probability.wilson_lower", "positive total", I( 0 ), I( 0 ) );
		Reject( f, "probability.entropy", "positive", Row( "0,0" ) );
	}

	static void Rating( List<string> f )
	{
		Expect( f, "rating.elo_expected", N( 0.090909090909 ), I( 1200 ), I( 1600 ) );
		Expect( f, "rating.elo_update", N( 1516 ), I( 1500 ), I( 1500 ), I( 1 ), I( 32 ) );
		Expect( f, "rating.adjusted_mean", N( 3.5 ), I( 5 ), I( 2 ), I( 3 ), I( 6 ) );
		Expect( f, "rating.adjusted_mean", N( 3 ), I( 0 ), I( 0 ), I( 3 ), I( 6 ) );
		Expect( f, "rating.head_to_head", N( 0.75 ), Row( "2,1" ), Row( "1,1" ) );
		Expect( f, "rating.retention", N( 0.5 ), Row( "3,0,5" ), Row( "0,5,3" ), I( 3 ) );
		Expect( f, "rating.conversion_z", N( 2.683281573 ), I( 8 ), I( 10 ), I( 2 ), I( 10 ) );
		Expect( f, "rating.effect_size", N( 2.598076211353 ), Row( "3,5" ), Row( "0,1,2" ) );
		Reject( f, "rating.retention", "threshold", Row( "1,2" ), Row( "3,4" ), I( 3 ) );
		Reject( f, "rating.conversion_z", "positive total", I( 2 ), I( 1 ), I( 1 ), I( 3 ) );
		Reject( f, "rating.effect_size", "spread", Row( "3,3" ), Row( "2,2" ) );
		Reject( f, "rating.elo_update", "0 to 1", I( 1 ), I( 2 ), I( 3 ), I( 4 ) );
	}

	static void Limits( List<string> f )
	{
		var full = "";
		for ( int i = 0; i < 32; i++ ) full += "1:1;";
		Expect( f, "samples.sum", N( 32 ), SBDataValue.Text( full ) );
		foreach ( var invalid in new[] { "", "0:;", "1:1;1:2", "2:1;", "1:1;2:2;;", full + "1:2;", new string( '1', 4097 ) } )
			Expect( f, "samples.valid", B( false ), SBDataValue.Text( invalid ) );
		foreach ( var bad in new[] { "1e4", "NaN", "Infinity", " 2", "1000000000000001", new string( '0', 33 ) } )
			Expect( f, "samples.valid", B( false ), Row( "1," + bad ) );
		Reject( f, "samples.mean", "text.pack", SBDataValue.Text( "" ) );
		Reject( f, "samples.min", "text.pack", Row( "1,2,bad" ) );
		Reject( f, "samples.sum", "result out of range", Row( "1000000000000000,1" ) );
		Reject( f, "series.forecast", "count", Row( "1,2" ), I( 4294967297L ) );
		Reject( f, "probability.poisson", "count", I( 5 ), I( -1 ) );
		Reject( f, "rating.elo_expected", "number", new SBValue( "number", "NaN" ), I( 1000 ) );
		Reject( f, "rating.elo_expected", "argument out of range", I( 1000000000000001L ), I( 1000 ) );
		Reject( f, "samples.unknown", "Unknown", Row( "1" ) );
	}
}
