/// <summary>Types come from the checked module, never from an imported document or an RPC.</summary>
public sealed class SBDesignField
{
	public string Kind;
	public string Default;
	public bool Behaviour;
	public bool Shared;
	public string Caption = "";
	public string Label( string key ) => Caption == "" ? key : Caption;
	public string Error( string key, string value )
	{
		if ( _length > 0 && value is not null && value.Length > _length ) return Label( key ) + " can have up to " + _length + " characters.";
		return "Invalid value for " + Label( key ) + ".";
	}
	double _low, _high;
	int _length;
	HashSet<string> _choices;

	// Keep scanning large plain text values in native code, including during a cold load of a full book.
	static readonly char[] Controls = Forbidden( false );
	static readonly char[] MultilineControls = Forbidden( true );

	static char[] Forbidden( bool multiline )
	{
		var chars = new StringBuilder();
		for ( int i = 0; i < 160; i++ )
		{
			var c = (char)i;
			if ( multiline && (c == '\t' || c == '\r' || c == '\n') ) continue;
			if ( char.IsControl( c ) ) chars.Append( c );
		}
		chars.Append( "\u202a\u202b\u202c\u202d\u202e\u2066\u2067\u2068\u2069" );
		return chars.ToString().ToCharArray();
	}

	public SBDesignField( string[] parts, string value )
	{
		Kind = parts[1];
		if ( Kind == "int" || Kind == "number" )
		{
			if ( parts.Length != 4 ) throw new Exception( "Supply minimum and maximum." );
			_low = Bound( parts[2] );
			_high = Bound( parts[3] );
			if ( _low > _high ) throw new Exception( "The minimum exceeds the maximum." );
		}
		else if ( Kind == "text" || Kind == "multiline" )
		{
			if ( parts.Length != 3 || !SuperuserArgumentParser.IsInteger( parts[2] ) ) throw new Exception( "Supply a text length." );
			var length = SuperuserArgumentParser.ReadInteger( parts[2] );
			if ( length < 1 || length > 2048 ) throw new Exception( "Use a text length of 1 to 2048." );
			_length = (int)length;
		}
		else if ( Kind == "choice" )
		{
			if ( parts.Length != 3 ) throw new Exception( "Supply choices." );
			_choices = new HashSet<string>();
			foreach ( var option in parts[2].Split( ',' ) )
				if ( option == "" || option.Length > 2048 || option.IndexOfAny( Controls ) >= 0 || !_choices.Add( option ) || _choices.Count > 32 )
					throw new Exception( "Use 1 to 32 distinct choices." );
		}
		else if ( parts.Length != 2 || Kind != "design" && Kind != "bool" && Kind != "color" ) throw new Exception( "Unknown field type or arguments." );
		Default = Check( value, false );
		if ( Default is null ) throw new Exception( "Invalid default for " + parts[0] + "." );
	}

	double Bound( string value )
	{
		if ( !SuperuserArgumentParser.IsNumber( value ) || Kind == "int" && !SuperuserArgumentParser.IsInteger( value ) ) throw new Exception( "Invalid numeric bounds." );
		var n = SuperuserArgumentParser.ReadNumber( value );
		if ( Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Numeric bound out of range." );
		return n;
	}

	public string Check( string value, bool clamp, bool slider = false )
	{
		if ( value is null || value.Length > 2048 ) return null;
		if ( Kind == "text" || Kind == "multiline" ) return value.Length <= _length && value.IndexOfAny( Kind == "text" ? Controls : MultilineControls ) < 0 ? value : null;
		if ( Kind == "choice" ) return _choices.Contains( value ) ? value : null;
		if ( Kind == "bool" ) return value == "true" || value == "false" ? value : null;
		if ( Kind == "design" ) return value == "" || SBDesignSchema.ValidName( value ) ? value : null;
		if ( Kind == "color" )
		{
			if ( value.Length != 7 && value.Length != 9 || value[0] != '#' ) return null;
			for ( int i = 1; i < value.Length; i++ ) if ( "0123456789abcdefABCDEF".IndexOf( value[i] ) < 0 ) return null;
			return value;
		}
		if ( !SuperuserArgumentParser.IsNumber( value ) || Kind == "int" && !slider && value.Contains( '.' ) ) return null;
		var n = SuperuserArgumentParser.ReadNumber( value );
		if ( !clamp && (n < _low || n > _high) ) return null;
		n = Math.Clamp( n, _low, _high );
		return Kind == "int" ? SuperuserArgumentParser.Whole( (long)Math.Round( n ) ) : SuperuserArgumentParser.Format( n );
	}
}
