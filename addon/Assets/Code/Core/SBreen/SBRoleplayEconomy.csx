/// <summary>Pure economy, shop, salary, tax and loan helpers.</summary>
public static class SBRoleplayEconomy
{
	public static SBValue Call( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "economy.format":
				return SBDataValue.Text( FormatCurrency( SBRoleplay.ReadInt( args, 0 ), Symbol( SBRoleplay.OptText( args, 1, "$" ) ), SBRoleplay.OptBool( args, 2, true ) ) );
			case "economy.parse":
				return SBDataValue.Int( ParseCurrency( SBRoleplay.ReadText( args, 0 ), Symbol( SBRoleplay.OptText( args, 1, "$" ) ) ) );
			case "economy.can_afford":
				return SBDataValue.Bool( CanAfford( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.NonnegInt( args, 1 ), SBRoleplay.OptInt( args, 2, 0, 0, 10000 ) ) );
			case "economy.spend":
				return SBDataValue.Int( Spend( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.NonnegInt( args, 1 ), SBRoleplay.OptInt( args, 2, 0, 0, 10000 ) ) );
			case "economy.transfer":
				return SBDataValue.Int( Transfer( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.PosInt( args, 1 ), SBRoleplay.OptInt( args, 2, 0, 0, 10000 ), SBRoleplay.OptInt( args, 3, 0, 0, SBRoleplay.Limit ) ) );
			case "economy.tax":
				var taxAmount = SBRoleplay.NonnegInt( args, 0 );
				var taxRate = SBRoleplay.BoundedInt( args, 1, 0, 10000 );
				var exempt = SBRoleplay.OptInt( args, 2, 0, 0, SBRoleplay.Limit );
				return SBDataValue.Int( taxAmount <= exempt ? 0 : SBRoleplay.BasisPoints( taxAmount - exempt, taxRate, false ) );
			case "economy.bracket_tax":
				return SBDataValue.Int( BracketTax( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.ReadText( args, 1 ), SBRoleplay.ReadText( args, 2 ) ) );
			case "economy.salary":
				return SBDataValue.Int( Salary( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.BoundedNumber( args, 1, 0, 1000 ), SBRoleplay.OptInt( args, 2, 0, 0, 10000 ), SBRoleplay.OptInt( args, 3, 0, 0, SBRoleplay.Limit ) ) );
			case "economy.buy_max":
				return SBDataValue.Int( BuyMax( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.PosInt( args, 1 ), SBRoleplay.OptInt( args, 2, SBRoleplay.Limit, 0, SBRoleplay.Limit ), SBRoleplay.OptInt( args, 3, 0, 0, 10000 ) ) );
			case "economy.shop_total":
				return SBDataValue.Int( ShopTotal( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.NonnegInt( args, 1 ), SBRoleplay.OptInt( args, 2, 0, 0, 10000 ), SBRoleplay.OptInt( args, 3, 0, 0, 10000 ) ) );
			case "economy.sell_price":
				var basePrice = SBRoleplay.NonnegInt( args, 0 );
				var condition = SBRoleplay.BoundedNumber( args, 1, 0, 1 );
				var buyback = SBRoleplay.OptInt( args, 2, 5000, 0, 10000 );
				return SBRoleplay.CheckedInt( Math.Floor( basePrice * condition * (buyback / 10000.0) + 1e-9 ), "Sell price out of range." );
			case "economy.markup":
				var cost = SBRoleplay.NonnegInt( args, 0 );
				var margin = SBRoleplay.BoundedInt( args, 1, 0, 100000 );
				var demand = SBRoleplay.OptNumber( args, 2, 1.0, 0.1, 10.0 );
				return SBRoleplay.CheckedInt( Math.Round( cost * (1.0 + margin / 10000.0) * demand, System.MidpointRounding.AwayFromZero ), "Markup price out of range." );
			case "economy.exchange":
				var exAmount = SBRoleplay.NonnegInt( args, 0 );
				var exRate = SBRoleplay.PosNumber( args, 1 );
				var exFee = SBRoleplay.OptInt( args, 2, 0, 0, 10000 );
				var grossDouble = Math.Floor( exAmount * exRate );
				if ( !double.IsFinite( grossDouble ) || grossDouble > SuperuserArgumentParser.MaximumMagnitude )
					throw new Exception( "Exchanged amount out of range." );
				var gross = (long)grossDouble;
				return SBDataValue.Int( gross - SBRoleplay.BasisPoints( gross, exFee, true ) );
			case "economy.interest":
				return SBDataValue.Int( Interest( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.BoundedInt( args, 1, 0, 10000 ), (int)SBRoleplay.BoundedInt( args, 2, 0, 32 ), SBRoleplay.OptBool( args, 3, true ) ) );
			case "economy.loan_payment":
				return SBDataValue.Int( LoanPayment( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.BoundedInt( args, 1, 0, 10000 ), (int)SBRoleplay.BoundedInt( args, 2, 1, 360 ) ) );
			case "economy.split_bill":
				return SBDataValue.Int( SplitBill( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.ReadText( args, 1 ), SBRoleplay.NonnegInt( args, 2 ) ) );
			case "economy.upkeep":
				return SBDataValue.Int( Upkeep( SBRoleplay.NonnegInt( args, 0 ), SBRoleplay.NonnegInt( args, 1 ), SBRoleplay.NonnegInt( args, 2 ), SBRoleplay.OptInt( args, 3, 0, 0, 10000 ) ) );
		}
		throw new Exception( "Unknown economy operation." );
	}

	static string Symbol( string symbol )
	{
		if ( symbol.Length > 16 ) throw new Exception( "Currency symbol cannot exceed 16 characters." );
		for ( var i = 0; i < symbol.Length; i++ )
			if ( char.IsControl( symbol[i] ) ) throw new Exception( "Currency symbol cannot contain control characters." );
		return symbol;
	}

	static string FormatCurrency( long amount, string symbol, bool prefix )
	{
		var digits = SuperuserArgumentParser.Whole( Math.Abs( amount ) );
		var grouped = new StringBuilder( digits.Length + digits.Length / 3 + symbol.Length + 1 );
		if ( amount < 0 ) grouped.Append( '-' );
		if ( prefix ) grouped.Append( symbol );
		var lead = digits.Length % 3;
		if ( lead == 0 ) lead = 3;
		grouped.Append( digits, 0, lead );
		for ( var i = lead; i < digits.Length; i += 3 )
		{
			grouped.Append( ',' );
			grouped.Append( digits, i, 3 );
		}
		if ( !prefix ) grouped.Append( symbol );
		return grouped.ToString();
	}

	static long ParseCurrency( string text, string symbol )
	{
		var span = text.Trim( ' ', '\t' );
		if ( span.Length == 0 ) throw new Exception( "Expected a currency amount." );
		var sign = 0;
		if ( span[0] == '-' || span[0] == '+' )
		{
			sign = span[0] == '-' ? -1 : 1;
			span = span.Substring( 1 ).TrimStart( ' ', '\t' );
		}
		if ( symbol.Length > 0 )
		{
			var trimmedSymbol = symbol.Trim( ' ', '\t' );
			if ( span.StartsWith( symbol, System.StringComparison.Ordinal ) )
				span = span.Substring( symbol.Length ).TrimStart( ' ', '\t' );
			else if ( span.EndsWith( symbol, System.StringComparison.Ordinal ) )
				span = span.Substring( 0, span.Length - symbol.Length ).TrimEnd( ' ', '\t' );
			else if ( trimmedSymbol.Length > 0 && span.StartsWith( trimmedSymbol, System.StringComparison.Ordinal ) )
				span = span.Substring( trimmedSymbol.Length ).TrimStart( ' ', '\t' );
			else if ( trimmedSymbol.Length > 0 && span.EndsWith( trimmedSymbol, System.StringComparison.Ordinal ) )
				span = span.Substring( 0, span.Length - trimmedSymbol.Length ).TrimEnd( ' ', '\t' );
		}
		if ( sign == 0 && span.Length > 0 && (span[0] == '-' || span[0] == '+') )
		{
			sign = span[0] == '-' ? -1 : 1;
			span = span.Substring( 1 ).TrimStart( ' ', '\t' );
		}
		if ( span.Length == 0 ) throw new Exception( "Expected currency digits." );
		long value = 0;
		var digits = 0;
		if ( span.IndexOf( ',' ) < 0 )
		{
			if ( span.Length > 18 ) throw new Exception( "Currency amount out of range." );
			for ( var i = 0; i < span.Length; i++ )
			{
				if ( span[i] < '0' || span[i] > '9' ) throw new Exception( "Invalid currency text." );
				value = value * 10 + (span[i] - '0');
			}
		}
		else
		{
			var groups = span.Split( ',' );
			if ( groups[0].Length < 1 || groups[0].Length > 3 ) throw new Exception( "Invalid grouped currency text." );
			for ( var g = 0; g < groups.Length; g++ )
			{
				var group = groups[g];
				if ( g > 0 && group.Length != 3 ) throw new Exception( "Invalid grouped currency text." );
				for ( var i = 0; i < group.Length; i++ )
				{
					if ( group[i] < '0' || group[i] > '9' || ++digits > 18 ) throw new Exception( "Invalid currency text." );
					value = value * 10 + (group[i] - '0');
				}
			}
		}
		if ( sign < 0 ) value = -value;
		if ( Math.Abs( value ) > SBRoleplay.Limit ) throw new Exception( "Currency amount out of range." );
		return value;
	}

	static bool CanAfford( long balance, long price, long feeBps )
	{
		if ( price > balance ) return false;
		return SBRoleplay.BasisPoints( price, feeBps, true ) <= balance - price;
	}

	static long Spend( long balance, long price, long feeBps )
	{
		var fee = SBRoleplay.BasisPoints( price, feeBps, true );
		if ( price > balance || fee > balance - price ) throw new Exception( "Insufficient funds." );
		return balance - price - fee;
	}

	static long Transfer( long balance, long amount, long taxBps, long minKeep )
	{
		if ( balance < minKeep || amount > balance - minKeep ) throw new Exception( "Insufficient funds above minimum reserve." );
		return amount - SBRoleplay.BasisPoints( amount, taxBps, false );
	}

	static long BracketTax( long income, string thresholdRow, string rateRow )
	{
		var thresholds = SBRoleplay.PackedInts( thresholdRow, false, true, 0, SBRoleplay.Limit );
		var rates = SBRoleplay.PackedInts( rateRow, false, false, 0, 10000 );
		if ( thresholds.Count != rates.Count ) throw new Exception( "Bracket thresholds and rates must have the same length." );
		long total = 0;
		for ( var i = 0; i < thresholds.Count; i++ )
		{
			if ( income <= thresholds[i] ) break;
			var upper = i + 1 < thresholds.Count ? Math.Min( income, thresholds[i + 1] ) : income;
			total += SBRoleplay.BasisPoints( upper - thresholds[i], rates[i], false );
		}
		return total;
	}

	static long Salary( long basePay, double multiplier, long taxBps, long bonus )
	{
		var scaled = Math.Floor( basePay * multiplier );
		if ( !double.IsFinite( scaled ) || scaled > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( "Salary out of range." );
		var whole = (long)scaled;
		if ( bonus > SBRoleplay.Limit - whole ) throw new Exception( "Salary out of range." );
		var gross = whole + bonus;
		return gross - SBRoleplay.BasisPoints( gross, taxBps, false );
	}

	static long BuyMax( long balance, long unitPrice, long limit, long feeBps )
	{
		var high = Math.Min( balance / unitPrice, limit );
		if ( feeBps == 0 || high == 0 ) return high;
		long low = 0;
		for ( var i = 0; i < 50 && low < high; i++ )
		{
			var mid = (low + high + 1) / 2;
			var subtotal = mid * unitPrice;
			if ( SBRoleplay.BasisPoints( subtotal, feeBps, true ) <= balance - subtotal ) low = mid;
			else high = mid - 1;
		}
		return low;
	}

	static long ShopTotal( long unitPrice, long quantity, long discountBps, long taxBps )
	{
		if ( unitPrice > 0 && quantity > SBRoleplay.Limit / unitPrice )
			throw new Exception( "Shop subtotal out of range." );
		var subtotal = unitPrice * quantity;
		var discounted = subtotal - SBRoleplay.BasisPoints( subtotal, discountBps, false );
		var tax = SBRoleplay.BasisPoints( discounted, taxBps, true );
		if ( tax > SBRoleplay.Limit - discounted ) throw new Exception( "Shop total out of range." );
		return discounted + tax;
	}

	static long Interest( long principal, long rateBps, int periods, bool compound )
	{
		if ( !compound )
		{
			var perPeriod = SBRoleplay.BasisPoints( principal, rateBps, false );
			if ( perPeriod > 0 && periods > (SBRoleplay.Limit - principal) / perPeriod )
				throw new Exception( "Interest balance out of range." );
			return principal + periods * perPeriod;
		}
		var balance = principal;
		for ( var i = 0; i < periods; i++ )
		{
			var delta = SBRoleplay.BasisPoints( balance, rateBps, false );
			if ( delta > SBRoleplay.Limit - balance ) throw new Exception( "Interest balance out of range." );
			balance += delta;
		}
		return balance;
	}

	static long LoanPayment( long principal, long rateBps, int periods )
	{
		if ( principal == 0 ) return 0;
		if ( rateBps == 0 ) return (principal + periods - 1) / periods;
		var rate = rateBps / 10000.0;
		var denom = 1.0 - Math.Pow( 1.0 + rate, -periods );
		var payment = Math.Ceiling( principal * rate / denom );
		if ( !double.IsFinite( payment ) || payment > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( "Loan payment out of range." );
		return (long)payment;
	}

	static long SplitBill( long total, string weightRow, long index )
	{
		var weights = SBRoleplay.PackedNumbers( weightRow, false );
		if ( index >= weights.Count ) throw new Exception( "Split index outside party weights." );
		double sum = 0;
		double c = 0;
		for ( var i = 0; i < weights.Count; i++ )
		{
			var y = weights[i] - c;
			var t = sum + y;
			c = (t - sum) - y;
			sum = t;
		}
		if ( !double.IsFinite( sum ) || sum <= 0 ) throw new Exception( "Split weights sum out of range." );
		var shares = new long[weights.Count];
		var remainders = new double[weights.Count];
		long allocated = 0;
		for ( var i = 0; i < weights.Count; i++ )
		{
			var exact = total * (weights[i] / sum);
			shares[i] = (long)Math.Floor( exact );
			remainders[i] = exact - shares[i];
			allocated += shares[i];
		}
		while ( allocated > total )
		{
			var drop = -1;
			for ( var i = weights.Count - 1; i >= 0; i-- )
			{
				if ( shares[i] <= 0 ) continue;
				if ( drop < 0 || remainders[i] < remainders[drop] ) drop = i;
			}
			shares[drop]--;
			allocated--;
		}
		var used = new bool[weights.Count];
		while ( allocated < total )
		{
			var best = -1;
			for ( var i = 0; i < weights.Count; i++ )
			{
				if ( used[i] ) continue;
				if ( best < 0 || remainders[i] > remainders[best] ) best = i;
			}
			if ( best < 0 )
			{
				for ( var i = 0; i < weights.Count; i++ ) used[i] = false;
				continue;
			}
			shares[best]++;
			used[best] = true;
			allocated++;
		}
		return shares[(int)index];
	}

	static long Upkeep( long assets, long unitCost, long freeSlots, long surchargeBps )
	{
		if ( assets <= freeSlots ) return 0;
		var extra = assets - freeSlots;
		if ( unitCost > 0 && extra > SBRoleplay.Limit / unitCost )
			throw new Exception( "Upkeep cost out of range." );
		var baseCost = extra * unitCost;
		if ( surchargeBps == 0 || extra == 1 || unitCost == 0 ) return baseCost;
		var pairs = (double)extra * (extra - 1) / 2.0;
		var surcharge = Math.Ceiling( unitCost * pairs * (surchargeBps / 10000.0) );
		if ( !double.IsFinite( surcharge ) || surcharge > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( "Upkeep cost out of range." );
		var extraFee = (long)surcharge;
		if ( extraFee > SBRoleplay.Limit - baseCost ) throw new Exception( "Upkeep cost out of range." );
		return baseCost + extraFee;
	}
}
