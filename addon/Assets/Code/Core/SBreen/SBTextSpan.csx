/// <summary>One compiled style, shared by every letter it encloses. Parameters are parsed only at edit time.</summary>
public sealed class SBTextSpan
{
	public string Name;
	public int Start;
	public int Count;
	public bool Caret;
	public double Ink = -1;
	public double Highlight = SuperuserPrefixColor.White;
	public double Speed = 1;
	public double Amp = 2;
	public double Intensity = 1;
	public int Field = 40;
	public int Weight = 800;
	public string Direction = "right";
	public SBTextGradient Ramp;
	public string Native;
	public double Clock = -1;
	public bool Reverse => Direction == "left" || Direction == "top";
	public bool Insert => Name == "dots" || Name == "stars";

	public static SBTextSpan Parse( string tag, double rank )
	{
		var words = tag.Trim().ToLowerInvariant().Replace( ':', ' ' ).Replace( ',', ' ' ).Replace( " =", "=" ).Replace( "= ", "=" ).Split( ' ' );
		var key = words[0];
		var equal = key.IndexOf( '=' );
		var name = equal < 0 ? key : key.Substring( 0, equal );
		var entry = SBTextEffects.Find( name );
		var span = new SBTextSpan();
		if ( entry is null || entry.Hex != "" || entry.Name == "rank" )
		{
			span.Ink = SBTextEffects.ColorValue( name, rank );
			if ( span.Ink < 0 ) return null;
			span.Name = "solid";
			span.Speed = 0;
		}
		else
		{
			span.Name = entry.Name;
			if ( span.Name == "gradient" || span.Name == "scroll" ) span.Ramp = new SBTextGradient();
			if ( span.Name == "gradient" ) span.Speed = 0;
			if ( span.Name == "rain" ) span.Direction = "left";
			if ( span.Name == "bounce" ) span.Amp = 3;
			if ( span.Name == "shadow" || span.Name == "fire" || span.Name == "breathe" || span.Name == "jitter" ) span.Amp = 1;
			if ( span.Name == "outline" || span.Name == "breathe" ) span.Intensity = 0.5;
			if ( span.Name == "pulse" || span.Name == "glitch" ) span.Intensity = 0.7;
			if ( span.Name == "glow" || span.Name == "shadow" || span.Name == "fade" || span.Name == "flicker" ) span.Intensity = 0.8;
		}
		if ( equal >= 0 ) span.Parameter( key.Substring( equal + 1 ), rank );
		for ( int i = 1; i < words.Length; i++ )
			if ( words[i] != "" ) span.Parameter( words[i], rank );
		if ( span.Ramp is not null ) span.Ramp.Finish( span.Direction );
		if ( span.Name == "solid" || span.Name == "bold" || span.Name == "italic" || span.Name == "outline" || span.Name == "glow" || span.Name == "shadow" ) span.Speed = 0;
		if ( span.Name == "solid" && span.Ink < 0 ) span.Ink = rank;
		if ( span.Ink < 0 )
		{
			if ( span.Name == "neon" ) span.Ink = SuperuserPrefixColor.ParseHex( "#58fff0" );
			if ( span.Name == "sparkle" ) span.Ink = SuperuserPrefixColor.ParseHex( "#fff6bf" );
			if ( span.Name == "matrix" ) span.Ink = SuperuserPrefixColor.ParseHex( "#50ff82" );
			if ( span.Name == "fire" ) span.Ink = SuperuserPrefixColor.ParseHex( "#ff491f" );
			if ( span.Name == "ice" ) span.Ink = SuperuserPrefixColor.ParseHex( "#68cdff" );
			if ( span.Name == "shimmer" ) span.Ink = SuperuserPrefixColor.White;
			if ( span.Name == "cyln" ) span.Ink = SBTextEffects.Code( 1 );
		}
		if ( span.Name == "fire" ) span.Highlight = SuperuserPrefixColor.ParseHex( "#ffec73" );
		return span;
	}

	void Parameter( string word, double rank )
	{
		var split = word.IndexOf( '=' );
		var key = split < 0 ? "" : word.Substring( 0, split );
		var value = word.Substring( split + 1 );
		if ( key == "dir" || key == "direction" || key == "" )
		{
			if ( value == "up" ) value = "top";
			if ( value == "down" ) value = "bottom";
			if ( value == "left" || value == "right" || value == "top" || value == "bottom" ) { Direction = value; return; }
		}
		if ( key == "" || key == "color" || key == "colors" || key == "from" || key == "to" || key == "hex" )
		{
			var ink = SBTextEffects.ColorValue( value, rank );
			if ( ink >= 0 )
			{
				if ( Ramp is not null ) Ramp.Add( ink );
				else Ink = ink;
				return;
			}
		}
		if ( !SuperuserArgumentParser.IsNumber( value ) ) return;
		var number = SuperuserArgumentParser.ReadNumber( value );
		if ( key == "speed" || key == "" ) Speed = Math.Clamp( number, 0.0, 8.0 );
		else if ( key == "amp" || key == "amplitude" ) Amp = Math.Clamp( number, 0.0, 8.0 );
		else if ( key == "intensity" ) Intensity = Math.Clamp( number, 0.0, 1.0 );
		else if ( key == "field" ) Field = (int)Math.Clamp( number, 1.0, 64.0 );
		else if ( key == "weight" ) Weight = (int)Math.Clamp( number, 400.0, 900.0 );
	}

	// Only the first draw needs stroke, shadow, italic, weight and movement geometry. In particular,
	// never parse a fresh shadow style in an animation tick. currentColor follows nested fills.
	public void Prepare( List<SBTextGlyph> glyphs )
	{
		if ( Count == 0 ) return;
		var shadow = "";
		var outline = "";
		if ( Name == "shadow" && Intensity > 0 )
		{
			var delta = (int)Math.Round( Amp );
			var baseInk = Ink < 0 ? SBTextEffects.Code( 0 ) : Ink;
			var tint = SuperuserPrefixColor.WithAlpha( baseInk, SuperuserPrefixColor.Alpha( baseInk ) * Intensity );
			shadow = delta + "px " + delta + "px 2px " + SuperuserPrefixColor.ToHex( tint );
		}
		if ( (Name == "glow" || Name == "neon") && Intensity > 0 )
		{
			var halo = Ink >= 0 ? SuperuserPrefixColor.ToHex( Ink ) : "currentColor";
			shadow = "0 0 " + (int)Math.Round( 2 + 6 * Intensity ) + "px " + halo;
			if ( Name == "neon" ) shadow += ", 0 0 3px " + halo;
		}
		if ( Name == "outline" && Intensity > 0 ) outline = (Intensity > 0.66 ? "2px " : "1px ") + (Ink < 0 ? "#000000" : SuperuserPrefixColor.ToHex( Ink ));
		for ( int i = Start; i < Start + Count; i++ )
		{
			var glyph = glyphs[i];
			if ( Speed > 0 ) glyph.Animated = true;
			if ( Name == "move" && Field > Count ) { glyph.Field = Field; glyph.Columns = Count; }
			if ( Name == "bold" ) glyph.Weight = Weight;
			if ( Name == "italic" ) glyph.Italic = true;
			if ( outline != "" ) glyph.Outline = outline;
			if ( shadow != "" ) glyph.Shadow = glyph.Shadow is null ? shadow : glyph.Shadow + ", " + shadow;
		}
	}

	// Stepped effects keep the exact script phase even after a slow frame, an invisible panel or a resize.
	public bool Advance( double elapsed )
	{
		if ( Count == 0 || Speed == 0 && Clock >= 0 ) return false;
		var clock = elapsed * Speed;
		// Native stop positions use whole percentages. Reuse the style until a stop advances.
		if ( Ramp is not null && (Ramp.Vertical || Count == 1) ) clock = Math.Floor( clock / 15 ) * 15;
		else if ( Name == "rain" || Name == "cycl" || Name == "matrix" ) clock = Math.Floor( clock / 100 ) * 100;
		else if ( Insert ) clock = Math.Floor( clock / 75 ) * 75;
		else if ( Name == "typewriter" ) clock = Math.Floor( clock / 120 ) * 120;
		else if ( Name == "flicker" || Name == "glitch" ) clock = Math.Floor( clock / 60 ) * 60;
		else if ( Name == "jitter" || Name == "shake" ) clock = Math.Floor( clock / 40 ) * 40;
		if ( clock == Clock ) return false;
		Clock = clock;
		if ( Ramp is not null && (Ramp.Vertical || Count == 1) ) Native = Ramp.Native( Clock );
		return true;
	}
}
