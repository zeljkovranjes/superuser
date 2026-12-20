public static class SBLanguageTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var source = "module \"clinic\" { version: \"1.2.0\", requires: \"town, tools\", permissions:[\"ui.web_view\"] }\n"
			+ "ui.playerAction(\"Restore\", command:\"heal\", perm:\"clinic.heal\");\n"
			+ "command \"heal\"(target: player, amount: int = 10, reason: string?) {\n"
			+ "  perm: \"clinic.heal\", immunity: true;\n"
			+ "  let n = 0; while (n < amount) { n = n + settings.step; }\n"
			+ "  if (n != 12 || !hasPerm(\"clinic.heal\")) { return; }\n"
			+ "  if (false && hasPerm(\"clinic.bypass\")) { players.kick(target, \"never\"); }\n"
			+ "  players.health(target, n * 2 + 1); print($\"{{ok}} {target.name}: {n}\");\n"
			+ "}\nsettings { step: int = 3 @range(1, 5) @label(\"Step\") mode: enum(\"on\", \"off\") = \"on\" }\n"
			+ "ui.page(\"Health\"); ui.tabs([\"General\", \"Staff\"]); ui.stat(\"Step\", value:settings.step); ui.richText(\"# Staff\"); ui.end();\n"
			+ "ui.webView(\"https://sbox.game/docs\");";
		var program = SBCompiler.Compile( source );
		if ( !SBRegistryWire.Newer( "1.10.0", "1.9.9" ) || SBRegistryWire.Newer( "1.10.0", "1.10.0" ) )
			failures.Add( "Per-release compatibility did not respect the minimum or an exact match." );
		var targeted = new Dictionary<string, string>();
		targeted["main.sbreen"] = source.Replace( "requires:", "minSuperuser: \"1.10.0\", requires:" );
		if ( SBCompiler.Project( targeted ).Program is not null ) failures.Add( "An author selected a Superuser target." );
		var host = new SBLanguageHost();
		var locals = new Dictionary<string, SBValue>();
		locals["target"] = new SBValue( "player", "42" );
		SBVm.Run( program.Commands[0], locals, host );
		if ( host.Health != "42:25" || host.Lines.Count != 1 || host.Lines[0] != "{ok} Lee: 12" || host.PermissionChecks != 1 )
			failures.Add( "Typed defaults, loops, precedence, interpolation or short circuiting changed the command result." );
		if ( program.Requires != "town,tools" || !program.Commands[0].Immunity || program.Settings[1].Choices != "on,off" || program.Ui[2].Args["0"] != "General,Staff" || program.Ui[3].Args["value"] != "settings.step" )
			failures.Add( "Declaration metadata did not survive compilation." );
		if ( !program.Capabilities.Contains( "players.kick" ) || !program.Capabilities.Contains( "players.health" ) || !program.Capabilities.Contains( "ui.webview" )
			|| program.Permissions.Count != 2 || !program.Permissions.Contains( "clinic.bypass" ) ) failures.Add( "The capability report omitted an unreachable or repeated permission." );

		var chat = SBCompiler.Compile( "module \"style\" {} on(\"chat.send\", priority: 9)(m) { m.setSegments([chat.badge(m.sender.rank, color:\"info\"), m.segments]); }" );
		var message = new Dictionary<string, SBValue>();
		message["m"] = new SBValue( "msg", "" );
		SBVm.Run( chat.Events[0], message, host );
		if ( chat.Events[0].Priority != 9 || host.Delivered.Items.Count != 2 || host.Delivered.Items[0].Text != "staff"
			|| SBChatText.Field( host.Delivered.Items[0], "color" ) != "info" || host.Delivered.Items[1].Text != "Good evening" )
			failures.Add( "A chat handler lost its sender, named styles or a prior handler's formatting." );

		var observer = SBCompiler.Compile( "module \"gate\" {} on(\"command.before\")(command,caller) { if (command == \"clean\" && caller.rank != \"staff\") { event.cancel(); } }" );
		var eventArgs = new Dictionary<string, SBValue>();
		eventArgs["command"] = new SBValue( "string", "clean" );
		eventArgs["caller"] = new SBValue( "player", "43" );
		SBVm.Run( observer.Events[0], eventArgs, host );
		if ( !host.Cancelled ) failures.Add( "A before-command observer could not veto a matching command." );

		var signal = SBCompiler.Compile( "module \"gate\" {} command \"notice\"(place:string) { perm:\"gate.view\"; hud.notify(caller,fmt.template(\"Welcome to {0}\",place),3) }" );
		if ( !SBContactRow.SafeCommand( signal.Commands[0], "gate.edit", "Town" ) )
			failures.Add( "A private contact notice using a pure formatter was refused." );

		var keys = SBCompiler.Compile( "module \"gate\" {} on(\"timer\")(id) { let key = \"seen_\" + id; "
			+ "print(fmt.template(\"{0}: {1}\",key,json.text(json.encode(id)))); print(list.join(text.pack(\"\",id),\",\")) }" );
		var playerId = "76561198000000001";
		var inputs = new Dictionary<string, SBValue>();
		inputs["id"] = SBDataValue.Text( playerId );
		var output = new SBLanguageHost();
		SBVm.Run( keys.Events[0], inputs, output );
		if ( output.Lines.Count != 2 || output.Lines[0] != "seen_" + playerId + ": " + playerId || output.Lines[1] != playerId )
			failures.Add( "A runtime player ID was not preserved through a key, formatter and data round trip." );
		return failures;
	}
}
