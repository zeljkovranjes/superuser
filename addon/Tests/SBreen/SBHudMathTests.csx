public static class SBHudMathTests
{
	static SBValue N( double value ) => SBDataValue.Number( value );
	static SBValue I( long value ) => SBDataValue.Int( value );
	static SBValue S( string value ) => SBDataValue.Text( value );
	static SBValue B( bool value ) => SBDataValue.Bool( value );

	static List<SBValue> Pack( SBValue a, SBValue b, SBValue c, SBValue d, SBValue e, SBValue f, SBValue g, SBValue h, SBValue i )
	{
		var list = new List<SBValue> { a };
		if ( b is not null ) list.Add( b );
		if ( c is not null ) list.Add( c );
		if ( d is not null ) list.Add( d );
		if ( e is not null ) list.Add( e );
		if ( f is not null ) list.Add( f );
		if ( g is not null ) list.Add( g );
		if ( h is not null ) list.Add( h );
		if ( i is not null ) list.Add( i );
		return list;
	}

	static void Check( List<string> failures, string name, SBValue expected, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null, SBValue g = null, SBValue h = null, SBValue i = null )
	{
		var actual = SBHudMath.Call( name, Pack( a, b, c, d, e, f, g, h, i ) );
		if ( actual.Kind != expected.Kind || actual.Text != expected.Text )
			failures.Add( name + ": expected " + expected.Kind + " " + expected.Text + ", got " + actual.Kind + " " + actual.Text );
	}

	static void Reject( List<string> failures, string name, SBValue a, SBValue b = null, SBValue c = null, SBValue d = null, SBValue e = null, SBValue f = null, SBValue g = null, SBValue h = null, SBValue i = null )
	{
		try { SBHudMath.Call( name, Pack( a, b, c, d, e, f, g, h, i ) ); failures.Add( name + " accepted invalid arguments." ); }
		catch ( Exception ) { }
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		HudOps( failures );
		RectOps( failures );
		GridOps( failures );
		Failures( failures );
		return failures;
	}

	static void HudOps( List<string> failures )
	{
		Check( failures, "hudmath.screen_scale", N( 48 ), N( 16 ), N( 1920 ) );
		Check( failures, "hudmath.screen_scale", N( 32 ), N( 16 ), N( 2560 ), N( 1280 ) );
		Check( failures, "hudmath.scale", N( 15 ), N( 10 ), N( 2560 ), N( 1080 ), N( 1280 ), N( 720 ) );
		Check( failures, "hudmath.scale", N( 15 ), N( 10 ), N( 2560 ), N( 1080 ), N( 1280 ), N( 720 ), S( "height" ) );
		Check( failures, "hudmath.scale", N( 20 ), N( 10 ), N( 2560 ), N( 1080 ), N( 1280 ), N( 720 ), S( "cover" ) );
		Check( failures, "hudmath.scale", N( 20 ), N( 10 ), N( 2560 ), N( 1080 ), N( 1280 ), N( 720 ), S( "width" ) );
		Check( failures, "hudmath.snap_pixel", N( 13 ), N( 12.5 ) );
		Check( failures, "hudmath.snap_pixel", N( -1 ), N( -0.5 ) );
		Check( failures, "hudmath.snap_pixel", N( 12.5 ), N( 12.26 ), N( 2 ) );
		Check( failures, "hudmath.aspect_size", N( 1920 ), N( 1080 ), N( 16 ), N( 9 ) );
		Check( failures, "hudmath.aspect_size", N( 1080 ), N( 1920 ), N( 16 ), N( 9 ), S( "height" ) );
		Check( failures, "hudmath.safe_zone", S( "96,54,1728,972" ), N( 1920 ), N( 1080 ), N( 0.05 ) );
		Check( failures, "hudmath.clamp_axis", N( 80 ), N( 120 ), N( 40 ), N( 10 ), N( 110 ) );
		Check( failures, "hudmath.clamp_axis", N( 10 ), N( 5 ), N( 200 ), N( 10 ), N( 100 ) );
		Check( failures, "hudmath.flip_axis", N( 1592 ), N( 1800 ), N( 200 ), N( 8 ), N( 0 ), N( 1920 ), B( true ) );
		Check( failures, "hudmath.flip_axis", N( 108 ), N( 100 ), N( 200 ), N( 8 ), N( 0 ), N( 1920 ), B( false ) );
		Check( failures, "hudmath.scroll_clamp", N( 400 ), N( 900 ), N( 200 ), N( 600 ) );
		Check( failures, "hudmath.scroll_clamp", N( 0 ), N( 50 ), N( 400 ), N( 300 ) );
		Check( failures, "hudmath.scroll_thumb_size", N( 50 ), N( 200 ), N( 800 ), N( 200 ) );
		Check( failures, "hudmath.scroll_thumb_size", N( 16 ), N( 10 ), N( 1000 ), N( 200 ), N( 16 ) );
		Check( failures, "hudmath.scroll_thumb_size", N( 200 ), N( 500 ), N( 300 ), N( 200 ) );
		Check( failures, "hudmath.scroll_thumb_pos", N( 75 ), N( 300 ), N( 200 ), N( 800 ), N( 200 ), N( 50 ) );
		Check( failures, "hudmath.scroll_thumb_pos", N( 0 ), N( 50 ), N( 300 ), N( 200 ), N( 200 ), N( 200 ) );
		Check( failures, "hudmath.scroll_into_view", N( 170 ), N( 100 ), N( 200 ), N( 320 ), N( 40 ), N( 10 ) );
		Check( failures, "hudmath.scroll_into_view", N( 40 ), N( 100 ), N( 200 ), N( 50 ), N( 40 ), N( 10 ) );
		Check( failures, "hudmath.scroll_into_view", N( 100 ), N( 100 ), N( 200 ), N( 120 ), N( 40 ) );
		Check( failures, "hudmath.scroll_into_view", N( 50 ), N( 50 ), N( 100 ), N( 50 ), N( 250 ) );
	}

	static void RectOps( List<string> failures )
	{
		var box = S( "10,20,100,50" );
		Check( failures, "rect.valid", B( true ), box );
		Check( failures, "rect.valid", B( false ), S( "10,20,100,-1" ) );
		Check( failures, "rect.valid", B( false ), S( "10,20,100" ) );
		Check( failures, "rect.valid", B( false ), S( "10, 20, 30, 40" ) );
		Check( failures, "rect.make", box, N( 10 ), N( 20 ), N( 100 ), N( 50 ) );
		Check( failures, "rect.field", N( 110 ), box, S( "right" ) );
		Check( failures, "rect.field", N( 70 ), box, S( "bottom" ) );
		Check( failures, "rect.field", N( 60 ), box, S( "cx" ) );
		Check( failures, "rect.field", N( 45 ), box, S( "cy" ) );
		Check( failures, "rect.field", N( 5000 ), box, S( "area" ) );
		Check( failures, "rect.field", N( 300 ), box, S( "perimeter" ) );
		Check( failures, "rect.field", N( 2 ), box, S( "aspect" ) );
		Check( failures, "rect.translate", S( "25,15,100,50" ), box, N( 15 ), N( -5 ) );
		Check( failures, "rect.inset", S( "20,30,80,30" ), box, N( 10 ) );
		Check( failures, "rect.inset", S( "20,25,80,40" ), box, N( 10 ), N( 5 ) );
		Check( failures, "rect.inset", S( "15,25,85,35" ), box, N( 5 ), N( 5 ), N( 10 ), N( 10 ) );
		Check( failures, "rect.inset", S( "6,16,108,58" ), box, N( -4 ) );
		Check( failures, "rect.inset", S( "60,45,0,0" ), box, N( 80 ), N( 40 ) );
		Check( failures, "rect.resize_anchor", S( "30,30,80,40" ), box, N( 80 ), N( 40 ), S( "bottom_right" ) );
		Check( failures, "rect.resize_anchor", S( "20,25,80,40" ), box, N( 80 ), N( 40 ), S( "center" ) );
		Check( failures, "rect.anchor", S( "82,54,20,10" ), box, N( 20 ), N( 10 ), S( "bottom_right" ), N( 8 ), N( 6 ) );
		Check( failures, "rect.anchor", S( "50,40,20,10" ), box, N( 20 ), N( 10 ), S( "center" ), N( 8 ), N( 6 ) );
		Check( failures, "rect.align_outside", S( "114,20,40,20" ), box, N( 40 ), N( 20 ), S( "right" ), N( 4 ), N( 0 ) );
		Check( failures, "rect.align_outside", S( "40,0,40,12" ), box, N( 40 ), N( 12 ), S( "top" ), N( 8 ), N( 0.5 ) );
		Check( failures, "rect.fit", S( "35,20,50,50" ), N( 200 ), N( 200 ), box );
		Check( failures, "rect.fit", S( "10,-5,100,100" ), N( 200 ), N( 200 ), box, S( "cover" ) );
		Check( failures, "rect.fit", S( "10,20,20,20" ), N( 20 ), N( 20 ), box, S( "scale_down" ), S( "top_left" ) );
		Check( failures, "rect.fit", box, N( 20 ), N( 20 ), box, S( "stretch" ) );
		Check( failures, "rect.subrect", S( "35,30,50,25" ), box, N( 0.25 ), N( 0.2 ), N( 0.5 ), N( 0.5 ) );
		Check( failures, "rect.clip", S( "50,30,60,40" ), box, S( "50,30,100,100" ) );
		Check( failures, "rect.clip", S( "0,0,0,0" ), box, S( "110,20,20,20" ) );
		Check( failures, "rect.clamp", S( "80,50,40,30" ), S( "120,80,40,30" ), S( "0,0,120,80" ) );
		Check( failures, "rect.union", S( "0,10,110,60" ), box, S( "0,10,20,20" ) );
		Check( failures, "rect.intersects", B( true ), box, S( "100,60,20,20" ) );
		Check( failures, "rect.intersects", B( false ), box, S( "110,20,20,20" ) );
		Check( failures, "rect.inside", B( true ), S( "20,30,80,30" ), box );
		Check( failures, "rect.inside", B( false ), S( "20,30,95,30" ), box );
		Check( failures, "rect.contains", B( true ), box, N( 10 ), N( 20 ) );
		Check( failures, "rect.contains", B( false ), box, N( 110 ), N( 20 ) );
		Check( failures, "rect.contains", B( false ), S( "0,0,0,10" ), N( 0 ), N( 0 ) );
		Check( failures, "rect.distance", N( 0 ), box, N( 110 ), N( 70 ) );
		Check( failures, "rect.distance", N( 5 ), box, N( 7 ), N( 16 ) );
		Check( failures, "rect.edge_hit", S( "top_left" ), box, N( 12 ), N( 22 ), N( 6 ) );
		Check( failures, "rect.edge_hit", S( "inside" ), box, N( 50 ), N( 45 ), N( 6 ) );
		Check( failures, "rect.edge_hit", S( "bottom_right" ), box, N( 108 ), N( 68 ), N( 6 ) );
		Check( failures, "rect.edge_hit", S( "" ), box, N( 110 ), N( 68 ), N( 6 ) );
		Check( failures, "rect.local_fraction", N( 0.75 ), box, N( 85 ), N( 45 ), S( "x" ) );
		Check( failures, "rect.local_fraction", N( 1.5 ), box, N( 85 ), N( 95 ), S( "y" ), B( false ) );
		Check( failures, "rect.split", S( "11:10,20,30,50;11:48,20,62,50;" ), box, S( "left" ), N( 30 ), N( 8 ) );
		Check( failures, "rect.split", S( "12:10,55,100,15;12:10,20,100,30;" ), box, S( "bottom" ), N( 15 ), N( 5 ) );
		Check( failures, "rect.distribute", S( "11:10,20,28,50;11:46,20,28,50;11:82,20,28,50;" ), box, I( 3 ), S( "x" ), N( 8 ) );
		Check( failures, "rect.columns", S( "11:10,20,20,50;11:34,20,48,50;11:86,20,24,50;" ), box, S( "20, 2fr, 1fr" ), N( 4 ) );
		Check( failures, "rect.rows", S( "13:10,20,100,8.4;16:10,32.4,100,18.6;12:10,55,100,15;" ), box, S( "20%, 1fr, 15" ), N( 4 ) );
		var cols = SBHudMath.Call( "rect.columns", new List<SBValue> { box, S( "20, 1fr, 30" ), N( 5 ) } );
		Check( failures, "rect.hit_index", I( 1 ), cols, N( 50 ), N( 40 ) );
		Check( failures, "rect.hit_index", I( -1 ), cols, N( 32 ), N( 40 ) );
	}

	static void GridOps( List<string> failures )
	{
		var r = S( "10,20,100,70" );
		Check( failures, "grid.columns_fit", I( 3 ), N( 100 ), N( 32 ), N( 2 ) );
		Check( failures, "grid.columns_fit", I( 0 ), N( 10 ), N( 32 ), N( 2 ), I( 0 ), I( 8 ) );
		Check( failures, "grid.rows_for", I( 3 ), I( 7 ), I( 3 ) );
		Check( failures, "grid.rows_for", I( 0 ), I( 0 ), I( 4 ) );
		Check( failures, "grid.col", I( 2 ), I( 7 ), I( 5 ) );
		Check( failures, "grid.row", I( 1 ), I( 7 ), I( 5 ) );
		Check( failures, "grid.index", I( 7 ), I( 2 ), I( 1 ), I( 5 ), I( 3 ) );
		Check( failures, "grid.index", I( -1 ), I( 5 ), I( 1 ), I( 5 ), I( 3 ) );
		Check( failures, "grid.content_rect", S( "4,8,108,74" ), N( 4 ), N( 8 ), I( 3 ), I( 2 ), N( 32 ), N( 32 ), N( 6 ), N( 10 ) );
		Check( failures, "grid.cell", S( "65,60,45,30" ), r, I( 2 ), I( 2 ), I( 3 ), N( 10 ), N( 10 ) );
		Check( failures, "grid.span", S( "10,20,100,30" ), r, I( 2 ), I( 2 ), I( 0 ), I( 0 ), I( 2 ), I( 1 ), N( 10 ), N( 10 ) );
		Check( failures, "grid.cells", S( "11:10,20,45,30;11:65,20,45,30;11:10,60,45,30;" ), r, I( 2 ), I( 2 ), I( 3 ), N( 10 ), N( 10 ) );
		Check( failures, "grid.flow_cell", S( "56,66,40,40" ), r, N( 40 ), N( 40 ), I( 3 ), N( 6 ), N( 6 ) );
		Check( failures, "grid.hit_index", I( 3 ), r, I( 2 ), I( 2 ), N( 70 ), N( 65 ), N( 10 ), N( 10 ) );
		Check( failures, "grid.hit_index", I( -1 ), r, I( 2 ), I( 2 ), N( 58 ), N( 65 ), N( 10 ), N( 10 ) );
		Check( failures, "grid.flow_hit", I( 2 ), r, N( 40 ), N( 40 ), I( 4 ), N( 20 ), N( 70 ), N( 6 ), N( 6 ) );
		Check( failures, "grid.flow_hit", I( -1 ), r, N( 40 ), N( 40 ), I( 3 ), N( 60 ), N( 70 ), N( 6 ), N( 6 ) );
		Check( failures, "grid.step", I( 1 ), I( 0 ), I( 3 ), I( 7 ), S( "right" ) );
		Check( failures, "grid.step", I( 0 ), I( 6 ), I( 3 ), I( 7 ), S( "down" ), B( true ) );
		Check( failures, "grid.step", I( 4 ), I( 1 ), I( 3 ), I( 7 ), S( "up" ), B( true ) );
		Check( failures, "grid.step", I( 6 ), I( 6 ), I( 3 ), I( 7 ), S( "left" ), B( false ) );
		Check( failures, "grid.visible_first", I( 4 ), N( 45 ), N( 40 ), N( 10 ), I( 4 ) );
		Check( failures, "grid.visible_last", I( -1 ), N( 45 ), N( 4 ), N( 40 ), N( 10 ), I( 4 ), I( 20 ) );
		Check( failures, "grid.visible_last", I( 11 ), N( 45 ), N( 60 ), N( 40 ), N( 10 ), I( 4 ), I( 20 ) );
	}

	static void Failures( List<string> failures )
	{
		Reject( failures, "hudmath.screen_scale", N( 10 ), N( 0 ) );
		Reject( failures, "hudmath.scale", N( 10 ), N( 100 ), N( 100 ), N( 100 ), N( 100 ), S( "bad" ) );
		Reject( failures, "hudmath.snap_pixel", N( 10 ), N( 0 ) );
		Reject( failures, "hudmath.snap_pixel", S( "NaN" ) );
		Reject( failures, "hudmath.aspect_size", N( -1 ), N( 16 ), N( 9 ) );
		Reject( failures, "hudmath.safe_zone", N( 1920 ), N( 1080 ), N( 0.5 ) );
		Reject( failures, "hudmath.clamp_axis", N( 0 ), N( -1 ), N( 0 ), N( 100 ) );
		Reject( failures, "hudmath.flip_axis", N( 0 ), N( 10 ), N( -1 ), N( 0 ), N( 100 ) );
		Reject( failures, "hudmath.scroll_clamp", N( 0 ), N( -1 ), N( 100 ) );
		Reject( failures, "hudmath.scroll_thumb_size", N( 10 ), N( 100 ), N( -1 ) );
		Reject( failures, "hudmath.scroll_thumb_pos", N( 0 ), N( 10 ), N( 100 ), N( -1 ), N( 10 ) );
		Reject( failures, "hudmath.scroll_into_view", N( 0 ), N( 10 ), N( 0 ), N( 10 ), N( -1 ) );

		var r = S( "0,0,10,10" );
		Reject( failures, "rect.make", N( 0 ), N( 0 ), N( -1 ), N( 10 ) );
		Reject( failures, "rect.field", r, S( "unknown" ) );
		Reject( failures, "rect.field", S( "0,0,10,0" ), S( "aspect" ) );
		Reject( failures, "rect.translate", S( "bad" ), N( 1 ), N( 1 ) );
		Reject( failures, "rect.resize_anchor", r, N( 10 ), N( 10 ), S( "middle" ) );
		Reject( failures, "rect.anchor", r, N( -1 ), N( 5 ), S( "center" ) );
		Reject( failures, "rect.align_outside", r, N( 5 ), N( 5 ), S( "diagonal" ) );
		Reject( failures, "rect.align_outside", r, N( 5 ), N( 5 ), S( "top" ), N( 0 ), N( 1.5 ) );
		Reject( failures, "rect.fit", N( 0 ), N( 10 ), r );
		Reject( failures, "rect.subrect", r, N( 0 ), N( 0 ), N( -0.1 ), N( 1 ) );
		Reject( failures, "rect.edge_hit", r, N( 5 ), N( 5 ), N( 0 ) );
		Reject( failures, "rect.local_fraction", S( "0,0,0,10" ), N( 0 ), N( 0 ), S( "x" ) );
		Reject( failures, "rect.split", r, S( "center" ), N( 5 ) );
		Reject( failures, "rect.distribute", r, I( 33 ), S( "x" ) );
		Reject( failures, "rect.columns", r, S( "0fr" ) );
		Reject( failures, "rect.rows", r, S( "101%" ) );
		Reject( failures, "rect.columns", r, S( "1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1" ) );
		Reject( failures, "rect.hit_index", S( "3:bad;" ), N( 0 ), N( 0 ) );

		Reject( failures, "grid.columns_fit", N( 100 ), N( 0 ) );
		Reject( failures, "grid.columns_fit", N( 100 ), N( 10 ), N( 0 ), I( 5 ), I( 3 ) );
		Reject( failures, "grid.rows_for", I( -1 ), I( 2 ) );
		Reject( failures, "grid.col", I( -1 ), I( 2 ) );
		Reject( failures, "grid.row", I( 0 ), I( 0 ) );
		Reject( failures, "grid.index", I( 0 ), I( 0 ), I( 0 ), I( 1 ) );
		Reject( failures, "grid.content_rect", N( 0 ), N( 0 ), I( -1 ), I( 1 ), N( 10 ), N( 10 ) );
		Reject( failures, "grid.cell", r, I( 2 ), I( 2 ), I( 4 ) );
		Reject( failures, "grid.span", r, I( 2 ), I( 2 ), I( 1 ), I( 0 ), I( 2 ), I( 1 ) );
		Reject( failures, "grid.cells", r, I( 6 ), I( 6 ) );
		Reject( failures, "grid.flow_cell", r, N( 0 ), N( 10 ), I( 0 ) );
		Reject( failures, "grid.hit_index", r, I( 0 ), I( 2 ), N( 0 ), N( 0 ) );
		Reject( failures, "grid.flow_hit", r, N( 10 ), N( 10 ), I( -1 ), N( 0 ), N( 0 ) );
		Reject( failures, "grid.step", I( 0 ), I( 2 ), I( 4 ), S( "diagonal" ) );
		Reject( failures, "grid.visible_first", N( -1 ), N( 10 ), N( 0 ), I( 2 ) );
		Reject( failures, "grid.visible_last", N( 0 ), N( 10 ), N( 0 ), N( 0 ), I( 2 ), I( 5 ) );
	}
}
