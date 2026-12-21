public static class SBBulkTests
{
	const string Module = "module \"batchdesk\" {} ";
	const string Header = "command \"review\"() { perm: \"batchdesk.review\", immunity:true, bulk:true; ";
	const string Single = "command \"single\"(p:player) {perm:\"batchdesk.single\",immunity:true; if false { bans.ban(p,\"5m\",\"no\"); }}";
	const string Bring = "let i=0; let n=people.count(); while i<n && i<12 {let p=people.at(i); if p.id!=caller.id {players.bring(p);} i=i+1;}";

	public static List<string> Run()
	{
		var failures = new List<string>();
		var approved = SBCompiler.Compile( Module + Header + Bring + "}" );
		if ( !approved.Capabilities.Contains( "commands.bulk" ) || !approved.Capabilities.Contains( "players.bring" ) )
			failures.Add( "Registry review did not disclose both the fan-out and the affected action." );
		foreach ( var action in new[] { "props.clear(p)", "props.freeze(p)", "players.kick(p,\"Spam\")", "players.gag(p,\"2m\",\"Spam\")", "players.ungag(p,\"Clear\")", "players.warn(p,\"Warning\")", "players.health(p,25)", "players.respawn(p)", "players.teleport(p,1,2,3)", "players.teleport(p,1,2,3,2)" } )
		{
			var program = SBCompiler.Compile( Module + Header + "let p=people.at(0);" + action + ";" + action + ";}" );
			if ( !program.Capabilities.Contains( "commands.bulk" ) ) failures.Add( "Undisclosed bulk action: " + action );
		}
		// Roster reads from an unrelated handler must not break explicit staff-only commands.
		var existing = SBCompiler.Compile( Module + Single + "command \"scan\"(){perm:\"batchdesk.scan\";let p=people.at(0);}" );
		if ( !existing.Capabilities.Contains( "bans.create" ) ) failures.Add( "Lost ordinary single-action ban disclosure." );
		foreach ( var source in new[] {
			Header + Bring + "}" + Single, Single + Header + Bring + "}",
			Header + "bans.ban(people.at(0),\"1h\",\"Spam\");}", Header + Bring + "players.kick(people.at(0),\"Spam\");}",
			Header + "kv.set(\"armed\",\"true\");" + Bring + "}", Header + "if false { chat.broadcast(\"test\"); }" + Bring + "}",
			Header + "players.bring(kv.get(\"target\"));}", Header + "server.lock(30);}", Header + "let i=people.count();}",
			Header.Replace( "immunity:true", "immunity:false" ) + Bring + "}", Header.Replace( "()", "(confirm:string)" ) + Bring + "}",
			Header.Replace( "()", "(t:int=3)" ) + Bring + "}", "on(\"join\")(p){players.bring(p);}" } )
		{
			var candidate = new Dictionary<string, string>();
			candidate["main.sbreen"] = Module + source;
			var result = SBCompiler.Project( candidate );
			if ( result.Program is not null ) failures.Add( "Accepted unsafe batch: " + source );
		}
		var files = new Dictionary<string, string>();
		files["main.sbreen"] = Module + Single;
		files["review.sbreen"] = Header + Bring + "}";
		if ( SBCompiler.Project( files ).Program is not null ) failures.Add( "A second file bypassed the module-wide ban restriction." );
		var before = SBCompiler.Compile( Module + Header.Replace( ", bulk:true", "" ) + Bring + "}" );
		approved.Version = "1.0.1";
		if ( SBUpdates.Review( before, approved ) == "" ) failures.Add( "A subscription silently acquired bulk authority." );
		return failures;
	}
}
