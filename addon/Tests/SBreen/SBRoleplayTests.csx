public static class SBRoleplayTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Economy( failures );
		Inventory( failures );
		Progress( failures );
		Limits( failures );
		return failures;
	}

	static SBValue I( long value ) => SBDataValue.Int( value );
	static SBValue N( double value ) => SBDataValue.Number( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );
	static SBValue T( string value ) => SBDataValue.Text( value );

	static SBValue Row( string csv )
	{
		var args = new List<SBValue> { T( "" ), T( "" ) };
		if ( csv == "" ) return T( "" );
		foreach ( var field in csv.Split( ',' ) )
		{
			args[1] = T( field );
			args[0] = SBDataText.Call( "text.pack", args );
		}
		return args[0];
	}

	static List<SBValue> Args( SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null, SBValue g = null, SBValue h = null )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		if ( e is not null ) args.Add( e );
		if ( f is not null ) args.Add( f );
		if ( g is not null ) args.Add( g );
		if ( h is not null ) args.Add( h );
		return args;
	}

	static void Check( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null, SBValue g = null, SBValue h = null )
	{
		try
		{
			var actual = SBRoleplay.Call( name, Args( a, b, c, d, e, f, g, h ) );
			if ( actual.Kind == expected.Kind )
			{
				if ( actual.Text == expected.Text ) return;
				if ( expected.Kind == "number" && SuperuserArgumentParser.IsNumber( actual.Text )
					&& Math.Abs( SuperuserArgumentParser.ReadNumber( actual.Text ) - SuperuserArgumentParser.ReadNumber( expected.Text ) ) < 1e-9 ) return;
			}
			failures.Add( name + " expected " + expected.Kind + ":" + expected.Text + ", got " + actual.Kind + ":" + actual.Text );
		}
		catch ( Exception error )
		{
			failures.Add( name + " threw: " + error.Message );
		}
	}

	static void Reject( List<string> failures, string name, string reason, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null, SBValue g = null, SBValue h = null )
	{
		try { SBRoleplay.Call( name, Args( a, b, c, d, e, f, g, h ) ); failures.Add( name + " accepted invalid input: " + reason ); }
		catch ( Exception error ) { if ( !error.Message.Contains( reason ) ) failures.Add( name + " unexpected error: " + error.Message ); }
	}

	static void Economy( List<string> f )
	{
		Check( f, "economy.format", T( "$0" ), I( 0 ) );
		Check( f, "economy.format", T( "-$1,250" ), I( -1250 ) );
		Check( f, "economy.format", T( "1,000,000 cr" ), I( 1000000 ), T( " cr" ), B( false ) );
		Check( f, "economy.parse", I( -1250 ), T( "-$1,250" ) );
		Check( f, "economy.parse", I( 1000000 ), T( "1,000,000 cr" ), T( " cr" ) );
		Check( f, "economy.parse", I( -42 ), T( "$ -42" ) );
		Check( f, "economy.can_afford", B( true ), I( 105 ), I( 100 ), I( 500 ) );
		Check( f, "economy.can_afford", B( false ), I( 100 ), I( 100 ), I( 1 ) );
		Check( f, "economy.can_afford", B( true ), I( 1000000000000000L ), I( 900000000000000L ), I( 1111 ) );
		Check( f, "economy.spend", I( 899 ), I( 1000 ), I( 100 ), I( 50 ) );
		Check( f, "economy.spend", I( 895 ), I( 1000 ), I( 100 ), I( 500 ) );
		Check( f, "economy.transfer", I( 95 ), I( 200 ), I( 100 ), I( 500 ), I( 100 ) );
		Check( f, "economy.tax", I( 0 ), I( 500 ), I( 1000 ), I( 500 ) );
		Check( f, "economy.tax", I( 150 ), I( 2000 ), I( 1000 ), I( 500 ) );
		Check( f, "economy.bracket_tax", I( 1400 ), I( 10000 ), Row( "0,1000,5000" ), Row( "0,1000,2000" ) );
		Check( f, "economy.salary", I( 1125 ), I( 800 ), N( 1.5 ), I( 1000 ), I( 50 ) );
		Check( f, "economy.buy_max", I( 9 ), I( 1000 ), I( 100 ), I( 20 ), I( 500 ) );
		Check( f, "economy.buy_max", I( 5 ), I( 1000 ), I( 100 ), I( 5 ), I( 0 ) );
		Check( f, "economy.buy_max", I( 1000000000000000L ), I( 1000000000000000L ), I( 1 ) );
		Check( f, "economy.shop_total", I( 945 ), I( 100 ), I( 10 ), I( 1000 ), I( 500 ) );
		Check( f, "economy.sell_price", I( 290 ), I( 1000 ), N( 0.29 ), I( 10000 ) );
		Check( f, "economy.sell_price", I( 375 ), I( 1000 ), N( 0.75 ) );
		Check( f, "economy.markup", I( 150 ), I( 100 ), I( 2500 ), N( 1.2 ) );
		Check( f, "economy.exchange", I( 490 ), I( 200 ), N( 2.5 ), I( 200 ) );
		Check( f, "economy.interest", I( 1210 ), I( 1000 ), I( 1000 ), I( 2 ) );
		Check( f, "economy.interest", I( 1200 ), I( 1000 ), I( 1000 ), I( 2 ), B( false ) );
		Check( f, "economy.loan_payment", I( 25 ), I( 100 ), I( 0 ), I( 4 ) );
		Check( f, "economy.loan_payment", I( 341 ), I( 1000 ), I( 100 ), I( 3 ) );
		Check( f, "economy.split_bill", I( 34 ), I( 100 ), Row( "1,1,1" ), I( 0 ) );
		Check( f, "economy.split_bill", I( 33 ), I( 100 ), Row( "1,1,1" ), I( 2 ) );
		Check( f, "economy.split_bill", I( 5 ), I( 10 ), Row( "1,2,3" ), I( 2 ) );
		Check( f, "economy.upkeep", I( 0 ), I( 3 ), I( 50 ), I( 3 ) );
		Check( f, "economy.upkeep", I( 165 ), I( 6 ), I( 50 ), I( 3 ), I( 1000 ) );

		Reject( f, "economy.format", "16", I( 1 ), T( new string( '$', 17 ) ) );
		Reject( f, "economy.parse", "grouped", T( "$1,23" ) );
		Reject( f, "economy.parse", "currency", T( "$$100" ) );
		Reject( f, "economy.spend", "Insufficient", I( 100 ), I( 100 ), I( 1 ) );
		Reject( f, "economy.transfer", "reserve", I( 150 ), I( 100 ), I( 0 ), I( 100 ) );
		Reject( f, "economy.bracket_tax", "strictly increase", I( 1000 ), Row( "0,1000,1000" ), Row( "0,500,1000" ) );
		Reject( f, "economy.bracket_tax", "same length", I( 1000 ), Row( "0,1000" ), Row( "0" ) );
		Reject( f, "economy.shop_total", "range", I( 1000000000000L ), I( 10000 ) );
		Reject( f, "economy.split_bill", "outside", I( 100 ), Row( "1,2" ), I( 2 ) );
		Reject( f, "economy.split_bill", "positive", I( 100 ), Row( "1,0" ), I( 0 ) );
		Reject( f, "economy.loan_payment", "range", I( 100 ), I( 0 ), I( 361 ) );
	}

	static void Inventory( List<string> f )
	{
		Check( f, "inventory.stacks_needed", I( 0 ), I( 0 ), I( 16 ) );
		Check( f, "inventory.stacks_needed", I( 3 ), I( 33 ), I( 16 ) );
		Check( f, "inventory.stack_split", I( 7 ), I( 10 ), I( 8 ), I( 3 ) );
		Check( f, "inventory.stack_split", I( 0 ), I( 2 ), I( 5 ), I( 5 ) );
		Check( f, "inventory.merge_stacks", I( 6 ), I( 10 ), I( 14 ), I( 20 ) );
		Check( f, "inventory.total_weight", N( 14.5 ), Row( "2,3" ), Row( "2.5,3.166666666667" ) );
		Check( f, "inventory.can_carry", B( true ), N( 0.1 ), N( 0.1 ), I( 2 ), N( 0.3 ) );
		Check( f, "inventory.can_carry", B( false ), N( 0.1 ), N( 0.1 ), I( 3 ), N( 0.3 ) );
		Check( f, "inventory.can_carry", B( false ), N( 0 ), N( 1000000000000000L ), I( 2 ), N( 1000000000000000L ) );
		Check( f, "inventory.can_carry", B( false ), N( 0 ), N( 1000000000000000L ), I( 1000000000000000L ), N( 1000000000000000L ) );
		Check( f, "inventory.carry_max", I( 2 ), N( 0.1 ), N( 0.1 ), N( 0.3 ) );
		Check( f, "inventory.carry_max", I( 1 ), N( 0.1 ), N( 0.1 ), N( 0.3 ), I( 1 ) );
		Check( f, "inventory.carry_max", I( 1 ), N( 0 ), N( 1000000000000000L ), N( 1000000000000000L ) );
		Check( f, "inventory.carry_max", I( 1000000000000000L ), N( 0 ), N( 1 ), N( 1000000000000000L ) );
		Check( f, "inventory.carry_max", I( 3 ), N( 0 ), N( 0.333333333333 ), N( 1 ) );
		Check( f, "inventory.encumbrance", N( 0 ), N( 10 ), N( 20 ), N( 40 ) );
		Check( f, "inventory.encumbrance", N( 0.5 ), N( 30 ), N( 20 ), N( 40 ) );
		Check( f, "inventory.encumbrance", N( 1 ), N( 50 ), N( 20 ), N( 40 ) );

		var bag = T( "{\"wood\":\"12\",\"iron\":\"5\"}" );
		Check( f, "inventory.dict_count", I( 17 ), bag );
		Check( f, "inventory.dict_get", I( 12 ), bag, T( "wood" ) );
		Check( f, "inventory.dict_get", I( 0 ), bag, T( "gold" ) );
		Check( f, "inventory.dict_add", T( "{\"wood\":\"12\",\"iron\":\"5\",\"coal\":\"3\"}" ), bag, T( "coal" ), I( 3 ), I( 4 ), I( 20 ) );
		Check( f, "inventory.dict_take", T( "{\"iron\":\"5\"}" ), bag, T( "wood" ), I( 12 ) );
		Check( f, "inventory.dict_has_all", B( true ), bag, T( "{\"wood\":\"10\",\"iron\":\"5\"}" ) );
		Check( f, "inventory.dict_has_all", B( false ), bag, T( "{\"wood\":\"10\",\"gold\":\"1\"}" ) );
		Check( f, "inventory.dict_craft", T( "{\"wood\":\"2\",\"pickaxe\":\"1\"}" ), bag, T( "{\"wood\":\"10\",\"iron\":\"5\"}" ), T( "pickaxe" ), I( 1 ), I( 2 ), I( 10 ) );

		var slots = SBRoleplay.Call( "inventory.slot_add", Args( T( "" ), T( "wood" ), I( 25 ), I( 4 ), I( 10 ) ) );
		Check( f, "inventory.slot_count", I( 25 ), slots, T( "wood" ) );
		var taken = SBRoleplay.Call( "inventory.slot_take", Args( slots, T( "wood" ), I( 12 ) ) );
		Check( f, "inventory.slot_count", I( 13 ), taken );
		var topped = SBRoleplay.Call( "inventory.slot_add", Args( taken, T( "stone" ), I( 4 ), I( 4 ), I( 10 ) ) );
		Check( f, "inventory.slot_count", I( 4 ), topped, T( "stone" ) );
		Check( f, "inventory.slot_count", I( 17 ), topped );

		Check( f, "inventory.grid_fits", B( true ), T( "" ), I( 4 ), I( 4 ), I( 2 ), I( 2 ), I( 1 ), I( 1 ) );
		var placed = SBRoleplay.Call( "inventory.grid_place", Args( T( "" ), I( 4 ), I( 3 ), I( 2 ), I( 2 ), I( 1 ), I( 0 ) ) );
		Check( f, "inventory.grid_fits", B( false ), placed, I( 4 ), I( 3 ), I( 2 ), I( 2 ), I( 0 ), I( 0 ) );
		Check( f, "inventory.grid_fits", B( true ), placed, I( 4 ), I( 3 ), I( 1 ), I( 3 ), I( 3 ), I( 0 ) );
		var cleared = SBRoleplay.Call( "inventory.grid_place", Args( placed, I( 4 ), I( 3 ), I( 2 ), I( 2 ), I( 1 ), I( 0 ), B( false ) ) );
		if ( cleared.Text != "............" ) f.Add( "inventory.grid_place failed to clear grid cells." );

		Reject( f, "inventory.merge_stacks", "exceeds", I( 1 ), I( 11 ), I( 10 ) );
		Reject( f, "inventory.dict_count", "out of range", T( "{\"wood\":\"-1\"}" ) );
		Reject( f, "inventory.dict_add", "max_types", bag, T( "coal" ), I( 1 ), I( 2 ) );
		Reject( f, "inventory.dict_add", "max_stack", bag, T( "wood" ), I( 1 ), I( 4 ), I( 12 ) );
		Reject( f, "inventory.dict_take", "Not enough", bag, T( "wood" ), I( 13 ) );
		Reject( f, "inventory.dict_craft", "Missing", bag, T( "{\"iron\":\"6\"}" ), T( "anvil" ), I( 1 ) );
		Reject( f, "inventory.slot_add", "space", slots, T( "wood" ), I( 20 ), I( 4 ), I( 10 ) );
		Reject( f, "inventory.slot_take", "Not enough", slots, T( "wood" ), I( 26 ) );
		Reject( f, "inventory.grid_place", "occupied", placed, I( 4 ), I( 3 ), I( 1 ), I( 1 ), I( 1 ), I( 0 ) );
		Reject( f, "inventory.grid_place", "bounds", T( "" ), I( 4 ), I( 3 ), I( 2 ), I( 2 ), I( 3 ), I( 0 ) );
	}

	static void Progress( List<string> f )
	{
		Check( f, "progress.exp_xp_for_level", I( 0 ), I( 1 ), N( 100 ), N( 1.2 ) );
		Check( f, "progress.exp_xp_for_level", I( 220 ), I( 3 ), N( 100 ), N( 1.2 ) );
		Check( f, "progress.exp_xp_for_level", I( 364 ), I( 4 ), N( 100 ), N( 1.2 ) );
		Check( f, "progress.exp_xp_for_level", I( 400 ), I( 5 ), N( 100 ), N( 1.0 ) );
		Check( f, "progress.exp_level_for_xp", I( 2 ), I( 219 ), N( 100 ), N( 1.2 ) );
		Check( f, "progress.exp_level_for_xp", I( 3 ), I( 220 ), N( 100 ), N( 1.2 ) );
		Check( f, "progress.exp_progress", N( 0.5 ), I( 292 ), N( 100 ), N( 1.2 ) );
		Check( f, "progress.xp_to_next", I( 72 ), I( 292 ), N( 100 ), N( 1.2 ) );
		Check( f, "progress.xp_to_next", I( 0 ), I( 500 ), N( 100 ), N( 1.2 ), I( 3 ) );

		Check( f, "progress.poly_xp_for_level", I( 0 ), I( 1 ), N( 100 ), N( 2 ) );
		Check( f, "progress.poly_xp_for_level", I( 900 ), I( 4 ), N( 100 ), N( 2 ) );
		Check( f, "progress.poly_level_for_xp", I( 3 ), I( 899 ), N( 100 ), N( 2 ) );
		Check( f, "progress.poly_level_for_xp", I( 4 ), I( 900 ), N( 100 ), N( 2 ) );
		Check( f, "progress.poly_level_for_xp", I( 1000 ), I( 1000000000000000L ), N( 1 ), N( 2 ), I( 1000 ) );

		Check( f, "progress.tier_for_points", I( 2 ), I( 500 ), Row( "100,500,1500" ) );
		Check( f, "progress.tier_progress", N( 0.5 ), I( 50 ), Row( "100,500,1500" ) );
		Check( f, "progress.tier_progress", N( 0.25 ), I( 750 ), Row( "100,500,1500" ) );
		Check( f, "progress.tier_progress", N( 1 ), I( 2000 ), Row( "100,500,1500" ) );

		Check( f, "progress.unlock_level", B( true ), I( 12 ), I( 1 ), I( 10 ), I( 1 ) );
		Check( f, "progress.unlock_level", B( false ), I( 20 ), I( 0 ), I( 10 ), I( 1 ) );
		Check( f, "progress.skill_points", I( 5 ), I( 6 ), I( 2 ), I( 7 ), I( 2 ) );
		Check( f, "progress.respec_cost", I( 1650 ), I( 5 ), I( 500 ), I( 200 ), I( 1 ), I( 1000 ) );
		Check( f, "progress.prestige_bonus", N( 1.45 ), I( 3 ), I( 1500 ) );
		Check( f, "progress.prestige_bonus", N( 2.0 ), I( 20 ), I( 1500 ), I( 10000 ) );
		Check( f, "progress.prestige_keep", I( 12 ), I( 55 ), I( 50 ), I( 2 ) );
		Check( f, "progress.daily_streak", I( 4 ), I( 4 ), I( 0 ), I( 7 ) );
		Check( f, "progress.daily_streak", I( 5 ), I( 4 ), I( 1 ), I( 7 ) );
		Check( f, "progress.daily_streak", I( 1 ), I( 4 ), I( 2 ), I( 7 ) );
		Check( f, "progress.xp_rate_eta", N( 0 ), I( 0 ), I( 500 ), I( 60 ) );
		Check( f, "progress.xp_rate_eta", N( -1 ), I( 1000 ), I( 0 ), I( 60 ) );
		Check( f, "progress.xp_rate_eta", N( 120 ), I( 1000 ), I( 500 ), I( 60 ) );

		Reject( f, "progress.exp_xp_for_level", "range", I( 1000 ), N( 100 ), N( 2 ) );
		Reject( f, "progress.tier_progress", "strictly increase", I( 50 ), Row( "100,100,200" ) );
		Reject( f, "progress.skill_points", "exceed", I( 3 ), I( 2 ), I( 5 ) );
		Reject( f, "progress.prestige_keep", "below", I( 49 ), I( 50 ) );
	}

	static void Limits( List<string> f )
	{
		Reject( f, "economy.unknown", "Unknown", I( 1 ) );
		Reject( f, "roleplay.unknown", "Unknown", I( 1 ) );
		foreach ( var bad in new[] { "NaN", "Infinity", "1000000000000001", new string( '9', 64 ) } )
		{
			try { SBRoleplay.Call( "inventory.encumbrance", Args( new SBValue( "number", bad ), N( 10 ), N( 20 ) ) ); f.Add( "inventory.encumbrance accepted invalid number: " + bad ); }
			catch ( Exception error ) { if ( !error.Message.Contains( "number" ) && !error.Message.Contains( "range" ) ) f.Add( error.Message ); }
		}
		var broken = new string( (char)55296, 1 );
		Reject( f, "inventory.dict_get", "4096", T( "{}" ), T( broken ) );
		Reject( f, "economy.format", "4096", I( 1 ), T( broken ) );
	}
}
