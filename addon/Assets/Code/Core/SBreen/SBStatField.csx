/// <summary>A scalar explicitly offered by a catalog provider. Its ID is never interpreted as an object path.</summary>
public sealed class SBStatField
{
	public string Id { get; set; } = "";
	public string Label { get; set; } = "";
	public string Kind { get; set; } = "";
	public string Default { get; set; } = "";
	public string Key { get; set; } = "";
	public double Min { get; set; }
	public double Max { get; set; }
	public List<string> Choices { get; set; } = new List<string>();

	public bool Valid( string value )
	{
		if ( value is null || value.Length > 192 ) return false;
		if ( Kind == "bool" ) return value == "true" || value == "false";
		if ( Kind == "choice" ) return Choices.Contains( value );
		if ( Kind == "integer" ? !SuperuserArgumentParser.IsInteger( value ) : Kind != "number" || !SuperuserArgumentParser.IsNumber( value ) ) return false;
		var n = SuperuserArgumentParser.ReadNumber( value );
		return n >= Min && n <= Max;
	}

	public string Normalize( string value )
	{
		if ( value == Default ) return Default;
		if ( !Valid( value ) ) throw new Exception( "Invalid value for " + Label + "." );
		if ( Kind != "number" && Kind != "integer" ) return value;
		var n = SuperuserArgumentParser.ReadNumber( value );
		if ( n == SuperuserArgumentParser.ReadNumber( Default ) ) return Default;
		var normalized = SuperuserArgumentParser.Format( n );
		if ( !Valid( normalized ) ) throw new Exception( "Value outside range for " + Label + "." );
		return normalized;
	}

	public string Scale( double percent, string value )
	{
		if ( (Kind != "number" && Kind != "integer") || !SuperuserArgumentParser.IsNumber( value ) ) return null;
		var result = SuperuserArgumentParser.ReadNumber( value ) * (100.0 + percent) / 100.0;
		if ( Kind == "integer" ) result = result < 0 ? Math.Ceiling( result - 0.5 ) : Math.Floor( result + 0.5 );
		if ( !double.IsFinite( result ) || result < Min || result > Max ) return null;
		var text = SuperuserArgumentParser.Format( result );
		return Valid( text ) ? text : null;
	}
}
