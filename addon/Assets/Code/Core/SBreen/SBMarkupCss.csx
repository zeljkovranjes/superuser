/// <summary>Allow entire property/value pairs, not snippets. No URLs, variables, external fonts, events or positioning.</summary>
public static class SBMarkupCss
{
	public static string Problem( string name, string value )
	{
		if ( value.Length == 0 || value.Length > 96 ) return "Use a value of 1–96 characters.";
		foreach ( var c in value )
			if ( !(c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c >= '0' && c <= '9') && " #%,()-\"'".IndexOf( c ) < 0 )
				return "Use literal values, without escapes, substitutions or extra declarations.";
		if ( name == "color" ) return Hex( value ) ? "" : "Use #RRGGBB.";
		if ( name == "background-color" || name == "background" )
		{
			if ( Paint( value ) ) return "";
			if ( name == "background-color" ) return "Use a hex color or transparent.";
			return Gradient( value ) ? "" : "Use a hex color or linear-gradient(to right, #112233, #445566).";
		}
		if ( name == "border" )
		{
			var fields = value.Split( ' ' );
			return fields.Length == 3 && Pixels( fields[0], 0, 4 ) && fields[1] == "solid" && Paint( fields[2] )
				? "" : "Use 0–4px solid #RRGGBB.";
		}
		if ( name == "box-shadow" || name == "text-shadow" )
		{
			var fields = value.Split( ' ' );
			return fields.Length == 4 && Pixels( fields[0], 0, 8 ) && Pixels( fields[1], 0, 8 )
				&& Pixels( fields[2], 0, 12 ) && Paint( fields[3] ) ? "" : "Use e.g. 0 2px 6px #00000080 (offsets 0–8px; blur 0–12px).";
		}
		if ( name == "font-family" )
		{
			if ( value.Length >= 2 && (value[0] == '"' || value[0] == '\'') && value[value.Length - 1] == value[0] )
				value = value.Substring( 1, value.Length - 2 );
			return value == "Gothic A1" || value == "Roboto Mono" || value == "Superuser CJK" ? "" : "Use Gothic A1, Roboto Mono or Superuser CJK.";
		}
		if ( name == "font-weight" ) return value.Length == 3 && value[0] >= '1' && value[0] <= '9' && value[1] == '0' && value[2] == '0'
			? "" : "Use 100, 200, …, 900.";
		if ( name == "font-size" ) return Pixels( value, 10, 36 ) ? "" : "Use 10–36px.";
		if ( name == "text-align" ) return value == "left" || value == "center" || value == "right" ? "" : "Use left, center or right.";
		if ( name == "flex-direction" ) return value == "column" || value == "row" ? "" : "Use column or row.";
		if ( name == "align-items" || name == "justify-content" )
		{
			if ( value == "flex-start" || value == "flex-end" || value == "center" ) return "";
			if ( name == "align-items" ) return value == "stretch" ? "" : "Use flex-start, center, flex-end or stretch.";
			return value == "space-between" || value == "space-around" ? "" : "Use flex-start, center, flex-end, space-between or space-around.";
		}
		if ( name == "flex-grow" || name == "flex-shrink" ) return Integer( value, value.Length, 0, 12 ) ? "" : "Use an integer from 0 to 12.";
		if ( name == "flex-basis" || name == "width" || name == "max-width" || name == "min-width" )
			return Pixels( value, 0, 1440 ) || value[value.Length - 1] == '%' && Integer( value, value.Length - 1, 0, 100 ) ? "" : "Use 0–1440px or 0–100%.";
		if ( name == "height" || name == "min-height" || name == "max-height" ) return Pixels( value, 0, 720 ) ? "" : "Use 0–720px.";
		if ( name == "border-radius" ) return Pixels( value, 0, 48 ) ? "" : "Use 0–48px.";
		if ( name == "gap" ) return Pixels( value, 0, 32 ) ? "" : "Use 0–32px.";
		if ( name == "padding" || name == "margin" )
		{
			var fields = value.Split( ' ' );
			if ( fields.Length > 4 ) return "Use one to four lengths.";
			foreach ( var field in fields )
				if ( !Pixels( field, 0, 32 ) ) return "Use 0–32px for each side.";
			return "";
		}
		return "unsupported";
	}

	static bool Integer( string value, int count, int min, int max )
	{
		if ( count < 1 || count > 4 ) return false;
		int number = 0;
		for ( int i = 0; i < count; i++ )
		{
			var c = value[i];
			if ( c < '0' || c > '9' ) return false;
			number = number * 10 + (c - '0');
		}
		return number >= min && number <= max;
	}

	static bool Pixels( string value, int min, int max ) => min == 0 && value == "0"
		|| value.EndsWith( "px" ) && Integer( value, value.Length - 2, min, max );
	static bool Hex( string value ) => value.Length == 7 && SuperuserPrefixColor.ParseHex( value ) >= 0;
	static bool Paint( string value ) => value == "transparent" || SuperuserPrefixColor.ParseHex( value ) >= 0;

	static bool Gradient( string value )
	{
		const string prefix = "linear-gradient(";
		if ( !value.StartsWith( prefix ) || !value.EndsWith( ")" ) ) return false;
		var parts = value.Substring( prefix.Length, value.Length - prefix.Length - 1 ).Split( ',' );
		if ( parts.Length != 3 || !Paint( parts[1].Trim() ) || !Paint( parts[2].Trim() ) ) return false;
		var direction = parts[0].Trim();
		return direction == "to right" || direction == "to bottom" || direction == "to left" || direction == "to top";
	}
}
