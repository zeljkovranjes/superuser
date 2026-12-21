public static class SBPaletteTests
{
	static SBValue T( string text ) => SBDataValue.Text( text );
	static SBValue I( long value ) => SBDataValue.Int( value );
	static SBValue N( double value ) => SBDataValue.Number( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );

	static List<SBValue> Args( SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		var args = new List<SBValue>();
		if ( a is not null ) args.Add( a );
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		return args;
	}

	static void Expect( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		var actual = SBPalette.Call( name, Args( a, b, c, d ) );
		if ( actual.Kind == expected.Kind )
		{
			if ( actual.Text == expected.Text ) return;
			if ( expected.Kind == "number" && SuperuserArgumentParser.IsNumber( actual.Text )
				&& Math.Abs( SuperuserArgumentParser.ReadNumber( actual.Text ) - SuperuserArgumentParser.ReadNumber( expected.Text ) ) < 1e-6 ) return;
		}
		failures.Add( name + " expected " + expected.Kind + ":" + expected.Text + ", got " + actual.Kind + ":" + actual.Text );
	}

	static void Reject( List<string> failures, string name, string reason, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		try { SBPalette.Call( name, Args( a, b, c, d ) ); failures.Add( name + " accepted invalid input: " + reason ); }
		catch ( Exception e ) { if ( !e.Message.Contains( reason ) ) failures.Add( name + ": " + e.Message ); }
	}

	static SBValue Pack( string csv )
	{
		var args = new List<SBValue> { T( "" ), T( "" ) };
		foreach ( var part in csv.Split( ',' ) )
		{
			args[1] = T( part );
			args[0] = SBDataText.Call( "text.pack", args );
		}
		return args[0];
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		ParsingAndConstruction( failures );
		Inspection( failures );
		ShadingAndTransforms( failures );
		BlendingAndDistance( failures );
		ContrastAndLegibility( failures );
		Palettes( failures );
		Boundaries( failures );
		return failures;
	}

	static void ParsingAndConstruction( List<string> f )
	{
		Expect( f, "color.valid", B( true ), T( "#abc" ) );
		Expect( f, "color.valid", B( true ), T( "#12abEF" ) );
		Expect( f, "color.valid", B( true ), T( "#12345680" ) );
		Expect( f, "color.valid", B( false ), T( "123456" ) );
		Expect( f, "color.valid", B( false ), T( "#12345" ) );
		Expect( f, "color.valid", B( false ), T( " #ffffff" ) );

		Expect( f, "color.normalize", T( "#AABBCC" ), T( "#abc" ) );
		Expect( f, "color.normalize", T( "#12ABEF" ), T( "#12abef" ) );
		Expect( f, "color.normalize", T( "#12ABEF" ), T( "#12abefFF" ) );
		Expect( f, "color.normalize", T( "#12ABEF80" ), T( "#12abef80" ) );

		Expect( f, "color.rgb", T( "#4CD280" ), I( 76 ), I( 210 ), I( 128 ) );
		Expect( f, "color.rgb", T( "#4CD28080" ), I( 76 ), I( 210 ), I( 128 ), N( 0.5 ) );
		Expect( f, "color.hsv", T( "#00FF00" ), N( 120 ), N( 1 ), N( 1 ) );
		Expect( f, "color.hsv", T( "#80FFFF80" ), N( -180 ), N( 0.5 ), N( 1 ), N( 0.5 ) );
		Expect( f, "color.hsl", T( "#FF8080" ), N( 360 ), N( 1 ), N( 0.75 ) );
		Expect( f, "color.hsl", T( "#0000FF40" ), N( 240 ), N( 1 ), N( 0.5 ), N( 0.25 ) );
		Expect( f, "color.hwb", T( "#FF8080" ), N( 0 ), N( 0.5 ), N( 0 ) );
		Expect( f, "color.hwb", T( "#AAAAAA" ), N( 120 ), N( 0.8 ), N( 0.4 ) );

		Expect( f, "color.named", T( "#79D9CC" ), T( " Accent " ) );
		Expect( f, "color.named", T( "#4CC27E" ), T( "ok" ) );
		Expect( f, "color.named", T( "#00000000" ), T( "transparent" ) );
		Expect( f, "color.named", T( "" ), T( "unknown" ) );
		Expect( f, "color.named", T( "#112233" ), T( "unknown" ), T( "#123" ) );

		Expect( f, "color.kelvin", T( "#FFA757" ), N( 2700 ) );
		Expect( f, "color.kelvin", T( "#FFFEFA" ), N( 6500 ) );
		Expect( f, "color.kelvin", T( "#CADAFF80" ), N( 10000 ), N( 0.5 ) );
	}

	static void Inspection( List<string> f )
	{
		Expect( f, "color.red", I( 18 ), T( "#12345680" ) );
		Expect( f, "color.green", I( 52 ), T( "#12345680" ) );
		Expect( f, "color.blue", I( 86 ), T( "#12345680" ) );
		Expect( f, "color.alpha", N( 128.0 / 255.0 ), T( "#12345680" ) );
		Expect( f, "color.alpha", N( 1 ), T( "#123456" ) );

		Expect( f, "color.hue", N( 300 ), T( "#FF00FF" ) );
		Expect( f, "color.hue", N( 0 ), T( "#777777" ) );
		Expect( f, "color.saturation", N( 0.5 ), T( "#336666" ) );
		Expect( f, "color.value", N( 1 ), T( "#80FFFF" ) );
		Expect( f, "color.lightness", N( 0.8 ), T( "#99FFFF" ) );
		Expect( f, "color.hsl_saturation", N( 1 ), T( "#FF8080" ) );
		Expect( f, "color.hsl_saturation", N( 0 ), T( "#808080" ) );
	}

	static void ShadingAndTransforms( List<string> f )
	{
		Expect( f, "color.with_alpha", T( "#12345680" ), T( "#123456" ), N( 0.5 ) );
		Expect( f, "color.with_alpha", T( "#123456" ), T( "#12345680" ), N( 1 ) );
		Expect( f, "color.scale_alpha", T( "#12345640" ), T( "#12345680" ), N( 0.5 ) );
		Expect( f, "color.scale_alpha", T( "#123456" ), T( "#12345680" ), N( 3 ) );

		Expect( f, "color.set_hue", T( "#0000FF80" ), T( "#FF000080" ), N( 240 ) );
		Expect( f, "color.shift_hue", T( "#00FF00" ), T( "#FF0000" ), N( 120 ) );
		Expect( f, "color.shift_hue", T( "#FF00FF" ), T( "#FF0000" ), N( -60 ) );
		Expect( f, "color.saturate", T( "#808080" ), T( "#FF0000" ), N( -1 ) );
		Expect( f, "color.lighten", T( "#FF8080" ), T( "#FF0000" ), N( 0.25 ) );
		Expect( f, "color.lighten", T( "#800000" ), T( "#FF0000" ), N( -0.25 ) );
		Expect( f, "color.shade", T( "#80C0FF" ), T( "#0080FF" ), N( 0.5 ) );
		Expect( f, "color.shade", T( "#004080" ), T( "#0080FF" ), N( -0.5 ) );
		Expect( f, "color.invert", T( "#EDCBAA80" ), T( "#12345580" ) );
		Expect( f, "color.grayscale", T( "#36363680" ), T( "#FF000080" ) );
		Expect( f, "color.gamma", T( "#404040" ), T( "#808080" ), N( 2 ) );
	}

	static void BlendingAndDistance( List<string> f )
	{
		Expect( f, "color.mix", T( "#808080" ), T( "#000000" ), T( "#FFFFFF" ), N( 0.5 ) );
		Expect( f, "color.mix", T( "#FFFFFF" ), T( "#000000" ), T( "#FFFFFF" ), N( 2 ) );
		Expect( f, "color.mix_hsv", T( "#FFFF00" ), T( "#FF0000" ), T( "#00FF00" ), N( 0.5 ) );
		Expect( f, "color.mix_hsv", T( "#408040" ), T( "#000000" ), T( "#00FF00" ), N( 0.5 ) );
		Expect( f, "color.mix_hsl", T( "#FF00FF" ), T( "#FF0000" ), T( "#0000FF" ), N( 0.5 ) );
		Expect( f, "color.over", T( "#800000" ), T( "#FF000080" ), T( "#000000" ) );
		Expect( f, "color.multiply", T( "#80400080" ), T( "#FF800080" ), T( "#808080" ) );
		Expect( f, "color.screen", T( "#FF8080" ), T( "#FF0000" ), T( "#008080" ) );
		Expect( f, "color.distance", N( 0 ), T( "#123456" ), T( "#123456FF" ) );
		Expect( f, "color.distance", N( 1 ), T( "#000000" ), T( "#FFFFFF" ) );
	}

	static void ContrastAndLegibility( List<string> f )
	{
		Expect( f, "color.luminance", N( 0 ), T( "#000000" ) );
		Expect( f, "color.luminance", N( 1 ), T( "#FFFFFF" ) );
		Expect( f, "color.contrast", N( 21 ), T( "#000000" ), T( "#FFFFFF" ) );
		Expect( f, "color.contrast", N( 1 ), T( "#191A1E" ), T( "#191A1E" ) );
		Expect( f, "color.is_dark", B( true ), T( "#191A1E" ) );
		Expect( f, "color.is_dark", B( false ), T( "#79D9CC" ) );
		Expect( f, "color.readable", B( true ), T( "#F0F1F3" ), T( "#121316" ) );
		Expect( f, "color.readable", B( false ), T( "#79D9CC" ), T( "#FFFFFF" ) );
		Expect( f, "color.on", T( "#FFFFFF" ), T( "#121316" ) );
		Expect( f, "color.on", T( "#121316" ), T( "#79D9CC" ) );
		Expect( f, "color.on", T( "#000000" ), T( "#FFFFFF" ), T( "#EEEEEE" ), T( "#000000" ) );

		var fixedFg = SBPalette.Call( "color.ensure_contrast", Args( T( "#79D9CC" ), T( "#FFFFFF" ), N( 4.5 ) ) );
		var fixedRatio = SuperuserArgumentParser.ReadNumber( SBPalette.Call( "color.contrast", Args( fixedFg, T( "#FFFFFF" ) ) ).Text );
		if ( fixedRatio < 4.5 ) f.Add( "color.ensure_contrast failed to reach 4.5: got " + fixedRatio );
		var fixedAlpha = SBPalette.Call( "color.ensure_contrast", Args( T( "#444444CC" ), T( "#121316" ), N( 4.5 ) ) );
		if ( !fixedAlpha.Text.EndsWith( "CC" ) ) f.Add( "color.ensure_contrast dropped alpha: " + fixedAlpha.Text );
		var alphaRatio = SuperuserArgumentParser.ReadNumber( SBPalette.Call( "color.contrast", Args( fixedAlpha, T( "#121316" ) ) ).Text );
		if ( alphaRatio < 4.5 ) f.Add( "color.ensure_contrast with alpha failed to reach 4.5: got " + alphaRatio );
	}

	static void Palettes( List<string> f )
	{
		var row = Pack( "#ff0000,#00ff00,#0000ff" );
		Expect( f, "palette.valid", B( true ), row );
		Expect( f, "palette.valid", B( false ), T( "" ) );
		Expect( f, "palette.valid", B( false ), Pack( "#ff0000,bad" ) );

		var theme = SBPalette.Call( "palette.theme", Args( T( "status" ) ) );
		if ( SBDataText.Call( "text.parts", Args( theme ) ).Text != "5" || SBDataText.Call( "text.part", Args( theme, I( 0 ) ) ).Text != "#4CC27E" )
			f.Add( "palette.theme status mismatch: " + theme.Text );

		Expect( f, "palette.ramp", Pack( "#000000,#808080,#FFFFFF" ), T( "#000000" ), T( "#FFFFFF" ), I( 3 ) );
		Expect( f, "palette.ramp", Pack( "#FF0000,#FFFF00,#00FF00" ), T( "#FF0000" ), T( "#00FF00" ), I( 3 ), T( "hsv" ) );

		Expect( f, "palette.stops", T( "#00FF00" ), row, N( 0.5 ) );
		Expect( f, "palette.stops", T( "#FFFF00" ), Pack( "#FF0000,#00FF00" ), N( 0.5 ), T( "hsv" ) );

		var triadic = SBPalette.Call( "palette.harmony", Args( T( "#FF0000" ), T( "triadic" ) ) );
		if ( triadic.Text != Pack( "#FF0000,#00FF00,#0000FF" ).Text ) f.Add( "palette.harmony triadic mismatch: " + triadic.Text );

		var shades = SBPalette.Call( "palette.shades", Args( T( "#79D9CC" ), I( 4 ) ) );
		if ( SBDataText.Call( "text.parts", Args( shades ) ).Text != "4" || SBPalette.Call( "palette.valid", Args( shades ) ).Text != "true" )
			f.Add( "palette.shades invalid output: " + shades.Text );

		var distinct = SBPalette.Call( "palette.distinct", Args( I( 5 ) ) );
		if ( SBDataText.Call( "text.parts", Args( distinct ) ).Text != "5" || SBDatasets.Call( "list.unique", Args( distinct ) ).Text != distinct.Text )
			f.Add( "palette.distinct did not produce 5 unique colors: " + distinct.Text );

		Expect( f, "palette.best_contrast", T( "#F0F1F3" ), Pack( "#22242A,#F0F1F3,#79D9CC" ), T( "#121316" ) );
		Expect( f, "palette.nearest", T( "#4CC27E" ), Pack( "#4CC27E,#E0584A,#91C9FF" ), T( "#3FD078" ) );

		var pair = SBPalette.Call( "palette.surface_pair", Args( T( "#79D9CC" ), B( false ) ) );
		if ( SBDataText.Call( "text.parts", Args( pair ) ).Text != "6" ) f.Add( "palette.surface_pair expected 6 colors." );
		var surface = SBDataText.Call( "text.part", Args( pair, I( 1 ) ) );
		var pairAccent = SBDataText.Call( "text.part", Args( pair, I( 3 ) ) );
		var pairText = SBDataText.Call( "text.part", Args( pair, I( 4 ) ) );
		var pairMuted = SBDataText.Call( "text.part", Args( pair, I( 5 ) ) );
		Expect( f, "color.readable", B( true ), pairAccent, surface, N( 4.5 ) );
		Expect( f, "color.readable", B( true ), pairText, surface, N( 4.5 ) );
		Expect( f, "color.readable", B( true ), pairMuted, surface, N( 4.5 ) );
	}

	static void Boundaries( List<string> f )
	{
		Reject( f, "color.normalize", "Expected", T( "#12" ) );
		Reject( f, "color.rgb", "0 to 255", I( 256 ), I( 0 ), I( 0 ) );
		Reject( f, "color.rgb", "0 to 1", I( 0 ), I( 0 ), I( 0 ), N( 1.1 ) );
		Reject( f, "color.hsv", "0 to 1", N( 0 ), N( -0.1 ), N( 1 ) );
		Reject( f, "color.hsl", "0 to 1", N( 0 ), N( 0.5 ), N( 1.1 ) );
		Reject( f, "color.hwb", "0 to 1", N( 0 ), N( 1.2 ), N( 0 ) );
		Reject( f, "color.named", "hex", T( "missing" ), T( "bad" ) );
		Reject( f, "color.kelvin", "1000 to 15000", N( 999 ) );
		Reject( f, "color.scale_alpha", "non-negative", T( "#112233" ), N( -0.5 ) );
		Reject( f, "color.saturate", "-1 to 1", T( "#112233" ), N( 1.5 ) );
		Reject( f, "color.lighten", "-1 to 1", T( "#112233" ), N( -1.5 ) );
		Reject( f, "color.shade", "-1 to 1", T( "#112233" ), N( 1.1 ) );
		Reject( f, "color.gamma", "0.1 to 10", T( "#112233" ), N( 0 ) );
		Reject( f, "color.readable", "1 to 21", T( "#FFFFFF" ), T( "#000000" ), N( 22 ) );
		Reject( f, "palette.theme", "Unknown", T( "neon" ) );
		Reject( f, "palette.ramp", "out of range", T( "#000000" ), T( "#FFFFFF" ), I( 1 ) );
		Reject( f, "palette.ramp", "out of range", T( "#000000" ), T( "#FFFFFF" ), I( 33 ) );
		Reject( f, "palette.ramp", "rgb, hsv or hsl", T( "#000000" ), T( "#FFFFFF" ), I( 4 ), T( "lab" ) );
		Reject( f, "palette.stops", "1 to 32", T( "" ), N( 0.5 ) );
		Reject( f, "palette.harmony", "Harmony scheme", T( "#FF0000" ), T( "square" ) );
		Reject( f, "palette.shades", "out of range", T( "#FF0000" ), I( 1 ) );
		Reject( f, "palette.distinct", "out of range", I( 33 ) );
		foreach ( var badNum in new[] { "NaN", "-Infinity", "1e20", "1000000000000001", new string( '9', 4096 ) } )
		{
			Reject( f, "color.mix", "number", T( "#000000" ), T( "#FFFFFF" ), new SBValue( "number", badNum ) );
			Reject( f, "color.hsv", "number", new SBValue( "number", badNum ), N( 1 ), N( 1 ) );
		}
	}
}
