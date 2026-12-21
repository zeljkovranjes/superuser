public static class SBContactTests
{
	static BBox Box( float x, float y, float z, float size )
	{
		return new BBox( new Vector3( x - size, y - size, z - size ), new Vector3( x + size, y + size, z + size ) );
	}

	static void Check( List<string> errors, SBContactPath path, List<SBContactVolume> volumes, BBox start, BBox end, string expected, string reason )
	{
		path.Begin( volumes.Count );
		for ( var i = 0; i < volumes.Count; i++ ) volumes[i].Sweep( path, i, start, end );
		path.Finish();
		var actual = "";
		foreach ( var winner in path.Winners ) actual += winner < 0 ? "-" : winner.ToString();
		if ( actual != expected ) errors.Add( reason + ": " + actual + " instead of " + expected );
	}

	public static List<string> Run()
	{
		var errors = new List<string>();
		var path = new SBContactPath();
		var precise = new SBContactVolume( "box:0,0,0;0.1,1,1" );
		if ( !precise.Includes( SBGeometry.Single( "0.1,1,1" ) ) || precise.Includes( SBGeometry.Single( "0.11,1,1" ) ) ) errors.Add( "A canonical point changed sides at a fractional boundary." );
		var box = new SBContactVolume( "box:-2,-2,-2;2,2,2" );
		var volumes = new List<SBContactVolume> { box };
		Check( errors, path, volumes, Box( -5000f, 3f, 0f, 1f ), Box( 5000f, 3f, 0f, 1f ), "-0-", "Fast grazing throw missed" );
		Check( errors, path, volumes, Box( -10f, 1f, 0f, 0f ), Box( 1f, 10f, 0f, 0f ), "-", "Swept union mistaken for collision" );
		Check( errors, path, volumes, Box( 5f, 0f, 0f, 0f ), Box( 5f, 0f, 0f, 4f ), "-0", "Resized hull missed by centre-only check" );
		Check( errors, path, volumes, Box( -10f, 0f, 0f, 0f ), Box( -2f, 0f, 0f, 0f ), "-0", "Closed endpoint lost" );
		Check( errors, path, volumes, Box( -2f, 0f, 0f, 0f ), Box( -10f, 0f, 0f, 0f ), "0-", "Starting contact lost" );
		volumes.Add( new SBContactVolume( "box:-8,-8,-8;8,8,8" ) );
		Check( errors, path, volumes, Box( -10f, 0f, 0f, 0f ), Box( 10f, 0f, 0f, 0f ), "-101-", "Priority did not resume on exit" );
		Check( errors, path, volumes, Box( 0f, 0f, 0f, 0f ), Box( 1f, 1f, 1f, 0f ), "0", "Covered row leaked" );
		var sphere = new SBContactVolume( "sphere:5:0,0,0" );
		volumes.Clear();
		volumes.Add( sphere );
		Check( errors, path, volumes, Box( -100f, 4f, 5f, 1f ), Box( 100f, 4f, 5f, 1f ), "-0-", "Rounded edge contact lost" );
		Check( errors, path, volumes, Box( -100f, 4.01f, 5f, 1f ), Box( 100f, 4.01f, 5f, 1f ), "-", "Sphere accepted a square corner" );
		if ( !sphere.Touches( Box( 4f, 5f, 0f, 1f ) ) || sphere.Touches( Box( 5f, 5f, 0f, 1f ) ) ) errors.Add( "Static sphere overlap is not closest-point distance." );
		var prism = new SBContactVolume( "prism:0:10:0,0,0;8,0,0;8,8,0;6,8,0;6,2,0;2,2,0;2,8,0;0,8,0" );
		volumes[0] = prism;
		Check( errors, path, volumes, Box( -5f, 5f, 1f, 0.5f ), Box( 15f, 5f, 1f, 0.5f ), "-0-0-", "Concave notch merged two crossings" );
		Check( errors, path, volumes, Box( 4f, 1f, -10f, 0f ), Box( 4f, 1f, 20f, 0f ), "-0-", "Vertical cap crossing missed" );
		Check( errors, path, volumes, Box( -4f, 1f, 9f, 0f ), Box( 4f, 1f, 20f, 0f ), "-", "Height not synchronized with XY" );
		if ( prism.Touches( Box( 4f, 6f, 1f, 1f ) ) || !prism.Touches( Box( 4f, 6f, 1f, 2f ) ) || !prism.Touches( Box( 4f, 4f, 4f, 8f ) ) ) errors.Add( "Concave footprint, edge or enclosing hull misclassified." );
		var json = SuperuserJson.Parse( "{\"id\":\"test\",\"name\":\"Test\",\"shape\":\"\",\"parts\":[{\"type\":\"a\",\"enabled\":false,\"config\":{\"v\":\"off\"}},{\"type\":\"a\",\"enabled\":true,\"config\":{\"v\":\"first\"}},{\"type\":\"a\",\"enabled\":true,\"config\":{\"v\":\"second\"}}]}" );
		var row = new SBContactRow( json, "", "" );
		if ( row.Lookup( "a", "v" ) != "first" || row.Value( 1, "v" ) != "second" || row.Lookup( "a", "missing" ) != "" ) errors.Add( "Disabled or repeated parts confused configuration lookup." );
		if ( !row.Matches( "tools,Models\\Chair.vmdl_c", "models/chair.vmdl" ) || !row.Matches( "chair", "models/chair.vmdl" ) || row.Matches( "models/a/chair.vmdl", "models/b/chair.vmdl" ) || row.Matches( "tool", "tools" ) ) errors.Add( "Asset allowlist widened to other folders or partial tokens." );
		if ( !row.MatchesTool( "Rope", "RopeTool" ) || !row.MatchesTool( "Ball Socket,ROPE", "ballsockettool" )
			|| !row.MatchesTool( "MyAddon.Fancy", "myaddon.fancytool" ) || !row.MatchesTool( "EyePoser", "eyeposer" )
			|| row.MatchesTool( "Rope", "Addon.RopeTool" ) || row.MatchesTool( "Rope", "RopeLightTool" ) || row.Matches( "Rope", "RopeTool" ) )
			errors.Add( "Tool lists must support short and registered names without conflating namespaces, other modes or unrelated lists." );
		var command = new SBHandler { Perm = "test.use", Body = new List<SBNode>() };
		command.Args.Add( new SBArg { Type = "string" } );
		var refusal = new SBNode( null, "host", "command.reject" );
		refusal.Add( new SBNode( null, "literal", "Not available" ) );
		command.Body.Add( refusal );
		if ( !SBContactRow.SafeCommand( command, "test.edit", "hello" ) ) errors.Add( "Private notices that can refuse a bad argument cannot be signalled." );
		if ( !SBContactRow.SafeCommand( command, "test.edit", "two words" ) || SBContactRow.SafeCommand( command, "test.edit", "one;two" ) || SBContactRow.SafeCommand( command, "test.use", "" ) ) errors.Add( "Signal allowed a delimiter or a management command, or refused a plain token." );
		var nested = new SBNode( null, "if", "" );
		nested.Otherwise = new List<SBNode> { new SBNode( null, "host", "players.kick" ) };
		command.Body.Add( nested );
		if ( SBContactRow.SafeCommand( command, "test.edit", "" ) ) errors.Add( "A nested command effect borrowed a visitor's privileges." );
		return errors;
	}
}
