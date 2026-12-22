using Breen;
using System.Text.Json;
using System.Text.RegularExpressions;

// Keep one Breen publication alive for a whole stream. Only the case build records calls;
// neither the production addon nor regular unit tests see the observer.
static class CatalogBatch
{
	static readonly Regex Scenario = new( @"^SB[A-Za-z0-9_]+\.[A-Za-z][A-Za-z0-9_]*$" );
	static readonly Regex Dispatch = new( @"(public (?:static|override) SBValue Call\(\s*string name,\s*List<SBValue> args(?:,\s*Dictionary<string,\s*SBValue> named)?\s*\)\s*\{)" );

	public static string Instrument( string file, string source )
	{
		if ( !Path.GetFileName( file ).StartsWith( "SB", StringComparison.Ordinal ) ) return source;
		source = Dispatch.Replace( source, "$1\n\t\tSBCaseTrace.Hit( name );" );
		if ( file.EndsWith( "SBGuiDefinition.csx" ) )
			source = source.Replace( "Declare( view );", "Declare( view ); SBCaseTrace.Hit( node.Name );" );
		if ( file.EndsWith( "SBMenuCatalog.csx" ) )
			source = source.Replace( "program.GameEntries.Add( entry );", "program.GameEntries.Add( entry ); SBCaseTrace.Hit( node.Name );" )
				.Replace( "checker.Capability( \"game.property:\"", "SBCaseTrace.Hit( \"game.property\" ); checker.Capability( \"game.property:\"" );
		if ( file.EndsWith( "SBTagSpec.csx" ) )
			source = source.Replace( "string subject )\n\t{", "string subject )\n\t{\n\t\tSBCaseTrace.Hit( name );" );
		if ( file.EndsWith( "SBViewChecker.csx" ) )
			source = source.Replace( "_checker.Program.Ui.Add( view );", "_checker.Program.Ui.Add( view ); SBCaseTrace.Hit( view.Kind );" );
		if ( file.EndsWith( "SBVm.csx" ) )
			source = source.Replace( "Bind( handler );", "Bind( handler ); SBCaseTrace.Hit( handler.Name );" )
				.Replace( "_host.Call( node.Name, args, named );", "_host.Call( node.Name, args, named ); SBCaseTrace.Hit( node.Name );" );
		return source;
	}

	static object Compile( ScriptModule module, JsonElement item )
	{
		var inputs = new Dictionary<string, object>();
		if ( item.TryGetProperty( "files", out var files ) )
		{
			inputs["Files"] = files.Deserialize<Dictionary<string, string>>();
			inputs["Source"] = module.Run<string>( "return SBCompiler.Join( Files );", inputs );
			inputs.Remove( "Files" );
		}
		else inputs["Source"] = item.GetProperty( "source" ).GetString();
		var result = module.Run<string>( """
			var program = SBCompiler.Compile( Source );
			var reply = new System.Text.Json.Nodes.JsonObject();
			var needs = new System.Text.Json.Nodes.JsonObject();
			foreach ( var id in program.Needs.Keys ) needs[id] = SuperuserJson.TextArray( program.Needs[id] );
			reply["ok"] = System.Text.Json.Nodes.JsonValue.Create( true );
			reply["minimumSuperuser"] = System.Text.Json.Nodes.JsonValue.Create( program.MinSuperuser );
			reply["capabilities"] = SuperuserJson.TextArray( program.Capabilities );
			var unknown = new System.Collections.Generic.List<string>();
			foreach ( var name in program.Capabilities )
				if ( new SBRegistryAbility( name ).Unknown ) unknown.Add( name );
			reply["unknownAbilities"] = SuperuserJson.TextArray( unknown );
			reply["promises"] = SuperuserJson.TextArray( program.Promises );
			reply["needs"] = needs;
			return reply.ToJsonString();
			""", inputs );
		return JsonSerializer.Deserialize<JsonElement>( result );
	}

	static object Execute( ScriptModule module, JsonElement item )
	{
		var watch = System.Diagnostics.Stopwatch.StartNew();
		var source = item.TryGetProperty( "src", out var src ) ? src.GetString() : "";
		var script = item.TryGetProperty( "script", out var name ) ? name.GetString() : "";
		var inputs = new Dictionary<string, object> { ["Source"] = source };
		var actual = "";
		string error = null;
		module.Run<int>( "SBCaseTrace.Names.Clear(); return 0;", null );
		try
		{
			if ( script == "compile" ) actual = module.Run<string>( "return SBCompiler.Compile( Source ).Id;", inputs );
			else if ( script == "preview" ) actual = module.Run<string>( "return SBCasePreview.Render( Source );", inputs );
			else if ( script == "preview-denied" )
			{
				inputs["Source"] = item.GetProperty( "fn" ).GetString();
				actual = module.Run<string>( "return SBCasePreview.Denied( Source );", inputs );
			}
			else if ( script == "" ) actual = module.Run<string>( "return SBCaseHost.Evaluate( Source );", inputs );
			else if ( Scenario.IsMatch( script ) )
			{
				var failures = module.Run<string>( $"return string.Join( \"\\n\", {script}() );", null );
				actual = failures == "" ? "pass" : failures;
			}
			else throw new ArgumentException( "Unknown scenario: " + script );
		}
		catch ( Exception e ) { error = e.Message; }
		var hits = module.Run<string>( "return string.Join( \"\\n\", SBCaseTrace.Names );", null );
		return new { actual, error, hits = hits.Split( '\n', StringSplitOptions.RemoveEmptyEntries ), ms = watch.Elapsed.TotalMilliseconds };
	}

	public static int Run( ScriptModule module, bool parity )
	{
		if ( !parity )
		{
			var entries = module.Run<string>( "return SBCaseHost.Catalog();", null );
			Console.WriteLine( JsonSerializer.Serialize( new { catalog = entries.Split( '\n', StringSplitOptions.RemoveEmptyEntries ) } ) );
		}
		while ( Console.ReadLine() is { } line )
		{
			object reply;
			try
			{
				using var doc = JsonDocument.Parse( line );
				reply = parity ? Compile( module, doc.RootElement ) : Execute( module, doc.RootElement );
			}
			catch ( Exception e )
			{
				reply = new { ok = false, capabilities = Array.Empty<string>(), minimumSuperuser = "", error = e.Message };
			}
			Console.WriteLine( JsonSerializer.Serialize( reply ) );
		}
		return 0;
	}
}
