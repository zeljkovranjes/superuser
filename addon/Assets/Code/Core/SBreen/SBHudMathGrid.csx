/// <summary>Pure grid indexing, stretched/wrapping cell layout, virtualization and cursor hit testing.</summary>
public static class SBHudMathGrid
{
	const long MaxAxis = 1000000;

	public static SBValue Call( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "grid.columns_fit":
				return ColumnsFit( args );
			case "grid.rows_for":
				var count = SBHudMath.Whole( args, 0, 0, (long)SuperuserArgumentParser.MaximumMagnitude );
				var cols = SBHudMath.Whole( args, 1, 1, MaxAxis );
				return SBDataValue.Int( count == 0 ? 0 : (count + cols - 1) / cols );
			case "grid.col":
				return SBDataValue.Int( SBHudMath.Whole( args, 0, 0, (long)SuperuserArgumentParser.MaximumMagnitude ) % SBHudMath.Whole( args, 1, 1, MaxAxis ) );
			case "grid.row":
				return SBDataValue.Int( SBHudMath.Whole( args, 0, 0, (long)SuperuserArgumentParser.MaximumMagnitude ) / SBHudMath.Whole( args, 1, 1, MaxAxis ) );
			case "grid.index":
				var ic = SBHudMath.Whole( args, 0, -MaxAxis, MaxAxis );
				var ir = SBHudMath.Whole( args, 1, -MaxAxis, MaxAxis );
				var icols = SBHudMath.Whole( args, 2, 1, MaxAxis );
				var irows = SBHudMath.Whole( args, 3, 1, MaxAxis );
				if ( ic < 0 || ic >= icols || ir < 0 || ir >= irows ) return SBDataValue.Int( -1 );
				return SBDataValue.Int( ir * icols + ic );
			case "grid.content_rect":
				return ContentRect( args );
			case "grid.cell":
				return Cell( args );
			case "grid.span":
				return Span( args );
			case "grid.cells":
				return Cells( args );
			case "grid.flow_cell":
				return FlowCell( args );
			case "grid.hit_index":
				return HitIndex( args );
			case "grid.flow_hit":
				return FlowHit( args );
			case "grid.step":
				return Step( args );
			case "grid.visible_first":
				return VisibleFirst( args );
			case "grid.visible_last":
				return VisibleLast( args );
		}
		throw new Exception( "Unknown grid operation." );
	}

	static long FitCount( double width, double cellW, double gapX )
	{
		if ( width < cellW ) return 0;
		var step = cellW + gapX;
		var fit = (long)Math.Floor( (width + gapX) / step );
		if ( (fit + 1) * cellW + fit * gapX <= width + 1e-12 * Math.Max( 1.0, width ) ) fit++;
		return fit;
	}

	static SBValue ColumnsFit( List<SBValue> args )
	{
		var width = SBHudMath.Nonnegative( args, 0 );
		var cellW = SBHudMath.Positive( args, 1 );
		var gapX = args.Count > 2 ? SBHudMath.Nonnegative( args, 2 ) : 0.0;
		var minCols = args.Count > 3 ? SBHudMath.Whole( args, 3, 0, 1024 ) : 1L;
		var maxCols = args.Count > 4 ? SBHudMath.Whole( args, 4, minCols, 1024 ) : 32L;
		if ( minCols > maxCols ) throw new Exception( "Minimum columns cannot exceed maximum columns." );
		var fit = FitCount( width, cellW, gapX );
		if ( fit < minCols ) fit = minCols;
		if ( fit > maxCols ) fit = maxCols;
		return SBDataValue.Int( fit );
	}

	static double EffectiveGap( double total, long count, double gap ) => count > 1 ? Math.Min( gap, total / (count - 1) ) : 0.0;
	static double CellSize( double total, long count, double effGap ) => count > 0 ? Math.Max( 0.0, (total - effGap * (count - 1)) / count ) : 0.0;

	static SBValue ContentRect( List<SBValue> args )
	{
		var x = SBHudMath.Read( args, 0 );
		var y = SBHudMath.Read( args, 1 );
		var cols = SBHudMath.Whole( args, 2, 0, MaxAxis );
		var rows = SBHudMath.Whole( args, 3, 0, MaxAxis );
		var cw = SBHudMath.Nonnegative( args, 4 );
		var ch = SBHudMath.Nonnegative( args, 5 );
		var gx = args.Count > 6 ? SBHudMath.Nonnegative( args, 6 ) : 0.0;
		var gy = args.Count > 7 ? SBHudMath.Nonnegative( args, 7 ) : 0.0;
		var w = cols == 0 ? 0.0 : cols * cw + (cols - 1) * gx;
		var h = rows == 0 ? 0.0 : rows * ch + (rows - 1) * gy;
		return SBDataValue.Text( SBHudMathRect.Format( x, y, w, h ) );
	}

	static SBValue Cell( List<SBValue> args )
	{
		var r = SBHudMathRect.Read( args, 0 );
		var cols = SBHudMath.Whole( args, 1, 1, MaxAxis );
		var rows = SBHudMath.Whole( args, 2, 1, MaxAxis );
		var total = cols * rows;
		var index = SBHudMath.Whole( args, 3, 0, total - 1 );
		var gx = args.Count > 4 ? SBHudMath.Nonnegative( args, 4 ) : 0.0;
		var gy = args.Count > 5 ? SBHudMath.Nonnegative( args, 5 ) : 0.0;
		var egx = EffectiveGap( r.W, cols, gx );
		var egy = EffectiveGap( r.H, rows, gy );
		var cw = CellSize( r.W, cols, egx );
		var ch = CellSize( r.H, rows, egy );
		var col = index % cols;
		var row = index / cols;
		return SBDataValue.Text( SBHudMathRect.Format( r.X + col * (cw + egx), r.Y + row * (ch + egy), cw, ch ) );
	}

	static SBValue Span( List<SBValue> args )
	{
		var r = SBHudMathRect.Read( args, 0 );
		var cols = SBHudMath.Whole( args, 1, 1, MaxAxis );
		var rows = SBHudMath.Whole( args, 2, 1, MaxAxis );
		var col = SBHudMath.Whole( args, 3, 0, cols - 1 );
		var row = SBHudMath.Whole( args, 4, 0, rows - 1 );
		var colSpan = SBHudMath.Whole( args, 5, 1, cols - col );
		var rowSpan = SBHudMath.Whole( args, 6, 1, rows - row );
		var gx = args.Count > 7 ? SBHudMath.Nonnegative( args, 7 ) : 0.0;
		var gy = args.Count > 8 ? SBHudMath.Nonnegative( args, 8 ) : 0.0;
		var egx = EffectiveGap( r.W, cols, gx );
		var egy = EffectiveGap( r.H, rows, gy );
		var cw = CellSize( r.W, cols, egx );
		var ch = CellSize( r.H, rows, egy );
		var x = r.X + col * (cw + egx);
		var y = r.Y + row * (ch + egy);
		var w = colSpan * cw + (colSpan - 1) * egx;
		var h = rowSpan * ch + (rowSpan - 1) * egy;
		return SBDataValue.Text( SBHudMathRect.Format( x, y, w, h ) );
	}

	static SBValue Cells( List<SBValue> args )
	{
		var r = SBHudMathRect.Read( args, 0 );
		var cols = SBHudMath.Whole( args, 1, 1, SBVm.MaximumItems );
		var rows = SBHudMath.Whole( args, 2, 1, SBVm.MaximumItems );
		var total = cols * rows;
		long count;
		if ( args.Count > 3 )
		{
			count = SBHudMath.Whole( args, 3, 0, SBVm.MaximumItems );
			if ( count > total ) throw new Exception( "Cell count exceeds grid capacity." );
		}
		else
		{
			if ( total > SBVm.MaximumItems ) throw new Exception( "Grid exceeds 32 cells; pass count up to 32." );
			count = total;
		}
		var gx = args.Count > 4 ? SBHudMath.Nonnegative( args, 4 ) : 0.0;
		var gy = args.Count > 5 ? SBHudMath.Nonnegative( args, 5 ) : 0.0;
		var egx = EffectiveGap( r.W, cols, gx );
		var egy = EffectiveGap( r.H, rows, gy );
		var cw = CellSize( r.W, cols, egx );
		var ch = CellSize( r.H, rows, egy );
		var list = new List<string>( (int)count );
		for ( long i = 0; i < count; i++ )
		{
			var col = i % cols;
			var row = i / cols;
			list.Add( SBHudMathRect.Format( r.X + col * (cw + egx), r.Y + row * (ch + egy), cw, ch ) );
		}
		return SBDataValue.Text( SBDatasets.Pack( list ) );
	}

	static SBValue FlowCell( List<SBValue> args )
	{
		var r = SBHudMathRect.Read( args, 0 );
		var cw = SBHudMath.Positive( args, 1 );
		var ch = SBHudMath.Positive( args, 2 );
		var index = SBHudMath.Whole( args, 3, 0, (long)SuperuserArgumentParser.MaximumMagnitude );
		var gx = args.Count > 4 ? SBHudMath.Nonnegative( args, 4 ) : 0.0;
		var gy = args.Count > 5 ? SBHudMath.Nonnegative( args, 5 ) : 0.0;
		var cols = Math.Max( 1L, Math.Min( 1024L, FitCount( r.W, cw, gx ) ) );
		var col = index % cols;
		var row = index / cols;
		return SBDataValue.Text( SBHudMathRect.Format( r.X + col * (cw + gx), r.Y + row * (ch + gy), cw, ch ) );
	}

	static SBValue HitIndex( List<SBValue> args )
	{
		var r = SBHudMathRect.Read( args, 0 );
		var cols = SBHudMath.Whole( args, 1, 1, MaxAxis );
		var rows = SBHudMath.Whole( args, 2, 1, MaxAxis );
		var px = SBHudMath.Read( args, 3 );
		var py = SBHudMath.Read( args, 4 );
		var gx = args.Count > 5 ? SBHudMath.Nonnegative( args, 5 ) : 0.0;
		var gy = args.Count > 6 ? SBHudMath.Nonnegative( args, 6 ) : 0.0;
		if ( !r.Contains( px, py ) ) return SBDataValue.Int( -1 );
		var egx = EffectiveGap( r.W, cols, gx );
		var egy = EffectiveGap( r.H, rows, gy );
		var cw = CellSize( r.W, cols, egx );
		var ch = CellSize( r.H, rows, egy );
		if ( cw <= 0 || ch <= 0 ) return SBDataValue.Int( -1 );
		var stepX = cw + egx;
		var stepY = ch + egy;
		var relX = px - r.X;
		var relY = py - r.Y;
		var col = Math.Min( cols - 1, Math.Max( 0L, (long)Math.Floor( relX / stepX ) ) );
		var row = Math.Min( rows - 1, Math.Max( 0L, (long)Math.Floor( relY / stepY ) ) );
		if ( relX - col * stepX >= cw || relY - row * stepY >= ch ) return SBDataValue.Int( -1 );
		return SBDataValue.Int( row * cols + col );
	}

	static SBValue FlowHit( List<SBValue> args )
	{
		var r = SBHudMathRect.Read( args, 0 );
		var cw = SBHudMath.Positive( args, 1 );
		var ch = SBHudMath.Positive( args, 2 );
		var count = SBHudMath.Whole( args, 3, 0, (long)SuperuserArgumentParser.MaximumMagnitude );
		var px = SBHudMath.Read( args, 4 );
		var py = SBHudMath.Read( args, 5 );
		var gx = args.Count > 6 ? SBHudMath.Nonnegative( args, 6 ) : 0.0;
		var gy = args.Count > 7 ? SBHudMath.Nonnegative( args, 7 ) : 0.0;
		if ( count == 0 || !r.Contains( px, py ) ) return SBDataValue.Int( -1 );
		var cols = Math.Max( 1L, Math.Min( 1024L, FitCount( r.W, cw, gx ) ) );
		var stepX = cw + gx;
		var stepY = ch + gy;
		var relX = px - r.X;
		var relY = py - r.Y;
		var col = (long)Math.Floor( relX / stepX );
		var row = (long)Math.Floor( relY / stepY );
		if ( col < 0 || col >= cols || row < 0 ) return SBDataValue.Int( -1 );
		if ( relX - col * stepX >= cw || relY - row * stepY >= ch ) return SBDataValue.Int( -1 );
		var idx = row * cols + col;
		return SBDataValue.Int( idx >= 0 && idx < count ? idx : -1 );
	}

	static SBValue Step( List<SBValue> args )
	{
		var cols = SBHudMath.Whole( args, 1, 1, MaxAxis );
		var count = SBHudMath.Whole( args, 2, 1, (long)SuperuserArgumentParser.MaximumMagnitude );
		var index = SBHudMath.Whole( args, 0, 0, count - 1 );
		var dir = SBHudMath.Code( args, 3 );
		var wrap = args.Count > 4 ? SBHudMath.Bool( args, 4 ) : false;
		var col = index % cols;
		var row = index / cols;
		if ( dir == "left" )
		{
			if ( col > 0 ) return SBDataValue.Int( index - 1 );
			return SBDataValue.Int( wrap ? Math.Min( count - 1, row * cols + cols - 1 ) : index );
		}
		if ( dir == "right" )
		{
			if ( col + 1 < cols && index + 1 < count ) return SBDataValue.Int( index + 1 );
			return SBDataValue.Int( wrap ? row * cols : index );
		}
		if ( dir == "up" )
		{
			if ( index - cols >= 0 ) return SBDataValue.Int( index - cols );
			if ( !wrap ) return SBDataValue.Int( index );
			var lastRow = (count - 1) / cols;
			var cand = lastRow * cols + col;
			if ( cand >= count ) cand -= cols;
			return SBDataValue.Int( cand );
		}
		if ( dir == "down" )
		{
			if ( index + cols < count ) return SBDataValue.Int( index + cols );
			return SBDataValue.Int( wrap ? col : index );
		}
		throw new Exception( "Direction must be left, right, up or down." );
	}

	static long FirstRow( double scrollY, double cellH, double gapY )
	{
		if ( scrollY < cellH ) return 0;
		var stepY = cellH + gapY;
		return (long)Math.Floor( (scrollY - cellH) / stepY ) + 1;
	}

	static SBValue VisibleFirst( List<SBValue> args )
	{
		var scrollY = SBHudMath.Nonnegative( args, 0 );
		var cellH = SBHudMath.Positive( args, 1 );
		var gapY = SBHudMath.Nonnegative( args, 2 );
		var cols = SBHudMath.Whole( args, 3, 1, MaxAxis );
		return SBDataValue.Int( FirstRow( scrollY, cellH, gapY ) * cols );
	}

	static SBValue VisibleLast( List<SBValue> args )
	{
		var scrollY = SBHudMath.Nonnegative( args, 0 );
		var viewportH = SBHudMath.Nonnegative( args, 1 );
		var cellH = SBHudMath.Positive( args, 2 );
		var gapY = SBHudMath.Nonnegative( args, 3 );
		var cols = SBHudMath.Whole( args, 4, 1, MaxAxis );
		var total = SBHudMath.Whole( args, 5, 0, (long)SuperuserArgumentParser.MaximumMagnitude );
		if ( total == 0 || viewportH == 0 ) return SBDataValue.Int( -1 );
		var firstRow = FirstRow( scrollY, cellH, gapY );
		if ( firstRow * cols >= total ) return SBDataValue.Int( -1 );
		var stepY = cellH + gapY;
		var bottom = SBHudMath.Checked( scrollY + viewportH );
		var lastRow = (long)Math.Ceiling( bottom / stepY ) - 1;
		if ( lastRow >= 0 && lastRow * stepY >= bottom ) lastRow--;
		if ( lastRow < firstRow ) return SBDataValue.Int( -1 );
		return SBDataValue.Int( Math.Min( total - 1, lastRow * cols + cols - 1 ) );
	}
}
