/// <summary>Immutable draw arguments. Geometry uses the same representation as space.*.</summary>
public sealed class SBPreviewDraw
{
	public string Name;
	public List<SBValue> Args;
	public string Text( int index ) => index < Args.Count ? Args[index].Text : "";
	public double Number( int index ) => SuperuserArgumentParser.ReadNumber( Text( index ) );
	public float Float( int index, float missing = 0f ) => index < Args.Count ? (float)Number( index ) : missing;
	public string Label( int index ) => SBChatText.Clean( Text( index ), 96 );
	public SBGeometry Point( int index ) => SBGeometry.Single( Text( index ) );

	// Compare only scalar presentation data; a new VM argument list need not invalidate a widget.
	public bool Same( SBPreviewDraw other )
	{
		if ( other == this ) return true;
		if ( other is null || Name != other.Name || Args.Count != other.Args.Count ) return false;
		for ( int i = 0; i < Args.Count; i++ ) if ( Args[i].Text != other.Args[i].Text ) return false;
		return true;
	}

	public static string Clock( long tenths ) => $"{tenths / 600:00}:{tenths / 10 % 60:00}.{tenths % 10}";
	public static long Tenths( double seconds ) => (long)Math.Floor( Math.Max( 0, seconds ) * 10 + 0.5 );

	public static SBPreviewDraw Marker( SBArchiveStream source, int index, double origin )
	{
		var row = SBDataValue.Text( source.At( index ) );
		var fields = new List<SBValue> { row, SBDataValue.Int( 0 ) };
		var label = SBChatText.Clean( SBDataText.Call( "text.part", fields ).Text, 80 );
		if ( label == "" ) return null;
		fields[1] = SBDataValue.Int( 1 );
		var tone = SBChatText.Clean( SBDataText.Call( "text.part", fields ).Text, 12 );
		var time = source.Time( index );
		var hint = label + " · " + Clock( Tenths( time - origin ) );
		return new SBPreviewDraw { Name = "preview.mark", Args = new List<SBValue> { SBDataValue.Number( time ), SBDataValue.Text( tone ), SBDataValue.Text( hint ) } };
	}

	// Scale is a dimensionless ratio, not a position: do not round it to world hundredths.
	public double[] Scale( int index )
	{
		var raw = Text( index );
		if ( raw.Length > 96 ) return null;
		var axes = raw.Split( ',' );
		if ( axes.Length != 3 ) return null;
		foreach ( var axis in axes ) if ( !SuperuserArgumentParser.IsNumber( axis ) ) return null;
		var x = SuperuserArgumentParser.ReadNumber( axes[0] );
		var y = SuperuserArgumentParser.ReadNumber( axes[1] );
		var z = SuperuserArgumentParser.ReadNumber( axes[2] );
		if ( x == 0 || y == 0 || z == 0 || Math.Abs( x ) > 1024 || Math.Abs( y ) > 1024 || Math.Abs( z ) > 1024 ) return null;
		return new double[] { x, y, z };
	}

	// Never accept package identifiers, prefabs, external URLs, traversal or mount-side arbitrary source formats.
	public static string LocalPath( string raw )
	{
		if ( string.IsNullOrEmpty( raw ) || raw.Length > 256 ) return "";
		var mount = raw.StartsWith( "mount://" );
		var path = SBSpaceValues.Asset( mount ? raw.Substring( 8 ) : raw );
		if ( !path.EndsWith( ".vmdl" ) || mount && !path.Contains( '/' ) ) return "";
		return mount ? "mount://" + path : path;
	}
}
