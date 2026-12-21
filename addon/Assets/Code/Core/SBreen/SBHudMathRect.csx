/// <summary>Canonical x,y,w,h pixel rectangle value and pure rect/column layout operations.</summary>
public sealed class SBHudRect
{
	public readonly double X;
	public readonly double Y;
	public readonly double W;
	public readonly double H;
	public double Right => X + W;
	public double Bottom => Y + H;
	public double Cx => X + W * 0.5;
	public double Cy => Y + H * 0.5;

	public SBHudRect( double x, double y, double w, double h )
	{
		X = x;
		Y = y;
		W = w;
		H = h;
	}

	public bool Contains( double px, double py ) => W > 0 && H > 0 && px >= X && px < X + W && py >= Y && py < Y + H;
	public string Text() => SBHudMathRect.Format( X, Y, W, H );
	public SBValue Value() => SBDataValue.Text( Text() );
}

public static class SBHudMathRect
{
	public static string Format( double x, double y, double w, double h )
	{
		if ( w < 0 || h < 0 ) throw new Exception( "Rect width and height must be nonnegative." );
		return SuperuserArgumentParser.Format( SBHudMath.Checked( x ) ) + ","
			+ SuperuserArgumentParser.Format( SBHudMath.Checked( y ) ) + ","
			+ SuperuserArgumentParser.Format( SBHudMath.Checked( w ) ) + ","
			+ SuperuserArgumentParser.Format( SBHudMath.Checked( h ) );
	}

	public static SBHudRect TryParse( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > 160 ) return null;
		var c1 = text.IndexOf( ',' );
		if ( c1 <= 0 ) return null;
		var c2 = text.IndexOf( ',', c1 + 1 );
		if ( c2 <= c1 + 1 ) return null;
		var c3 = text.IndexOf( ',', c2 + 1 );
		if ( c3 <= c2 + 1 || c3 + 1 >= text.Length || text.IndexOf( ',', c3 + 1 ) >= 0 ) return null;
		var s0 = text.Substring( 0, c1 );
		var s1 = text.Substring( c1 + 1, c2 - c1 - 1 );
		var s2 = text.Substring( c2 + 1, c3 - c2 - 1 );
		var s3 = text.Substring( c3 + 1 );
		if ( !SuperuserArgumentParser.IsNumber( s0 ) || !SuperuserArgumentParser.IsNumber( s1 )
			|| !SuperuserArgumentParser.IsNumber( s2 ) || !SuperuserArgumentParser.IsNumber( s3 ) ) return null;
		var x = SuperuserArgumentParser.ReadNumber( s0 );
		var y = SuperuserArgumentParser.ReadNumber( s1 );
		var w = SuperuserArgumentParser.ReadNumber( s2 );
		var h = SuperuserArgumentParser.ReadNumber( s3 );
		var max = SuperuserArgumentParser.MaximumMagnitude;
		if ( !double.IsFinite( x ) || !double.IsFinite( y ) || !double.IsFinite( w ) || !double.IsFinite( h )
			|| Math.Abs( x ) > max || Math.Abs( y ) > max || w < 0 || w > max || h < 0 || h > max ) return null;
		return new SBHudRect( x, y, w, h );
	}

	public static SBHudRect Read( List<SBValue> args, int index )
	{
		var v = args[index];
		if ( !SBChecker.Text( v.Kind ) ) throw new Exception( "Expected a rect string." );
		var r = TryParse( v.Text );
		if ( r is null ) throw new Exception( "Expected a valid x,y,w,h rect string." );
		return r;
	}

	static double AnchorX( string anchor )
	{
		if ( anchor == "top_left" || anchor == "center_left" || anchor == "bottom_left" ) return 0.0;
		if ( anchor == "top_center" || anchor == "center" || anchor == "bottom_center" ) return 0.5;
		if ( anchor == "top_right" || anchor == "center_right" || anchor == "bottom_right" ) return 1.0;
		throw new Exception( "Unknown rect anchor: " + anchor );
	}

	static double AnchorY( string anchor )
	{
		if ( anchor == "top_left" || anchor == "top_center" || anchor == "top_right" ) return 0.0;
		if ( anchor == "center_left" || anchor == "center" || anchor == "center_right" ) return 0.5;
		if ( anchor == "bottom_left" || anchor == "bottom_center" || anchor == "bottom_right" ) return 1.0;
		throw new Exception( "Unknown rect anchor: " + anchor );
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		if ( name == "rect.valid" ) return SBDataValue.Bool( SBChecker.Text( args[0].Kind ) && TryParse( args[0].Text ) is not null );
		if ( name == "rect.make" ) return SBDataValue.Text( Format( SBHudMath.Read( args, 0 ), SBHudMath.Read( args, 1 ), SBHudMath.Nonnegative( args, 2 ), SBHudMath.Nonnegative( args, 3 ) ) );
		if ( name == "rect.fit" ) return Fit( args );
		if ( name == "rect.hit_index" ) return HitIndex( args );
		var r = Read( args, 0 );
		switch ( name )
		{
			case "rect.field": return Field( r, SBHudMath.Code( args, 1 ) );
			case "rect.translate": return SBDataValue.Text( Format( r.X + SBHudMath.Read( args, 1 ), r.Y + SBHudMath.Read( args, 2 ), r.W, r.H ) );
			case "rect.inset": return Inset( r, args );
			case "rect.resize_anchor":
				var nw = SBHudMath.Nonnegative( args, 1 );
				var nh = SBHudMath.Nonnegative( args, 2 );
				var ra = args.Count > 3 ? SBHudMath.Code( args, 3 ) : "top_left";
				var rax = AnchorX( ra );
				var ray = AnchorY( ra );
				return SBDataValue.Text( Format( r.X + rax * (r.W - nw), r.Y + ray * (r.H - nh), nw, nh ) );
			case "rect.anchor":
				var aw = SBHudMath.Nonnegative( args, 1 );
				var ah = SBHudMath.Nonnegative( args, 2 );
				var anc = SBHudMath.Code( args, 3 );
				var ax = AnchorX( anc );
				var ay = AnchorY( anc );
				var mx = args.Count > 4 ? SBHudMath.Read( args, 4 ) : 0.0;
				var my = args.Count > 5 ? SBHudMath.Read( args, 5 ) : 0.0;
				var offX = ax == 0.0 ? mx : ax == 1.0 ? -mx : 0.0;
				var offY = ay == 0.0 ? my : ay == 1.0 ? -my : 0.0;
				return SBDataValue.Text( Format( r.X + ax * (r.W - aw) + offX, r.Y + ay * (r.H - ah) + offY, aw, ah ) );
			case "rect.align_outside": return AlignOutside( r, args );
			case "rect.subrect":
				return SBDataValue.Text( Format( r.X + SBHudMath.Read( args, 1 ) * r.W, r.Y + SBHudMath.Read( args, 2 ) * r.H, SBHudMath.Nonnegative( args, 3 ) * r.W, SBHudMath.Nonnegative( args, 4 ) * r.H ) );
			case "rect.clip":
				var cb = Read( args, 1 );
				var cx0 = Math.Max( r.X, cb.X );
				var cy0 = Math.Max( r.Y, cb.Y );
				var cx1 = Math.Min( r.Right, cb.Right );
				var cy1 = Math.Min( r.Bottom, cb.Bottom );
				if ( cx1 <= cx0 || cy1 <= cy0 ) return SBDataValue.Text( "0,0,0,0" );
				return SBDataValue.Text( Format( cx0, cy0, cx1 - cx0, cy1 - cy0 ) );
			case "rect.clamp":
				var kb = Read( args, 1 );
				return SBDataValue.Text( Format( SBHudMath.ClampAxis( r.X, r.W, kb.X, kb.W ), SBHudMath.ClampAxis( r.Y, r.H, kb.Y, kb.H ), r.W, r.H ) );
			case "rect.union":
				var ub = Read( args, 1 );
				var ux0 = Math.Min( r.X, ub.X );
				var uy0 = Math.Min( r.Y, ub.Y );
				return SBDataValue.Text( Format( ux0, uy0, Math.Max( r.Right, ub.Right ) - ux0, Math.Max( r.Bottom, ub.Bottom ) - uy0 ) );
			case "rect.intersects":
				var ib = Read( args, 1 );
				return SBDataValue.Bool( r.X < ib.Right && r.Right > ib.X && r.Y < ib.Bottom && r.Bottom > ib.Y );
			case "rect.inside":
				var outer = Read( args, 1 );
				return SBDataValue.Bool( r.X >= outer.X && r.Right <= outer.Right && r.Y >= outer.Y && r.Bottom <= outer.Bottom );
			case "rect.contains":
				return SBDataValue.Bool( r.Contains( SBHudMath.Read( args, 1 ), SBHudMath.Read( args, 2 ) ) );
			case "rect.distance":
				var px = SBHudMath.Read( args, 1 );
				var py = SBHudMath.Read( args, 2 );
				var dx = px < r.X ? r.X - px : px > r.Right ? px - r.Right : 0.0;
				var dy = py < r.Y ? r.Y - py : py > r.Bottom ? py - r.Bottom : 0.0;
				return SBHudMath.Number( Math.Sqrt( dx * dx + dy * dy ) );
			case "rect.edge_hit":
				return EdgeHit( r, SBHudMath.Read( args, 1 ), SBHudMath.Read( args, 2 ), SBHudMath.Positive( args, 3 ) );
			case "rect.local_fraction":
				return LocalFraction( r, args );
			case "rect.split": return Split( r, args );
			case "rect.distribute": return Distribute( r, args );
			case "rect.columns": return Tracks( r, args, true );
			case "rect.rows": return Tracks( r, args, false );
		}
		throw new Exception( "Unknown rect operation." );
	}

	static SBValue Field( SBHudRect r, string name )
	{
		switch ( name )
		{
			case "x": case "left": return SBHudMath.Number( r.X );
			case "y": case "top": return SBHudMath.Number( r.Y );
			case "w": return SBHudMath.Number( r.W );
			case "h": return SBHudMath.Number( r.H );
			case "right": return SBHudMath.Number( r.Right );
			case "bottom": return SBHudMath.Number( r.Bottom );
			case "cx": return SBHudMath.Number( r.Cx );
			case "cy": return SBHudMath.Number( r.Cy );
			case "area": return SBHudMath.Number( r.W * r.H );
			case "perimeter": return SBHudMath.Number( 2.0 * (r.W + r.H) );
			case "aspect":
				if ( r.H <= 0 ) throw new Exception( "Aspect ratio requires positive rect height." );
				return SBHudMath.Number( r.W / r.H );
		}
		throw new Exception( "Unknown rect field: " + name );
	}

	static SBValue Inset( SBHudRect r, List<SBValue> args )
	{
		var left = SBHudMath.Read( args, 1 );
		var top = args.Count > 2 ? SBHudMath.Read( args, 2 ) : left;
		var right = args.Count > 3 ? SBHudMath.Read( args, 3 ) : left;
		var bottom = args.Count > 4 ? SBHudMath.Read( args, 4 ) : top;
		var nw = r.W - left - right;
		var nh = r.H - top - bottom;
		var nx = nw >= 0 ? r.X + left : r.X + (left >= 0 && right >= 0 ? (left + right > 0 ? r.W * (left / (left + right)) : 0.0) : Math.Clamp( left, 0.0, r.W ));
		var ny = nh >= 0 ? r.Y + top : r.Y + (top >= 0 && bottom >= 0 ? (top + bottom > 0 ? r.H * (top / (top + bottom)) : 0.0) : Math.Clamp( top, 0.0, r.H ));
		return SBDataValue.Text( Format( nx, ny, Math.Max( 0.0, nw ), Math.Max( 0.0, nh ) ) );
	}

	static SBValue AlignOutside( SBHudRect t, List<SBValue> args )
	{
		var w = SBHudMath.Nonnegative( args, 1 );
		var h = SBHudMath.Nonnegative( args, 2 );
		var side = SBHudMath.Code( args, 3 );
		var gap = args.Count > 4 ? SBHudMath.Read( args, 4 ) : 0.0;
		var align = args.Count > 5 ? SBHudMath.Fraction( args, 5 ) : 0.5;
		if ( side == "top" ) return SBDataValue.Text( Format( t.X + align * (t.W - w), t.Y - gap - h, w, h ) );
		if ( side == "bottom" ) return SBDataValue.Text( Format( t.X + align * (t.W - w), t.Bottom + gap, w, h ) );
		if ( side == "left" ) return SBDataValue.Text( Format( t.X - gap - w, t.Y + align * (t.H - h), w, h ) );
		if ( side == "right" ) return SBDataValue.Text( Format( t.Right + gap, t.Y + align * (t.H - h), w, h ) );
		throw new Exception( "Side must be top, bottom, left or right." );
	}

	static SBValue Fit( List<SBValue> args )
	{
		var cw = SBHudMath.Positive( args, 0 );
		var ch = SBHudMath.Positive( args, 1 );
		var c = Read( args, 2 );
		var mode = args.Count > 3 ? SBHudMath.Code( args, 3 ) : "contain";
		var anc = args.Count > 4 ? SBHudMath.Code( args, 4 ) : "center";
		var ax = AnchorX( anc );
		var ay = AnchorY( anc );
		if ( mode == "stretch" ) return c.Value();
		if ( c.W == 0 || c.H == 0 ) return SBDataValue.Text( Format( c.X, c.Y, 0.0, 0.0 ) );
		var sx = c.W / cw;
		var sy = c.H / ch;
		double s;
		if ( mode == "contain" ) s = Math.Min( sx, sy );
		else if ( mode == "cover" ) s = Math.Max( sx, sy );
		else if ( mode == "scale_down" ) s = Math.Min( 1.0, Math.Min( sx, sy ) );
		else throw new Exception( "Fit mode must be contain, cover, stretch or scale_down." );
		var fw = cw * s;
		var fh = ch * s;
		return SBDataValue.Text( Format( c.X + ax * (c.W - fw), c.Y + ay * (c.H - fh), fw, fh ) );
	}

	static SBValue EdgeHit( SBHudRect r, double px, double py, double border )
	{
		if ( !r.Contains( px, py ) ) return SBDataValue.Text( "" );
		var bx = Math.Min( border, r.W * 0.5 );
		var by = Math.Min( border, r.H * 0.5 );
		var h = px < r.X + bx ? 0 : px >= r.Right - bx ? 2 : 1;
		var v = py < r.Y + by ? 0 : py >= r.Bottom - by ? 2 : 1;
		if ( v == 0 ) return SBDataValue.Text( h == 0 ? "top_left" : h == 2 ? "top_right" : "top" );
		if ( v == 2 ) return SBDataValue.Text( h == 0 ? "bottom_left" : h == 2 ? "bottom_right" : "bottom" );
		return SBDataValue.Text( h == 0 ? "left" : h == 2 ? "right" : "inside" );
	}

	static SBValue LocalFraction( SBHudRect r, List<SBValue> args )
	{
		var px = SBHudMath.Read( args, 1 );
		var py = SBHudMath.Read( args, 2 );
		var axis = SBHudMath.Code( args, 3 );
		var clamp = args.Count > 4 ? SBHudMath.Bool( args, 4 ) : true;
		double t;
		if ( axis == "x" )
		{
			if ( r.W <= 0 ) throw new Exception( "Horizontal fraction requires positive rect width." );
			t = (px - r.X) / r.W;
		}
		else if ( axis == "y" )
		{
			if ( r.H <= 0 ) throw new Exception( "Vertical fraction requires positive rect height." );
			t = (py - r.Y) / r.H;
		}
		else throw new Exception( "Axis must be x or y." );
		return SBHudMath.Number( clamp ? Math.Clamp( t, 0.0, 1.0 ) : t );
	}

	static SBValue Split( SBHudRect r, List<SBValue> args )
	{
		var side = SBHudMath.Code( args, 1 );
		var size = SBHudMath.Nonnegative( args, 2 );
		var gap = args.Count > 3 ? SBHudMath.Nonnegative( args, 3 ) : 0.0;
		var list = new List<string>( 2 );
		if ( side == "left" || side == "right" )
		{
			var take = Math.Min( size, r.W );
			var used = Math.Min( r.W, take + gap );
			var remW = Math.Max( 0.0, r.W - used );
			if ( side == "left" )
			{
				list.Add( Format( r.X, r.Y, take, r.H ) );
				list.Add( Format( r.X + used, r.Y, remW, r.H ) );
			}
			else
			{
				list.Add( Format( r.Right - take, r.Y, take, r.H ) );
				list.Add( Format( r.X, r.Y, remW, r.H ) );
			}
		}
		else if ( side == "top" || side == "bottom" )
		{
			var take = Math.Min( size, r.H );
			var used = Math.Min( r.H, take + gap );
			var remH = Math.Max( 0.0, r.H - used );
			if ( side == "top" )
			{
				list.Add( Format( r.X, r.Y, r.W, take ) );
				list.Add( Format( r.X, r.Y + used, r.W, remH ) );
			}
			else
			{
				list.Add( Format( r.X, r.Bottom - take, r.W, take ) );
				list.Add( Format( r.X, r.Y, r.W, remH ) );
			}
		}
		else throw new Exception( "Side must be left, right, top or bottom." );
		return SBDataValue.Text( SBDatasets.Pack( list ) );
	}

	static SBValue Distribute( SBHudRect r, List<SBValue> args )
	{
		var count = (int)SBHudMath.Whole( args, 1, 1, SBVm.MaximumItems );
		var axis = SBHudMath.Code( args, 2 );
		var gap = args.Count > 3 ? SBHudMath.Nonnegative( args, 3 ) : 0.0;
		if ( axis != "x" && axis != "y" ) throw new Exception( "Axis must be x or y." );
		var horizontal = axis == "x";
		var total = horizontal ? r.W : r.H;
		var effGap = count > 1 ? Math.Min( gap, total / (count - 1) ) : 0.0;
		var item = Math.Max( 0.0, (total - effGap * (count - 1)) / count );
		var rects = new List<string>( count );
		var pos = horizontal ? r.X : r.Y;
		for ( var i = 0; i < count; i++ )
		{
			rects.Add( horizontal ? Format( pos, r.Y, item, r.H ) : Format( r.X, pos, r.W, item ) );
			pos += item + effGap;
		}
		return SBDataValue.Text( SBDatasets.Pack( rects ) );
	}

	static SBValue Tracks( SBHudRect r, List<SBValue> args, bool horizontal )
	{
		var spec = args[1].Text;
		if ( spec.Length == 0 || spec.Length > 512 ) throw new Exception( "Expected 1 to 32 comma-separated track sizes." );
		var gap = args.Count > 2 ? SBHudMath.Nonnegative( args, 2 ) : 0.0;
		var kinds = new List<int>();
		var values = new List<double>();
		var start = 0;
		while ( start <= spec.Length )
		{
			var comma = spec.IndexOf( ',', start );
			var end = comma < 0 ? spec.Length : comma;
			var token = spec.Substring( start, end - start ).Trim();
			if ( token.Length == 0 ) throw new Exception( "Empty track size." );
			if ( kinds.Count >= SBVm.MaximumItems ) throw new Exception( "At most 32 tracks are allowed." );
			if ( token.EndsWith( "fr" ) )
			{
				var num = token.Substring( 0, token.Length - 2 );
				if ( !SuperuserArgumentParser.IsNumber( num ) ) throw new Exception( "Invalid fr track: " + token );
				var w = SBHudMath.Checked( SuperuserArgumentParser.ReadNumber( num ) );
				if ( w <= 0 ) throw new Exception( "Flex track weight must be positive." );
				kinds.Add( 2 );
				values.Add( w );
			}
			else if ( token.EndsWith( "%" ) )
			{
				var num = token.Substring( 0, token.Length - 1 );
				if ( !SuperuserArgumentParser.IsNumber( num ) ) throw new Exception( "Invalid percentage track: " + token );
				var pct = SBHudMath.Checked( SuperuserArgumentParser.ReadNumber( num ) );
				if ( pct < 0 || pct > 100 ) throw new Exception( "Percentage track must be from 0% to 100%." );
				kinds.Add( 1 );
				values.Add( pct );
			}
			else
			{
				if ( !SuperuserArgumentParser.IsNumber( token ) ) throw new Exception( "Invalid pixel track: " + token );
				var px = SBHudMath.Checked( SuperuserArgumentParser.ReadNumber( token ) );
				if ( px < 0 ) throw new Exception( "Pixel track must be nonnegative." );
				kinds.Add( 0 );
				values.Add( px );
			}
			if ( comma < 0 ) break;
			start = comma + 1;
		}
		var count = kinds.Count;
		var total = horizontal ? r.W : r.H;
		var effGap = count > 1 ? Math.Min( gap, total / (count - 1) ) : 0.0;
		var avail = Math.Max( 0.0, total - effGap * (count - 1) );
		var fixedSum = 0.0;
		var frSum = 0.0;
		var resolved = new double[count];
		for ( var i = 0; i < count; i++ )
		{
			if ( kinds[i] == 0 ) { resolved[i] = values[i]; fixedSum += values[i]; }
			else if ( kinds[i] == 1 ) { resolved[i] = avail * (values[i] / 100.0); fixedSum += resolved[i]; }
			else frSum += values[i];
		}
		if ( fixedSum > avail && fixedSum > 0 )
		{
			var shrink = avail / fixedSum;
			for ( var i = 0; i < count; i++ ) resolved[i] = kinds[i] == 2 ? 0.0 : resolved[i] * shrink;
		}
		else if ( frSum > 0 )
		{
			var rem = avail - fixedSum;
			for ( var i = 0; i < count; i++ ) if ( kinds[i] == 2 ) resolved[i] = rem * (values[i] / frSum);
		}
		var rects = new List<string>( count );
		var pos = horizontal ? r.X : r.Y;
		for ( var i = 0; i < count; i++ )
		{
			var size = Math.Max( 0.0, resolved[i] );
			rects.Add( horizontal ? Format( pos, r.Y, size, r.H ) : Format( r.X, pos, r.W, size ) );
			pos += size + effGap;
		}
		return SBDataValue.Text( SBDatasets.Pack( rects ) );
	}

	static SBValue HitIndex( List<SBValue> args )
	{
		var items = SBDatasets.Unpack( args[0].Text, 160 );
		if ( items is null ) throw new Exception( "Expected a valid text.pack row of rects." );
		var px = SBHudMath.Read( args, 1 );
		var py = SBHudMath.Read( args, 2 );
		for ( var i = 0; i < items.Count; i++ )
		{
			var r = TryParse( items[i] );
			if ( r is null ) throw new Exception( "Invalid rect at packed index " + i + "." );
			if ( r.Contains( px, py ) ) return SBDataValue.Int( i );
		}
		return SBDataValue.Int( -1 );
	}
}
