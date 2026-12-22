/// <summary>A declaration, not a client-provided type or permission. Only scalar values can be persisted or sent.</summary>
public sealed class SBDataField
{
	public const int MaximumText = 512;
	public string Name;
	public string Kind;
	public string Audience = "";
	public bool Indexed;
	public SBValue Default;
	public string Cell => Kind + ":" + Name;

	public SBValue Initial() => Default ?? Zero( Kind );

	public static SBValue Zero( string kind ) => new SBValue( kind, kind == "string" ? "" : kind == "bool" ? "false" : "0" );

	public static SBValue Scalar( string kind, SBValue value )
	{
		if ( value.Kind == "map" || value.Kind == "enum" || value.Kind == "duration" ) value = SBDataValue.Text( value.Text );
		if ( kind == "map" || kind == "enum" || kind == "duration" ) kind = "string";
		if ( value.Kind != kind && !(kind == "number" && value.Kind == "int") ) throw new Exception( "Expected " + kind + "." );
		var text = value.Text;
		if ( kind == "string" )
		{
			if ( text.Length > MaximumText ) throw new Exception( "Data strings hold at most 512 characters." );
			return value;
		}
		if ( kind == "bool" && (text == "true" || text == "false") ) return value;
		if ( kind == "int" && SuperuserArgumentParser.IsInteger( text ) || kind == "number" && SuperuserArgumentParser.IsNumber( text ) )
		{
			var n = SuperuserArgumentParser.ReadNumber( text );
			if ( double.IsFinite( n ) && Math.Abs( n ) <= SuperuserArgumentParser.MaximumMagnitude )
				return kind == "int" ? SBDataValue.Int( SuperuserArgumentParser.ReadInteger( text ) ) : Decimal( value );
		}
		throw new Exception( "Invalid or out-of-range data value." );
	}

	// Normalize plain decimal spelling without a second floating point conversion on each read.
	static SBValue Decimal( SBValue value )
	{
		var text = value.Text;
		var first = text[0] == '-' || text[0] == '+' ? 1 : 0;
		var dot = text.IndexOf( '.' );
		var last = text.Length;
		if ( dot >= 0 )
		{
			while ( last > dot + 1 && text[last - 1] == '0' ) last--;
			if ( last == dot + 1 ) last--;
		}
		while ( first < last && text[first] == '0' ) first++;
		if ( first == last ) return Zero( "number" );
		var prefix = text[0] == '-' ? "-" : "";
		if ( first == dot ) prefix += "0";
		if ( first == prefix.Length && last == text.Length && value.Kind == "number" && text.StartsWith( prefix ) ) return value;
		return new SBValue( "number", prefix + text.Substring( first, last - first ) );
	}

	public SBValue Add( SBValue before, SBValue amount )
	{
		if ( Kind != "int" && Kind != "number" ) throw new Exception( "Expected a numeric field." );
		var value = Scalar( Kind, amount );
		var sum = SuperuserArgumentParser.ReadNumber( before.Text ) + SuperuserArgumentParser.ReadNumber( value.Text );
		if ( !double.IsFinite( sum ) || Math.Abs( sum ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Data addition out of range." );
		return Kind == "int" ? SBDataValue.Int( (long)sum ) : SBDataValue.Number( sum );
	}
}
