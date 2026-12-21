/// <summary>Pure map grid, spatial zoning and radar/compass operations. No host access, HUD rects or trajectories.</summary>
public static class SBMapKit
{
	const long MixPrime = 2147483647L;
	const int MaxGridDim = 10000;

	public static SBValue Call( string name, List<SBValue> args )
	{
		foreach ( var arg in args )
			if ( !SBDatasets.ValidText( arg.Text ) ) throw new Exception( "Expected well-formed text within 4096 characters." );
		switch ( name )
		{
			case "mapgrid.square_bounds": return SquareBounds( args[0] );
			case "mapgrid.pad_bounds": return PadBounds( args[0], Read( args[1] ) );
			case "mapgrid.world_to_uv": return WorldToUv( args[0], args[1], args.Count > 2 && Bool( args[2] ) );
			case "mapgrid.uv_to_world": return UvToWorld( args[0], Read( args[1] ), Read( args[2] ), args.Count > 3 ? Read( args[3] ) : double.NaN );
			case "mapgrid.minimap_uv": return MinimapUv( args[0], args[1], Positive( args[2] ), args.Count > 3 ? Read( args[3] ) : 90.0, args.Count > 4 && Bool( args[4] ) );
			case "mapgrid.zoom_span": return ZoomSpan( args );
			case "mapgrid.scale_per_pixel": return ScalePerPixel( args[0], Positive( args[1] ) );
			case "mapgrid.grid_span": return GridSpan( args[0], Positive( args[1] ) );
			case "mapgrid.cell_size": return CellSize( args[0], Dim( args[1] ), Dim( args[2] ) );
			case "mapgrid.cell_at": return CellAt( args[0], args[1], Dim( args[2] ), Dim( args[3] ), args.Count > 4 && Bool( args[4] ) );
			case "mapgrid.cell_index": return CellIndex( args[0], args[1], Dim( args[2] ), Dim( args[3] ) );
			case "mapgrid.cell_bounds": return CellBounds( args[0], Whole( args[1] ), Whole( args[2] ), Dim( args[3] ), Dim( args[4] ) );
			case "mapgrid.cell_center": return CellCenter( args[0], Whole( args[1] ), Whole( args[2] ), Dim( args[3] ), Dim( args[4] ) );
			case "mapgrid.cell_label": return CellLabel( Whole( args[0] ), Whole( args[1] ), Dim( args[2] ), Dim( args[3] ), args.Count < 5 || Bool( args[4] ) );
			case "mapgrid.world_label": return WorldLabel( args[0], args[1], Dim( args[2] ), Dim( args[3] ), args.Count < 5 || Bool( args[4] ), false );
			case "mapgrid.parse_label": return ParseLabel( args[0].Text, Dim( args[1] ), Dim( args[2] ), args.Count < 4 || Bool( args[3] ) );
			case "mapgrid.subgrid_label": return WorldLabel( args[0], args[1], Dim( args[2] ), Dim( args[3] ), args.Count < 5 || Bool( args[4] ), true );
			case "mapgrid.cell_neighbors": return CellNeighbors( Whole( args[0] ), Whole( args[1] ), Dim( args[2] ), Dim( args[3] ), args.Count > 4 && Bool( args[4] ) );

			case "zonecalc.ring_contains": return SBDataValue.Bool( RingDistance( args ) <= 0 );
			case "zonecalc.ring_distance": return Number( RingDistance( args ) );
			case "zonecalc.shrink_zone": return ShrinkZone( args[0], args[1], Read( args[2] ) );
			case "zonecalc.shrink_radius": return ShrinkRadius( args );
			case "zonecalc.next_center": return NextCenter( args[0], Nonnegative( args[1] ), Whole( args[2] ), Whole( args[3] ) );
			case "zonecalc.edge_margin": return Number( EdgeMargin( args[0], args[1] ) );
			case "zonecalc.height_ok": return HeightOk( args[0], args[1] );
			case "zonecalc.clamp_inside": return ClampInside( args[0], args[1], args.Count > 2 ? Nonnegative( args[2] ) : 0.0 );
			case "zonecalc.contains_box": return SBDataValue.Bool( ContainsSolid( args[0], args[1] ) );
			case "zonecalc.overlap_fraction": return Number( OverlapFraction( args[0], args[1], args.Count > 2 && Bool( args[2] ) ) );
			case "zonecalc.split_box": return SplitBox( args[0], args[1].Text, Read( args[2] ), Whole( args[3] ) );
			case "zonecalc.tile_box": return TileBox( args[0], Whole( args[1] ), Whole( args[2] ) );
			case "zonecalc.footprint_box": return FootprintBox( args[0], Read( args[1] ), Read( args[2] ), args.Count > 3 ? Nonnegative( args[3] ) : 0.0 );
			case "zonecalc.area_xy": return Number( AreaXy( args[0] ) );
			case "zonecalc.point_in_any": return PointInAny( args[0], args[1] );
			case "zonecalc.nearest_zone": return NearestZone( args[0], args[1] );

			case "radar.bearing": return Bearing( args[0], args[1], args.Count > 2 ? Read( args[2] ) : 90.0 );
			case "radar.yaw_to_bearing": return Number( Wrap360( (args.Count > 1 ? Read( args[1] ) : 90.0) - Read( args[0] ) ) );
			case "radar.bearing_to_yaw": return Number( Wrap180( (args.Count > 1 ? Read( args[1] ) : 90.0) - Read( args[0] ) ) );
			case "radar.cardinal": return Cardinal( Read( args[0] ), args.Count > 1 ? Whole( args[1] ) : 8 );
			case "radar.relative_bearing": return Number( RelativeBearing( SBSpatialVector.Read( args[0] ), Read( args[1] ), SBSpatialVector.Read( args[2] ) ) );
			case "radar.clock_sector": return ClockSector( args[0], Read( args[1] ), args[2] );
			case "radar.blip_xy": return BlipXy( args[0], Read( args[1] ), args[2], Positive( args[3] ), args.Count < 5 || Bool( args[4] ) );
			case "radar.blip_polar": return BlipPolar( args[0], Read( args[1] ), args[2], Positive( args[3] ), args.Count < 5 || Bool( args[4] ) );
			case "radar.range_ring": return RangeRing( Nonnegative( args[0] ), Positive( args[1] ), Whole( args[2] ) );
			case "radar.in_sweep": return InSweep( args );
			case "radar.sweep_angle": return Number( Wrap360( (args.Count > 2 ? Read( args[2] ) : 0.0) + Read( args[0] ) * Read( args[1] ) * 6.0 ) );
			case "radar.signal_strength": return SignalStrength( args );
			case "radar.elevation_band": return ElevationBand( args[0], args[1], Nonnegative( args[2] ) );
			case "radar.doppler_closing": return DopplerClosing( args[0], args[1], args[2], args[3] );
			case "radar.sector_index": return SectorIndex( Read( args[0] ), Whole( args[1] ) );
			case "radar.compass_offset": return CompassOffset( Read( args[0] ), Read( args[1] ), Read( args[2] ) );
		}
		throw new Exception( "Unknown map kit operation." );
	}

	static double Checked( double value )
	{
		if ( !double.IsFinite( value ) || Math.Abs( value ) > SuperuserArgumentParser.MaximumMagnitude )
			throw new Exception( "Map kit value out of range." );
		return value;
	}

	static SBValue Number( double value ) => SBDataValue.Number( Checked( value ) );

	static double Read( SBValue arg )
	{
		if ( !SBChecker.Number( arg.Kind ) || !SuperuserArgumentParser.IsNumber( arg.Text ) || (arg.Kind == "int" && !SuperuserArgumentParser.IsInteger( arg.Text )) )
			throw new Exception( "Expected a number." );
		return Checked( SuperuserArgumentParser.ReadNumber( arg.Text ) );
	}

	static double Nonnegative( SBValue arg )
	{
		var n = Read( arg );
		if ( n < 0 ) throw new Exception( "Expected a non-negative number." );
		return n;
	}

	static double Positive( SBValue arg )
	{
		var n = Read( arg );
		if ( n <= 0 ) throw new Exception( "Expected a positive number." );
		return n;
	}

	static long Whole( SBValue arg )
	{
		if ( arg.Kind != "int" || arg.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( arg.Text ) )
			throw new Exception( "Expected an integer." );
		var n = SuperuserArgumentParser.ReadInteger( arg.Text );
		if ( Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Integer out of range." );
		return n;
	}

	static int Dim( SBValue arg )
	{
		var n = Whole( arg );
		if ( n < 1 || n > MaxGridDim ) throw new Exception( "Grid dimension must be 1 to 10000." );
		return (int)n;
	}

	static bool Bool( SBValue arg )
	{
		if ( arg.Kind != "bool" || (arg.Text != "true" && arg.Text != "false") )
			throw new Exception( "Expected a boolean." );
		return arg.Text == "true";
	}

	static SBGeometry Shape( SBValue arg )
	{
		var g = SBGeometry.Decode( arg.Text );
		if ( g is null || g.Kind == "points" ) throw new Exception( "Expected a box, sphere or prism." );
		return g;
	}

	static SBGeometry Box( SBValue arg )
	{
		var g = SBGeometry.Decode( arg.Text );
		if ( g is null || g.Kind != "box" ) throw new Exception( "Expected a box." );
		return g;
	}

	static SBGeometry Solid( SBValue arg )
	{
		var g = SBGeometry.Decode( arg.Text );
		if ( g is null || (g.Kind != "box" && g.Kind != "sphere") ) throw new Exception( "Expected a box or sphere." );
		return g;
	}

	static SBValue PackNumbers( double a, double b )
	{
		var row = SBDatasets.Pack( new List<string> { SuperuserArgumentParser.Format( Checked( a ) ), SuperuserArgumentParser.Format( Checked( b ) ) } );
		return SBDataValue.Text( row );
	}

	static SBValue PackInts( long a, long b )
	{
		var row = SBDatasets.Pack( new List<string> { SuperuserArgumentParser.Whole( a ), SuperuserArgumentParser.Whole( b ) } );
		return SBDataValue.Text( row );
	}

	static double Wrap360( double degrees )
	{
		var n = degrees % 360.0;
		if ( n < 0 ) n += 360.0;
		return n >= 360.0 ? 0.0 : n;
	}

	static double Wrap180( double degrees )
	{
		var n = degrees % 360.0;
		return n >= 180.0 ? n - 360.0 : n < -180.0 ? n + 360.0 : n;
	}

	static void Extents( SBGeometry g, out double minX, out double minY, out double maxX, out double maxY )
	{
		minX = g.X( 0 );
		minY = g.Y( 0 );
		maxX = minX;
		maxY = minY;
		for ( var i = 1; i < g.Count; i++ )
		{
			var x = g.X( i );
			var y = g.Y( i );
			if ( x < minX ) minX = x;
			if ( x > maxX ) maxX = x;
			if ( y < minY ) minY = y;
			if ( y > maxY ) maxY = y;
		}
		if ( g.Kind == "sphere" )
		{
			minX -= g.Radius;
			minY -= g.Radius;
			maxX += g.Radius;
			maxY += g.Radius;
		}
	}

	// ---- mapgrid.* ----

	static SBValue SquareBounds( SBValue arg )
	{
		var g = SBGeometry.Decode( arg.Text );
		if ( g is null ) throw new Exception( "Expected a space shape or draft." );
		Extents( g, out var minX, out var minY, out var maxX, out var maxY );
		var half = Math.Max( maxX - minX, maxY - minY ) * 0.5;
		if ( half <= 0 ) return SBDataValue.Text( "" );
		var cx = (minX + maxX) * 0.5;
		var cy = (minY + maxY) * 0.5;
		var floor = g.Floor;
		var ceiling = g.Ceiling > floor ? g.Ceiling : floor + 1.0;
		var low = SBGeometry.Point( cx - half, cy - half, floor );
		var high = SBGeometry.Point( cx + half, cy + half, ceiling );
		return SBDataValue.Text( low == "" || high == "" ? "" : SBGeometry.Box( low, high ) );
	}

	static SBValue PadBounds( SBValue arg, double ratio )
	{
		var b = Box( arg );
		if ( ratio <= -0.5 ) throw new Exception( "Padding ratio must be greater than -0.5." );
		var dx = (b.X( 1 ) - b.X( 0 )) * ratio;
		var dy = (b.Y( 1 ) - b.Y( 0 )) * ratio;
		var low = SBGeometry.Point( b.X( 0 ) - dx, b.Y( 0 ) - dy, b.Z( 0 ) );
		var high = SBGeometry.Point( b.X( 1 ) + dx, b.Y( 1 ) + dy, b.Z( 1 ) );
		return SBDataValue.Text( low == "" || high == "" ? "" : SBGeometry.Box( low, high ) );
	}

	static SBValue WorldToUv( SBValue boxArg, SBValue pointArg, bool clamp )
	{
		var b = Box( boxArg );
		var p = SBSpatialVector.Read( pointArg );
		var u = (p.X - b.X( 0 )) / (b.X( 1 ) - b.X( 0 ));
		var v = (p.Y - b.Y( 0 )) / (b.Y( 1 ) - b.Y( 0 ));
		if ( clamp )
		{
			u = Math.Clamp( u, 0.0, 1.0 );
			v = Math.Clamp( v, 0.0, 1.0 );
		}
		return PackNumbers( u, v );
	}

	static SBValue UvToWorld( SBValue boxArg, double u, double v, double z )
	{
		var b = Box( boxArg );
		var x = b.X( 0 ) + (b.X( 1 ) - b.X( 0 )) * u;
		var y = b.Y( 0 ) + (b.Y( 1 ) - b.Y( 0 )) * v;
		var worldZ = double.IsNaN( z ) ? (b.Z( 0 ) + b.Z( 1 )) * 0.5 : z;
		return SBDataValue.Text( SBGeometry.Point( x, y, worldZ ) );
	}

	static SBValue MinimapUv( SBValue centerArg, SBValue targetArg, double radius, double yaw, bool clamp )
	{
		var c = SBSpatialVector.Read( centerArg );
		var t = SBSpatialVector.Read( targetArg );
		var dx = t.X - c.X;
		var dy = t.Y - c.Y;
		var rad = (yaw % 360.0) * (Math.PI / 180.0);
		var fx = Math.Cos( rad );
		var fy = Math.Sin( rad );
		var right = dx * fy - dy * fx;
		var forward = dx * fx + dy * fy;
		var span = 2.0 * radius;
		var u = 0.5 + right / span;
		var v = 0.5 + forward / span;
		if ( clamp )
		{
			u = Math.Clamp( u, 0.0, 1.0 );
			v = Math.Clamp( v, 0.0, 1.0 );
		}
		return PackNumbers( u, v );
	}

	static SBValue ZoomSpan( List<SBValue> args )
	{
		var baseSpan = Positive( args[0] );
		var zoom = Positive( args[1] );
		var span = baseSpan / zoom;
		var hasMin = args.Count > 2;
		var hasMax = args.Count > 3;
		var minSpan = hasMin ? Positive( args[2] ) : 0.0;
		var maxSpan = hasMax ? Positive( args[3] ) : double.MaxValue;
		if ( hasMin && hasMax && minSpan > maxSpan ) throw new Exception( "Minimum span cannot exceed maximum span." );
		if ( hasMin && span < minSpan ) span = minSpan;
		if ( hasMax && span > maxSpan ) span = maxSpan;
		return Number( span );
	}

	static SBValue ScalePerPixel( SBValue boxArg, double pixels )
	{
		var b = Box( boxArg );
		var span = Math.Max( b.X( 1 ) - b.X( 0 ), b.Y( 1 ) - b.Y( 0 ) );
		return Number( span / pixels );
	}

	static SBValue GridSpan( SBValue boxArg, double cellSize )
	{
		var b = Box( boxArg );
		var c = Math.Ceiling( (b.X( 1 ) - b.X( 0 )) / cellSize );
		var r = Math.Ceiling( (b.Y( 1 ) - b.Y( 0 )) / cellSize );
		if ( !double.IsFinite( c ) || !double.IsFinite( r ) || c > MaxGridDim || r > MaxGridDim )
			throw new Exception( "Grid dimensions exceed 10000 cells per axis." );
		return PackInts( Math.Max( 1L, (long)c ), Math.Max( 1L, (long)r ) );
	}

	static SBValue CellSize( SBValue boxArg, int cols, int rows )
	{
		var b = Box( boxArg );
		return PackNumbers( (b.X( 1 ) - b.X( 0 )) / cols, (b.Y( 1 ) - b.Y( 0 )) / rows );
	}

	static bool TryCell( SBGeometry b, SBSpatialVector p, int cols, int rows, bool clamp, out int col, out int row )
	{
		col = 0;
		row = 0;
		var minX = b.X( 0 );
		var maxX = b.X( 1 );
		var minY = b.Y( 0 );
		var maxY = b.Y( 1 );
		if ( !clamp && (p.X < minX || p.X > maxX || p.Y < minY || p.Y > maxY) ) return false;
		var tx = Math.Clamp( (p.X - minX) / (maxX - minX), 0.0, 1.0 );
		var ty = Math.Clamp( (p.Y - minY) / (maxY - minY), 0.0, 1.0 );
		col = tx >= 1.0 ? cols - 1 : Math.Min( cols - 1, (int)Math.Floor( tx * cols ) );
		row = ty >= 1.0 ? rows - 1 : Math.Min( rows - 1, (int)Math.Floor( ty * rows ) );
		return true;
	}

	static SBValue CellAt( SBValue boxArg, SBValue pointArg, int cols, int rows, bool clamp )
	{
		var b = Box( boxArg );
		var p = SBSpatialVector.Read( pointArg );
		if ( !TryCell( b, p, cols, rows, clamp, out var col, out var row ) ) return SBDataValue.Text( "" );
		return PackInts( col, row );
	}

	static SBValue CellIndex( SBValue boxArg, SBValue pointArg, int cols, int rows )
	{
		var b = Box( boxArg );
		var p = SBSpatialVector.Read( pointArg );
		if ( !TryCell( b, p, cols, rows, false, out var col, out var row ) ) return SBDataValue.Int( -1 );
		return SBDataValue.Int( (long)row * cols + col );
	}

	static void CheckCell( long col, long row, int cols, int rows )
	{
		if ( col < 0 || col >= cols || row < 0 || row >= rows )
			throw new Exception( "Cell coordinate outside grid dimensions." );
	}

	static SBValue CellBounds( SBValue boxArg, long col, long row, int cols, int rows )
	{
		var b = Box( boxArg );
		CheckCell( col, row, cols, rows );
		var minX = b.X( 0 );
		var maxX = b.X( 1 );
		var minY = b.Y( 0 );
		var maxY = b.Y( 1 );
		var w = (maxX - minX) / cols;
		var h = (maxY - minY) / rows;
		var x0 = minX + col * w;
		var x1 = col == cols - 1 ? maxX : minX + (col + 1) * w;
		var y0 = minY + row * h;
		var y1 = row == rows - 1 ? maxY : minY + (row + 1) * h;
		return SBDataValue.Text( SBGeometry.Box( SBGeometry.Point( x0, y0, b.Z( 0 ) ), SBGeometry.Point( x1, y1, b.Z( 1 ) ) ) );
	}

	static SBValue CellCenter( SBValue boxArg, long col, long row, int cols, int rows )
	{
		var b = Box( boxArg );
		CheckCell( col, row, cols, rows );
		var cx = b.X( 0 ) + (col + 0.5) * (b.X( 1 ) - b.X( 0 )) / cols;
		var cy = b.Y( 0 ) + (row + 0.5) * (b.Y( 1 ) - b.Y( 0 )) / rows;
		var cz = (b.Z( 0 ) + b.Z( 1 )) * 0.5;
		return SBDataValue.Text( SBGeometry.Point( cx, cy, cz ) );
	}

	static string FormatLabel( int col, int row, int rows, bool topDown )
	{
		var letters = "";
		var c = col;
		while ( true )
		{
			letters = (char)('A' + (c % 26)) + letters;
			c = c / 26 - 1;
			if ( c < 0 ) break;
		}
		var rowNumber = topDown ? rows - row : row + 1;
		return letters + SuperuserArgumentParser.Whole( rowNumber );
	}

	static SBValue CellLabel( long col, long row, int cols, int rows, bool topDown )
	{
		CheckCell( col, row, cols, rows );
		return SBDataValue.Text( FormatLabel( (int)col, (int)row, rows, topDown ) );
	}

	static SBValue WorldLabel( SBValue boxArg, SBValue pointArg, int cols, int rows, bool topDown, bool subgrid )
	{
		var b = Box( boxArg );
		var p = SBSpatialVector.Read( pointArg );
		if ( !TryCell( b, p, cols, rows, false, out var col, out var row ) ) return SBDataValue.Text( "" );
		var label = FormatLabel( col, row, rows, topDown );
		if ( !subgrid ) return SBDataValue.Text( label );
		var w = (b.X( 1 ) - b.X( 0 )) / cols;
		var h = (b.Y( 1 ) - b.Y( 0 )) / rows;
		var lx = Math.Clamp( (p.X - (b.X( 0 ) + col * w)) / w, 0.0, 1.0 );
		var ly = Math.Clamp( (p.Y - (b.Y( 0 ) + row * h)) / h, 0.0, 1.0 );
		var subCol = lx >= 1.0 ? 2 : Math.Min( 2, (int)Math.Floor( lx * 3.0 ) );
		var subRow = ly >= 1.0 ? 2 : Math.Min( 2, (int)Math.Floor( ly * 3.0 ) );
		var keypad = subRow * 3 + subCol + 1;
		return SBDataValue.Text( label + "-" + SuperuserArgumentParser.Whole( keypad ) );
	}

	static SBValue ParseLabel( string text, int cols, int rows, bool topDown )
	{
		if ( text.Length < 2 || text.Length > 16 ) return SBDataValue.Text( "" );
		var i = 0;
		var colAccum = 0;
		while ( i < text.Length && ((text[i] >= 'A' && text[i] <= 'Z') || (text[i] >= 'a' && text[i] <= 'z')) )
		{
			if ( i >= 4 ) return SBDataValue.Text( "" );
			var ch = text[i] >= 'a' ? (text[i] - 'a') : (text[i] - 'A');
			colAccum = colAccum * 26 + ch + 1;
			i++;
		}
		if ( i == 0 || i == text.Length ) return SBDataValue.Text( "" );
		var col = colAccum - 1;
		if ( col < 0 || col >= cols ) return SBDataValue.Text( "" );
		if ( text[i] == '0' ) return SBDataValue.Text( "" );
		var rowNum = 0;
		var digits = 0;
		while ( i < text.Length )
		{
			if ( text[i] < '0' || text[i] > '9' || ++digits > 5 ) return SBDataValue.Text( "" );
			rowNum = rowNum * 10 + (text[i] - '0');
			i++;
		}
		if ( rowNum < 1 || rowNum > rows ) return SBDataValue.Text( "" );
		var row = topDown ? rows - rowNum : rowNum - 1;
		return PackInts( col, row );
	}

	static SBValue CellNeighbors( long col, long row, int cols, int rows, bool diagonals )
	{
		CheckCell( col, row, cols, rows );
		var list = new List<string>( diagonals ? 8 : 4 );
		for ( var dr = -1; dr <= 1; dr++ )
		{
			for ( var dc = -1; dc <= 1; dc++ )
			{
				if ( dc == 0 && dr == 0 ) continue;
				if ( !diagonals && dc != 0 && dr != 0 ) continue;
				var nc = col + dc;
				var nr = row + dr;
				if ( nc >= 0 && nc < cols && nr >= 0 && nr < rows )
					list.Add( SuperuserArgumentParser.Whole( nr * cols + nc ) );
			}
		}
		return SBDataValue.Text( SBDatasets.Pack( list ) );
	}

	// ---- zonecalc.* ----

	static double RingDistance( List<SBValue> args )
	{
		var c = SBSpatialVector.Read( args[0] );
		var inner = Nonnegative( args[1] );
		var outer = Nonnegative( args[2] );
		if ( inner > outer ) throw new Exception( "Inner radius cannot exceed outer radius." );
		var p = SBSpatialVector.Read( args[3] );
		var use3d = args.Count > 4 && Bool( args[4] );
		var delta = p.Sub( c );
		var dist = use3d ? delta.Length : delta.Horizontal;
		if ( dist < inner ) return inner - dist;
		if ( dist > outer ) return dist - outer;
		return -Math.Min( dist - inner, outer - dist );
	}

	static SBValue ShrinkZone( SBValue currentArg, SBValue targetArg, double fraction )
	{
		var a = Solid( currentArg );
		var b = Solid( targetArg );
		if ( a.Kind != b.Kind ) throw new Exception( "Both zones must be the same shape kind." );
		var t = Math.Clamp( fraction, 0.0, 1.0 );
		if ( a.Kind == "sphere" )
		{
			var ca = SBSpatialVector.At( a, 0 );
			var cb = SBSpatialVector.At( b, 0 );
			var center = ca.Interpolate( cb, t ).Point();
			var radius = a.Radius + (b.Radius - a.Radius) * t;
			return SBDataValue.Text( center == "" || radius <= 0 ? "" : SBGeometry.Sphere( center, radius ) );
		}
		var low = SBSpatialVector.At( a, 0 ).Interpolate( SBSpatialVector.At( b, 0 ), t ).Point();
		var high = SBSpatialVector.At( a, 1 ).Interpolate( SBSpatialVector.At( b, 1 ), t ).Point();
		return SBDataValue.Text( low == "" || high == "" ? "" : SBGeometry.Box( low, high ) );
	}

	static SBValue ShrinkRadius( List<SBValue> args )
	{
		var radius = Nonnegative( args[0] );
		var factor = Positive( args[1] );
		if ( factor > 1.0 ) throw new Exception( "Shrink factor cannot exceed 1." );
		var minRadius = args.Count > 2 ? Nonnegative( args[2] ) : 0.0;
		if ( minRadius > radius ) throw new Exception( "Minimum radius cannot exceed current radius." );
		return Number( Math.Max( minRadius, radius * factor ) );
	}

	static long Mix( long key, long n )
	{
		var h = ((key % MixPrime) * 48271L + n % MixPrime + 19937L) % MixPrime;
		if ( h < 0 ) h += MixPrime;
		h = ((h ^ (h >> 16)) * 73244475L) % MixPrime;
		h = ((h ^ (h >> 16)) * 73244475L) % MixPrime;
		return (h ^ (h >> 16)) % MixPrime;
	}

	static SBValue NextCenter( SBValue outerArg, double newRadius, long seed, long step )
	{
		var outer = Solid( outerArg );
		var u = (double)Mix( seed, step * 2L ) / MixPrime;
		var v = (double)Mix( seed, step * 2L + 1L ) / MixPrime;
		if ( outer.Kind == "sphere" )
		{
			if ( newRadius > outer.Radius ) return SBDataValue.Text( "" );
			var maxOffset = outer.Radius - newRadius;
			var r = maxOffset * Math.Sqrt( u );
			var angle = 2.0 * Math.PI * v;
			var c = SBSpatialVector.At( outer, 0 );
			return SBDataValue.Text( SBGeometry.Point( c.X + r * Math.Cos( angle ), c.Y + r * Math.Sin( angle ), c.Z ) );
		}
		var loX = outer.X( 0 ) + newRadius;
		var hiX = outer.X( 1 ) - newRadius;
		var loY = outer.Y( 0 ) + newRadius;
		var hiY = outer.Y( 1 ) - newRadius;
		if ( loX > hiX || loY > hiY ) return SBDataValue.Text( "" );
		var x = loX + (hiX - loX) * u;
		var y = loY + (hiY - loY) * v;
		var z = (outer.Z( 0 ) + outer.Z( 1 )) * 0.5;
		return SBDataValue.Text( SBGeometry.Point( x, y, z ) );
	}

	static double EdgeMargin( SBValue shapeArg, SBValue pointArg )
	{
		var g = Shape( shapeArg );
		var p = SBSpatialVector.Read( pointArg );
		if ( g.Kind == "sphere" )
		{
			var dx = p.X - g.X( 0 );
			var dy = p.Y - g.Y( 0 );
			return g.Radius - Math.Sqrt( dx * dx + dy * dy );
		}
		if ( g.Kind == "box" )
		{
			var dx = Math.Min( p.X - g.X( 0 ), g.X( 1 ) - p.X );
			var dy = Math.Min( p.Y - g.Y( 0 ), g.Y( 1 ) - p.Y );
			if ( dx >= 0 && dy >= 0 ) return Math.Min( dx, dy );
			var ox = dx < 0 ? -dx : 0.0;
			var oy = dy < 0 ? -dy : 0.0;
			return -Math.Sqrt( ox * ox + oy * oy );
		}
		// Prism: XY point-in-polygon plus shortest distance to any boundary segment.
		var n = g.Count;
		var inside = false;
		var minDistSq = double.MaxValue;
		var a = n - 1;
		for ( var b = 0; b < n; b++ )
		{
			var ax = g.X( a );
			var ay = g.Y( a );
			var bx = g.X( b );
			var by = g.Y( b );
			var ex = bx - ax;
			var ey = by - ay;
			var lenSq = ex * ex + ey * ey;
			var t = lenSq == 0 ? 0.0 : Math.Clamp( ((p.X - ax) * ex + (p.Y - ay) * ey) / lenSq, 0.0, 1.0 );
			var cx = p.X - (ax + ex * t);
			var cy = p.Y - (ay + ey * t);
			var d2 = cx * cx + cy * cy;
			if ( d2 < minDistSq ) minDistSq = d2;
			if ( (ay > p.Y) != (by > p.Y) && p.X < ax + (p.Y - ay) * ex / (by - ay) ) inside = !inside;
			a = b;
		}
		var dist = Math.Sqrt( minDistSq );
		return dist == 0 ? 0.0 : (inside ? dist : -dist);
	}

	static SBValue HeightOk( SBValue shapeArg, SBValue pointArg )
	{
		var g = Shape( shapeArg );
		var p = SBSpatialVector.Read( pointArg );
		return SBDataValue.Bool( p.Z >= g.Floor && p.Z <= g.Ceiling );
	}

	static SBValue ClampInside( SBValue shapeArg, SBValue pointArg, double margin )
	{
		var s = Solid( shapeArg );
		var p = SBSpatialVector.Read( pointArg );
		if ( s.Kind == "sphere" )
		{
			var c = SBSpatialVector.At( s, 0 );
			var effective = s.Radius - margin;
			if ( effective <= 0 ) return c.Value();
			var delta = p.Sub( c );
			var len = delta.Length;
			return len <= effective ? p.Value() : c.Along( delta, effective / len ).Value();
		}
		var minX = s.X( 0 ) + margin;
		var maxX = s.X( 1 ) - margin;
		var minY = s.Y( 0 ) + margin;
		var maxY = s.Y( 1 ) - margin;
		var minZ = s.Z( 0 ) + margin;
		var maxZ = s.Z( 1 ) - margin;
		var x = minX > maxX ? (s.X( 0 ) + s.X( 1 )) * 0.5 : Math.Clamp( p.X, minX, maxX );
		var y = minY > maxY ? (s.Y( 0 ) + s.Y( 1 )) * 0.5 : Math.Clamp( p.Y, minY, maxY );
		var z = minZ > maxZ ? (s.Z( 0 ) + s.Z( 1 )) * 0.5 : Math.Clamp( p.Z, minZ, maxZ );
		return SBDataValue.Text( SBGeometry.Point( x, y, z ) );
	}

	static bool ContainsSolid( SBValue outerArg, SBValue innerArg )
	{
		var outer = Solid( outerArg );
		var inner = Solid( innerArg );
		if ( outer.Kind == "box" )
		{
			if ( inner.Kind == "box" )
				return inner.X( 0 ) >= outer.X( 0 ) && inner.X( 1 ) <= outer.X( 1 )
					&& inner.Y( 0 ) >= outer.Y( 0 ) && inner.Y( 1 ) <= outer.Y( 1 )
					&& inner.Z( 0 ) >= outer.Z( 0 ) && inner.Z( 1 ) <= outer.Z( 1 );
			var cx = inner.X( 0 );
			var cy = inner.Y( 0 );
			var cz = inner.Z( 0 );
			var r = inner.Radius;
			return cx - r >= outer.X( 0 ) && cx + r <= outer.X( 1 )
				&& cy - r >= outer.Y( 0 ) && cy + r <= outer.Y( 1 )
				&& cz - r >= outer.Z( 0 ) && cz + r <= outer.Z( 1 );
		}
		var oc = SBSpatialVector.At( outer, 0 ).Units();
		var oru = Math.Round( outer.Radius * 100 );
		if ( inner.Kind == "sphere" )
		{
			var iru = Math.Round( inner.Radius * 100 );
			if ( iru > oru ) return false;
			var diff = oru - iru;
			return SBSpatialVector.At( inner, 0 ).Units().Sub( oc ).Squared <= diff * diff;
		}
		var dx = Math.Max( Math.Abs( oc.X - Math.Round( inner.X( 0 ) * 100 ) ), Math.Abs( oc.X - Math.Round( inner.X( 1 ) * 100 ) ) );
		var dy = Math.Max( Math.Abs( oc.Y - Math.Round( inner.Y( 0 ) * 100 ) ), Math.Abs( oc.Y - Math.Round( inner.Y( 1 ) * 100 ) ) );
		var dz = Math.Max( Math.Abs( oc.Z - Math.Round( inner.Z( 0 ) * 100 ) ), Math.Abs( oc.Z - Math.Round( inner.Z( 1 ) * 100 ) ) );
		return dx * dx + dy * dy + dz * dz <= oru * oru;
	}

	static double OverlapFraction( SBValue aArg, SBValue bArg, bool xyOnly )
	{
		var a = Box( aArg );
		var b = Box( bArg );
		var ox = Math.Max( 0.0, Math.Min( a.X( 1 ), b.X( 1 ) ) - Math.Max( a.X( 0 ), b.X( 0 ) ) );
		var oy = Math.Max( 0.0, Math.Min( a.Y( 1 ), b.Y( 1 ) ) - Math.Max( a.Y( 0 ), b.Y( 0 ) ) );
		if ( ox <= 0 || oy <= 0 ) return 0.0;
		var ax = a.X( 1 ) - a.X( 0 );
		var ay = a.Y( 1 ) - a.Y( 0 );
		if ( xyOnly ) return Math.Clamp( (ox * oy) / (ax * ay), 0.0, 1.0 );
		var oz = Math.Max( 0.0, Math.Min( a.Z( 1 ), b.Z( 1 ) ) - Math.Max( a.Z( 0 ), b.Z( 0 ) ) );
		if ( oz <= 0 ) return 0.0;
		var az = a.Z( 1 ) - a.Z( 0 );
		return Math.Clamp( (ox * oy * oz) / (ax * ay * az), 0.0, 1.0 );
	}

	static SBValue SplitBox( SBValue boxArg, string axis, double ratio, long index )
	{
		var b = Box( boxArg );
		if ( axis != "x" && axis != "y" && axis != "z" ) throw new Exception( "Axis must be x, y or z." );
		if ( ratio <= 0 || ratio >= 1 ) throw new Exception( "Split ratio must be strictly between 0 and 1." );
		if ( index != 0 && index != 1 ) throw new Exception( "Split index must be 0 or 1." );
		var x0 = b.X( 0 ); var y0 = b.Y( 0 ); var z0 = b.Z( 0 );
		var x1 = b.X( 1 ); var y1 = b.Y( 1 ); var z1 = b.Z( 1 );
		if ( axis == "x" )
		{
			var split = x0 + (x1 - x0) * ratio;
			if ( index == 0 ) x1 = split; else x0 = split;
		}
		else if ( axis == "y" )
		{
			var split = y0 + (y1 - y0) * ratio;
			if ( index == 0 ) y1 = split; else y0 = split;
		}
		else
		{
			var split = z0 + (z1 - z0) * ratio;
			if ( index == 0 ) z1 = split; else z0 = split;
		}
		return SBDataValue.Text( SBGeometry.Box( SBGeometry.Point( x0, y0, z0 ), SBGeometry.Point( x1, y1, z1 ) ) );
	}

	static SBValue TileBox( SBValue boxArg, long cols, long rows )
	{
		var b = Box( boxArg );
		if ( cols < 1 || rows < 1 || cols > SBVm.MaximumItems || rows > SBVm.MaximumItems || cols * rows > SBVm.MaximumItems )
			throw new Exception( "Tile grid must have 1 to 32 total cells." );
		var minX = b.X( 0 ); var maxX = b.X( 1 );
		var minY = b.Y( 0 ); var maxY = b.Y( 1 );
		var minZ = b.Z( 0 ); var maxZ = b.Z( 1 );
		var w = (maxX - minX) / cols;
		var h = (maxY - minY) / rows;
		var boxes = new List<string>( (int)(cols * rows) );
		for ( var r = 0; r < rows; r++ )
		{
			var y0 = minY + r * h;
			var y1 = r == rows - 1 ? maxY : minY + (r + 1) * h;
			for ( var c = 0; c < cols; c++ )
			{
				var x0 = minX + c * w;
				var x1 = c == cols - 1 ? maxX : minX + (c + 1) * w;
				var cell = SBGeometry.Box( SBGeometry.Point( x0, y0, minZ ), SBGeometry.Point( x1, y1, maxZ ) );
				if ( cell == "" ) return SBDataValue.Text( "" );
				boxes.Add( cell );
			}
		}
		return SBDataValue.Text( SBDatasets.Pack( boxes ) );
	}

	static SBValue FootprintBox( SBValue pointsArg, double floor, double ceiling, double padding )
	{
		var g = SBGeometry.Decode( pointsArg.Text );
		if ( g is null || g.Kind != "points" ) throw new Exception( "Expected a space points draft." );
		if ( floor >= ceiling ) throw new Exception( "Floor must be strictly below ceiling." );
		Extents( g, out var minX, out var minY, out var maxX, out var maxY );
		var low = SBGeometry.Point( minX - padding, minY - padding, floor );
		var high = SBGeometry.Point( maxX + padding, maxY + padding, ceiling );
		return SBDataValue.Text( low == "" || high == "" ? "" : SBGeometry.Box( low, high ) );
	}

	static double AreaXy( SBValue shapeArg )
	{
		var g = Shape( shapeArg );
		if ( g.Kind == "box" ) return (g.X( 1 ) - g.X( 0 )) * (g.Y( 1 ) - g.Y( 0 ));
		if ( g.Kind == "sphere" ) return Math.PI * g.Radius * g.Radius;
		var sum = 0.0;
		var a = g.Count - 1;
		for ( var b = 0; b < g.Count; b++ )
		{
			sum += g.X( a ) * g.Y( b ) - g.X( b ) * g.Y( a );
			a = b;
		}
		return Math.Abs( sum ) * 0.5;
	}

	static SBValue PointInAny( SBValue zonesArg, SBValue pointArg )
	{
		var zones = SBDatasets.Fields( zonesArg.Text );
		var p = SBGeometry.Single( pointArg.Text );
		if ( p is null ) throw new Exception( "Expected a valid space point." );
		for ( var i = 0; i < zones.Count; i++ )
		{
			var shape = SBGeometry.Decode( zones[i] );
			if ( shape is null || shape.Kind == "points" ) throw new Exception( "Zone entries must be boxes, spheres or prisms." );
			if ( shape.Includes( p ) ) return SBDataValue.Int( i );
		}
		return SBDataValue.Int( -1 );
	}

	static SBValue NearestZone( SBValue zonesArg, SBValue pointArg )
	{
		var zones = SBDatasets.Fields( zonesArg.Text );
		if ( zones.Count == 0 ) throw new Exception( "Expected at least one zone." );
		var p = SBSpatialVector.Read( pointArg );
		var best = -1.0;
		var index = 0;
		for ( var i = 0; i < zones.Count; i++ )
		{
			var g = SBGeometry.Decode( zones[i] );
			if ( g is null || (g.Kind != "box" && g.Kind != "sphere") )
				throw new Exception( "Nearest zone requires boxes or spheres." );
			double d2;
			if ( g.Kind == "sphere" )
			{
				var d = Math.Max( 0.0, p.Sub( SBSpatialVector.At( g, 0 ) ).Length - g.Radius );
				d2 = d * d;
			}
			else
			{
				var dx = Math.Max( 0.0, Math.Max( g.X( 0 ) - p.X, p.X - g.X( 1 ) ) );
				var dy = Math.Max( 0.0, Math.Max( g.Y( 0 ) - p.Y, p.Y - g.Y( 1 ) ) );
				var dz = Math.Max( 0.0, Math.Max( g.Z( 0 ) - p.Z, p.Z - g.Z( 1 ) ) );
				d2 = dx * dx + dy * dy + dz * dz;
			}
			if ( best >= 0 && d2 >= best ) continue;
			best = d2;
			index = i;
		}
		return SBDataValue.Int( index );
	}

	// ---- radar.* ----

	static SBValue Bearing( SBValue originArg, SBValue targetArg, double northYaw )
	{
		var o = SBSpatialVector.Read( originArg );
		var t = SBSpatialVector.Read( targetArg );
		var dx = t.X - o.X;
		var dy = t.Y - o.Y;
		if ( dx == 0 && dy == 0 ) return Number( -1 );
		var yaw = Math.Atan2( dy, dx ) * (180.0 / Math.PI);
		return Number( Wrap360( northYaw - yaw ) );
	}

	static readonly string[] Card4 = new[] { "N", "E", "S", "W" };
	static readonly string[] Card8 = new[] { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };
	static readonly string[] Card16 = new[] { "N", "NNE", "NE", "ENE", "E", "ESE", "SE", "SSE", "S", "SSW", "SW", "WSW", "W", "WNW", "NW", "NNW" };

	static SBValue Cardinal( double bearing, long points )
	{
		if ( points != 4 && points != 8 && points != 16 )
			throw new Exception( "Compass points must be 4, 8 or 16." );
		var b = Wrap360( bearing );
		var step = 360.0 / points;
		var index = (int)Math.Floor( Wrap360( b + step * 0.5 ) / step );
		if ( index >= points ) index = 0;
		var names = points == 4 ? Card4 : points == 8 ? Card8 : Card16;
		return SBDataValue.Text( names[index] );
	}

	static double RelativeBearing( SBSpatialVector origin, double yaw, SBSpatialVector target )
	{
		var dx = target.X - origin.X;
		var dy = target.Y - origin.Y;
		if ( dx == 0 && dy == 0 ) return 0.0;
		var rad = (yaw % 360.0) * (Math.PI / 180.0);
		var fx = Math.Cos( rad );
		var fy = Math.Sin( rad );
		var right = dx * fy - dy * fx;
		var forward = dx * fx + dy * fy;
		return Wrap180( Math.Atan2( right, forward ) * (180.0 / Math.PI) );
	}

	static SBValue ClockSector( SBValue originArg, double yaw, SBValue targetArg )
	{
		var o = SBSpatialVector.Read( originArg );
		var t = SBSpatialVector.Read( targetArg );
		if ( o.X == t.X && o.Y == t.Y ) return SBDataValue.Int( 0 );
		var rel = Wrap360( RelativeBearing( o, yaw, t ) );
		var sector = (int)Math.Floor( Wrap360( rel + 15.0 ) / 30.0 );
		if ( sector >= 12 ) sector = 0;
		return SBDataValue.Int( sector == 0 ? 12 : sector );
	}

	static SBValue BlipXy( SBValue originArg, double yaw, SBValue targetArg, double range, bool clamp )
	{
		var o = SBSpatialVector.Read( originArg );
		var t = SBSpatialVector.Read( targetArg );
		var dx = t.X - o.X;
		var dy = t.Y - o.Y;
		var rad = (yaw % 360.0) * (Math.PI / 180.0);
		var fx = Math.Cos( rad );
		var fy = Math.Sin( rad );
		var rx = (dx * fy - dy * fx) / range;
		var ry = (dx * fx + dy * fy) / range;
		if ( clamp )
		{
			var len2 = rx * rx + ry * ry;
			if ( len2 > 1.0 )
			{
				var scale = 1.0 / Math.Sqrt( len2 );
				rx *= scale;
				ry *= scale;
			}
		}
		return PackNumbers( rx, ry );
	}

	static SBValue BlipPolar( SBValue originArg, double yaw, SBValue targetArg, double range, bool clamp )
	{
		var o = SBSpatialVector.Read( originArg );
		var t = SBSpatialVector.Read( targetArg );
		var dx = t.X - o.X;
		var dy = t.Y - o.Y;
		var dist = Math.Sqrt( dx * dx + dy * dy ) / range;
		if ( clamp && dist > 1.0 ) dist = 1.0;
		var angle = RelativeBearing( o, yaw, t );
		return PackNumbers( angle, dist );
	}

	static SBValue RangeRing( double distance, double maxRange, long rings )
	{
		if ( rings < 1 || rings > 64 ) throw new Exception( "Radar ring count must be 1 to 64." );
		if ( distance > maxRange ) return SBDataValue.Int( -1 );
		if ( distance == maxRange ) return SBDataValue.Int( rings - 1 );
		return SBDataValue.Int( Math.Min( rings - 1, (long)Math.Floor( distance / maxRange * rings ) ) );
	}

	static SBValue InSweep( List<SBValue> args )
	{
		var o = SBSpatialVector.Read( args[0] );
		var t = SBSpatialVector.Read( args[1] );
		var sweep = Wrap360( Read( args[2] ) );
		var width = Positive( args[3] );
		if ( width > 360.0 ) throw new Exception( "Beam width cannot exceed 360 degrees." );
		var range = Positive( args[4] );
		var northYaw = args.Count > 5 ? Read( args[5] ) : 90.0;
		var dx = t.X - o.X;
		var dy = t.Y - o.Y;
		if ( dx * dx + dy * dy > range * range ) return SBDataValue.Bool( false );
		if ( dx == 0 && dy == 0 ) return SBDataValue.Bool( true );
		var targetBearing = Wrap360( northYaw - Math.Atan2( dy, dx ) * (180.0 / Math.PI) );
		var diff = Math.Abs( Wrap180( targetBearing - sweep ) );
		return SBDataValue.Bool( diff <= width * 0.5 + 1e-12 );
	}

	static SBValue SignalStrength( List<SBValue> args )
	{
		var dist = Nonnegative( args[0] );
		var maxRange = Positive( args[1] );
		var exp = args.Count > 2 ? Positive( args[2] ) : 2.0;
		var linear = Math.Clamp( 1.0 - dist / maxRange, 0.0, 1.0 );
		return Number( Math.Pow( linear, exp ) );
	}

	static SBValue ElevationBand( SBValue originArg, SBValue targetArg, double threshold )
	{
		var o = SBSpatialVector.Read( originArg );
		var t = SBSpatialVector.Read( targetArg );
		var dz = t.Z - o.Z;
		if ( dz > threshold ) return SBDataValue.Int( 1 );
		if ( dz < -threshold ) return SBDataValue.Int( -1 );
		return SBDataValue.Int( 0 );
	}

	static SBValue DopplerClosing( SBValue originArg, SBValue velAArg, SBValue targetArg, SBValue velBArg )
	{
		var o = SBSpatialVector.Read( originArg );
		var va = SBSpatialVector.Read( velAArg );
		var t = SBSpatialVector.Read( targetArg );
		var vb = SBSpatialVector.Read( velBArg );
		var dx = t.X - o.X;
		var dy = t.Y - o.Y;
		var dist = Math.Sqrt( dx * dx + dy * dy );
		if ( dist == 0 ) return Number( 0 );
		return Number( ((va.X - vb.X) * dx + (va.Y - vb.Y) * dy) / dist );
	}

	static SBValue SectorIndex( double bearing, long sectors )
	{
		if ( sectors < 2 || sectors > 360 ) throw new Exception( "Sector count must be 2 to 360." );
		var b = Wrap360( bearing );
		var step = 360.0 / sectors;
		var idx = (long)Math.Floor( Wrap360( b + step * 0.5 ) / step );
		if ( idx >= sectors ) idx = 0;
		return SBDataValue.Int( idx );
	}

	static SBValue CompassOffset( double bearing, double centerBearing, double halfFov )
	{
		if ( halfFov <= 0 || halfFov > 180.0 ) throw new Exception( "Compass half FOV must be in (0, 180]." );
		var delta = Wrap180( Wrap360( bearing ) - Wrap360( centerBearing ) );
		return Number( delta / halfFov );
	}
}
