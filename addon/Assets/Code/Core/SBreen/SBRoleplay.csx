/// <summary>Stateless scalar roleplay helpers for economy, inventory and progression. Bounded to 32 items and 4096 chars.</summary>
public static class SBRoleplay
{
	public const long Limit = (long)SuperuserArgumentParser.MaximumMagnitude;

	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( name.StartsWith( "economy." ) ) return SBRoleplayEconomy.Call( name, args );
		if ( name.StartsWith( "inventory." ) ) return SBRoleplayInventory.Call( name, args );
		if ( name.StartsWith( "progress." ) ) return SBRoleplayProgress.Call( name, args );
		throw new Exception( "Unknown roleplay operation." );
	}

	public static long ReadInt( List<SBValue> args, int index )
	{
		if ( index >= args.Count ) throw new Exception( "Missing integer argument." );
		var v = args[index];
		if ( v.Kind != "int" || v.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( v.Text ) )
			throw new Exception( "Expected a whole integer." );
		var n = SuperuserArgumentParser.ReadInteger( v.Text );
		if ( Math.Abs( n ) > Limit ) throw new Exception( "Integer out of range." );
		return n;
	}

	public static long NonnegInt( List<SBValue> args, int index )
	{
		var n = ReadInt( args, index );
		if ( n < 0 ) throw new Exception( "Expected a nonnegative integer." );
		return n;
	}

	public static long PosInt( List<SBValue> args, int index )
	{
		var n = ReadInt( args, index );
		if ( n <= 0 ) throw new Exception( "Expected a positive integer." );
		return n;
	}

	public static long BoundedInt( List<SBValue> args, int index, long min, long max )
	{
		var n = ReadInt( args, index );
		if ( n < min || n > max ) throw new Exception( "Integer argument out of range." );
		return n;
	}

	public static long OptInt( List<SBValue> args, int index, long fallback, long min, long max )
		=> args.Count <= index ? fallback : BoundedInt( args, index, min, max );

	public static double ReadNumber( List<SBValue> args, int index )
	{
		if ( index >= args.Count ) throw new Exception( "Missing numeric argument." );
		var v = args[index];
		if ( !SBChecker.Number( v.Kind ) || !SuperuserArgumentParser.IsNumber( v.Text ) || v.Kind == "int" && !SuperuserArgumentParser.IsInteger( v.Text ) )
			throw new Exception( "Expected a number." );
		var n = SuperuserArgumentParser.ReadNumber( v.Text );
		if ( !double.IsFinite( n ) || Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( "Number out of range." );
		return n;
	}

	public static double NonnegNumber( List<SBValue> args, int index )
	{
		var n = ReadNumber( args, index );
		if ( n < 0 ) throw new Exception( "Expected a nonnegative number." );
		return n;
	}

	public static double PosNumber( List<SBValue> args, int index )
	{
		var n = ReadNumber( args, index );
		if ( n <= 0 ) throw new Exception( "Expected a positive number." );
		return n;
	}

	public static double BoundedNumber( List<SBValue> args, int index, double min, double max )
	{
		var n = ReadNumber( args, index );
		if ( n < min || n > max ) throw new Exception( "Numeric argument out of range." );
		return n;
	}

	public static double OptNumber( List<SBValue> args, int index, double fallback, double min, double max )
		=> args.Count <= index ? fallback : BoundedNumber( args, index, min, max );

	public static bool OptBool( List<SBValue> args, int index, bool fallback )
	{
		if ( args.Count <= index ) return fallback;
		var v = args[index];
		if ( v.Kind != "bool" || v.Text != "true" && v.Text != "false" )
			throw new Exception( "Expected a boolean." );
		return v.Text == "true";
	}

	public static string ReadText( List<SBValue> args, int index )
	{
		if ( index >= args.Count ) throw new Exception( "Missing text argument." );
		var v = args[index];
		if ( !SBChecker.Text( v.Kind ) || !SBDatasets.ValidText( v.Text ) )
			throw new Exception( "Expected well-formed text within 4096 characters." );
		return v.Text;
	}

	public static string OptText( List<SBValue> args, int index, string fallback )
		=> args.Count <= index ? fallback : ReadText( args, index );

	// Split whole units and remainder so large amounts multiplied by basis points never overflow a long.
	public static long BasisPoints( long amount, long rate, bool roundUp )
	{
		if ( rate < 0 || rate > 10000 ) throw new Exception( "Basis points must be 0 to 10000." );
		return amount / 10000 * rate + (amount % 10000 * rate + (roundUp ? 9999 : 0)) / 10000;
	}

	public static List<long> PackedInts( string row, bool nondecreasing, bool strictlyIncreasing, long min, long max )
	{
		var fields = SBDatasets.Fields( row );
		if ( fields.Count == 0 ) throw new Exception( "Expected 1 to 32 packed integers." );
		var result = new List<long>( fields.Count );
		for ( var i = 0; i < fields.Count; i++ )
		{
			var field = fields[i];
			if ( field.Length > 19 || !SuperuserArgumentParser.IsInteger( field ) )
				throw new Exception( "Expected packed whole integers." );
			var n = SuperuserArgumentParser.ReadInteger( field );
			if ( n < min || n > max ) throw new Exception( "Packed integer out of range." );
			if ( i > 0 )
			{
				if ( strictlyIncreasing && n <= result[i - 1] ) throw new Exception( "Packed thresholds must strictly increase." );
				if ( nondecreasing && n < result[i - 1] ) throw new Exception( "Packed thresholds must not decrease." );
			}
			result.Add( n );
		}
		return result;
	}

	public static List<double> PackedNumbers( string row, bool allowZero )
	{
		var fields = SBDatasets.Fields( row );
		if ( fields.Count == 0 ) throw new Exception( "Expected 1 to 32 packed numbers." );
		var result = new List<double>( fields.Count );
		foreach ( var field in fields )
		{
			if ( !SuperuserArgumentParser.IsNumber( field ) ) throw new Exception( "Expected packed plain numbers." );
			var n = SuperuserArgumentParser.ReadNumber( field );
			if ( !double.IsFinite( n ) || Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude )
				throw new Exception( "Packed number out of range." );
			if ( allowZero ? n < 0 : n <= 0 )
				throw new Exception( allowZero ? "Expected nonnegative packed numbers." : "Expected positive packed numbers." );
			result.Add( n );
		}
		return result;
	}

	public static SBValue CheckedNumber( double value, string message )
	{
		if ( !double.IsFinite( value ) || Math.Abs( value ) > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( message );
		return SBDataValue.Number( value );
	}

	public static SBValue CheckedInt( double value, string message )
	{
		if ( !double.IsFinite( value ) || Math.Abs( value ) > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( message );
		return SBDataValue.Int( (long)value );
	}
}
