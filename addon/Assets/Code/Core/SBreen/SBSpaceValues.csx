/// <summary>Value-only space calls. A miss or a malformed value from KV is not a script fault.</summary>
public static class SBSpaceValues
{
	static SBValue Text( string value ) => new SBValue( "string", value );
	static SBValue Bool( bool value ) => new SBValue( "bool", value ? "true" : "false" );
	static SBValue Number( double value ) => new SBValue( "number", SuperuserArgumentParser.Format( value ) );

	static double Numeric( SBValue arg )
	{
		if ( !SBChecker.Number( arg.Kind ) || !SuperuserArgumentParser.IsNumber( arg.Text ) ) throw new Exception( "Expected a number." );
		var n = SuperuserArgumentParser.ReadNumber( arg.Text );
		if ( Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Number out of range." );
		return n;
	}

	// Check the original number before narrowing: a huge integer must never wrap to a valid index.
	static int Index( SBValue arg )
	{
		var n = Numeric( arg );
		return n < 0 || n >= SBGeometry.MaxPoints || Math.Floor( n ) != n ? -1 : (int)n;
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		var text = args[0].Text;
		switch ( name )
		{
			case "space.point": return Text( SBGeometry.Point( Numeric( args[0] ), Numeric( args[1] ), Numeric( args[2] ) ) );
			case "space.isPoint": return Bool( SBGeometry.Single( text ) is not null );
			case "space.x":
			case "space.y":
			case "space.z":
				var point = SBGeometry.Single( text );
				if ( point is null ) return Number( 0 );
				return Number( name == "space.x" ? point.X( 0 ) : name == "space.y" ? point.Y( 0 ) : point.Z( 0 ) );
			case "space.distance": return Number( SBGeometry.Distance( text, args[1].Text ) );
			case "space.append": return Text( SBGeometry.Append( text, args[1].Text ) );
			case "space.remove": return Text( SBGeometry.Remove( text, Index( args[1] ) ) );
			case "space.turn": return Text( SBTurn.Mix( SBGeometry.Single( text ), SBGeometry.Single( args[1].Text ), Numeric( args[2] ) ) );
			case "space.box": return Text( SBGeometry.Box( text, args[1].Text ) );
			case "space.sphere": return Text( SBGeometry.Sphere( text, Numeric( args[1] ) ) );
			case "space.prism": return Text( SBGeometry.Prism( text, Numeric( args[1] ), Numeric( args[2] ) ) );
			case "space.valid": return Bool( SBGeometry.Valid( text ) );
			case "space.contains": return Bool( SBGeometry.Contains( text, args[1].Text ) );
		}

		var value = SBGeometry.Decode( text );
		switch ( name )
		{
			case "space.kind": return Text( value is null ? "" : value.Kind );
			case "space.points": return Text( value is null ? "" : text.Substring( text.LastIndexOf( ':' ) + 1 ) );
			case "space.count": return new SBValue( "int", value is null ? "0" : SuperuserArgumentParser.Whole( value.Count ) );
			case "space.at": return Text( value is null ? "" : value.At( Index( args[1] ) ) );
			case "space.floor": return Number( value is null ? 0.0 : value.Floor );
			case "space.ceiling": return Number( value is null ? 0.0 : value.Ceiling );
			case "space.radius": return Number( value is null ? 0.0 : value.Radius );
		}
		throw new Exception( "Unknown space operation." );
	}

	// Spawn data is supplied by the game and may not describe a model at all. Only return a package
	// identifier or relative resource path, never an arbitrary payload, URL, launch argument or absolute path.
	public static string Asset( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > 256 || SBLexer.HasIdentity( text ) ) return "";
		var path = text.Trim().Replace( '\\', '/' ).ToLowerInvariant();
		if ( path.EndsWith( ".vmdl_c" ) ) path = path.Substring( 0, path.Length - 2 );
		if ( SBGameMapTarget.Valid( path ) ) return path;
		if ( !path.EndsWith( ".vmdl" ) && !path.EndsWith( ".prefab" ) && !path.EndsWith( ".sent" ) ) return "";
		if ( path.StartsWith( "/" ) || path.StartsWith( "." ) || path.Contains( "//" ) || path.Contains( "/." ) || path.Contains( ".." ) ) return "";
		foreach ( var c in path )
			if ( !(c >= 'a' && c <= 'z') && !(c >= '0' && c <= '9') && c != '-' && c != '_' && c != '.' && c != '/' && c != ' ' ) return "";
		return path;
	}
}
