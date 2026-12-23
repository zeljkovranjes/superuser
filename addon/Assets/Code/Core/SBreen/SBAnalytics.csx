/// <summary>Pure analytics over caller-supplied scalars. Ordered rows run oldest to newest; paired rows share indices.</summary>
public static class SBAnalytics
{
	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( name == "samples.valid" ) return SBDataValue.Bool( Parse( args[0] ) is not null );
		if ( name == "samples.add" ) return AddRows( args[0], args[1] );
		if ( name == "samples.scale" ) return ScaleRow( args );
		if ( name.StartsWith( "samples." ) ) return Samples( name, args );
		if ( name.StartsWith( "series." ) ) return Series( name, args );
		if ( name.StartsWith( "probability." ) ) return Number( Probability( name, args ) );
		if ( name.StartsWith( "rating." ) ) return Number( Rating( name, args ) );
		throw new Exception( "Unknown analytics operation." );
	}

	static bool InRange( double value ) => double.IsFinite( value ) && Math.Abs( value ) <= SuperuserArgumentParser.MaximumMagnitude;

	static SBValue Number( double value )
	{
		if ( !InRange( value ) ) throw new Exception( "Analytics result out of range." );
		return SBDataValue.Number( value );
	}

	static double Read( SBValue arg )
	{
		if ( !SBChecker.Number( arg.Kind ) || !SuperuserArgumentParser.IsNumber( arg.Text ) ) throw new Exception( "Expected a number." );
		var value = SuperuserArgumentParser.ReadNumber( arg.Text );
		if ( !InRange( value ) ) throw new Exception( "Analytics argument out of range." );
		return value;
	}

	static double Positive( SBValue arg )
	{
		var value = Read( arg );
		if ( value <= 0 ) throw new Exception( "Expected a positive number." );
		return value;
	}

	static double Unit( double value )
	{
		if ( value < 0 || value > 1 ) throw new Exception( "Expected a value from 0 to 1." );
		return value;
	}

	static long Count( SBValue arg )
	{
		if ( arg.Kind != "int" || arg.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( arg.Text ) ) throw new Exception( "Expected an integer count." );
		var count = SuperuserArgumentParser.ReadInteger( arg.Text );
		if ( count < 0 || count > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Sample count out of range." );
		return count;
	}

	// Check the long before narrowing. No count used to control a loop may exceed MaximumItems.
	static int Size( SBValue arg, int minimum, int maximum )
	{
		var count = Count( arg );
		if ( count < minimum || count > maximum ) throw new Exception( "Sample or trial count out of range." );
		return (int)count;
	}

	static List<string> Fields( SBValue arg )
	{
		if ( !SBChecker.Text( arg.Kind ) ) throw new Exception( "Expected a numeric text.pack row." );
		var fields = SBDatasets.Unpack( arg.Text, 32 );
		return fields is null || fields.Count == 0 ? null : fields;
	}

	static List<double> Parse( SBValue arg )
	{
		var fields = Fields( arg );
		if ( fields is null ) return null;
		var values = new List<double>( fields.Count );
		foreach ( var field in fields )
		{
			if ( !SuperuserArgumentParser.IsNumber( field ) ) return null;
			var value = SuperuserArgumentParser.ReadNumber( field );
			if ( !InRange( value ) ) return null;
			values.Add( value );
		}
		return values;
	}

	static List<double> Row( SBValue arg )
	{
		var values = Parse( arg );
		if ( values is null ) throw new Exception( "Expected 1 to 32 plain numbers in a text.pack row." );
		return values;
	}

	static List<double> Paired( SBValue arg, int count )
	{
		var values = Row( arg );
		if ( values.Count != count ) throw new Exception( "Paired rows must have the same length." );
		return values;
	}

	static string FormatScalar( double value )
	{
		if ( !InRange( value ) ) throw new Exception( "Analytics result out of range." );
		var whole = Math.Round( value );
		if ( Math.Abs( value - whole ) < 1e-9 && whole >= -900000000000000.0 && whole <= 900000000000000.0 )
			return SuperuserArgumentParser.Whole( (long)whole );
		return SuperuserArgumentParser.Format( Math.Round( value, 4 ) );
	}

	static SBValue AddRows( SBValue leftArg, SBValue rightArg )
	{
		if ( !SBChecker.Text( leftArg.Kind ) || !SBChecker.Text( rightArg.Kind ) ) throw new Exception( "Expected a numeric text.pack row." );
		var leftEmpty = leftArg.Text.Length == 0;
		var rightEmpty = rightArg.Text.Length == 0;
		if ( leftEmpty && rightEmpty ) return SBDataValue.Text( "" );
		if ( leftEmpty ) { Row( rightArg ); return rightArg; }
		if ( rightEmpty ) { Row( leftArg ); return leftArg; }
		var left = Row( leftArg );
		var right = Paired( rightArg, left.Count );
		var outFields = new List<string>( left.Count );
		for ( int i = 0; i < left.Count; i++ ) outFields.Add( FormatScalar( left[i] + right[i] ) );
		return SBDataValue.Text( SBDatasets.Pack( outFields ) );
	}

	static SBValue ScaleRow( List<SBValue> args )
	{
		if ( !SBChecker.Text( args[0].Kind ) ) throw new Exception( "Expected a numeric text.pack row." );
		var factor = Read( args[1] );
		var mode = args.Count > 2 ? args[2].Text : "";
		if ( mode != "" && mode != "floor" && mode != "round" ) throw new Exception( "Scale mode must be floor or round." );
		if ( args[0].Text.Length == 0 ) return SBDataValue.Text( "" );
		var values = Row( args[0] );
		var outFields = new List<string>( values.Count );
		for ( int i = 0; i < values.Count; i++ )
		{
			var v = values[i] * factor;
			if ( !InRange( v ) ) throw new Exception( "Analytics result out of range." );
			if ( mode == "floor" ) v = Math.Floor( v );
			else if ( mode == "round" ) v = Math.Round( v, System.MidpointRounding.AwayFromZero );
			outFields.Add( FormatScalar( v ) );
		}
		return SBDataValue.Text( SBDatasets.Pack( outFields ) );
	}

	// Compensate cancellation, including a small value between two large opposing scores.
	static double Sum( List<double> values, int start, int end )
	{
		var total = 0.0;
		var correction = 0.0;
		for ( int i = start; i < end; i++ )
		{
			var x = values[i];
			var next = total + x;
			correction += Math.Abs( total ) >= Math.Abs( x ) ? (total - next) + x : (x - next) + total;
			total = next;
		}
		return total + correction;
	}

	static double Mean( List<double> values ) => Sum( values, 0, values.Count ) / values.Count;

	// Parsed lists are private to this call. Remove a common offset before averaging so
	// closely spaced samples at large absolute timestamps retain their spread.
	static double Center( List<double> values )
	{
		if ( values.Count < 2 ) throw new Exception( "At least two samples required." );
		var origin = values[0];
		for ( int i = 0; i < values.Count; i++ ) values[i] -= origin;
		var mean = Mean( values );
		var squares = 0.0;
		for ( int i = 0; i < values.Count; i++ )
		{
			var delta = values[i] - mean;
			values[i] = delta;
			squares += delta * delta;
		}
		return squares;
	}

	static double Quantile( List<double> sorted, double fraction )
	{
		var position = fraction * (sorted.Count - 1);
		var lower = (int)position;
		if ( lower == sorted.Count - 1 ) return sorted[lower];
		return sorted[lower] + (position - lower) * (sorted[lower + 1] - sorted[lower]);
	}

	static double Weight( List<double> weights )
	{
		var total = 0.0;
		foreach ( var weight in weights )
		{
			if ( weight < 0 ) throw new Exception( "Weights cannot be negative." );
			total += weight;
		}
		if ( total == 0 ) throw new Exception( "Expected positive total weight." );
		return total;
	}

	static SBValue Samples( string name, List<SBValue> args )
	{
		var row = Row( args[0] );
		var n = row.Count;
		switch ( name )
		{
			case "samples.sum": return Number( Sum( row, 0, n ) );
			case "samples.mean": return Number( Mean( row ) );
			case "samples.min":
			case "samples.max":
				var extreme = row[0];
				var minimum = name == "samples.min";
				for ( int i = 1; i < n; i++ ) extreme = minimum ? Math.Min( row[i], extreme ) : Math.Max( row[i], extreme );
				return Number( extreme );
			case "samples.percentile":
				var percent = Read( args[1] );
				if ( percent < 0 || percent > 100 ) throw new Exception( "Percentile must be from 0 to 100." );
				row.Sort();
				return Number( Quantile( row, percent / 100.0 ) );
			case "samples.percentile_rank":
				var value = Read( args[1] );
				var below = 0.0;
				foreach ( var sample in row ) below += sample < value ? 1.0 : sample == value ? 0.5 : 0.0;
				return Number( 100.0 * below / n );
			case "samples.trimmed_mean":
				var trim = Size( args[1], 0, (n - 1) / 2 );
				row.Sort();
				return Number( Sum( row, trim, n - trim ) / (n - 2 * trim) );
			case "samples.weighted_mean":
				var weights = Paired( args[1], n );
				var total = Weight( weights );
				for ( int i = 0; i < n; i++ ) row[i] *= weights[i];
				return Number( Sum( row, 0, n ) / total );
			case "samples.deviation": return Number( Math.Sqrt( Center( row ) / (n - 1) ) );
			case "samples.mad":
				row.Sort();
				var median = Quantile( row, 0.5 );
				for ( int i = 0; i < n; i++ ) row[i] = Math.Abs( row[i] - median );
				row.Sort();
				return Number( Quantile( row, 0.5 ) );
			case "samples.z_score":
				var offset = Read( args[1] ) - row[0];
				var deviation = Math.Sqrt( Center( row ) / (n - 1) );
				if ( deviation == 0 ) throw new Exception( "A z-score requires nonzero spread." );
				return Number( (offset + row[0]) / deviation );
			case "samples.outlier":
				if ( n < 4 ) throw new Exception( "At least four samples required for outlier fences." );
				var probe = Read( args[1] );
				row.Sort();
				var lower = Quantile( row, 0.25 );
				var upper = Quantile( row, 0.75 );
				var margin = 1.5 * (upper - lower);
				return SBDataValue.Bool( probe < lower - margin || probe > upper + margin );
			case "samples.rmse":
			case "samples.rms":
				if ( name == "samples.rmse" )
				{
					var predicted = Paired( args[1], n );
					for ( int i = 0; i < n; i++ ) row[i] -= predicted[i];
				}
				var squares = 0.0;
				foreach ( var error in row ) squares += error * error;
				return Number( Math.Sqrt( squares / n ) );
			case "samples.correlation":
				var second = Paired( args[1], n );
				var scale = Math.Sqrt( Center( row ) * Center( second ) );
				if ( scale == 0 ) throw new Exception( "Correlation requires two varying rows." );
				for ( int i = 0; i < n; i++ ) row[i] *= second[i];
				return Number( Math.Clamp( Sum( row, 0, n ) / scale, -1.0, 1.0 ) );
		}
		throw new Exception( "Unknown samples operation." );
	}

	static SBValue Sessions( SBValue times, SBValue idle )
	{
		var fields = Fields( times );
		if ( fields is null ) throw new Exception( "Expected 1 to 32 plain numbers in a text.pack row." );
		Positive( idle );
		var sessions = 1;
		string previous = null;
		foreach ( var time in fields )
		{
			SBDatasets.DecimalValue( time );
			if ( previous is not null )
			{
				if ( SBGameMath.GapAtLeast( time, previous, idle.Text ) ) sessions++;
				else if ( !SBGameMath.GapAtLeast( time, previous, "0" ) ) throw new Exception( "Session times must be nondecreasing." );
			}
			previous = time;
		}
		return SBDataValue.Int( sessions );
	}

	static SBValue Series( string name, List<SBValue> args )
	{
		if ( name == "series.sessions" ) return Sessions( args[0], args[1] );
		var row = Row( args[0] );
		var n = row.Count;
		switch ( name )
		{
			case "series.trailing_mean":
				var window = Size( args[1], 1, n );
				return Number( Sum( row, n - window, n ) / window );
			case "series.ema":
				var alpha = Unit( Positive( args[1] ) );
				var average = row[0];
				for ( int i = 1; i < n; i++ ) average = alpha * row[i] + (1.0 - alpha) * average;
				return Number( average );
			case "series.slope":
			case "series.forecast":
				if ( n < 2 ) throw new Exception( "A trend requires two samples." );
				// Pair equidistant points around the mean index; sum of squared offsets is n(n²-1)/12.
				var midpoint = (n - 1) * 0.5;
				var trend = 0.0;
				for ( int i = 0; i < n / 2; i++ ) trend += (midpoint - i) * (row[n - 1 - i] - row[i]);
				var slope = 12.0 * trend / (n * (n * n - 1));
				if ( name == "series.slope" ) return Number( slope );
				return Number( Mean( row ) + slope * (midpoint + Size( args[1], 1, SBVm.MaximumItems )) );
			case "series.jitter":
				if ( n < 2 ) throw new Exception( "Jitter requires two samples." );
				var change = 0.0;
				for ( int i = 1; i < n; i++ ) change += Math.Abs( row[i] - row[i - 1] );
				return Number( change / (n - 1) );
			case "series.drawdown":
				var peak = row[0];
				var drop = 0.0;
				for ( int i = 1; i < n; i++ )
				{
					peak = Math.Max( peak, row[i] );
					drop = Math.Max( drop, peak - row[i] );
				}
				return Number( drop );
			case "series.streak":
			case "series.longest_streak":
				var minimum = Read( args[1] );
				var run = 0;
				var best = 0;
				foreach ( var sample in row )
				{
					run = sample >= minimum ? run + 1 : 0;
					if ( run > best ) best = run;
				}
				return SBDataValue.Int( name == "series.streak" ? run : best );
			case "series.crossings":
				var threshold = Read( args[1] );
				var crossings = 0;
				for ( int i = 1; i < n; i++ ) if ( (row[i] < threshold) != (row[i - 1] < threshold) ) crossings++;
				return SBDataValue.Int( crossings );
			case "series.integral":
				if ( n < 2 ) throw new Exception( "An integral requires two samples." );
				row[0] *= 0.5;
				row[n - 1] *= 0.5;
				return Number( Sum( row, 0, n ) * Positive( args[1] ) );
		}
		throw new Exception( "Unknown series operation." );
	}

	static double Binomial( List<SBValue> args, bool tail )
	{
		var chance = Unit( Read( args[0] ) );
		var trials = Size( args[1], 0, SBVm.MaximumItems );
		var hits = Size( args[2], 0, trials );
		if ( tail && hits == 0 ) return 1.0;
		var result = 0.0;
		var combinations = 1.0;
		for ( int k = 0; k <= trials; k++ )
		{
			if ( k >= hits )
			{
				result += combinations * Math.Pow( chance, k ) * Math.Pow( 1.0 - chance, trials - k );
				if ( !tail ) break;
			}
			combinations = combinations * (trials - k) / (k + 1);
		}
		return Math.Min( 1.0, result );
	}

	static double Successes( SBValue arg, long total )
	{
		var count = Count( arg );
		if ( total == 0 || count > total ) throw new Exception( "Successes must be within a positive total." );
		return count;
	}

	static double Probability( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "probability.binomial": return Binomial( args, false );
			case "probability.at_least": return Binomial( args, true );
			case "probability.draw_chance":
				var pool = Count( args[0] );
				var targets = Successes( args[1], pool );
				var draws = Size( args[2], 0, SBVm.MaximumItems );
				if ( draws > pool ) throw new Exception( "Draws cannot exceed the pool." );
				if ( draws > pool - targets ) return 1.0;
				var found = 0.0;
				for ( int i = 0; i < draws; i++ ) found += (1.0 - found) * targets / (pool - i);
				return found;
			case "probability.any":
				var any = 0.0;
				foreach ( var chance in Row( args[0] ) ) any += (1.0 - any) * Unit( chance );
				return any;
			case "probability.bayes":
				var prior = Unit( Read( args[0] ) );
				var positive = prior * Unit( Read( args[1] ) );
				var signal = positive + (1.0 - prior) * Unit( Read( args[2] ) );
				if ( signal == 0 ) throw new Exception( "Conditioning signal is impossible." );
				return positive / signal;
			case "probability.poisson":
				var expected = Read( args[0] );
				if ( expected < 0 ) throw new Exception( "Expected event count must be nonnegative." );
				var events = Size( args[1], 0, SBVm.MaximumItems );
				var mass = Math.Exp( -expected );
				for ( int i = 1; i <= events; i++ ) mass *= expected / i;
				return mass;
			case "probability.wilson_lower":
				var total = Count( args[1] );
				var hits = Successes( args[0], total );
				if ( hits == 0 ) return 0.0;
				var p = hits / total;
				var z = 1.96;
				return (hits + 0.5 * z * z - z * Math.Sqrt( hits * (1.0 - p) + 0.25 * z * z )) / (total + z * z);
			case "probability.entropy":
				var weights = Row( args[0] );
				var sum = Weight( weights );
				var entropy = 0.0;
				foreach ( var weight in weights )
				{
					if ( weight == 0 ) continue;
					var share = weight / sum;
					entropy -= share * Math.Log2( share );
				}
				return entropy;
		}
		throw new Exception( "Unknown probability operation." );
	}

	static double Rating( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "rating.elo_expected":
			case "rating.elo_update":
				var player = Read( args[0] );
				var opponent = Read( args[1] );
				// Keep the exponent nonpositive even for widely separated ratings.
				var ratio = Math.Pow( 10.0, -Math.Abs( opponent - player ) / 400.0 );
				var expected = (player < opponent ? ratio : 1.0) / (1.0 + ratio);
				if ( name == "rating.elo_expected" ) return expected;
				return player + Positive( args[3] ) * (Unit( Read( args[2] ) ) - expected);
			case "rating.adjusted_mean":
				var mean = Read( args[0] );
				var count = Count( args[1] );
				var prior = Read( args[2] );
				var strength = Positive( args[3] );
				return count == 0 ? prior : (mean * count + prior * strength) / (count + strength);
			case "rating.head_to_head":
			case "rating.retention":
				var before = Row( args[0] );
				var after = Paired( args[1], before.Count );
				var score = 0.0;
				if ( name == "rating.head_to_head" )
				{
					for ( int i = 0; i < before.Count; i++ ) score += before[i] > after[i] ? 1.0 : before[i] == after[i] ? 0.5 : 0.0;
					return score / before.Count;
				}
				var minimum = Read( args[2] );
				var eligible = 0;
				for ( int i = 0; i < before.Count; i++ )
				{
					if ( before[i] < minimum ) continue;
					eligible++;
					if ( after[i] >= minimum ) score++;
				}
				if ( eligible == 0 ) throw new Exception( "No players met the initial threshold." );
				return score / eligible;
			case "rating.conversion_z":
				var total = Count( args[1] );
				var hits = Successes( args[0], total );
				var control = Count( args[3] );
				var baseline = Successes( args[2], control );
				var pooled = (hits + baseline) / (total + control);
				if ( pooled == 0 || pooled == 1 ) return 0.0;
				return (hits / total - baseline / control) / Math.Sqrt( pooled * (1.0 - pooled) * (1.0 / total + 1.0 / control) );
			case "rating.effect_size":
				var first = Row( args[0] );
				var second = Row( args[1] );
				var difference = Mean( first ) - Mean( second );
				var spread = Math.Sqrt( (Center( first ) + Center( second )) / (first.Count + second.Count - 2) );
				if ( spread == 0 ) throw new Exception( "Effect size requires nonzero pooled spread." );
				return difference / spread;
		}
		throw new Exception( "Unknown rating operation." );
	}
}
