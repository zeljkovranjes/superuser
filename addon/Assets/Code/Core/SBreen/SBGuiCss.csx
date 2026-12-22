/// <summary>Parse values, not stylesheets. No selector text, substitutions, unbounded filters or resource loaders.</summary>
public static class SBGuiCss
{
	public static Dictionary<string, string> Parse( string css )
	{
		if ( string.IsNullOrWhiteSpace( css ) || css.Length > 2048 ) throw new Exception( "GUI style must fit in 2048 characters." );
		var style = new Dictionary<string, string>();
		foreach ( var raw in css.Split( ';' ) )
		{
			var pair = raw.Trim();
			if ( pair.Length == 0 ) continue;
			var split = pair.IndexOf( ':' );
			if ( split < 1 || style.Count >= 32 ) throw new Exception( "Use at most 32 CSS declarations." );
			var key = pair.Substring( 0, split ).Trim();
			var value = pair.Substring( split + 1 ).Trim();
			if ( !Allowed( key, value ) )
			{
				var hint = key == "color" || key == "background-color" || key == "border-color" ? ". Use a hex color such as #ff0000." : "";
				throw new Exception( "Unsafe or unsupported GUI style: " + key + hint );
			}
			if ( key == "background" ) key = Paint( value ) ? "background-color" : "background-image";
			if ( key == "font-family" ) value = value.Replace( "\"", "" ).Replace( "'", "" );
			if ( style.ContainsKey( key ) ) throw new Exception( "Repeated GUI property: " + key );
			style.Add( key, value );
		}
		if ( style.Count == 0 ) throw new Exception( "Empty GUI style." );
		return style;
	}

	public static bool Allowed( string name, string value )
	{
		if ( string.IsNullOrEmpty( value ) || value.Length > 256 ) return false;
		foreach ( var c in value ) if ( !char.IsAsciiLetterOrDigit( c ) && " #%,().-'\"".IndexOf( c ) < 0 ) return false;
		switch ( name )
		{
			case "position": return value == "absolute" || value == "relative";
			case "left": case "right": case "top": case "bottom": return Length( value, -4096, 4096 );
			case "width": case "min-width": case "max-width": case "height": case "min-height": case "max-height": case "flex-basis":
				return Length( value, 0, 4096 ) || value == "auto";
			case "margin": case "padding": case "border-radius":
				var fields = value.Split( ' ' );
				if ( fields.Length > 4 ) return false;
				foreach ( var field in fields ) if ( !Length( field, name == "margin" ? -256 : 0, 512 ) ) return false;
				return true;
			case "gap": case "row-gap": case "column-gap": return Px( value, 0, 256 );
			case "display": return value == "flex" || value == "none" || value == "grid";
			case "grid-template-columns": case "grid-template-rows":
				var tracks = value.Split( ' ' );
				if ( tracks.Length > 12 ) return false;
				foreach ( var track in tracks ) if ( !Length( track, 0, 4096 ) && !Number( track, "fr", 0.01, 12 ) && track != "auto" ) return false;
				return true;
			case "flex-wrap": return value == "wrap" || value == "nowrap";
			case "overflow": return SBGuiSurface.In( value, "hidden scroll visible" );
			case "white-space": return SBGuiSurface.In( value, "normal nowrap pre pre-wrap" );
			case "text-overflow": return value == "ellipsis" || value == "clip";
			case "font-size": return Px( value, 6, 192 );
			case "line-height": return Px( value, 6, 256 );
			case "text-stroke":
				var outline = value.Split( ' ' );
				return outline.Length == 2 && Px( outline[0], 0, 8 ) && Paint( outline[1] );
			case "letter-spacing": return Px( value, -8, 32 );
			case "font-family": return value == "Inter" || SBMarkupCss.Problem( name, value ) == "";
			case "flex-direction": case "flex-grow": case "flex-shrink": case "font-weight": case "text-align": case "align-items": case "justify-content":
				return SBMarkupCss.Problem( name, value ) == "";
			case "align-self": return SBMarkupCss.Problem( "align-items", value ) == "";
			case "opacity": return Number( value, "", 0, 1 );
			case "color": case "background-color": case "border-color": return Paint( value );
			case "background": return Paint( value ) || Gradient( value );
			case "background-image": return Gradient( value );
			case "border": case "border-top": case "border-right": case "border-bottom": case "border-left":
				var parts = value.Split( ' ' );
				return parts.Length == 3 && Px( parts[0], 0, 24 ) && parts[1] == "solid" && Paint( parts[2] );
			case "box-shadow": case "text-shadow":
				var items = value.Split( ' ' );
				return items.Length == 4 && Px( items[0], -48, 48 ) && Px( items[1], -48, 48 ) && Px( items[2], 0, 24 ) && Paint( items[3] );
			case "backdrop-filter": case "filter": return value.StartsWith( "blur(" ) && value.EndsWith( ")" ) && Px( value.Substring( 5, value.Length - 6 ), 0, 12 );
			case "transform": return Transform( value );
			case "transition": return Transition( value );
		}
		return false;
	}

	static bool Paint( string value ) => value == "transparent" || (value.Length == 7 || value.Length == 9) && value[0] == '#' && SuperuserPrefixColor.ParseHex( value ) >= 0;
	static bool Px( string value, int low, int high ) => value == "0" && low <= 0 || Number( value, "px", low, high );
	static bool Length( string value, int low, int high ) => Px( value, low, high ) || Number( value, "%", low < 0 ? -100 : 0, 100 );

	static bool Number( string value, string suffix, double low, double high )
	{
		if ( !value.EndsWith( suffix ) || value.Length <= suffix.Length || value.Length > 24 ) return false;
		var text = value.Substring( 0, value.Length - suffix.Length );
		if ( !SuperuserArgumentParser.IsNumber( text ) ) return false;
		var n = SuperuserArgumentParser.ReadNumber( text );
		return n >= low && n <= high;
	}

	static bool Gradient( string value )
	{
		if ( !value.StartsWith( "linear-gradient(" ) || !value.EndsWith( ")" ) ) return false;
		var parts = value.Substring( 16, value.Length - 17 ).Split( ',' );
		if ( parts.Length < 3 || parts.Length > 9 ) return false;
		var direction = parts[0].Trim();
		if ( !Number( direction, "deg", -360, 360 ) && direction != "to top" && direction != "to bottom" && direction != "to right" && direction != "to left" ) return false;
		for ( int i = 1; i < parts.Length; i++ )
		{
			var stop = parts[i].Trim().Split( ' ' );
			if ( stop.Length > 2 || !Paint( stop[0] ) || stop.Length == 2 && !Number( stop[1], "%", 0, 100 ) ) return false;
		}
		return true;
	}

	static bool Transform( string value )
	{
		var items = value.Split( ')' );
		if ( items.Length < 2 || items.Length > 5 || items[items.Length - 1] != "" ) return false;
		for ( int i = 0; i < items.Length - 1; i++ )
		{
			var parts = items[i].Trim().Split( '(' );
			if ( parts.Length != 2 ) return false;
			var arg = parts[1].Trim();
			string key = parts[0];
			if ( key == "rotate" && Number( arg, "deg", -1080, 1080 ) || key == "scale" && Number( arg, "", 0.01, 4 ) ) continue;
			if ( (key == "translateX" || key == "translateY") && Length( arg, -4096, 4096 ) ) continue;
			var axes = arg.Split( ',' );
			if ( key != "translate" || axes.Length != 2 || !Length( axes[0].Trim(), -4096, 4096 ) || !Length( axes[1].Trim(), -4096, 4096 ) ) return false;
		}
		return true;
	}

	static bool Transition( string value )
	{
		var items = value.Split( ',' );
		if ( items.Length > 4 ) return false;
		foreach ( var item in items )
		{
			var parts = item.Trim().Split( ' ' );
			if ( parts.Length < 2 || parts.Length > 3 || !SBGuiSurface.In( parts[0], "all opacity color background-color transform width height left top" ) ) return false;
			if ( !Number( parts[1], "s", 0, 10 ) && !Number( parts[1], "ms", 0, 10000 ) ) return false;
			if ( parts.Length == 3 && !SBGuiSurface.In( parts[2], "ease ease-in ease-out ease-in-out linear" ) ) return false;
		}
		return true;
	}
}
