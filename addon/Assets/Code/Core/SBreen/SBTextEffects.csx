/// <summary>The style language is data. It never dispatches a script function or passes source to UI styles.</summary>
public static class SBTextEffects
{
	public const int MaximumSource = 1024;
	public const int MaximumGlyphs = SuperuserPrefixLetters.MaximumLetters;
	public const int MaximumStops = 8;
	public const int MaximumDepth = 8;
	static readonly Dictionary<string, SBTextEffectInfo> Tags = new Dictionary<string, SBTextEffectInfo>();
	static readonly double[] Codes = new double[8];

	static void Add( string name, string category, string description, string parameters )
	{
		Tags[name] = new SBTextEffectInfo { Name = name, Category = category, Description = description, Parameters = parameters };
	}

	static void Swatch( string name, string hex )
	{
		Add( name, "Colors", "Solid " + name + " " + hex, "" );
		Tags[name].Hex = hex;
		Tags[name].Ink = SuperuserPrefixColor.ParseHex( hex );
	}

	static void Load()
	{
		if ( Tags.Count > 0 ) return;
		Add( "solid", "Color", "Set a named, hex or rank color", "color=#ff0055" );
		Tags["hex"] = Tags["solid"];
		Tags["color"] = Tags["solid"];
		Add( "rank", "Variable", "Use the current rank color", "" );
		Add( "gradient", "Color", "Blend 2 to 8 stops toward left, right, top or bottom", ":#ff4d4d:#f9cb28 dir=right speed=0" );
		Add( "scroll", "Color", "Scroll a gradient toward left, right, top or bottom", ":#ff4d4d:#f9cb28 dir=right speed=1" );
		Add( "rainbow", "Color", "Roll a continuous spectrum across the letters", "speed=1 dir=right intensity=1" );
		Add( "wave", "Motion", "Lift each letter in a traveling wave", "amp=2 speed=1 dir=right" );
		Add( "bounce", "Motion", "Hop from the baseline in sequence", "amp=3 speed=1 dir=right" );
		Add( "shake", "Motion", "Shake the whole span together", "amp=2 speed=1" );
		Add( "jitter", "Motion", "Tremble one letter at a time", "amp=1 speed=1" );
		Add( "pulse", "Light", "Beat between your color and a bright tint", "speed=1 intensity=0.7 color=rank" );
		Add( "fade", "Light", "Fade each letter down and back up", "speed=1 intensity=0.8 dir=right" );
		Add( "breathe", "Light", "Rise and dim slowly as one", "speed=1 amp=1 intensity=0.5" );
		Add( "glow", "Light", "Cast a soft halo around the text", "intensity=0.8 color=rank" );
		Add( "neon", "Light", "Light a hot core with a pulsing halo", "speed=1 intensity=1 color=#58fff0" );
		Add( "shimmer", "Light", "Sweep a narrow highlight across the text", "speed=1 intensity=1 color=#ffffff dir=right" );
		Tags["shine"] = Tags["shimmer"];
		Add( "sparkle", "Light", "Flash individual letters like glints", "speed=1 intensity=1 color=#fff6bf" );
		Add( "glitch", "Motion", "Split letters into short chromatic jumps", "speed=1 amp=2 intensity=0.7" );
		Add( "flicker", "Light", "Blink in irregular bursts", "speed=1 intensity=0.8" );
		Add( "fire", "Light", "Lift embers from amber to yellow", "speed=1 amp=1 color=#ff491f" );
		Add( "ice", "Light", "Sweep a cold white glint over blue", "speed=1 intensity=1 color=#68cdff" );
		Add( "matrix", "Motion", "Run a trail of green digits through the text", "speed=1 dir=right color=#50ff82" );
		Add( "typewriter", "Motion", "Reveal one letter at a time, then pause", "speed=1 dir=right" );
		Add( "outline", "Style", "Trace the edge of the letters", "color=#000000 intensity=0.5" );
		Add( "shadow", "Style", "Offset a colored shadow behind the text", "color=#000000 amp=1 intensity=0.8" );
		Add( "bold", "Style", "Set the font weight from 400 to 900", "weight=800" );
		Add( "italic", "Style", "Slant the letters in the selected color", "" );
		Add( "cycl", "Classic", "Wipe in one palette color every 100 ms per letter", "speed=1 dir=right" );
		Add( "rain", "Classic", "Step through five colors every 100 ms", "speed=1 dir=left" );
		Add( "cyln", "Classic", "Scan one bright letter back and forth", "speed=1 color=red" );
		Tags["krdr"] = Tags["cyln"];
		Add( "move", "Classic", "Slide the span in a 40-letter field", "speed=1 field=40" );
		Add( "dots", "Classic", "Insert a bouncing o among four dots", "speed=1" );
		Add( "stars", "Classic", "Insert a bouncing plus among four dashes", "speed=1" );
		Tags["...."] = Tags["dots"];
		Tags["****"] = Tags["stars"];
		for ( int i = 0; i < SuperuserPrefixEffectSymbols.ColorCount; i++ )
		{
			var name = SuperuserPrefixEffectSymbols.ColorName( i );
			Swatch( name, SuperuserPrefixEffectSymbols.ColorHex( i ) );
			if ( i < 8 ) Codes[i] = Tags[name].Ink;
		}
		Tags["grn"] = Tags["green"];
		Tags["yelw"] = Tags["yellow"];
		Tags["grey"] = Tags["gray"];
		Swatch( "gold", "#FFD046" );
		Swatch( "teal", "#26D7C5" );
		Swatch( "violet", "#B694FF" );
		Swatch( "magenta", "#FF00FF" );
	}

	public static SBTextEffectInfo Find( string name )
	{
		Load();
		var key = (name ?? "").Trim().ToLowerInvariant();
		if ( key == "{rank_color}" || key == "rank_color" ) key = "rank";
		return Tags.ContainsKey( key ) ? Tags[key] : null;
	}

	public static List<string> Names()
	{
		Load();
		var names = new List<string>();
		foreach ( var name in Tags.Keys ) names.Add( name );
		return names;
	}

	public static string Description( string name ) => Find( name )?.Description ?? "";
	public static string Parameters( string name ) => Find( name )?.Parameters ?? "";
	public static string Category( string name ) => Find( name )?.Category ?? "";
	public static string Hex( string name ) => Find( name )?.Hex ?? "";
	public static string Escape( string text ) => (text ?? "").Replace( "[", "[[" ).Replace( "^", "^^" );

	public static double Code( int digit )
	{
		Load();
		return Codes[digit & 7];
	}

	public static double ColorValue( string value, double rank )
	{
		if ( string.IsNullOrEmpty( value ) ) return -1;
		if ( value[0] == '#' ) return SuperuserPrefixColor.ParseHex( value );
		if ( value.Length == 2 && value[0] == '^' && char.IsAsciiDigit( value[1] ) ) return Code( value[1] - '0' );
		var entry = Find( value );
		if ( entry is null ) return -1;
		return entry.Name == "rank" ? rank : entry.Ink;
	}

	public static bool Hidden( char c ) => char.IsControl( c ) || c == 1564 || c >= 8203 && c <= 8207 && c != 8205
		|| c >= 8232 && c <= 8238 || c >= 8288 && c <= 8303 || c == 65279;

	// StringInfo is outside the script sandbox. Keep pairs, modifiers, combining marks, flags and
	// joined emoji in the same label. Never let a joiner swallow the next markup delimiter.
	public static int GlyphLength( string text, int start )
	{
		if ( start < 0 || start >= text.Length ) return 0;
		var end = start;
		var regional = false;
		while ( end < text.Length )
		{
			var pair = end + 1 < text.Length && char.IsSurrogatePair( text[end], text[end + 1] );
			var point = pair ? char.ConvertToUtf32( text, end ) : (int)text[end];
			var flag = point >= 127462 && point <= 127487;
			if ( end > start && !(flag && regional) && text[end - 1] != 8205 && point != 8205
				&& !(point >= 127995 && point <= 127999) && !(point >= 917536 && point <= 917631) )
			{
				if ( point < 768 ) break;
				var category = (int)char.GetUnicodeCategory( text, end );
				if ( category < 5 || category > 7 ) break;
			}
			if ( end > start && (point == '[' || point == '^' || Hidden( text[end] ) || (point >= 55296 && point <= 57343)) ) break;
			regional = flag && end == start;
			end += pair ? 2 : 1;
		}
		return end - start;
	}
}
