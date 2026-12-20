public static class SBAppearanceTests
{
	const string Module = "module \"wardrobe\" {required_addons:[{ident:\"studio.models\",name:\"Models\"}]}\n";
	const string Command = "command \"adjust\"(p:player) { perm:\"wardrobe.adjust\", immunity:true; ";
	const string Review = "on(\"appearance.applying\")(p,a) { ";

	public static List<string> Run()
	{
		var failures = new List<string>();
		var policy = SBCompiler.Compile( Module + Review
			+ "if a.source_type == \"mount\" && a.source_id == \"game\" && a.scale > 2 && a.opacity < 0.5 && a.effects == 7 {"
			+ "appearance.limit(p,2,0.5,4); appearance.limit(p,3,0.8,1) }"
			+ "if a.model_path == \"models/blocked.vmdl\" { appearance.deny(a.model_name); appearance.deny(\"other\") } }" );
		var features = new List<string> { "addon:studio.models", "appearance:studio.other" };
		if ( SBRequirements.Problem( policy, features, new List<string>(), false ) == "" ) failures.Add( "Unrelated provider satisfied this module." );
		features.Add( "appearance:studio.models" );
		if ( SBRequirements.Problem( policy, features, new List<string>(), false ) != "" ) failures.Add( "Declared provider missing from preflight." );
		var candidate = new SBAppearanceInfo { SourceType = "mount", SourceId = "game", ModelName = "Blocked\nmodel", ModelPath = "models/blocked.vmdl",
			Scale = 3f, Opacity = 0.2f, Effects = 7, Thumbnail = "https://example.com/a.jpg" };
		var input = new Dictionary<string, SBValue>();
		input["p"] = new SBValue( "player", "42" );
		input["a"] = candidate.Snapshot();
		var host = new SBLanguageHost { Appearance = new SBAppearanceRule { Subject = "42" } };
		SBVm.Run( policy.Events[0], input, host );
		var decision = host.Appearance;
		if ( decision.Scale != 2f || decision.Opacity != 0.8f || decision.Effects != 1 || decision.Reason != "Blockedmodel" )
			failures.Add( "Overlapping policy handlers relaxed an earlier restriction or overwrote its reason." );
		if ( input["a"].Fields["thumbnail"].Text != "thumb:models/blocked.vmdl"
			|| SBAppearanceInfo.Image( "thumb:mount://game/models/suit.vmdl" ) == "" )
			failures.Add( "A local model thumbnail was unavailable." );
		foreach ( var unsafeImage in new List<string> { "https://example.com/a.jpg", "thumb:https://example.com/a.vmdl",
			"thumb:mount://game/../outside.vmdl", "thumb:mount:///root/file.vmdl", "thumb:models/file.prefab", "thumb:models/x?y.vmdl" } )
			if ( SBAppearanceInfo.Image( unsafeImage ) != "" ) failures.Add( "Accepted untrusted thumbnail: " + unsafeImage );
		candidate.ModelPath += "\n";
		if ( candidate.Canonical() ) failures.Add( "A malformed model identity could be reviewed under a different path." );
		input["p"] = new SBValue( "player", "43" );
		try { SBVm.Run( policy.Events[0], input, host ); failures.Add( "A policy applied to another subject." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "current candidate" ) ) failures.Add( e.Message ); }
		var digest = SBDataText.Call( "text.hash", new List<SBValue> { SBDataValue.Text( "abc" ) } );
		if ( digest.Text != "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad" ) failures.Add( "Storage key digest changed." );

		var source = Command + "let info=appearance.get(p); let rows=appearance.sources(0); if appearance.count(rows)>0 { let item=appearance.at(rows,0);"
			+ "if item.usage>0 { appearance.apply(p,info.model_path,item.source_id) } } }";
		var release = Command.Replace( "adjust", "release" ) + "appearance.release(p) }";
		var allowed = SBCompiler.Compile( Module + source + release );
		var next = SBCompiler.Compile( Module.Replace( "{required_addons", "{version:\"1.0.1\",required_addons" )
			+ source.Replace( "appearance.apply(p,info.model_path,item.source_id)", "appearance.release(p)" )
			+ release.Replace( "appearance.release(p)", "appearance.apply(p,\"model\",\"local\")" ) );
		if ( SBUpdates.Review( allowed, next ) == "" ) failures.Add( "An update swapped command permissions while retaining the same capabilities." );
		Refuse( failures, "module \"wardrobe\" {} " + source );
		foreach ( var body in new List<string> {
			Review + "let alias=p; appearance.limit(alias,2,1,0) }", Review + "if false {appearance.revalidate()} }", Review + "appearance.reset(p,\"x\") }",
			Review + "ledger.put(0,\"x\",\"y\") }", Review + "kv.set(\"x\",\"y\") }", Review + "print(a.session) }", Review + "if a.usage>0 {return} }",
			"on(\"appearance.ready\")(){appearance.revalidate()}", "on(\"appearance.changed\")(p){appearance.release(p)}", "on(\"join\")(p){appearance.limit(p,1,1,0)}",
			Command + "appearance.deny(\"no\") }", Command + "appearance.stripEffects(caller) }", Command + "while true {appearance.revalidate()} }",
			Command + "appearance.revalidate(); players.freeze(p) }", Command + "players.freeze(p); appearance.release(p) }",
			Command + "appearance.stripEffects(p); appearance.apply(p,\"a\",\"b\") }", Command.Replace( "true", "false" ) + "appearance.reset(p,\"x\") }",
			Command.Replace( "p:player", "p:player?" ) + "appearance.stripEffects(p) }", source.Replace( "item.usage", "item.effects" )
		} ) Refuse( failures, Module + body );
		return failures;
	}

	static void Refuse( List<string> failures, string source )
	{
		if ( SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", source } } ).Program is not null )
			failures.Add( "Accepted unsafe appearance program: " + source );
	}
}
