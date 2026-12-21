public static class SBSandboxTests
{
	const string Module = "module \"safe\" {}\n";
	const string Command = "command \"act\"(target: player) { perm:\"safe.act\"; ";

	public static List<string> Run()
	{
		var failures = new List<string>();
		foreach ( var body in new List<string>
		{
			"host[\"k\" + \"ick\"](target);", "kv.get(\"x\").GetType();", "FileSystem.Data(\"key\");", "eval(\"1\");", "engine.action(\"kick\");",
			"players.kick(target.id, \"no\");", "maps.change(\"org.map\");", "if (false) { ranks.set(target, \"owner\"); }", "bans.wipe();",
			"if (target.id == \"76561199000000001\") { return; }", "print(\"76561199\" + \"000000001\");", "print($\"{target.GetType()}\");",
			"let id = \"76561199\"; let tail = \"000000001\"; if (target.id == id + tail) { players.freeze(target); }",
			"hasPerm(\"safe.\" + \"hidden\");", "hasPerm(kv.get(\"key\"));", "chat.span(\"ok\", bold:true, bold:false);", "chat.broadcast([target]);",
			"addons.require(target.name);", "hooks.read(target.name);", "hooks.read(\"other@latest/x\");", "addons.optional(\"../wire@v1\");",
			"logs.open(caller);", "let alias = target; logs.open(alias);", "while true { logs.open(target); }", "logs.include();",
			"math[\"sqrt\"](1);", "math.abs(target);", "kv.delete(\"core\", \"owner\");", "hooks.emit(target.name, \"x\");",
			"if (true) { let secret = 1; } print(secret);", "target = caller;", "msg.cancel();", "event.cancel();", "let t = print(\"x\");"
		} ) Refuse( failures, Command + body + "}" );
		foreach ( var declaration in new List<string>
		{
			"engine \"safe\";", "on(\"start\")() { players.kick(caller, \"no\"); }", "on(\"timer\")(key) { maps.change(key); }", "on(\"join\")(p) { players.kick(p, \"no\"); }",
			"on(\"start\")() { sight.remove(); }", "on(\"start\")() { event.cancel(); }",
			"on(\"start\")() { evidence.alert(\"other.receive\", \"notice\"); }",
			"on(\"start\")() { evidence.problem(\"other.staff\", \"key\", \"red\", \"a\", \"b\"); }",
			"on(\"command.before\")(name,caller) { bans.ban(caller, \"perm\", \"no\"); }", "on(\"command.after\")() { event.cancel(); }",
			"command \"see\"(p:player?) {perm:\"safe.see\"; logs.open(p)}", "on(\"join\")(p) { logs.open(p) }",
			"on(\"damage\")(p) { logs.include() }", "on(\"damage.applied\")(p) { event.cancel() }",
			"on(\"weapon.pickup\")(p) { logs.include() }", "on(\"weapon.acquired\")(p) { event.cancel() }",
			"on(\"player.spawned\")(p) { kv.set(\"id\",p.id) }", "on(\"player.spawned\")(p,n:int) { logs.include() }",
			"on(\"damage.applied\")(p,src,n) { logs.include(n) }", "on(\"damage.applied\")(p) { logs.include(\"42\") }",
			"on(\"damage.applied\")(p) { if false { logs.record(\"hit\",p.name,p) } }", "on(\"damage.applied\")(p) { hooks.emit(\"info\",p.id) }",
			"command \"run\"() { perm:\"admin.kick\" }", "command \"run\"(a:string?,b:bool) { perm:\"safe.act\" }",
			"settings { scale:int=3 @range(1,2) }", "settings { mode:enum(\"a\",\"A\")=\"a\" }", "ui.page(\"X\", css:\"injected\");",
			"ui.button(\"Click\",command:\"kick\");", "settings { op:string=\"act\" } " + Command + "} ui.button(\"Click\", command:settings.op);",
			"chat.channel(\"private\",prefix:\"!\");", "ui.webView(\"https://localhost/\");", "ui.webView(\"javascript:alert(1)\");",
			"settings { url:string=\"https://sbox.game\" } ui.webView(settings.url);", "ui.webView(\"https://user@example.com\");"
		} ) Refuse( failures, declaration );
		Refuse( failures, "on(\"engine.configure\")() { engine.guard(false, false, false, false); }" );
		Refuse( failures, "on(\"timer\")() { engine.departure(0, \"unlock\"); }" );
		Refuse( failures, "on(\"join\")(p) { engine.share(p); }" );
		foreach ( var operation in new List<string>
		{
			"scene.remove(target,\"body\")", "scene.removeVisual(target,\"body\",0)", "scene.velocity(target,\"body\",\"0,0,0\")",
			"scene.collision(target,\"body\",false,2)",
			"vehicle.stop(target)", "combat.remove(target,\"weapon\")", "evidence.screenshot(target,\"id\",\"check\")", "replay.save(target,\"id\")"
		} )
		{
			var allowed = "command \"test\"(target:player) { perm:\"safe.test\", immunity:true; ";
			Refuse( failures, Command + operation + " }" );
			Refuse( failures, allowed + operation.Replace( "target", "caller" ) + " }" );
			Refuse( failures, allowed + "while true { " + operation + " } }" );
			Refuse( failures, allowed + operation + "; evidence.remove(\"id\") }" );
			Refuse( failures, allowed + "evidence.remove(\"id\"); " + operation + " }" );
		}
		Policy( failures );
		var spatial = "ui.collection(\"regions\",\"Region\",\"Effects\",spatial:true,perm:\"safe.edit\"); ui.end(); ";
		foreach ( var script in new List<string>
		{
			"on(\"contact.entity\")(family,asset,kind){ contact.kill() }",
			"on(\"contact.player\")(who,phase,kind){ players.kick(who,\"reason\") }",
			"on(\"contact.attempt\")(who,act,asset,kind){ if false { kv.set(\"secret\",asset) } }",
			"on(\"contact.player\")(){ records.delete(contact.id()) }",
			"on(\"timer\")(){ contact.remove() }", "on(\"join\")(p){ contact.motion(\"walk\",2) }",
			"on(\"contact.attempt\")(){ contact.travel(\"0,0,0\") }"
		} ) Refuse( failures, spatial + script );
		Refuse( failures, "on(\"timer\")() { print(" + new string( '!', 1000 ) + "true); }" );
		var chain = "1";
		for ( var i = 0; i < 60; i++ ) chain += "+1";
		Refuse( failures, "on(\"timer\")() { print(" + chain + "); }" );
		var unsafeSignal = SBCompiler.Compile( Module + "command \"notice\"() { perm:\"safe.view\"; if false { hud.notify(caller,fmt.template(\"{0}\",kv.get(\"secret\")),3) } }" );
		if ( SBContactRow.SafeCommand( unsafeSignal.Commands[0], "safe.edit", "" ) )
			failures.Add( "A pure formatter hid a private data read in a contact command." );

		foreach ( var expression in new List<string>
		{
			"fmt.template(\"{0}{1}\",\"76561199\",\"000000001\")",
			"list.join(\"8:76561199;9:000000001;\",\"\")",
			"json.text(\"\\\"76561199\\\\u003000000001\\\"\")",
			"fmt.template(\"{0} {1}{2}\",id,\"76561199\",\"000000001\")",
			"id + \" 76561199\" + \"000000001\"",
			"fmt.template(\"{0}{1}\",\"STEAM_0\",\":1:42\")"
		} ) Stop( failures, "let value = " + expression + ";", "Constructed Steam IDs", "76561198000000001" );

		var controls = "0,0,0";
		for ( var i = 1; i < 32; i++ ) controls += ";0,0,0";
		Stop( failures, "let points = \"" + controls + "\"; while true { path3.bezier(points,0.5) }", "Instruction budget" );
		Stop( failures, "let i = 0; while i < 24 { path3.resample(\"0,0,0;1,0,0\",32); i = i + 1 }", "memory budget" );
		Stop( failures, "while (true) {}", "Instruction budget" );
		Stop( failures, "let s = \"x\"; while (true) { s = s + s; }", "4096" );
		Stop( failures, "let s = \"abcdefghij\"; while (true) { s = s + \"abcdefghij\"; }", "memory budget" );
		Stop( failures, "let z = 2; print(3 / (z - 2));", "Division by zero" );
		return failures;
	}

	static void Policy( List<string> failures )
	{
		foreach ( var declaration in new List<string> {
			"on(\"join\")(p) { ownership.grant(p,\"all\") }", "on(\"timer\")() { command.reject(\"no\") }",
			"on(\"props.configure\")() { rule.deny(\"no\") }", "on(\"props.presets\")() { physics.watch(\"impact\") }",
			"on(\"props.configure\")() { ownership.guard(\"admin\") }", "on(\"props.configure\")() { ownership.expire(1.5,\"unlock\") }",
			"on(\"props.asset\")() { rule.admit(1,2,3) }", "on(\"props.tool\")() { rule.clamp(12) }",
			"on(\"wire.input\")() { event.cancel() }", "on(\"world.light\")(device,count:bool) {}",
			"on(\"world.tracking\")() { if false { chat.broadcast(\"spam\") } }", "on(\"props.batch\")() { kv.set(\"key\",\"value\") }",
			"on(\"props.impact\")() { timers.after(1,\"spam\") }", "on(\"props.access\")() { ownership.inspect() }",
			"on(\"props.presets\")() { ownership.diagnostics(\"other.view\") }",
			"on(\"props.presets\")() { ownership.diagnostics(\"safe.one\"); ownership.diagnostics(\"safe.two\") }",
			"on(\"props.presets\")() { while true { permission.declare(\"safe.x\",\"X\",\"Y\",\"admin\") } }",
			"on(\"props.presets\")() { permission.declare(\"admin.kick\",\"X\",\"Y\",\"player\") }",
			"on(\"props.presets\")() { permission.declare(\"safe.x\",\"X\",\"Y\",\"owner\") }",
			"on(\"props.presets\")() { permission.declare(\"safe.\" + \"x\",\"X\",\"Y\",\"admin\") }",
			"on(\"props.presets\")() { let rank=\"admin\"; permission.declare(\"safe.x\",\"X\",\"Y\",rank) }",
			"settings { x:int=1 } on(\"props.presets\")() { presets.set(\"test\",\"other.x\",\"2\") }",
			"settings { x:int=1 } on(\"props.presets\")() { let k=\"x\"; presets.set(\"test\",k,\"2\") }",
			"settings { x:string=\"\" } on(\"props.tool\")(tool) { rule.matches(\"x\",tool,\"tool\") }",
			"settings { x:string=\"\" } ui.asset_picker(\"X\",\"tools\",\"x\"); on(\"props.tool\")(tool) { rule.matches(\"x\",tool,tool) }",
			"settings { x:string=\"\" } ui.asset_picker(\"X\",\"tools\",\"x\"); on(\"props.tool\")(tool) { rule.matches(\"x\",tool,\"regex\") }",
			"settings { x:string=\"\" } ui.asset_picker(\"X\",\"tools\",\"x\"); on(\"props.tool\")(tool) { rule.matches(tool,tool,\"tool\") }",
			Command + "rule.deny(\"no\") }", Command + "ownership.remove(target) }", Command + "ownership.revoke(caller) }",
			Command + "ownership.grant(target,\"tool\") }", Command + "ownership.grant(target,\"a\" + \"ll\") }",
			Command + "ownership.grant(target,\"all\"); ownership.revoke(target) }", Command + "players.freeze(target); ownership.revoke(target) }",
			Command + "if false { ownership.revoke(target) } ownership.revoke(target) }", Command + "while true { ownership.revoke(target) } }",
			"command \"share\"(p:player,a:enum(\"tool\",\"all\")) {perm:\"safe.share\"; ownership.grant(p,\"all\")}",
			"command \"share\"(p:player,a:string=\"all\") {perm:\"safe.share\"; ownership.grant(p,a)}",
			"command \"wipe\"(c:enum(\"props\"),ack:enum(\"confirm\")=\"confirm\",s:string?) {perm:\"safe.wipe\"; ownership.removeCategory(c,ack,s)}",
			"command \"wipe\"(c:enum(\"props\"),ack:enum(\"confirm\"),s:string?) {perm:\"safe.wipe\"; ownership.removeCategory(ack,c,s)}",
			"command \"wipe\"(c:enum(\"props\"),ack:enum(\"confirm\"),s:string?) {perm:\"safe.wipe\"; ownership.removeCategory(c,ack,\"\")}"
		} ) Refuse( failures, declaration );
	}

	static void Refuse( List<string> failures, string source )
	{
		try { SBCompiler.Compile( Module + source ); }
		catch ( Exception e )
		{
			if ( !e.Message.StartsWith( "2:" ) ) failures.Add( "Invalid source was not diagnosed on line 2: " + e.Message );
			return;
		}
		failures.Add( "Accepted unsafe source: " + source );
	}

	static void Stop( List<string> failures, string code, string reason, string id = "" )
	{
		var program = SBCompiler.Compile( Module + "on(\"timer\")(id) { " + code + " }" );
		var inputs = new Dictionary<string, SBValue>();
		inputs["id"] = SBDataValue.Text( id );
		try { SBVm.Run( program.Events[0], inputs, new SBHost() ); }
		catch ( Exception e )
		{
			if ( !e.Message.Contains( reason ) || !e.Message.StartsWith( "2:" ) ) failures.Add( "Expected " + reason + ", got " + e.Message );
			return;
		}
		failures.Add( "Failed to stop: " + code );
	}
}
