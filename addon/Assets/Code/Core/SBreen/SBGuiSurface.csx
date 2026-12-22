public sealed class SBGuiSurface
{
	public string Id, Layer, Key, Perm, Anchor;
	public int X, Y, Width, Height, Fps, Order, Bit;
	public bool Cursor;
	// Full-screen axes already occupy the parent; a named anchor must not shift them off-screen.
	public int Left => Width == 0 || Anchor.EndsWith( "left" ) ? 0 : Anchor.EndsWith( "right" ) ? 100 : 50;
	public int Top => Height == 0 || Anchor.StartsWith( "top" ) ? 0 : Anchor.StartsWith( "bottom" ) ? 100 : 50;
	public float OffsetX => X - Width * Left / 100f;
	public float OffsetY => Y - Height * Top / 100f;

	public static bool In( string value, string choices ) => value != "" && !value.Contains( ' ' ) && (" " + choices + " ").Contains( " " + value + " " );

	static int Number( SBViewWire view, string key, int low, int high, int fallback )
	{
		if ( !view.Spec.Args.ContainsKey( key ) ) return fallback;
		var number = SuperuserArgumentParser.ReadInteger( view.Spec.Args[key] );
		if ( number < low || number > high ) throw new Exception( key + " outside allowed range." );
		return (int)number;
	}

	public SBGuiSurface( SBViewWire view, int bit )
	{
		Bit = bit;
		Id = view.Spec.Args["id"];
		Layer = view.Spec.Args["layer"];
		Key = view.Arg( "key", -1, "" );
		Perm = view.Arg( "perm", -1, "" );
		Anchor = view.Arg( "anchor", -1, "center" );
		if ( !SBParser.IsId( Id ) || Key != "" && !SBParser.IsId( Key ) ) throw new Exception( "Invalid GUI id or bind key." );
		if ( !In( Layer, "hud panel nameplate world" ) || !In( Anchor, "top-left top top-right left center right bottom-left bottom bottom-right" ) )
			throw new Exception( "Unknown GUI layer or anchor." );
		X = Number( view, "x", -4096, 4096, 0 );
		Y = Number( view, "y", -4096, 4096, 0 );
		Width = Number( view, "width", 1, 4096, 0 );
		Height = Number( view, "height", 1, 4096, 0 );
		Order = Number( view, "order", -100, 100, 0 );
		Fps = Number( view, "fps", 0, 30, 0 );
		Cursor = view.Arg( "cursor", -1, Layer == "panel" ? "true" : "false" ) == "true";
	}
}
