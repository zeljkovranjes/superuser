/// <summary>
/// Pure HUD/UI color and palette helpers.
/// Canonical single-color interchange format: uppercase #RRGGBB (opaque) or #RRGGBBAA (alpha &lt; 255).
/// Multi-color palettes use text.pack rows of 1-32 canonical hex colors.
/// </summary>
public static class SBPalette
{
	const string HexDigits = "0123456789ABCDEF";
	const double GoldenAngle = 137.50776405003785;
	// Max CompuPhase redmean distance between #000000 and #FFFFFF: 255 * sqrt(8 + 255/256).
	static readonly double MaxRedmeanDistance = 255.0 * Math.Sqrt( 8.0 + 255.0 / 256.0 );

	sealed class SBColor4
	{
		public readonly double R;
		public readonly double G;
		public readonly double B;
		public readonly double A;

		public SBColor4( double r, double g, double b, double a )
		{
			R = r;
			G = g;
			B = b;
			A = a;
		}
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( name.StartsWith( "palette." ) ) return Palette( name, args );
		switch ( name )
		{
			case "color.valid": return SBDataValue.Bool( TryParseHex( args[0].Text ) is not null );
			case "color.normalize": return SBDataValue.Text( FormatHex( ParseHex( args[0] ) ) );
			case "color.rgb":
				var r = ChannelByte( args, 0 );
				var g = ChannelByte( args, 1 );
				var b = ChannelByte( args, 2 );
				var alpha = args.Count > 3 ? Fraction( args, 3 ) : 1.0;
				return SBDataValue.Text( FormatBytes( r, g, b, ToByte( alpha ) ) );
			case "color.hsv":
				return SBDataValue.Text( FormatHex( FromHsv( Number( args, 0 ), Fraction( args, 1 ), Fraction( args, 2 ), args.Count > 3 ? Fraction( args, 3 ) : 1.0 ) ) );
			case "color.hsl":
				return SBDataValue.Text( FormatHex( FromHsl( Number( args, 0 ), Fraction( args, 1 ), Fraction( args, 2 ), args.Count > 3 ? Fraction( args, 3 ) : 1.0 ) ) );
			case "color.hwb":
				return SBDataValue.Text( FormatHex( FromHwb( Number( args, 0 ), Fraction( args, 1 ), Fraction( args, 2 ), args.Count > 3 ? Fraction( args, 3 ) : 1.0 ) ) );
			case "color.named": return Named( args );
			case "color.kelvin": return SBDataValue.Text( FormatHex( FromKelvin( Number( args, 0 ), args.Count > 1 ? Fraction( args, 1 ) : 1.0 ) ) );

			case "color.red": return SBDataValue.Int( ToByte( ParseHex( args[0] ).R ) );
			case "color.green": return SBDataValue.Int( ToByte( ParseHex( args[0] ).G ) );
			case "color.blue": return SBDataValue.Int( ToByte( ParseHex( args[0] ).B ) );
			case "color.alpha": return SBDataValue.Number( ParseHex( args[0] ).A );
			case "color.hue": return SBDataValue.Number( Hue( ParseHex( args[0] ) ) );
			case "color.saturation": return SBDataValue.Number( HsvSaturation( ParseHex( args[0] ) ) );
			case "color.value":
				var cv = ParseHex( args[0] );
				return SBDataValue.Number( Math.Max( cv.R, Math.Max( cv.G, cv.B ) ) );
			case "color.lightness": return SBDataValue.Number( HslLightness( ParseHex( args[0] ) ) );
			case "color.hsl_saturation": return SBDataValue.Number( HslSaturation( ParseHex( args[0] ) ) );

			case "color.with_alpha":
				var ca = ParseHex( args[0] );
				return SBDataValue.Text( FormatHex( new SBColor4( ca.R, ca.G, ca.B, Fraction( args, 1 ) ) ) );
			case "color.scale_alpha":
				var cs = ParseHex( args[0] );
				var factor = Nonnegative( args, 1 );
				return SBDataValue.Text( FormatHex( new SBColor4( cs.R, cs.G, cs.B, Math.Clamp( cs.A * factor, 0.0, 1.0 ) ) ) );
			case "color.set_hue": return SBDataValue.Text( FormatHex( SetHue( ParseHex( args[0] ), Number( args, 1 ), false ) ) );
			case "color.shift_hue": return SBDataValue.Text( FormatHex( SetHue( ParseHex( args[0] ), Number( args, 1 ), true ) ) );
			case "color.saturate": return SBDataValue.Text( FormatHex( ShiftHsl( ParseHex( args[0] ), SignedUnit( args, 1 ), true ) ) );
			case "color.lighten": return SBDataValue.Text( FormatHex( ShiftHsl( ParseHex( args[0] ), SignedUnit( args, 1 ), false ) ) );
			case "color.shade": return SBDataValue.Text( FormatHex( Shade( ParseHex( args[0] ), SignedUnit( args, 1 ) ) ) );
			case "color.invert":
				var ci = ParseHex( args[0] );
				return SBDataValue.Text( FormatHex( new SBColor4( 1.0 - ci.R, 1.0 - ci.G, 1.0 - ci.B, ci.A ) ) );
			case "color.grayscale":
				var cg = ParseHex( args[0] );
				var luma = Math.Clamp( 0.2126 * cg.R + 0.7152 * cg.G + 0.0722 * cg.B, 0.0, 1.0 );
				return SBDataValue.Text( FormatHex( new SBColor4( luma, luma, luma, cg.A ) ) );
			case "color.gamma":
				var cm = ParseHex( args[0] );
				var exp = Number( args, 1 );
				if ( exp < 0.1 || exp > 10.0 ) throw new Exception( "Gamma exponent must be from 0.1 to 10." );
				return SBDataValue.Text( FormatHex( new SBColor4( Math.Pow( cm.R, exp ), Math.Pow( cm.G, exp ), Math.Pow( cm.B, exp ), cm.A ) ) );

			case "color.mix": return SBDataValue.Text( FormatHex( MixRgb( ParseHex( args[0] ), ParseHex( args[1] ), Math.Clamp( Number( args, 2 ), 0.0, 1.0 ) ) ) );
			case "color.mix_hsv": return SBDataValue.Text( FormatHex( MixHsv( ParseHex( args[0] ), ParseHex( args[1] ), Math.Clamp( Number( args, 2 ), 0.0, 1.0 ) ) ) );
			case "color.mix_hsl": return SBDataValue.Text( FormatHex( MixHsl( ParseHex( args[0] ), ParseHex( args[1] ), Math.Clamp( Number( args, 2 ), 0.0, 1.0 ) ) ) );
			case "color.over": return SBDataValue.Text( FormatHex( Over( ParseHex( args[0] ), ParseHex( args[1] ) ) ) );
			case "color.multiply":
				var ma = ParseHex( args[0] );
				var mb = ParseHex( args[1] );
				return SBDataValue.Text( FormatHex( new SBColor4( ma.R * mb.R, ma.G * mb.G, ma.B * mb.B, ma.A ) ) );
			case "color.screen":
				var sa = ParseHex( args[0] );
				var sb = ParseHex( args[1] );
				return SBDataValue.Text( FormatHex( new SBColor4( 1.0 - (1.0 - sa.R) * (1.0 - sb.R), 1.0 - (1.0 - sa.G) * (1.0 - sb.G), 1.0 - (1.0 - sa.B) * (1.0 - sb.B), sa.A ) ) );
			case "color.distance": return SBDataValue.Number( RedmeanDistance( ParseHex( args[0] ), ParseHex( args[1] ) ) );

			case "color.luminance":
				var cl = ParseHex( args[0] );
				return SBDataValue.Number( Luminance( cl.R, cl.G, cl.B ) );
			case "color.contrast": return SBDataValue.Number( Contrast( ParseHex( args[0] ), ParseHex( args[1] ) ) );
			case "color.is_dark":
				var cd = ParseHex( args[0] );
				return SBDataValue.Bool( Luminance( cd.R, cd.G, cd.B ) <= 0.179 );
			case "color.readable":
				var minReadable = args.Count > 2 ? ContrastMinimum( args, 2 ) : 4.5;
				return SBDataValue.Bool( Contrast( ParseHex( args[0] ), ParseHex( args[1] ) ) >= minReadable );
			case "color.on":
				var bgOn = ParseHex( args[0] );
				var lightOn = args.Count > 1 ? ParseHex( args[1] ) : new SBColor4( 1.0, 1.0, 1.0, 1.0 );
				var darkOn = args.Count > 2 ? ParseHex( args[2] ) : ParseHexText( "#121316" );
				return SBDataValue.Text( FormatHex( Contrast( lightOn, bgOn ) >= Contrast( darkOn, bgOn ) ? lightOn : darkOn ) );
			case "color.ensure_contrast":
				var minEnsure = args.Count > 2 ? ContrastMinimum( args, 2 ) : 4.5;
				return SBDataValue.Text( FormatHex( EnsureContrast( ParseHex( args[0] ), ParseHex( args[1] ), minEnsure ) ) );
		}
		throw new Exception( "Unknown color operation." );
	}

	static SBValue Palette( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "palette.valid": return SBDataValue.Bool( TryParsePalette( args[0].Text ) is not null );
			case "palette.theme": return PackRow( ThemeColors( args[0].Text ) );
			case "palette.ramp":
				var from = ParseHex( args[0] );
				var to = ParseHex( args[1] );
				var rampCount = (int)WholeCount( args, 2, 2, SBVm.MaximumItems );
				var rampSpace = args.Count > 3 ? ColorSpace( args[3].Text ) : "rgb";
				var ramp = new List<string>( rampCount );
				for ( var i = 0; i < rampCount; i++ )
					ramp.Add( FormatHex( Interpolate( from, to, i / (double)(rampCount - 1), rampSpace ) ) );
				return PackRow( ramp );
			case "palette.stops":
				var stops = ParsePalette( args[0] );
				var t = Math.Clamp( Number( args, 1 ), 0.0, 1.0 );
				var stopSpace = args.Count > 2 ? ColorSpace( args[2].Text ) : "rgb";
				if ( stops.Count == 1 ) return SBDataValue.Text( FormatHex( stops[0] ) );
				var scaled = t * (stops.Count - 1);
				var idx = Math.Min( (int)Math.Floor( scaled ), stops.Count - 2 );
				return SBDataValue.Text( FormatHex( Interpolate( stops[idx], stops[idx + 1], scaled - idx, stopSpace ) ) );
			case "palette.harmony": return PackRow( Harmony( ParseHex( args[0] ), args[1].Text ) );
			case "palette.shades":
				var baseColor = ParseHex( args[0] );
				var shadeCount = (int)WholeCount( args, 1, 2, SBVm.MaximumItems );
				var hue = Hue( baseColor );
				var sat = HslSaturation( baseColor );
				var shades = new List<string>( shadeCount );
				for ( var i = 0; i < shadeCount; i++ )
					shades.Add( FormatHex( FromHsl( hue, sat, 0.12 + 0.78 * i / (shadeCount - 1), baseColor.A ) ) );
				return PackRow( shades );
			case "palette.distinct":
				var distCount = (int)WholeCount( args, 0, 1, SBVm.MaximumItems );
				var distSat = args.Count > 1 ? Fraction( args, 1 ) : 0.72;
				var distLight = args.Count > 2 ? Fraction( args, 2 ) : 0.62;
				var startHue = args.Count > 3 ? Number( args, 3 ) : 0.0;
				var distinct = new List<string>( distCount );
				for ( var i = 0; i < distCount; i++ )
					distinct.Add( FormatHex( FromHsl( startHue + i * GoldenAngle, distSat, distLight, 1.0 ) ) );
				return PackRow( distinct );
			case "palette.best_contrast":
				var contrastPool = ParsePalette( args[0] );
				var bg = ParseHex( args[1] );
				var bestContrast = contrastPool[0];
				var bestRatio = Contrast( bestContrast, bg );
				for ( var i = 1; i < contrastPool.Count; i++ )
				{
					var ratio = Contrast( contrastPool[i], bg );
					if ( ratio > bestRatio ) { bestRatio = ratio; bestContrast = contrastPool[i]; }
				}
				return SBDataValue.Text( FormatHex( bestContrast ) );
			case "palette.nearest":
				var nearPool = ParsePalette( args[0] );
				var target = ParseHex( args[1] );
				var bestNear = nearPool[0];
				var bestDist = RedmeanDistance( bestNear, target );
				for ( var i = 1; i < nearPool.Count; i++ )
				{
					var dist = RedmeanDistance( nearPool[i], target );
					if ( dist < bestDist ) { bestDist = dist; bestNear = nearPool[i]; }
				}
				return SBDataValue.Text( FormatHex( bestNear ) );
			case "palette.surface_pair":
				var accent = ParseHex( args[0] );
				var dark = args.Count > 1 ? ReadBool( args, 1 ) : true;
				return PackRow( SurfacePair( accent, dark ) );
		}
		throw new Exception( "Unknown palette operation." );
	}

	static double Number( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( !SBChecker.Number( v.Kind ) || !SuperuserArgumentParser.IsNumber( v.Text ) || v.Kind == "int" && !SuperuserArgumentParser.IsInteger( v.Text ) )
			throw new Exception( "Expected a number." );
		var n = SuperuserArgumentParser.ReadNumber( v.Text );
		if ( !double.IsFinite( n ) || Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Color number out of range." );
		return n;
	}

	static double Nonnegative( List<SBValue> args, int index )
	{
		var n = Number( args, index );
		if ( n < 0 ) throw new Exception( "Expected a non-negative number." );
		return n;
	}

	static double Fraction( List<SBValue> args, int index )
	{
		var n = Number( args, index );
		if ( n < 0 || n > 1 ) throw new Exception( "Expected a fraction from 0 to 1." );
		return n;
	}

	static double SignedUnit( List<SBValue> args, int index )
	{
		var n = Number( args, index );
		if ( n < -1 || n > 1 ) throw new Exception( "Adjustment amount must be from -1 to 1." );
		return n;
	}

	static double ContrastMinimum( List<SBValue> args, int index )
	{
		var n = Number( args, index );
		if ( n < 1 || n > 21 ) throw new Exception( "Contrast ratio minimum must be from 1 to 21." );
		return n;
	}

	static long WholeCount( List<SBValue> args, int index, long min, long max )
	{
		var v = args[index];
		if ( v.Kind != "int" || v.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( v.Text ) ) throw new Exception( "Expected a whole number." );
		var n = SuperuserArgumentParser.ReadInteger( v.Text );
		if ( n < min || n > max ) throw new Exception( "Value out of range." );
		return n;
	}

	static int ChannelByte( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( v.Kind != "int" || v.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( v.Text ) ) throw new Exception( "Expected a whole RGB byte." );
		var n = SuperuserArgumentParser.ReadInteger( v.Text );
		if ( n < 0 || n > 255 ) throw new Exception( "RGB channel must be from 0 to 255." );
		return (int)n;
	}

	static bool ReadBool( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( v.Kind != "bool" || v.Text != "true" && v.Text != "false" ) throw new Exception( "Expected a boolean." );
		return v.Text == "true";
	}

	static string ColorSpace( string text )
	{
		if ( text == "rgb" || text == "hsv" || text == "hsl" ) return text;
		throw new Exception( "Color space must be rgb, hsv or hsl." );
	}

	static int HexNibble( char c )
	{
		if ( c >= '0' && c <= '9' ) return c - '0';
		if ( c >= 'a' && c <= 'f' ) return c - 'a' + 10;
		if ( c >= 'A' && c <= 'F' ) return c - 'A' + 10;
		return -1;
	}

	static SBColor4 TryParseHex( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text[0] != '#' ) return null;
		var digits = text.Length - 1;
		if ( digits != 3 && digits != 6 && digits != 8 ) return null;
		if ( digits == 3 )
		{
			var r = HexNibble( text[1] );
			var g = HexNibble( text[2] );
			var b = HexNibble( text[3] );
			if ( r < 0 || g < 0 || b < 0 ) return null;
			return new SBColor4( (r * 17) / 255.0, (g * 17) / 255.0, (b * 17) / 255.0, 1.0 );
		}
		var rH = HexNibble( text[1] ); var rL = HexNibble( text[2] );
		var gH = HexNibble( text[3] ); var gL = HexNibble( text[4] );
		var bH = HexNibble( text[5] ); var bL = HexNibble( text[6] );
		if ( rH < 0 || rL < 0 || gH < 0 || gL < 0 || bH < 0 || bL < 0 ) return null;
		var a = 255;
		if ( digits == 8 )
		{
			var aH = HexNibble( text[7] ); var aL = HexNibble( text[8] );
			if ( aH < 0 || aL < 0 ) return null;
			a = aH * 16 + aL;
		}
		return new SBColor4( (rH * 16 + rL) / 255.0, (gH * 16 + gL) / 255.0, (bH * 16 + bL) / 255.0, a / 255.0 );
	}

	static SBColor4 ParseHexText( string text )
	{
		var parsed = TryParseHex( text );
		if ( parsed is null ) throw new Exception( "Expected #rgb, #rrggbb or #rrggbbaa hex color." );
		return parsed;
	}

	static SBColor4 ParseHex( SBValue value )
	{
		if ( !SBChecker.Text( value.Kind ) ) throw new Exception( "Expected a hex color string." );
		return ParseHexText( value.Text );
	}

	static int ToByte( double channel ) => (int)Math.Round( Math.Clamp( channel, 0.0, 1.0 ) * 255.0 );

	static SBColor4 Quantize( SBColor4 c ) => new SBColor4( ToByte( c.R ) / 255.0, ToByte( c.G ) / 255.0, ToByte( c.B ) / 255.0, ToByte( c.A ) / 255.0 );

	static string FormatBytes( int r, int g, int b, int a )
	{
		var builder = new StringBuilder( a == 255 ? 7 : 9 );
		builder.Append( '#' );
		builder.Append( HexDigits[(r >> 4) & 15] ).Append( HexDigits[r & 15] );
		builder.Append( HexDigits[(g >> 4) & 15] ).Append( HexDigits[g & 15] );
		builder.Append( HexDigits[(b >> 4) & 15] ).Append( HexDigits[b & 15] );
		if ( a < 255 ) builder.Append( HexDigits[(a >> 4) & 15] ).Append( HexDigits[a & 15] );
		return builder.ToString();
	}

	static string FormatHex( SBColor4 c ) => FormatBytes( ToByte( c.R ), ToByte( c.G ), ToByte( c.B ), ToByte( c.A ) );

	static double WrapHue( double degrees )
	{
		var h = degrees % 360.0;
		if ( h < 0 ) h += 360.0;
		return h >= 360.0 || h == 0.0 ? 0.0 : h;
	}

	static double Hue( SBColor4 c )
	{
		var max = Math.Max( c.R, Math.Max( c.G, c.B ) );
		var min = Math.Min( c.R, Math.Min( c.G, c.B ) );
		var d = max - min;
		if ( d == 0 ) return 0.0;
		double h;
		if ( max == c.R ) h = 60.0 * ((c.G - c.B) / d);
		else if ( max == c.G ) h = 60.0 * ((c.B - c.R) / d + 2.0);
		else h = 60.0 * ((c.R - c.G) / d + 4.0);
		return WrapHue( h );
	}

	static double HsvSaturation( SBColor4 c )
	{
		var max = Math.Max( c.R, Math.Max( c.G, c.B ) );
		var min = Math.Min( c.R, Math.Min( c.G, c.B ) );
		return max == 0 ? 0.0 : (max - min) / max;
	}

	static double HslLightness( SBColor4 c )
	{
		var max = Math.Max( c.R, Math.Max( c.G, c.B ) );
		var min = Math.Min( c.R, Math.Min( c.G, c.B ) );
		return 0.5 * (max + min);
	}

	static double HslSaturation( SBColor4 c )
	{
		var max = Math.Max( c.R, Math.Max( c.G, c.B ) );
		var min = Math.Min( c.R, Math.Min( c.G, c.B ) );
		var d = max - min;
		if ( d == 0 ) return 0.0;
		var denom = 1.0 - Math.Abs( max + min - 1.0 );
		return denom <= 0 ? 0.0 : Math.Clamp( d / denom, 0.0, 1.0 );
	}

	static SBColor4 FromHsv( double hue, double s, double v, double a )
	{
		var sectorPos = WrapHue( hue ) / 60.0;
		var chroma = Math.Clamp( v, 0.0, 1.0 ) * Math.Clamp( s, 0.0, 1.0 );
		var x = chroma * (1.0 - Math.Abs( sectorPos % 2.0 - 1.0 ));
		var m = Math.Clamp( v, 0.0, 1.0 ) - chroma;
		var sector = (int)Math.Floor( sectorPos );
		if ( sector == 0 ) return new SBColor4( chroma + m, x + m, m, a );
		if ( sector == 1 ) return new SBColor4( x + m, chroma + m, m, a );
		if ( sector == 2 ) return new SBColor4( m, chroma + m, x + m, a );
		if ( sector == 3 ) return new SBColor4( m, x + m, chroma + m, a );
		if ( sector == 4 ) return new SBColor4( x + m, m, chroma + m, a );
		return new SBColor4( chroma + m, m, x + m, a );
	}

	static SBColor4 FromHsl( double hue, double s, double l, double a )
	{
		var sectorPos = WrapHue( hue ) / 60.0;
		var sat = Math.Clamp( s, 0.0, 1.0 );
		var light = Math.Clamp( l, 0.0, 1.0 );
		var chroma = (1.0 - Math.Abs( 2.0 * light - 1.0 )) * sat;
		var x = chroma * (1.0 - Math.Abs( sectorPos % 2.0 - 1.0 ));
		var m = light - 0.5 * chroma;
		var sector = (int)Math.Floor( sectorPos );
		if ( sector == 0 ) return new SBColor4( chroma + m, x + m, m, a );
		if ( sector == 1 ) return new SBColor4( x + m, chroma + m, m, a );
		if ( sector == 2 ) return new SBColor4( m, chroma + m, x + m, a );
		if ( sector == 3 ) return new SBColor4( m, x + m, chroma + m, a );
		if ( sector == 4 ) return new SBColor4( x + m, m, chroma + m, a );
		return new SBColor4( chroma + m, m, x + m, a );
	}

	static SBColor4 FromHwb( double hue, double w, double b, double a )
	{
		if ( w + b >= 1.0 )
		{
			var gray = w / (w + b);
			return new SBColor4( gray, gray, gray, a );
		}
		var pure = FromHsl( hue, 1.0, 0.5, a );
		var scale = 1.0 - w - b;
		return new SBColor4( pure.R * scale + w, pure.G * scale + w, pure.B * scale + w, a );
	}

	static SBColor4 FromKelvin( double kelvin, double a )
	{
		if ( kelvin < 1000.0 || kelvin > 15000.0 ) throw new Exception( "Kelvin temperature must be from 1000 to 15000." );
		var temp = kelvin / 100.0;
		var r = temp <= 66.0 ? 255.0 : 329.698727446 * Math.Pow( temp - 60.0, -0.1332047592 );
		var g = temp <= 66.0
			? 99.4708025861 * Math.Log( temp ) - 161.1195681661
			: 288.1221695283 * Math.Pow( temp - 60.0, -0.0755148492 );
		var b = temp >= 66.0 ? 255.0 : temp <= 19.0 ? 0.0 : 138.5177312231 * Math.Log( temp - 10.0 ) - 305.0447927307;
		return new SBColor4( Math.Clamp( r / 255.0, 0.0, 1.0 ), Math.Clamp( g / 255.0, 0.0, 1.0 ), Math.Clamp( b / 255.0, 0.0, 1.0 ), a );
	}

	static SBColor4 SetHue( SBColor4 c, double degrees, bool relative )
	{
		var h = relative ? Hue( c ) + degrees : degrees;
		var v = Math.Max( c.R, Math.Max( c.G, c.B ) );
		return FromHsv( h, HsvSaturation( c ), v, c.A );
	}

	static SBColor4 ShiftHsl( SBColor4 c, double delta, bool saturation )
	{
		var h = Hue( c );
		var s = HslSaturation( c );
		var l = HslLightness( c );
		if ( saturation ) s = Math.Clamp( s + delta, 0.0, 1.0 );
		else l = Math.Clamp( l + delta, 0.0, 1.0 );
		return FromHsl( h, s, l, c.A );
	}

	static SBColor4 Shade( SBColor4 c, double amount )
	{
		if ( amount < 0 )
		{
			var k = 1.0 + amount;
			return new SBColor4( c.R * k, c.G * k, c.B * k, c.A );
		}
		return new SBColor4( c.R + (1.0 - c.R) * amount, c.G + (1.0 - c.G) * amount, c.B + (1.0 - c.B) * amount, c.A );
	}

	static SBColor4 MixRgb( SBColor4 a, SBColor4 b, double t ) =>
		new SBColor4( a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t, a.A + (b.A - a.A) * t );

	static double LerpHue( double h1, bool valid1, double h2, bool valid2, double t )
	{
		if ( !valid1 && !valid2 ) return 0.0;
		if ( !valid1 ) return h2;
		if ( !valid2 ) return h1;
		var diff = ((h2 - h1 + 540.0) % 360.0) - 180.0;
		return WrapHue( h1 + diff * t );
	}

	static SBColor4 MixHsv( SBColor4 a, SBColor4 b, double t )
	{
		var s1 = HsvSaturation( a ); var v1 = Math.Max( a.R, Math.Max( a.G, a.B ) );
		var s2 = HsvSaturation( b ); var v2 = Math.Max( b.R, Math.Max( b.G, b.B ) );
		var h = LerpHue( Hue( a ), s1 > 0 && v1 > 0, Hue( b ), s2 > 0 && v2 > 0, t );
		return FromHsv( h, s1 + (s2 - s1) * t, v1 + (v2 - v1) * t, a.A + (b.A - a.A) * t );
	}

	static SBColor4 MixHsl( SBColor4 a, SBColor4 b, double t )
	{
		var s1 = HslSaturation( a ); var l1 = HslLightness( a );
		var s2 = HslSaturation( b ); var l2 = HslLightness( b );
		var h = LerpHue( Hue( a ), s1 > 0 && l1 > 0 && l1 < 1, Hue( b ), s2 > 0 && l2 > 0 && l2 < 1, t );
		return FromHsl( h, s1 + (s2 - s1) * t, l1 + (l2 - l1) * t, a.A + (b.A - a.A) * t );
	}

	static SBColor4 Interpolate( SBColor4 a, SBColor4 b, double t, string space )
	{
		if ( space == "hsv" ) return MixHsv( a, b, t );
		if ( space == "hsl" ) return MixHsl( a, b, t );
		return MixRgb( a, b, t );
	}

	static SBColor4 Over( SBColor4 fg, SBColor4 bg )
	{
		var outA = fg.A + bg.A * (1.0 - fg.A);
		if ( outA <= 0.0 ) return new SBColor4( 0.0, 0.0, 0.0, 0.0 );
		var inv = bg.A * (1.0 - fg.A);
		return new SBColor4(
			(fg.R * fg.A + bg.R * inv) / outA,
			(fg.G * fg.A + bg.G * inv) / outA,
			(fg.B * fg.A + bg.B * inv) / outA,
			outA
		);
	}

	static double RedmeanDistance( SBColor4 a, SBColor4 b )
	{
		var r1 = a.R * 255.0; var g1 = a.G * 255.0; var b1 = a.B * 255.0;
		var r2 = b.R * 255.0; var g2 = b.G * 255.0; var b2 = b.B * 255.0;
		var rMean = 0.5 * (r1 + r2);
		var dr = r1 - r2; var dg = g1 - g2; var db = b1 - b2;
		var raw = Math.Sqrt( (2.0 + rMean / 256.0) * dr * dr + 4.0 * dg * dg + (2.0 + (255.0 - rMean) / 256.0) * db * db );
		return Math.Clamp( raw / MaxRedmeanDistance, 0.0, 1.0 );
	}

	static double Linearize( double channel ) => channel <= 0.04045 ? channel / 12.92 : Math.Pow( (channel + 0.055) / 1.055, 2.4 );

	static double Luminance( double r, double g, double b ) => 0.2126 * Linearize( r ) + 0.7152 * Linearize( g ) + 0.0722 * Linearize( b );

	static double Contrast( SBColor4 fg, SBColor4 bg )
	{
		var bgLum = Luminance( bg.R, bg.G, bg.B );
		var fgR = fg.R * fg.A + bg.R * (1.0 - fg.A);
		var fgG = fg.G * fg.A + bg.G * (1.0 - fg.A);
		var fgB = fg.B * fg.A + bg.B * (1.0 - fg.A);
		var fgLum = Luminance( fgR, fgG, fgB );
		var hi = Math.Max( fgLum, bgLum );
		var lo = Math.Min( fgLum, bgLum );
		return (hi + 0.05) / (lo + 0.05);
	}

	static SBColor4 EnsureContrast( SBColor4 fg, SBColor4 bg, double minimum )
	{
		if ( Contrast( fg, bg ) >= minimum ) return fg;
		var white = new SBColor4( 1.0, 1.0, 1.0, fg.A );
		var black = new SBColor4( 0.0, 0.0, 0.0, fg.A );
		var cWhite = Contrast( white, bg );
		var cBlack = Contrast( black, bg );
		if ( cWhite < minimum && cBlack < minimum ) return cWhite >= cBlack ? white : black;

		var h = Hue( fg );
		var s = HslSaturation( fg );
		var l = HslLightness( fg );
		SBColor4 upBest = null;
		var upDelta = 2.0;
		if ( cWhite >= minimum )
		{
			var lo = l;
			var hi = 1.0;
			upBest = white;
			for ( var i = 0; i < 24; i++ )
			{
				var mid = 0.5 * (lo + hi);
				var cand = Quantize( FromHsl( h, s, mid, fg.A ) );
				if ( Contrast( cand, bg ) >= minimum ) { upBest = cand; hi = mid; }
				else lo = mid;
			}
			upDelta = Math.Abs( HslLightness( upBest ) - l );
		}
		SBColor4 downBest = null;
		var downDelta = 2.0;
		if ( cBlack >= minimum )
		{
			var lo = 0.0;
			var hi = l;
			downBest = black;
			for ( var i = 0; i < 24; i++ )
			{
				var mid = 0.5 * (lo + hi);
				var cand = Quantize( FromHsl( h, s, mid, fg.A ) );
				if ( Contrast( cand, bg ) >= minimum ) { downBest = cand; lo = mid; }
				else hi = mid;
			}
			downDelta = Math.Abs( HslLightness( downBest ) - l );
		}
		if ( upBest is null ) return downBest;
		if ( downBest is null ) return upBest;
		return upDelta <= downDelta ? upBest : downBest;
	}

	static SBValue Named( List<SBValue> args )
	{
		var raw = args[0].Text;
		if ( raw.Length > 32 ) throw new Exception( "Color name exceeds 32 characters." );
		var key = raw.Trim().ToLowerInvariant();
		string resolved = null;
		switch ( key )
		{
			case "accent": resolved = "#79D9CC"; break;
			case "window": resolved = "#121316"; break;
			case "surface": resolved = "#191A1E"; break;
			case "well": resolved = "#22242A"; break;
			case "selected": resolved = "#303239"; break;
			case "text": resolved = "#F0F1F3"; break;
			case "muted": resolved = "#A9ADB6"; break;
			case "on_light": resolved = "#121316"; break;
			case "success": case "ok": resolved = "#4CC27E"; break;
			case "warning": case "warn": resolved = "#E0A84A"; break;
			case "danger": resolved = "#E0584A"; break;
			case "info": resolved = "#91C9FF"; break;
			case "permissions": resolved = "#C7B7EF"; break;
			case "config": resolved = "#92CBD8"; break;
			case "moderation": resolved = "#E4B67C"; break;
			case "black": resolved = "#000000"; break;
			case "white": resolved = "#FFFFFF"; break;
			case "red": resolved = "#FF3333"; break;
			case "green": resolved = "#00FF00"; break;
			case "blue": resolved = "#0000FF"; break;
			case "yellow": resolved = "#FFFF00"; break;
			case "cyan": resolved = "#00FFFF"; break;
			case "pink": resolved = "#FF5CFF"; break;
			case "orange": resolved = "#FF8800"; break;
			case "purple": resolved = "#9933FF"; break;
			case "gray": case "grey": resolved = "#888888"; break;
			case "gold": resolved = "#FFD046"; break;
			case "teal": resolved = "#26D7C5"; break;
			case "violet": resolved = "#B694FF"; break;
			case "magenta": resolved = "#FF00FF"; break;
			case "transparent": resolved = "#00000000"; break;
		}
		if ( resolved is not null ) return SBDataValue.Text( resolved );
		if ( args.Count < 2 || args[1].Text == "" ) return SBDataValue.Text( "" );
		return SBDataValue.Text( FormatHex( ParseHex( args[1] ) ) );
	}

	static List<SBColor4> TryParsePalette( string row )
	{
		var items = SBDatasets.Unpack( row, 9 );
		if ( items is null || items.Count == 0 ) return null;
		var colors = new List<SBColor4>( items.Count );
		for ( var i = 0; i < items.Count; i++ )
		{
			var parsed = TryParseHex( items[i] );
			if ( parsed is null ) return null;
			colors.Add( parsed );
		}
		return colors;
	}

	static List<SBColor4> ParsePalette( SBValue value )
	{
		if ( !SBChecker.Text( value.Kind ) ) throw new Exception( "Expected a packed palette string." );
		var colors = TryParsePalette( value.Text );
		if ( colors is null ) throw new Exception( "Expected a text.pack row of 1 to 32 valid hex colors." );
		return colors;
	}

	static SBValue PackRow( List<string> hexes )
	{
		var packed = SBDatasets.Pack( hexes );
		return new SBValue( "string", packed ) { PackedCount = hexes.Count };
	}

	static List<string> ThemeColors( string name )
	{
		switch ( name )
		{
			case "superuser": return new List<string> { "#121316", "#191A1E", "#22242A", "#303239", "#79D9CC", "#F0F1F3", "#A9ADB6" };
			case "status": return new List<string> { "#4CC27E", "#E0A84A", "#E0584A", "#91C9FF", "#A9ADB6" };
			case "classic": return new List<string> { "#000000", "#FF3333", "#00FF00", "#FFFF00", "#0000FF", "#00FFFF", "#FF5CFF", "#FFFFFF" };
			case "ranks": return new List<string> { "#C7B7EF", "#92CBD8", "#E4B67C", "#88B59B", "#B2BFCE" };
			case "hud": return new List<string> { "#4CC27E", "#E0A84A", "#E0584A", "#91C9FF", "#79D9CC", "#F0F1F3" };
		}
		throw new Exception( "Unknown palette theme." );
	}

	static List<string> Harmony( SBColor4 c, string scheme )
	{
		var h = Hue( c );
		var s = HslSaturation( c );
		var l = HslLightness( c );
		var a = c.A;
		switch ( scheme )
		{
			case "complementary": return new List<string> { FormatHex( c ), FormatHex( FromHsl( h + 180.0, s, l, a ) ) };
			case "analogous": return new List<string> { FormatHex( FromHsl( h - 30.0, s, l, a ) ), FormatHex( c ), FormatHex( FromHsl( h + 30.0, s, l, a ) ) };
			case "triadic": return new List<string> { FormatHex( c ), FormatHex( FromHsl( h + 120.0, s, l, a ) ), FormatHex( FromHsl( h + 240.0, s, l, a ) ) };
			case "split": return new List<string> { FormatHex( c ), FormatHex( FromHsl( h + 150.0, s, l, a ) ), FormatHex( FromHsl( h + 210.0, s, l, a ) ) };
			case "tetradic": return new List<string> { FormatHex( c ), FormatHex( FromHsl( h + 90.0, s, l, a ) ), FormatHex( FromHsl( h + 180.0, s, l, a ) ), FormatHex( FromHsl( h + 270.0, s, l, a ) ) };
			case "monochrome":
				return new List<string>
				{
					FormatHex( FromHsl( h, s, 0.18, a ) ),
					FormatHex( FromHsl( h, s, 0.34, a ) ),
					FormatHex( FromHsl( h, s, 0.50, a ) ),
					FormatHex( FromHsl( h, s, 0.68, a ) ),
					FormatHex( FromHsl( h, s, 0.84, a ) )
				};
		}
		throw new Exception( "Harmony scheme must be complementary, analogous, triadic, split, tetradic or monochrome." );
	}

	static List<string> SurfacePair( SBColor4 accent, bool dark )
	{
		var h = Hue( accent );
		var s = Math.Min( HslSaturation( accent ), 0.16 );
		var bg = Quantize( FromHsl( h, s, dark ? 0.08 : 0.97, 1.0 ) );
		var surface = Quantize( FromHsl( h, s, dark ? 0.12 : 0.93, 1.0 ) );
		var border = Quantize( FromHsl( h, s, dark ? 0.24 : 0.78, 1.0 ) );
		var opaqueAccent = new SBColor4( accent.R, accent.G, accent.B, 1.0 );
		var accentOut = EnsureContrast( opaqueAccent, surface, 4.5 );
		var text = ParseHexText( dark ? "#F0F1F3" : "#121316" );
		var muted = EnsureContrast( Quantize( FromHsl( h, s, dark ? 0.68 : 0.36, 1.0 ) ), surface, 4.5 );
		return new List<string>
		{
			FormatHex( bg ),
			FormatHex( surface ),
			FormatHex( border ),
			FormatHex( accentOut ),
			FormatHex( text ),
			FormatHex( muted )
		};
	}
}
