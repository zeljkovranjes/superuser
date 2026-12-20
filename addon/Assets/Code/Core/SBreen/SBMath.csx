/// <summary>Fixed arity scalar operations. Never format an infinity, NaN or out-of-range value into VM text.</summary>
public static class SBMath
{
	static double Read( List<SBValue> args, int i )
	{
		if ( i >= args.Count ) return 0.0;
		var value = args[i];
		if ( !SBChecker.Number( value.Kind ) || !SuperuserArgumentParser.IsNumber( value.Text ) ) throw new Exception( "Expected a number." );
		var number = SuperuserArgumentParser.ReadNumber( value.Text );
		if ( !double.IsFinite( number ) || Math.Abs( number ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Number out of range." );
		return number;
	}

	static double Smooth( double t )
	{
		t = Math.Clamp( t, 0.0, 1.0 );
		return t * t * (3.0 - 2.0 * t);
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		var a = Read( args, 0 );
		var b = Read( args, 1 );
		var c = Read( args, 2 );
		if ( name == "math.clamp" && b > c || name == "math.smoothstep" && a == b || name == "math.logBase" && (b <= 0 || b == 1) )
			throw new Exception( name + ": invalid bounds or base." );
		double result;
		switch ( name )
		{
			case "math.pi": result = Math.PI; break;
			case "math.tau": result = 2.0 * Math.PI; break;
			case "math.e": result = Math.E; break;
			case "math.abs": result = Math.Abs( a ); break;
			case "math.sign": result = Math.Sign( a ); break;
			case "math.sqrt": result = Math.Sqrt( a ); break;
			case "math.cbrt": result = Math.Cbrt( a ); break;
			case "math.floor": result = Math.Floor( a ); break;
			case "math.ceiling": result = Math.Ceiling( a ); break;
			case "math.truncate": result = Math.Truncate( a ); break;
			case "math.round": result = Math.Round( a ); break;
			case "math.exp": result = Math.Exp( a ); break;
			case "math.log": result = Math.Log( a ); break;
			case "math.log2": result = Math.Log2( a ); break;
			case "math.log10": result = Math.Log10( a ); break;
			case "math.sin": result = Math.Sin( a ); break;
			case "math.cos": result = Math.Cos( a ); break;
			case "math.tan": result = Math.Tan( a ); break;
			case "math.asin": result = Math.Asin( a ); break;
			case "math.acos": result = Math.Acos( a ); break;
			case "math.atan": result = Math.Atan( a ); break;
			case "math.sinh": result = Math.Sinh( a ); break;
			case "math.cosh": result = Math.Cosh( a ); break;
			case "math.tanh": result = Math.Tanh( a ); break;
			case "math.asinh": result = Math.Asinh( a ); break;
			case "math.acosh": result = Math.Acosh( a ); break;
			case "math.atanh": result = Math.Atanh( a ); break;
			case "math.min": result = Math.Min( a, b ); break;
			case "math.max": result = Math.Max( a, b ); break;
			case "math.pow": result = Math.Pow( a, b ); break;
			case "math.atan2": result = Math.Atan2( a, b ); break;
			case "math.logBase": result = Math.Log( a, b ); break;
			case "math.rad": result = a * (Math.PI / 180.0); break;
			case "math.deg": result = a * (180.0 / Math.PI); break;
			case "math.hypot": result = Math.Sqrt( a * a + b * b ); break;
			case "math.length": result = Math.Sqrt( a * a + b * b + c * c ); break;
			case "math.clamp": result = Math.Clamp( a, b, c ); break;
			case "math.lerp": result = a + (b - a) * c; break;
			case "math.inverseLerp": result = (c - a) / (b - a); break;
			case "math.smoothstep": result = Smooth( (c - a) / (b - a) ); break;
			case "math.mod": result = a % b; break;
			case "math.fraction": result = a - Math.Floor( a ); break;
			case "math.saturate": result = Math.Clamp( a, 0.0, 1.0 ); break;
			case "math.distance": result = Math.Abs( b - a ); break;
			case "math.copySign": result = Math.CopySign( a, b ); break;
			case "math.remainder": result = Math.IEEERemainder( a, b ); break;
			case "math.fma": result = Math.FusedMultiplyAdd( a, b, c ); break;
			default: throw new Exception( "Unknown math operation." );
		}
		if ( !double.IsFinite( result ) || Math.Abs( result ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( name + ": invalid argument or result out of range." );
		return SBDataValue.Number( result );
	}
}
