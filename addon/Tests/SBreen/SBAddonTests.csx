public static class SBAddonTests
{
	const string Entry = "{ident:\"studio.palette\",name:\"Palette\"}";
	const string Module = "module \"gallery\" {required_addons:[" + Entry + "]}";

	public static List<string> Run()
	{
		var failures = new List<string>();
		var program = SBCompiler.Compile( Module );
		var pins = new List<string> { "studio.palette@1.0.0" };
		var features = new List<string> { "addon:other.palette" };
		var problem = SBRequirements.Problem( program, features, pins, false );
		if ( !problem.Contains( "Palette" ) || !problem.Contains( "studio.palette" ) ) failures.Add( "Another publisher or a cached export satisfied a required addon." );
		features.Add( "addon:studio.palette" );
		if ( SBRequirements.Problem( program, features, pins, true ) != "" || !program.Capabilities.Contains( "addon:studio.palette" ) ) failures.Add( "Enabled addon missing from author review." );
		var policy = SBCompiler.Compile( Module + " on(\"appearance.changed\")(player){print(\"changed\")}" );
		features.Add( "appearance:other.palette" );
		if ( SBRequirements.Problem( policy, features, pins, false ) == "" ) failures.Add( "An unrelated addon satisfied an appearance provider requirement." );
		features.Add( "appearance:studio.palette" );
		if ( SBRequirements.Problem( policy, features, pins, false ) != "" ) failures.Add( "The declared appearance provider was rejected." );
		var multiple = SBCompiler.Compile( Module.Replace( Entry, Entry + ",{ident:\"other.palette\",name:\"Second\"}" ) + " on(\"appearance.changed\")(player){print(\"changed\")}" );
		if ( SBRequirements.Problem( multiple, features, pins, false ) == "" ) failures.Add( "Two declared appearance providers were selected without resolving ambiguity." );
		features.Remove( "appearance:other.palette" );
		if ( SBRequirements.Problem( multiple, features, pins, false ) != "" ) failures.Add( "An additional non-appearance dependency blocked a single provider." );
		var both = SBCompiler.Compile( Module + " on(\"start\")(){addons.require(\"studio.palette@1.0.0\")}" );
		if ( SBRequirements.Problem( both, features, new List<string>(), false ) == "" || SBRequirements.Problem( both, features, pins, false ) != "" ) failures.Add( "An enabled addon bypassed an exact export pin." );
		var optional = SBCompiler.Compile( "module \"gallery\" {} on(\"start\")(){if addons.is_installed(\"studio.palette\") {print(\"active\")}}" );
		if ( SBRequirements.Problem( optional, new List<string>(), new List<string>(), true ) != "" ) failures.Add( "A presence probe prevented publishing without its optional addon." );

		var registry = new SBAddonRegistry();
		System.Func<string, bool> active = registry.IsActive;
		System.Func<string, bool> unavailable = ident => false;
		var enabled = false;
		System.Func<bool> live = () => enabled;
		var owner = new SBProgram();
		if ( SBRequirements.AddonProblem( program, active, unavailable ) == "" ) failures.Add( "Missing provider passed activation." );
		registry.Register( "studio.palette", owner, live );
		if ( SBRequirements.AddonProblem( program, active, unavailable ) == "" ) failures.Add( "Disabled provider passed activation." );
		enabled = true;
		if ( SBRequirements.AddonProblem( program, active, unavailable ) != "" ) failures.Add( "An enabled bridge could not start the module." );
		enabled = false;
		if ( SBRequirements.AddonProblem( program, active, unavailable ) == "" ) failures.Add( "Disabling a provider left its module runnable." );
		System.Func<bool> running = () => true;
		registry.Register( "studio.palette", program, running );
		if ( registry.Owns( "studio.palette", owner ) || !registry.Owns( "studio.palette", program ) ) failures.Add( "A stale bridge retained ownership after replacement." );
		if ( SBRequirements.AddonProblem( policy, active, unavailable ) == "" ) failures.Add( "A live addon with its appearance service off passed activation." );
		registry.Unregister( "studio.palette", owner );
		if ( !registry.IsActive( "studio.palette" ) ) failures.Add( "An old session removed its replacement." );
		registry.Unregister( "studio.palette", program );
		if ( SBRequirements.AddonProblem( program, active, unavailable ) == "" ) failures.Add( "An unloaded provider remained live." );

		var next = Module.Replace( "{required_addons", "{version:\"1.0.1\",required_addons" );
		if ( SBUpdates.Review( program, SBCompiler.Compile( next ) ) != "" ) failures.Add( "A maintenance update with the same addon was blocked." );
		foreach ( var change in new List<string> { next.Replace( Entry, "" ), next.Replace( "studio.palette", "other.palette" ), next.Replace( "Palette", "Other" ) } )
			if ( SBUpdates.Review( program, SBCompiler.Compile( change ) ) == "" ) failures.Add( "Subscription silently changed addon requirements: " + change );
		foreach ( var entry in new List<string> { "{name:\"Palette\"}", "{ident:\"studio.palette\"}", Entry + "," + Entry,
			Entry.Replace( "studio.palette", "studio.palette@1.0.0" ), Entry.Replace( "studio.palette", "../palette" ), Entry.Replace( "studio.palette", "Palette" ),
			Entry.Replace( "name:", "ident:\"other.palette\",name:" ), Entry.Replace( "name:", "path:\"code\",name:" ), Entry.Replace( "Palette", "  " ) } )
		{
			var result = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", Module.Replace( Entry, entry ) } } );
			if ( result.Program is not null ) failures.Add( "Accepted malformed addon declaration: " + entry );
		}
		return failures;
	}
}
