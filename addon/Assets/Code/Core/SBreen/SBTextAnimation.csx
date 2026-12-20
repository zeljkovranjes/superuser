/// <summary>Elapsed milliseconds, never a frame counter. Each effect starts at the left edge of its own span.</summary>
public static class SBTextAnimation
{
	// Deterministic, independent of frame rate and of the number of other labels on screen.
	static double Noise( double tick, int index )
	{
		var value = Math.Sin( tick * 12.9898 + index * 78.233 + 4.19 ) * 43758.5453;
		return value - Math.Floor( value );
	}

	static double Beat( double phase ) => 0.5 + 0.5 * Math.Sin( phase );

	public static void Apply( SBTextSpan span, List<SBTextGlyph> glyphs, bool first )
	{
		var name = span.Name;
		var t = span.Clock;
		var length = span.Count;
		var amp = span.Amp;
		var intensity = span.Intensity;
		var reverse = span.Reverse;
		var ink = span.Ink;
		var step = Math.Floor( t / 100 );
		var eye = 0;
		var amount = 0.0;
		var shift = 0.0;
		// Classic timings: github.com/zeljkovranjes/waw-color-tags. The scanner can sit just past
		// the final glyph at its turning point. Both four-character inserts pause at each end.
		if ( name == "cyln" ) eye = (int)Math.Floor( (Math.Cos( t * 0.004 ) + 1.0) * 0.5 * length );
		else if ( name == "move" ) eye = (int)Math.Floor( (1.0 - Math.Abs( Math.Sin( t * 0.004 ) )) * Math.Max( 0, span.Field - length ) );
		else if ( span.Insert )
		{
			var phase = (int)(Math.Floor( t / 75 ) % 8);
			eye = phase < 4 ? phase : 7 - phase;
		}
		else if ( name == "typewriter" ) eye = span.Speed == 0 ? length : (int)(Math.Floor( t / 120 ) % (length + 8));
		else if ( name == "shake" ) { amount = amp * (2 * Noise( t, 0 ) - 1); shift = amp * (2 * Noise( t, 1 ) - 1); }
		else if ( name == "pulse" ) amount = Beat( t * 0.006 ) * intensity;
		else if ( name == "breathe" ) amount = Beat( t * 0.002 );
		else if ( name == "neon" ) amount = Beat( t * 0.005 ) * intensity;
		else if ( name == "flicker" ) amount = Noise( t, 0 ) < 0.23 ? intensity : 0;
		else if ( name == "shimmer" || name == "ice" ) shift = (t % 1800) / 1800.0 * (length + 4) - 2;

		for ( int index = 0; index < length; index++ )
		{
			var glyph = glyphs[span.Start + index];
			if ( !first && !glyph.Animated ) continue;
			var i = reverse ? length - index - 1 : index;
			switch ( name )
			{
				case "rain":
					var phase = (int)(step % 5);
					glyph.Paint( SBTextEffects.Code( 1 + (index + (reverse ? phase : 5 - phase)) % 5 ) );
					break;
				case "cycl":
					var incoming = (int)(Math.Floor( step / length ) % 5);
					glyph.Paint( SBTextEffects.Code( 1 + (i < step % length ? incoming : (incoming + 4) % 5) ) );
					break;
				case "cyln": glyph.Paint( i == eye ? ink : SuperuserPrefixColor.White ); break;
				case "move": glyph.Offset = eye; break;
				case "dots": glyph.Text = i == eye ? "o" : "."; break;
				case "stars": glyph.Text = i == eye ? "+" : "-"; break;
				case "gradient":
				case "scroll":
					if ( span.Native is not null ) { glyph.Ink = span.Ramp.Sample( 0.5, t ); glyph.Gradient = span.Native; }
					else glyph.Paint( span.Ramp.Sample( index / (double)(length - 1), t ) );
					break;
				case "rainbow": glyph.Paint( SuperuserPrefixColor.FromHsv( i * 30 - t * 0.2, intensity, 1.0 ) ); break;
				case "shimmer":
				case "ice":
					var light = Math.Max( 0.0, 1.0 - Math.Abs( i - shift ) / 1.8 ) * intensity;
					if ( name == "ice" ) glyph.Paint( SuperuserPrefixColor.Mix( ink, span.Highlight, light ) );
					else
					{
						if ( light > 0 ) glyph.Paint( SuperuserPrefixColor.Mix( glyph.Ink, ink, light ) );
						glyph.Opacity *= 1.0 - 0.25 * (intensity - light);
					}
					break;
				case "sparkle":
					var flash = Math.Pow( Beat( t * 0.009 + i * 4.17 ), 14.0 ) * intensity;
					glyph.Paint( SuperuserPrefixColor.Mix( glyph.Ink, ink, flash ) );
					glyph.Opacity *= 1.0 - 0.22 * (intensity - flash);
					break;
				case "fire":
					var heat = 0.65 * Beat( t * 0.013 + i * 1.81 ) + 0.35 * Noise( Math.Floor( t / 80 ), i );
					glyph.Paint( SuperuserPrefixColor.Mix( ink, span.Highlight, heat ) );
					glyph.Y -= amp * heat;
					break;
				case "matrix":
					var tail = (int)((step + length + 4 - i) % (length + 4));
					glyph.Paint( tail == 0 ? SuperuserPrefixColor.White : ink );
					if ( tail == 1 || tail == 2 ) glyph.Text = Noise( step, i ) > 0.5 ? "1" : "0";
					glyph.Opacity *= tail > 3 ? 0.65 : 1.0;
					break;
				case "neon":
					glyph.Paint( SuperuserPrefixColor.Mix( ink, span.Highlight, 0.45 + 0.45 * amount ) );
					glyph.Opacity *= 1.0 - 0.22 * (intensity - amount);
					break;
				case "shadow":
				case "outline":
				case "glow": break;
				default:
					if ( ink >= 0 ) glyph.Paint( ink );
					if ( name == "wave" ) glyph.Y += amp * Math.Sin( t * 0.006 - i * 0.78 );
					else if ( name == "bounce" ) glyph.Y -= amp * Math.Abs( Math.Sin( t * 0.005 - i * 0.36 ) );
					else if ( name == "shake" ) { glyph.X += amount; glyph.Y += shift; }
					else if ( name == "jitter" ) { glyph.X += amp * (2 * Noise( t, 2 * i ) - 1); glyph.Y += amp * (2 * Noise( t, 2 * i + 1 ) - 1); }
					else if ( name == "glitch" && Noise( t, i ) < 0.3 * intensity )
					{
						var right = Noise( t, i + 11 ) < 0.5;
						glyph.X += right ? amp : -amp;
						glyph.Paint( SBTextEffects.Code( right ? 5 : 6 ) );
					}
					else if ( name == "pulse" )
					{
						if ( glyph.Gradient is null ) glyph.Paint( SuperuserPrefixColor.Mix( glyph.Ink, span.Highlight, amount * 0.6 ) );
						glyph.Opacity *= 1.0 - (intensity - amount) * 0.6;
					}
					else if ( name == "fade" ) glyph.Opacity *= 1.0 - intensity * Beat( t * 0.004 - i * 0.48 );
					else if ( name == "flicker" ) glyph.Opacity *= 1.0 - amount;
					else if ( name == "breathe" ) { glyph.Y -= amount * amp; glyph.Opacity *= 1.0 - intensity * (1.0 - amount); }
					else if ( name == "typewriter" && i >= eye ) glyph.Opacity = 0;
					break;
			}
		}
	}
}
