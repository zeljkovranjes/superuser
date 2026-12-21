public static class SBGameActionTests
{
	const string Module = "module \"fixture\" {}\n";
	const string Command = "command \"act\"(target:player, destination:map) { perm:\"fixture.act\"; ";

	public static List<string> Run()
	{
		var failures = new List<string>();
		// Same typed handles are available to commands and events. Only the former have authority to mutate.
		foreach ( var action in new[]
		{
			"players.slay(target)", "players.respawn(target)", "players.armor(target, 0)", "players.god(target, false)",
			"players.jail(target, 128)", "players.release(target)", "players.teleport(target, -42, 12, 0)", "players.return(target)",
			"players.unstuck(target)", "players.movement(target, \"walk\", 200)", "players.resetMovement(target)",
			"players.teleport(target, 0, 0, 0, 0.5)", "players.collision(target, false, 1)", "players.collision(target, true)",
			"players.exitNoclip(target)", "props.freeze(target)", "maps.cancel()", "server.lock(30)", "server.unlock()"
		} )
		{
			var program = SBCompiler.Compile( Module + Command + action + "; }" );
			if ( !program.Capabilities.Contains( action.Substring( 0, action.IndexOf( '(' ) ) ) ) failures.Add( "Undisclosed gameplay capability: " + action );
			Deny( failures, "on(\"join\")(target) { " + action + "; }" );
		}
		foreach ( var action in new[]
		{
			"players.god(target, 1)", "players.armor(target.id, 100)", "players.teleport(target, 1, 2)",
			"players.exitNoclip(target.id)", "players.exitNoclip(target, true)",
			"players.collision(target, 0)", "players.collision(target.id, false)", "players.teleport(target, 1, 2, 3, true)",
			"players.jail(target, \"large\")", "props.freeze(target.name)", "maps.change(destination, true)",
			"maps.change(game.map(), 20)", "game.propCount(target.id)", "game.movement(target, 1)", "server.lock(\"open\")"
		} ) Deny( failures, Command + action + "; }" );
		var source = Command + "if (game.alive(target) && game.health(target) > 0 && game.propCount(target) > game.frozenPropCount(target)) { maps.change(destination, 20); } else { maps.change(destination); } }";
		var map = SBCompiler.Compile( Module + source );
		if ( !map.Capabilities.Contains( "maps.change" ) || !map.Capabilities.Contains( "game.health" ) ) failures.Add( "Changes and inspection must be disclosed to the installer." );
		Components( failures );
		return failures;
	}

	static void Components( List<string> failures )
	{
		const string flags = "settings {enabled:bool=true actions:bool=false size:int=1} ";
		const string command = "command \"gather\"(p:player) {perm:\"fixture.arrange\"; immunity:true; ";
		const string open = "session.start(p,\"\",true,true)";
		const string hook = "on(\"grip.input\")(who,p,button){ ";
		var gated = SBCompiler.Compile( Module + "when settings.enabled && settings.actions { "
			+ hook + "if button == \"reload\" { grip.pull(\"gather\") } } "
			+ command + "if " + open + " { session.hud(\"Group\", \"End:done:none\") } } } "
			+ "command \"done\"(){perm:\"fixture.arrange\"; session.end()} " + flags );
		if ( SBRequirements.Problem( gated, new List<string> { "players", "weapons" }, new List<string>(), false ) == ""
			|| SBRequirements.Problem( gated, new List<string> { "interactions" }, new List<string>(), false ) != "" )
			failures.Add( "A grouping module must require a host offering protected interactions." );
		foreach ( var bad in new[]
		{
			flags + "when settings.size { on(\"join\")(p){} }",
			flags + "when settings.enabled && settings.unknown { on(\"leave\")(p){} }",
			flags + "when settings.enabled { on(\"permissions\")(){permission.declare(\"fixture.use\",\"Use\",\"Use\",\"admin\")} }",
			flags + "when settings.enabled { when settings.actions { on(\"join\")(p){} } }",
			hook + "grip.pull(\"kick\") } command \"kick\"(p:player){perm:\"fixture.kick\"; players.kick(p,\"reason\")}",
			hook + "grip.hold(\"admin.players.freeze\",64,true,true,true,true) }",
			hook + "grip.pin(who.name,true) }",
			hook + "session.add(p) }",
			"on(\"join\")(p){ grip.release() }",
			"on(\"timer\")(key){ session.end() }",
			"command \"open\"(p:player){perm:\"fixture.arrange\"; " + open + " }",
			command + "session.add(caller) }",
			command + "session.remove(people.at(0),true) }",
			command + "while true { " + open + " } }",
			command + open + "; players.freeze(p) }",
			command + "players.freeze(p); " + open + " }",
			command + "session.hud(\"Group\", \"End:done:none\") }"
		} ) Deny( failures, bad );

		var commands = new SuperuserDispatcher();
		var ranks = new SuperuserRankResolver( SuperuserDefaultRanks.Create(), new SuperuserOwners(), SuperuserPermissions.All(), false );
		var actor = SuperuserRankResolver.Console;
		var online = new List<SuperuserPlayerCandidate>();
		var first = new SuperuserCommandDescriptor( "fixture.one", SuperuserPermissions.Help, "One", SuperuserExecutionPolicy.ReadOnly );
		var second = new SuperuserCommandDescriptor( "fixture.two", SuperuserPermissions.Help, "Two", SuperuserExecutionPolicy.ReadOnly );
		commands.Register( first, "fixture", false );
		commands.Register( second, "fixture", false );
		first.Disabled = true;
		if ( commands.Prepare( actor, "fixture.one", ranks, online ).IsReady || commands.Prepare( actor, "!one", ranks, online ).IsReady
			|| commands.ChatCommand( "!one private" ) != "fixture.one" || commands.Catalog( ranks, actor ).Contains( first )
			|| !commands.Prepare( actor, "!two", ranks, online ).IsReady ) failures.Add( "A disabled command ran, leaked to public chat or disabled its sibling." );
		first.Disabled = false;
		if ( !commands.Prepare( actor, "!one", ranks, online ).IsReady || !commands.Catalog( ranks, actor ).Contains( first ) )
			failures.Add( "An enabled command stayed hidden or unavailable." );
	}

	static void Deny( List<string> failures, string source )
	{
		try { SBCompiler.Compile( Module + source ); }
		catch ( Exception e )
		{
			if ( !e.Message.StartsWith( "2:" ) ) failures.Add( "Expected a source diagnostic, got " + e.Message );
			return;
		}
		failures.Add( "Accepted unauthorized or mistyped gameplay operation: " + source );
	}
}
