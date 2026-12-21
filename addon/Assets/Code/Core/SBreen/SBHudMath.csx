/// <summary>Stateless HUD pixel layout, scale/fit, scrollbars and shared validation helpers.</summary>
public static class SBHudMath
{
	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( name.StartsWith( "rect." ) ) return SBHudMathRect.Call( name, args );
		if ( name.StartsWith( "grid." ) ) return SBHudMathGrid.Call( name, args );
		switch ( name )
		{
			case "hudmath.screen_scale":
				var baseW = args.Count > 2 ? Positive( args, 2 ) : 640.0;
				return Number( Read( args, 0 ) * (Positive( args, 1 ) / baseW) );
			case "hudmath.scale":
				return Scale( args );
			case "hudmath.snap_pixel":
				var val = Read( args, 0 );
				var uiScale = args.Count > 1 ? Positive( args, 1 ) : 1.0;
				var scaled = Checked( val * uiScale );
				var mag = Math.Abs( scaled );
				var fl = Math.Floor( mag );
				var rounded = mag - fl >= 0.5 ? fl + 1.0 : fl;
				return Number( (scaled < 0 ? -rounded : rounded) / uiScale );
			case "hudmath.aspect_size":
				var known = Nonnegative( args, 0 );
				var aw = Positive( args, 1 );
				var ah = Positive( args, 2 );
				var target = args.Count > 3 ? Code( args, 3 ) : "width";
				if ( target == "width" ) return Number( known * aw / ah );
				if ( target == "height" ) return Number( known * ah / aw );
				throw new Exception( "Aspect target must be width or height." );
			case "hudmath.safe_zone":
				var sw = Nonnegative( args, 0 );
				var sh = Nonnegative( args, 1 );
				var overscan = Read( args, 2 );
				if ( overscan < 0 || overscan > 0.45 ) throw new Exception( "Overscan fraction must be from 0 to 0.45." );
				var mx = sw * overscan;
				var my = sh * overscan;
				return SBDataValue.Text( SBHudMathRect.Format( mx, my, Math.Max( 0.0, sw - 2.0 * mx ), Math.Max( 0.0, sh - 2.0 * my ) ) );
			case "hudmath.clamp_axis":
				return Number( ClampAxis( Read( args, 0 ), Nonnegative( args, 1 ), Read( args, 2 ), Nonnegative( args, 3 ) ) );
			case "hudmath.flip_axis":
				return Number( FlipAxis( args ) );
			case "hudmath.scroll_clamp":
				var scroll = Read( args, 0 );
				var viewport = Nonnegative( args, 1 );
				var content = Nonnegative( args, 2 );
				return Number( Math.Clamp( scroll, 0.0, Math.Max( 0.0, content - viewport ) ) );
			case "hudmath.scroll_thumb_size":
				return Number( ThumbSize( Nonnegative( args, 0 ), Nonnegative( args, 1 ), Nonnegative( args, 2 ), args.Count > 3 ? Nonnegative( args, 3 ) : 12.0 ) );
			case "hudmath.scroll_thumb_pos":
				return Number( ThumbPos( Read( args, 0 ), Nonnegative( args, 1 ), Nonnegative( args, 2 ), Nonnegative( args, 3 ), Nonnegative( args, 4 ) ) );
			case "hudmath.scroll_into_view":
				return Number( ScrollIntoView( Read( args, 0 ), Nonnegative( args, 1 ), Read( args, 2 ), Nonnegative( args, 3 ), args.Count > 4 ? Nonnegative( args, 4 ) : 0.0 ) );
		}
		throw new Exception( "Unknown hudmath operation." );
	}

	static SBValue Scale( List<SBValue> args )
	{
		var size = Read( args, 0 );
		var sx = Positive( args, 1 ) / Positive( args, 3 );
		var sy = Positive( args, 2 ) / Positive( args, 4 );
		var mode = args.Count > 5 ? Code( args, 5 ) : "fit";
		double factor;
		if ( mode == "fit" ) factor = Math.Min( sx, sy );
		else if ( mode == "cover" ) factor = Math.Max( sx, sy );
		else if ( mode == "width" ) factor = sx;
		else if ( mode == "height" ) factor = sy;
		else throw new Exception( "Scale mode must be fit, cover, width or height." );
		return Number( size * factor );
	}

	public static double ClampAxis( double pos, double size, double viewStart, double viewSize )
	{
		if ( size >= viewSize ) return viewStart;
		return Math.Clamp( pos, viewStart, viewStart + viewSize - size );
	}

	static double FlipAxis( List<SBValue> args )
	{
		var anchor = Read( args, 0 );
		var size = Nonnegative( args, 1 );
		var gap = Nonnegative( args, 2 );
		var viewStart = Read( args, 3 );
		var viewSize = Nonnegative( args, 4 );
		var preferAfter = args.Count > 5 ? Bool( args, 5 ) : true;
		var viewEnd = Checked( viewStart + viewSize );
		var after = Checked( anchor + gap );
		var before = Checked( anchor - gap - size );
		var afterFit = after >= viewStart && after + size <= viewEnd;
		var beforeFit = before >= viewStart && before + size <= viewEnd;
		double pos;
		if ( preferAfter )
		{
			if ( afterFit ) pos = after;
			else if ( beforeFit ) pos = before;
			else
			{
				var overAfter = Math.Max( 0.0, viewStart - after ) + Math.Max( 0.0, after + size - viewEnd );
				var overBefore = Math.Max( 0.0, viewStart - before ) + Math.Max( 0.0, before + size - viewEnd );
				pos = overAfter <= overBefore ? after : before;
			}
		}
		else
		{
			if ( beforeFit ) pos = before;
			else if ( afterFit ) pos = after;
			else
			{
				var overAfter = Math.Max( 0.0, viewStart - after ) + Math.Max( 0.0, after + size - viewEnd );
				var overBefore = Math.Max( 0.0, viewStart - before ) + Math.Max( 0.0, before + size - viewEnd );
				pos = overBefore <= overAfter ? before : after;
			}
		}
		return ClampAxis( pos, size, viewStart, viewSize );
	}

	static double ThumbSize( double viewport, double content, double track, double minThumb )
	{
		if ( track == 0 ) return 0;
		if ( content <= 0 || viewport >= content ) return track;
		var floor = Math.Min( minThumb, track );
		return Math.Clamp( track * (viewport / content), floor, track );
	}

	static double ThumbPos( double scroll, double viewport, double content, double track, double thumbSize )
	{
		var maxScroll = Math.Max( 0.0, content - viewport );
		if ( maxScroll <= 0 || thumbSize >= track ) return 0;
		var clamped = Math.Clamp( scroll, 0.0, maxScroll );
		return (track - thumbSize) * (clamped / maxScroll);
	}

	static double ScrollIntoView( double scroll, double viewport, double itemPos, double itemSize, double padding )
	{
		var top = Checked( itemPos - padding );
		var bottom = Checked( itemPos + itemSize + padding );
		if ( top < scroll ) return top;
		if ( bottom > scroll + viewport ) return Math.Min( top, bottom - viewport );
		return scroll;
	}

	public static double Checked( double value )
	{
		if ( !double.IsFinite( value ) || Math.Abs( value ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "HUD layout value out of range." );
		return value;
	}

	public static SBValue Number( double value ) => SBDataValue.Number( Checked( value ) );

	public static double Read( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( !SBChecker.Number( v.Kind ) || !SuperuserArgumentParser.IsNumber( v.Text ) || v.Kind == "int" && !SuperuserArgumentParser.IsInteger( v.Text ) )
			throw new Exception( "Expected a number." );
		return Checked( SuperuserArgumentParser.ReadNumber( v.Text ) );
	}

	public static double Nonnegative( List<SBValue> args, int index )
	{
		var n = Read( args, index );
		if ( n < 0 ) throw new Exception( "Expected a nonnegative number." );
		return n;
	}

	public static double Positive( List<SBValue> args, int index )
	{
		var n = Read( args, index );
		if ( n <= 0 ) throw new Exception( "Expected a positive number." );
		return n;
	}

	public static double Fraction( List<SBValue> args, int index )
	{
		var n = Read( args, index );
		if ( n < 0 || n > 1 ) throw new Exception( "Expected a fraction from 0 to 1." );
		return n;
	}

	public static long Whole( List<SBValue> args, int index, long min, long max )
	{
		var v = args[index];
		if ( v.Kind != "int" || v.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( v.Text ) ) throw new Exception( "Expected an integer." );
		var n = SuperuserArgumentParser.ReadInteger( v.Text );
		if ( n < min || n > max ) throw new Exception( "Integer argument out of range." );
		return n;
	}

	public static bool Bool( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( v.Kind != "bool" || (v.Text != "true" && v.Text != "false") ) throw new Exception( "Expected a boolean." );
		return v.Text == "true";
	}

	public static string Code( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( !SBChecker.Text( v.Kind ) || v.Text.Length > 24 ) throw new Exception( "Expected a short option name." );
		return v.Text;
	}
}
