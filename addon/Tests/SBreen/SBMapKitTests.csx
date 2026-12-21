public static class SBMapKitTests
{
	static SBValue S( string text ) => SBDataValue.Text( text );
	static SBValue N( double value ) => SBDataValue.Number( value );
	static SBValue I( long value ) => SBDataValue.Int( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );

	static List<SBValue> Args( SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null )
	{
		var args = new List<SBValue> { a };
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		if ( e is not null ) args.Add( e );
		if ( f is not null ) args.Add( f );
		return args;
	}

	static void Check( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null )
	{
		var actual = SBMapKit.Call( name, Args( a, b, c, d, e, f ) );
		if ( actual.Kind == expected.Kind )
		{
			if ( actual.Text == expected.Text ) return;
			if ( expected.Kind == "number" && SuperuserArgumentParser.IsNumber( actual.Text )
				&& Math.Abs( SuperuserArgumentParser.ReadNumber( actual.Text ) - SuperuserArgumentParser.ReadNumber( expected.Text ) ) < 1e-9 ) return;
		}
		failures.Add( name + ": expected " + expected.Kind + " " + expected.Text + ", got " + actual.Kind + " " + actual.Text );
	}

	static void CheckPair( List<string> failures, string name, double x, double y, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null )
	{
		var actual = SBMapKit.Call( name, Args( a, b, c, d, e ) );
		if ( actual.Kind != "string" ) { failures.Add( name + ": expected packed string" ); return; }
		var fields = SBDatasets.Fields( actual.Text );
		if ( fields.Count != 2 ) { failures.Add( name + ": expected 2 packed items, got " + fields.Count ); return; }
		var ax = SuperuserArgumentParser.ReadNumber( fields[0] );
		var ay = SuperuserArgumentParser.ReadNumber( fields[1] );
		if ( Math.Abs( ax - x ) > 1e-9 || Math.Abs( ay - y ) > 1e-9 )
			failures.Add( name + ": expected (" + x + "," + y + "), got (" + fields[0] + "," + fields[1] + ")" );
	}

	static void Reject( List<string> failures, string name, string reason, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null )
	{
		try { SBMapKit.Call( name, Args( a, b, c, d, e ) ); failures.Add( name + " accepted invalid input: " + reason ); }
		catch ( Exception error ) { if ( !error.Message.Contains( reason ) ) failures.Add( name + ": " + error.Message ); }
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		MapGrid( failures );
		ZoneCalc( failures );
		Radar( failures );
		Boundaries( failures );
		return failures;
	}

	static void MapGrid( List<string> f )
	{
		var box = S( "box:0,0,0;100,200,50" );
		var square = S( "box:0,0,0;100,100,20" );
		Check( f, "mapgrid.square_bounds", S( "box:-50,0,0;150,200,50" ), box );
		Check( f, "mapgrid.square_bounds", S( "box:-10,0,0;10,20,1" ), S( "-10,0,0;10,20,0" ) );
		Check( f, "mapgrid.square_bounds", S( "" ), S( "1,2,3" ) );
		Check( f, "mapgrid.pad_bounds", S( "box:-10,-20,0;110,220,50" ), box, N( 0.1 ) );
		CheckPair( f, "mapgrid.world_to_uv", 0.25, 0.5, box, S( "25,100,10" ) );
		CheckPair( f, "mapgrid.world_to_uv", 1.5, -0.25, box, S( "150,-50,0" ), B( false ) );
		CheckPair( f, "mapgrid.world_to_uv", 1.0, 0.0, box, S( "150,-50,0" ), B( true ) );
		Check( f, "mapgrid.uv_to_world", S( "25,100,25" ), box, N( 0.25 ), N( 0.5 ) );
		Check( f, "mapgrid.uv_to_world", S( "25,100,12" ), box, N( 0.25 ), N( 0.5 ), N( 12 ) );
		CheckPair( f, "mapgrid.minimap_uv", 0.75, 0.5, S( "0,0,0" ), S( "50,0,0" ), N( 100 ) );
		CheckPair( f, "mapgrid.minimap_uv", 0.5, 0.75, S( "0,0,0" ), S( "50,0,0" ), N( 100 ), N( 0 ) );
		CheckPair( f, "mapgrid.minimap_uv", 1.0, 0.5, S( "0,0,0" ), S( "300,0,0" ), N( 100 ), N( 90 ), B( true ) );
		Check( f, "mapgrid.zoom_span", N( 500 ), N( 1000 ), N( 2 ) );
		Check( f, "mapgrid.zoom_span", N( 400 ), N( 1000 ), N( 4 ), N( 400 ), N( 800 ) );
		Check( f, "mapgrid.scale_per_pixel", N( 0.5 ), box, N( 400 ) );
		CheckPair( f, "mapgrid.grid_span", 4, 8, box, N( 25 ) );
		CheckPair( f, "mapgrid.cell_size", 25, 20, box, I( 4 ), I( 10 ) );
		CheckPair( f, "mapgrid.cell_at", 1, 2, square, S( "35,65,0" ), I( 4 ), I( 4 ) );
		CheckPair( f, "mapgrid.cell_at", 3, 3, square, S( "100,100,0" ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.cell_at", S( "" ), square, S( "120,50,0" ), I( 4 ), I( 4 ) );
		CheckPair( f, "mapgrid.cell_at", 3, 0, square, S( "120,-5,0" ), I( 4 ), I( 4 ), B( true ) );
		Check( f, "mapgrid.cell_index", I( 9 ), square, S( "35,65,0" ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.cell_index", I( -1 ), square, S( "-1,50,0" ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.cell_bounds", S( "box:25,50,0;50,75,20" ), square, I( 1 ), I( 2 ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.cell_center", S( "37.5,62.5,10" ), square, I( 1 ), I( 2 ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.cell_label", S( "B2" ), I( 1 ), I( 2 ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.cell_label", S( "B3" ), I( 1 ), I( 2 ), I( 4 ), I( 4 ), B( false ) );
		Check( f, "mapgrid.cell_label", S( "AA1" ), I( 26 ), I( 3 ), I( 30 ), I( 4 ) );
		Check( f, "mapgrid.world_label", S( "B2" ), square, S( "35,65,0" ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.world_label", S( "" ), square, S( "101,65,0" ), I( 4 ), I( 4 ) );
		CheckPair( f, "mapgrid.parse_label", 1, 2, S( "b2" ), I( 4 ), I( 4 ) );
		CheckPair( f, "mapgrid.parse_label", 26, 3, S( "AA1" ), I( 30 ), I( 4 ) );
		Check( f, "mapgrid.parse_label", S( "" ), S( "E1" ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.parse_label", S( "" ), S( "A01" ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.subgrid_label", S( "A1-7" ), square, S( "2,98,0" ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.subgrid_label", S( "D4-3" ), square, S( "98,2,0" ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.cell_neighbors", S( "1:1;1:4;" ), I( 0 ), I( 0 ), I( 4 ), I( 4 ) );
		Check( f, "mapgrid.cell_neighbors", S( "1:1;1:4;1:5;" ), I( 0 ), I( 0 ), I( 4 ), I( 4 ), B( true ) );
	}

	static void ZoneCalc( List<string> f )
	{
		var zero = S( "0,0,0" );
		Check( f, "zonecalc.ring_contains", B( true ), zero, N( 10 ), N( 20 ), S( "15,0,50" ) );
		Check( f, "zonecalc.ring_contains", B( false ), zero, N( 10 ), N( 20 ), S( "15,0,50" ), B( true ) );
		Check( f, "zonecalc.ring_distance", N( -4 ), zero, N( 10 ), N( 20 ), S( "14,0,0" ) );
		Check( f, "zonecalc.ring_distance", N( 3 ), zero, N( 10 ), N( 20 ), S( "7,0,0" ) );
		Check( f, "zonecalc.ring_distance", N( 5 ), zero, N( 10 ), N( 20 ), S( "25,0,0" ) );
		Check( f, "zonecalc.shrink_zone", S( "sphere:50:10,0,0" ), S( "sphere:80:0,0,0" ), S( "sphere:20:20,0,0" ), N( 0.5 ) );
		Check( f, "zonecalc.shrink_zone", S( "box:5,5,0;20,20,10" ), S( "box:0,0,0;20,20,10" ), S( "box:10,10,0;20,20,10" ), N( 0.5 ) );
		Check( f, "zonecalc.shrink_radius", N( 75 ), N( 100 ), N( 0.5 ), N( 75 ) );
		var outer = S( "box:0,0,0;100,100,20" );
		var c1 = SBMapKit.Call( "zonecalc.next_center", Args( outer, N( 20 ), I( 42 ), I( 1 ) ) );
		var c2 = SBMapKit.Call( "zonecalc.next_center", Args( outer, N( 20 ), I( 42 ), I( 1 ) ) );
		if ( c1.Text != c2.Text || !SBGeometry.Contains( S( "box:20,20,0;80,80,20" ).Text, c1.Text ) )
			f.Add( "zonecalc.next_center failed determinism or bounds: " + c1.Text );
		Check( f, "zonecalc.next_center", S( "" ), outer, N( 60 ), I( 1 ), I( 1 ) );
		var prism = S( "prism:0:10:0,0,0;10,0,0;10,10,0;0,10,0" );
		Check( f, "zonecalc.edge_margin", N( 3 ), prism, S( "3,5,99" ) );
		Check( f, "zonecalc.edge_margin", N( -2 ), prism, S( "12,5,0" ) );
		Check( f, "zonecalc.edge_margin", N( 4 ), S( "sphere:10:0,0,0" ), S( "6,0,0" ) );
		Check( f, "zonecalc.height_ok", B( true ), prism, S( "99,99,5" ) );
		Check( f, "zonecalc.height_ok", B( false ), prism, S( "5,5,11" ) );
		Check( f, "zonecalc.clamp_inside", S( "8,8,5" ), S( "box:0,0,0;10,10,10" ), S( "20,9,5" ), N( 2 ) );
		Check( f, "zonecalc.clamp_inside", S( "5,5,5" ), S( "box:0,0,0;10,10,10" ), S( "20,9,5" ), N( 8 ) );
		Check( f, "zonecalc.contains_box", B( true ), S( "box:0,0,0;10,10,10" ), S( "sphere:5:5,5,5" ) );
		Check( f, "zonecalc.contains_box", B( true ), S( "sphere:10:0,0,0" ), S( "box:-5,-5,-5;5,5,5" ) );
		Check( f, "zonecalc.contains_box", B( false ), S( "sphere:8:0,0,0" ), S( "box:-5,-5,-5;5,5,5" ) );
		Check( f, "zonecalc.overlap_fraction", N( 0.25 ), S( "box:0,0,0;10,10,10" ), S( "box:5,0,0;15,5,10" ) );
		Check( f, "zonecalc.overlap_fraction", N( 0.5 ), S( "box:0,0,0;10,10,10" ), S( "box:5,0,20;15,10,30" ), B( true ) );
		Check( f, "zonecalc.split_box", S( "box:0,0,0;4,10,10" ), S( "box:0,0,0;10,10,10" ), S( "x" ), N( 0.4 ), I( 0 ) );
		Check( f, "zonecalc.split_box", S( "box:4,0,0;10,10,10" ), S( "box:0,0,0;10,10,10" ), S( "x" ), N( 0.4 ), I( 1 ) );
		var tiled = SBMapKit.Call( "zonecalc.tile_box", Args( S( "box:0,0,0;10,10,5" ), I( 2 ), I( 2 ) ) );
		if ( SBDatasets.Fields( tiled.Text ).Count != 4 || SBDatasets.Fields( tiled.Text )[3] != "box:5,5,0;10,10,5" )
			f.Add( "zonecalc.tile_box unexpected output: " + tiled.Text );
		Check( f, "zonecalc.footprint_box", S( "box:-2,-2,0;2,2,10" ), S( "0,0,5" ), N( 0 ), N( 10 ), N( 2 ) );
		Check( f, "zonecalc.area_xy", N( 100 ), prism );
		Check( f, "zonecalc.area_xy", N( Math.PI * 25 ), S( "sphere:5:1,2,3" ) );
		var packedZones = SBDatasets.Pack( new List<string> { "box:0,0,0;10,10,10", "sphere:5:30,0,0", prism.Text } );
		Check( f, "zonecalc.point_in_any", I( 1 ), S( packedZones ), S( "32,0,0" ) );
		Check( f, "zonecalc.point_in_any", I( -1 ), S( packedZones ), S( "99,99,0" ) );
		Check( f, "zonecalc.point_in_any", I( -1 ), S( "" ), S( "0,0,0" ) );
		var twoZones = SBDatasets.Pack( new List<string> { "box:0,0,0;10,10,10", "sphere:5:30,0,0" } );
		Check( f, "zonecalc.nearest_zone", I( 1 ), S( twoZones ), S( "24,0,0" ) );
	}

	static void Radar( List<string> f )
	{
		var zero = S( "0,0,0" );
		Check( f, "radar.bearing", N( 0 ), zero, S( "0,10,0" ) );
		Check( f, "radar.bearing", N( 90 ), zero, S( "10,0,0" ) );
		Check( f, "radar.bearing", N( 180 ), zero, S( "0,-10,0" ) );
		Check( f, "radar.bearing", N( 270 ), zero, S( "-10,0,0" ) );
		Check( f, "radar.bearing", N( -1 ), zero, zero );
		Check( f, "radar.yaw_to_bearing", N( 0 ), N( 90 ) );
		Check( f, "radar.yaw_to_bearing", N( 90 ), N( 0 ) );
		Check( f, "radar.bearing_to_yaw", N( -90 ), N( 180 ) );
		Check( f, "radar.cardinal", S( "N" ), N( 355 ) );
		Check( f, "radar.cardinal", S( "NE" ), N( 45 ) );
		Check( f, "radar.cardinal", S( "NNE" ), N( 22.5 ), I( 16 ) );
		Check( f, "radar.cardinal", S( "W" ), N( 270 ), I( 4 ) );
		Check( f, "radar.relative_bearing", N( 90 ), zero, N( 90 ), S( "10,0,0" ) );
		Check( f, "radar.relative_bearing", N( -90 ), zero, N( 90 ), S( "-10,0,0" ) );
		Check( f, "radar.clock_sector", I( 12 ), zero, N( 90 ), S( "0,10,0" ) );
		Check( f, "radar.clock_sector", I( 3 ), zero, N( 90 ), S( "10,0,0" ) );
		Check( f, "radar.clock_sector", I( 0 ), zero, N( 90 ), zero );
		CheckPair( f, "radar.blip_xy", 0.5, 0.0, zero, N( 90 ), S( "50,0,0" ), N( 100 ) );
		CheckPair( f, "radar.blip_xy", 0.6, 0.8, zero, N( 90 ), S( "300,400,0" ), N( 100 ), B( true ) );
		CheckPair( f, "radar.blip_polar", 90.0, 0.5, zero, N( 90 ), S( "50,0,0" ), N( 100 ) );
		Check( f, "radar.range_ring", I( 0 ), N( 24 ), N( 100 ), I( 4 ) );
		Check( f, "radar.range_ring", I( 3 ), N( 100 ), N( 100 ), I( 4 ) );
		Check( f, "radar.range_ring", I( -1 ), N( 101 ), N( 100 ), I( 4 ) );
		Check( f, "radar.in_sweep", B( true ), zero, S( "1,15,0" ), N( 355 ), N( 20 ), N( 50 ) );
		Check( f, "radar.in_sweep", B( false ), zero, S( "1,100,0" ), N( 0 ), N( 20 ), N( 50 ) );
		Check( f, "radar.sweep_angle", N( 90 ), N( 5 ), N( 3 ) );
		Check( f, "radar.signal_strength", N( 0.25 ), N( 50 ), N( 100 ) );
		Check( f, "radar.elevation_band", I( 1 ), zero, S( "0,0,15" ), N( 10 ) );
		Check( f, "radar.elevation_band", I( 0 ), zero, S( "0,0,-10" ), N( 10 ) );
		Check( f, "radar.elevation_band", I( -1 ), zero, S( "0,0,-15" ), N( 10 ) );
		Check( f, "radar.doppler_closing", N( 100 ), zero, S( "100,0,0" ), S( "50,0,0" ), zero );
		Check( f, "radar.doppler_closing", N( -50 ), zero, zero, S( "50,0,0" ), S( "50,0,0" ) );
		Check( f, "radar.sector_index", I( 0 ), N( 350 ), I( 8 ) );
		Check( f, "radar.sector_index", I( 1 ), N( 45 ), I( 8 ) );
		Check( f, "radar.compass_offset", N( -0.5 ), N( 345 ), N( 0 ), N( 30 ) );
		Check( f, "radar.compass_offset", N( 1.5 ), N( 45 ), N( 0 ), N( 30 ) );
	}

	static void Boundaries( List<string> f )
	{
		var box = S( "box:0,0,0;10,10,10" );
		var zero = S( "0,0,0" );
		Reject( f, "mapgrid.pad_bounds", "ratio", box, N( -0.5 ) );
		Reject( f, "mapgrid.cell_at", "dimension", box, zero, I( 0 ), I( 4 ) );
		Reject( f, "mapgrid.cell_center", "outside", box, I( 4 ), I( 0 ), I( 4 ), I( 4 ) );
		Reject( f, "mapgrid.zoom_span", "exceed", N( 100 ), N( 1 ), N( 50 ), N( 10 ) );
		Reject( f, "zonecalc.ring_contains", "Inner", zero, N( 20 ), N( 10 ), zero );
		Reject( f, "zonecalc.shrink_radius", "factor", N( 100 ), N( 1.1 ) );
		Reject( f, "zonecalc.shrink_radius", "Minimum", N( 50 ), N( 0.5 ), N( 60 ) );
		Reject( f, "zonecalc.split_box", "Axis", box, S( "w" ), N( 0.5 ), I( 0 ) );
		Reject( f, "zonecalc.split_box", "ratio", box, S( "x" ), N( 1 ), I( 0 ) );
		Reject( f, "zonecalc.tile_box", "32", box, I( 4 ), I( 9 ) );
		Reject( f, "zonecalc.footprint_box", "Floor", zero, N( 10 ), N( 10 ) );
		Reject( f, "zonecalc.nearest_zone", "at least one", S( "" ), zero );
		Reject( f, "radar.cardinal", "4, 8 or 16", N( 0 ), I( 12 ) );
		Reject( f, "radar.range_ring", "64", N( 0 ), N( 100 ), I( 65 ) );
		Reject( f, "radar.in_sweep", "positive", zero, zero, N( 0 ), N( 0 ), N( 10 ) );
		Reject( f, "radar.in_sweep", "Beam", zero, zero, N( 0 ), N( 361 ), N( 10 ) );
		Reject( f, "radar.compass_offset", "FOV", N( 0 ), N( 0 ), N( 181 ) );
		Reject( f, "radar.sector_index", "Sector", N( 0 ), I( 1 ) );
		Reject( f, "radar.unknown", "Unknown", zero );
	}
}
