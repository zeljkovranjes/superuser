public static class SBIntegrationTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var features = new List<string> { "game:darkrp", "tools" };
		var pins = new List<string> { "tool/wire@r2" };
		var p = SBCompiler.Compile( "module \"safe\" {changelog:\"release notes\"} on(\"tool\")(p) { if addons.matches(\"tool/wire@r2\") { event.cancel() } }" );
		if ( p.Changelog != "release notes" || !p.Capabilities.Contains( "requires:tool/wire@r2" ) || SBRequirements.Problem( p, features, pins, false ) != "" ) failures.Add( "A compatible derived game should allow an installed tool." );
		if ( SBRequirements.Problem( p, features, new List<string> { "tool/wire@r3" }, false ) == "" ) failures.Add( "Different addon release accepted." );
		if ( SBRequirements.Problem( p, new List<string>(), pins, false ) == "" ) failures.Add( "Missing game hook accepted." );
		var weld = SBCompiler.Compile( "module \"weldguard\" {} on(\"toolInfo.weld\")(p,first,second,start,end,firstMap,secondMap) { "
			+ "if firstMap || secondMap || first==\"\" || second==\"\" || !space.isPoint(start) || !space.isPoint(end) { event.cancel(); } }" );
		if ( SBRequirements.Problem( weld, features, pins, false ) == "" || SBRequirements.Problem( weld, new List<string> { "worlds" }, pins, false ) != "" )
			failures.Add( "Weld selection must require a world provider, not just an aim-only tool hook." );
		if ( SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", "module \"probe\" {} on(\"toolInfo.applied\")(p,count) { event.cancel(); }" } } ).Program is not null )
			failures.Add( "A completed tool observation must not be cancellable." );
		var damage = SBCompiler.Compile( "module \"clinic\" {} settings { include:bool=true step:int=5 @range(1,200) } "
			+ "when settings.include { on(\"damage.applied\")(victim,source,amount) { if source == \"player\" && amount >= 1 { logs.include(settings.step) } } "
			+ "command \"review\"(p:player) { perm:\"clinic.review\"; if !logs.open(p) { return } } }" );
		if ( SBRequirements.Problem( damage, features, pins, false ) == ""
			|| SBRequirements.Problem( damage, new List<string> { "damage" }, pins, false ) != "" )
			failures.Add( "Hit logging must require a post-damage source, not merely a game with a veto hook." );
		var telemetry = SBCompiler.Compile( "module \"observer\" {} on(\"motion.sample\")(who,now) { if motion.read(who,\"finite\") == \"true\" { print(combat.active(who)) } } "
			+ "on(\"combat.fired\")(who,key) { print(combat.read(key,\"delay\")) } on(\"combat.strike\")(who) { if combat.tag(\"bullet\") && combat.hit(\"shooter\") == who.id { event.cancel() } }" );
		if ( SBRequirements.Problem( telemetry, new List<string> { "bodies" }, pins, false ) != "" || SBRequirements.Problem( telemetry, features, pins, false ) != "" )
			failures.Add( "Optional motion observations must work without a game-specific body contract." );
		var property = SBCompiler.Compile( "module \"signal\" {} on(\"join\")(p){print(game.property(p,\"YardHealth\",\"Signal\"))}" );
		if ( SBRequirements.Problem( property, features, pins, false ) != "" ) failures.Add( "Public component reads must not require a Sandbox player adapter." );
		var positional = SBCompiler.Compile( "module \"locator\" {} on(\"join\")(p){print(space.position(p))}" );
		if ( SBRequirements.Problem( positional, features, pins, false ) == "" ) failures.Add( "Explicit pawn-dependent operations still require a bodies adapter." );
		foreach ( var source in new string[] {
			"command \"move\"(p:player) { perm:\"safe.move\"; players.teleport(p,0,0,0) }",
			"command \"mute\"(p:player) { perm:\"safe.mute\"; players.gag(p,\"1m\",\"Spam\") }",
			"command \"info\"(){perm:\"safe.info\";print(\"ok\")} menu.bar(\"Menu\",\"Info\",\"info\");",
			"ui.collection(\"areas\",\"Area\",\"Parts\",spatial:true,perm:\"safe.edit\"); ui.end();",
			"on(\"player.death\")(p,killer,weapon){print(p.name)}",
			"on(\"prop.removed\")(p,name){print(name)}"
		} )
		{
			var gated = SBCompiler.Compile( "module \"safe\" {} " + source );
			var supported = new List<string> { "players", "menus", "contacts", "worlds", "props", "gag" };
			if ( SBRequirements.Problem( gated, features, pins, false ) == "" || SBRequirements.Problem( gated, supported, pins, false ) != "" )
				failures.Add( "Wrong game requirements for " + source );
		}
		if ( SBObservationCatalog.Scale( 1.234567, -0.000125, 1024 ) != "1.234567,-0.000125,1024"
			|| SBObservationCatalog.Scale( 1, double.NaN, 1 ) != "" || SBObservationCatalog.Scale( double.PositiveInfinity, 1, 1 ) != ""
			|| SBObservationCatalog.Scale( 1, 1, -1024.01 ) != "" )
			failures.Add( "Scale projection distorted a small model or turned invalid components into numbers." );
		var observations = SBCompiler.Compile( "module \"samples\" {} on(\"observe.hurt\")(victim,source,amount) { print(combat.hit(\"boneLocal\")) } "
			+ "on(\"observe.trace\")(who,start,end,kind) { print(observe.detail(\"eye\")) } on(\"observe.projectile\")(who,key) { print(observe.entity(key,\"position\")) } "
			+ "on(\"observe.grab\")(who,key,mode) { print(observe.read(who,\"held\")) } on(\"observe.spawn\")(who,count) { print(observe.near(\"0,0,0\",32)) }" );
		if ( SBRequirements.Problem( observations, new List<string>(), pins, false ) != "" )
			failures.Add( "An optional observation prevented loading on a host without an observation provider." );
		if ( SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", "module \"samples\" {} on(\"observe.hurt\")(victim,source,amount) { event.cancel() }" } } ).Program is not null )
			failures.Add( "Accepted damage observations must not be cancellable." );
		var inventory = SBCompiler.Compile( "module \"inventory\" {} on(\"join\")(who) { print(combat.inventory(who)) }" );
		if ( SBRequirements.Problem( inventory, features, pins, false ) == "" || SBRequirements.Problem( inventory, new List<string> { "worlds" }, pins, false ) != "" )
			failures.Add( "Inventory snapshots still need a world provider." );
		var playerEvents = SBCompiler.Compile( "module \"clinic\" {} on(\"player.spawned\")(p,first) { if !first { logs.include(2) } } "
			+ "on(\"weapon.acquired\")(p,path,age) { if age >= 2 { logs.include() } }" );
		if ( SBRequirements.Problem( playerEvents, new List<string> { "weapons" }, pins, false ) == ""
			|| SBRequirements.Problem( playerEvents, new List<string> { "activity" }, pins, false ) != "" )
			failures.Add( "Pickup logging accepted a veto-only game or rejected a post-event provider." );
		var optional = SBCompiler.Compile( "module \"safe\" {} on(\"tool\")(p) { if addons.optional(\"tool/wire@r2\") { event.cancel() } }" );
		var available = SBCompiler.Compile( "module \"safe\" {} on(\"start\")() { print(addons.available(\"tool/wire@r2\")) }" );
		foreach ( var probe in new List<SBProgram> { optional, available } )
			if ( SBRequirements.Problem( probe, features, new List<string>(), true ) != "" || SBRequirements.Problem( probe, features, new List<string>(), false ) != "" ) failures.Add( "An optional dependency prevented a save or install." );
		var reader = SBCompiler.Compile( "module \"reader\" {} on(\"join\")(player) { print(hooks.read(\"safe@1.2.0/value\")) }" );
		var writer = SBCompiler.Compile( "module \"safe\" {version:\"1.2.0\"} on(\"join\")(player) { hooks.emit(\"value\",\"hi\") }" );
		if ( reader.Requires != "safe" || SBHooks.Problem( reader, "safe", writer ) != "" || SBHooks.Problem( reader, "safe", null ) == "" ) failures.Add( "Incorrect module link." );
		foreach ( var version in new List<string> { "1.1.9", "1.2.1" } )
		{
			writer.Version = version;
			if ( SBHooks.Problem( reader, "safe", writer ) == "" ) failures.Add( "Wrong provider accepted: " + version );
		}
		writer.Version = "1.2.0";
		writer.Exports.Clear();
		if ( SBHooks.Problem( reader, "safe", writer ) == "" ) failures.Add( "Missing exported hook accepted." );
		var next = SBCompiler.Compile( "module \"safe\" {version:\"1.0.1\"} on(\"tool\")(p) { if addons.matches(\"tool/wire@r2\") { event.cancel() } }" );
		if ( SBUpdates.Review( p, next ) != "" || SBUpdates.Review( next, p ) == "" ) failures.Add( "A subscription must move strictly forward." );
		next.Capabilities.Add( "players.kick" );
		if ( SBUpdates.Review( p, next ) == "" ) failures.Add( "Automatic update added a dangerous capability." );
		var amount = SBMath.Call( "math.lerp", new List<SBValue> { SBDataValue.Int( 10 ), SBDataValue.Int( 50 ), SBDataValue.Number( 0.25 ) } );
		if ( amount.Text != "20" ) failures.Add( "Interpolation returned " + amount.Text );
		foreach ( var operation in new List<string> { "math.sqrt", "math.log", "math.pow", "math.fake" } )
		{
			try { SBMath.Call( operation, new List<SBValue> { SBDataValue.Int( -3 ), SBDataValue.Int( 1024 ) } ); failures.Add( "Unbounded result: " + operation ); }
			catch ( Exception ) { }
		}
		var data = SBFields.Load( "{\"key\":\"ok\"}" );
		if ( SBFields.Field( data, "key" ) != "ok" || SBFields.Field( data, "removed" ) != "" || !SuperuserKey.IsValid( SBFields.File( "999999.999999.999999" ) ) ) failures.Add( "Broken field names or missing field defaults." );
		foreach ( var version in new List<string> { "../../owner", "1.0.0/other", "1.0.00", "current" } )
		{
			try { SBFields.File( version ); failures.Add( "Unsafe storage release accepted: " + version ); }
			catch ( Exception ) { }
		}
		var stats = new SBRegistrySeries( SuperuserJson.Parse( "{\"visitors\":19229,\"subscribers\":27856,\"uniqueSubscribers\":30230,\"favorites\":728,\"uniqueFavorites\":748,\"up\":227,\"down\":8,\"days\":[{\"date\":\"2026-12-06\",\"visitors\":116,\"ratings\":2,\"positive\":1,\"subscribers\":2,\"cumulative\":30230}]}" ) );
		if ( stats.Percentage( true ) != "97%" || stats.Percentage( false ) != "3%" || stats.Visits[0] != 116 || stats.Cumulative[0] != 30230 ) failures.Add( "Analytics confused real ratings with the prior or current with lifetime totals." );
		Extensions( failures );
		Policy( failures );
		Updates( failures );
		return failures;
	}

	static void Updates( List<string> failures )
	{
		var bare = SBCompiler.Compile( "module \"reader\" {}" );
		foreach ( var grant in new List<string> { "http.read", "ui.web_view" } )
		{
			var requested = SBCompiler.Compile( "module \"reader\" {version:\"1.0.1\", permissions:[\"" + grant + "\"]}" );
			if ( SBUpdates.Review( bare, requested ) == "" ) failures.Add( "An unused manifest grant bypassed update review: " + grant );
		}

		var header = "module \"reader\" {permissions:[\"http.read\",\"ui.web_view\"]} ";
		var request = "http.get(\"https://rules.example.com/news\",\"news\")";
		var startup = "on(\"start\")(){ " + request + " } ";
		var command = "command \"refresh\"(){perm:\"reader.refresh\"; print(\"ready\") } ";
		var source = header + "settings { auto:bool=false url:string=\"https://rules.example.com/welcome\" } "
			+ "when settings.auto { " + startup + "} " + command
			+ "on(\"join\")(p){ ui.web_view(settings.url); pages.show() } "
			+ "ui.page(\"Rules\",perm:\"reader.refresh\"); ui.webView(\"https://rules.example.com/page\"); ui.end();";
		var current = SBCompiler.Compile( source );
		var next = source.Replace( "{permissions:", "{version:\"1.0.1\", changelog:\"Patch\", permissions:" );
		var maintenance = next.Replace( "print(\"ready\")", "print( words.at(\"Now ready\", 1) )" ).Replace( "\"Rules\"", "\"Server rules\"" );
		if ( SBUpdates.Review( current, SBCompiler.Compile( maintenance ) ) != "" )
			failures.Add( "A maintenance change to static text blocked an otherwise identical subscription." );
		foreach ( var change in new List<string> {
			next.Replace( "/news", "/other" ), next.Replace( "/welcome", "/other" ), next.Replace( "/page", "/other" ),
			next.Replace( "auto:bool=false", "auto:bool=true" ), next.Replace( startup, startup + startup ),
			next.Replace( "on(\"start\")", "on(\"start\",priority:10)" ), next.Replace( request, "if false { " + request + " }" ),
			next.Replace( "print(\"ready\")", request ).Replace( startup, "on(\"start\")(){ print(\"ready\") } " ),
			next.Replace( "ui.page(\"Rules\",perm:\"reader.refresh\")", "ui.page(\"Rules\")" ) } )
			if ( SBUpdates.Review( current, SBCompiler.Compile( change ) ) == "" ) failures.Add( "Automatic update changed document access: " + change );

		var save = "command \"save\"(s:string,k:string,v:string){perm:\"reader.manage\"; styles.set(s,k,v)} ";
		var show = "command \"show\"(s:string,k:string,v:string){perm:\"reader.view\"; print(v)} ";
		var before = SBCompiler.Compile( header + save + show );
		var after = SBCompiler.Compile( header + save.Replace( "styles.set(s,k,v)", "print(v)" ) + show.Replace( "print(v)", "styles.set(s,k,v)" ) );
		after.Version = "1.0.1";
		if ( SBUpdates.Review( before, after ) == "" ) failures.Add( "An existing style write moved to a different permission." );
	}

	static void Policy( List<string> failures )
	{
		var source = "module \"workshop\" {version:\"1.0.0\"} "
			+ "settings { step:int=3 @advanced(true) access:enum(\"all\",\"tool\")=\"tool\" exit:enum(\"unlock\",\"remove\")=\"unlock\" deny:string=\"\" } "
			+ "on(\"props.presets\")() { permission.declare(\"workshop.audit\",\"Audit\",\"View ownership\",\"moderator\"); "
			+ "ownership.diagnostics(\"workshop.audit\"); presets.set(\"strict\",\"step\",\"1\") } "
			+ "on(\"props.configure\")() { ownership.guard(\"use\"); ownership.share(settings.access); ownership.expire(settings.step * 60, settings.exit); "
			+ "physics.ghost(\"held\"); physics.window(1.5); physics.limit(\"awake\",10); physics.watch(\"impact\"); performance.sample(75,8) } "
			+ "on(\"props.batch\")(count,slow) { if slow && count > settings.step { rule.deny(\"Too many: \" + count); return } "
			+ "if !rule.admit(count,10,0.5) { rule.deny(\"Slow down\") } } "
			+ "on(\"props.access\")(action,shared,bypass) { if action == \"tool\" && !shared && !bypass { rule.deny(action) } } "
			+ "on(\"props.asset\")(kind,key) { if kind == \"model\" && rule.matches(\"deny\",key,\"path\") { rule.deny(key) } } "
			+ "on(\"props.tool\")(tool,label,slow) { if !rule.admit(1,5,1) { rule.deny(label) } } "
			+ "on(\"props.impact\")(held,recent,blamed,created,transferred) { if held || recent || blamed && created || transferred { rule.deny(\"Impact\") } } "
			+ "on(\"wire.input\")(device,input,player,authorized) { if player && !authorized { rule.deny(device + input) } } "
			+ "on(\"world.light\")(device,count,active) { if active && count >= 3 { rule.deny(device) } else { rule.clamp(math.min(512,1024)) } } "
			+ "on(\"world.tracking\")(device) { if text.lower(device) == \"camera\" { rule.deny(device) } } "
			+ "ui.asset_picker(\"Models\",\"models\",\"deny\"); "
			+ "command \"trust\"(guest:player, rights:enum(\"all\",\"physgun+tool\")) { perm:\"workshop.share\"; ownership.grant(guest,rights) } "
			+ "command \"wipe\"(kind:enum(\"props\",\"npcs\"), ack:enum(\"confirm\"), origin:string?) { perm:\"workshop.clean\"; ownership.removeCategory(kind,ack,origin) } "
			+ "command \"hold\"(who:player) { perm:\"workshop.freeze\", immunity:true; if who == caller { command.reject(\"Other players only\"); return } ownership.freeze(who) }";
		var program = SBCompiler.Compile( source );
		var pins = new List<string>();
		if ( SBRequirements.Problem( program, new List<string> { "props" }, pins, false ) != ""
			|| SBRequirements.Problem( program, new List<string> { "tools", "ownership" }, pins, false ) == "" )
			failures.Add( "A policy must require the prop service, not a particular module or game ID." );
		if ( !program.Permissions.Contains( "workshop.audit" ) || !program.Settings[0].Definition( program.Id ).Advanced
			|| !program.Capabilities.Contains( "rule.matches" ) || !program.Capabilities.Contains( "ownership.diagnostics" )
			|| program.Commands[2].PropAction != "ownership.freeze" )
			failures.Add( "A third-party policy lost permission, setting, list or command metadata." );
		var host = new SBLanguageHost();
		var values = new Dictionary<string, SBValue>();
		values["count"] = new SBValue( "int", "4" );
		values["slow"] = new SBValue( "bool", "true" );
		SBVm.Run( program.Events[2], values, host );
		if ( host.Denial != "Too many: 4" ) failures.Add( "The script failed to decide the batch limit and reason." );
		values.Clear();
		values["guest"] = new SBValue( "player", "42" );
		values["rights"] = new SBValue( "enum", "physgun+tool" );
		SBVm.Run( program.Commands[0], values, host );
		if ( host.OperationArgs[0].Text != "42" || host.OperationArgs[1].Text != "physgun+tool" ) failures.Add( "A sharing grant lost its player or explicit access." );
		values.Clear();
		values["kind"] = new SBValue( "enum", "props" );
		values["ack"] = new SBValue( "enum", "confirm" );
		SBVm.Run( program.Commands[1], values, host );
		if ( host.OperationArgs[2].Kind != "string" || host.OperationArgs[2].Text != "" ) failures.Add( "An omitted source must reach category cleanup as empty text." );

		var next = source.Replace( "1.0.0", "1.0.1" );
		if ( SBUpdates.Review( program, SBCompiler.Compile( next ) ) != ""
			|| SBUpdates.Review( program, SBCompiler.Compile( next.Replace( "moderator", "player" ) ) ) == "" )
			failures.Add( "An automatic update could silently lower a default permission rank." );
		if ( SBUpdates.Review( program, SBCompiler.Compile( next.Replace( "diagnostics(\"workshop.audit\")", "diagnostics(\"workshop.share\")" ) ) ) == "" )
			failures.Add( "A new diagnostics permission escaped update review." );
		foreach ( var id in new List<string> { "workshop", "propprotection", "antipropgriefing" } )
		{
			var module = "module \"" + id + "\" {} ";
			var custom = SBCompiler.Compile( module + "command \"share\"(other:player) {perm:\"" + id + ".grant\"; ownership.grant(other,\"all\")}" );
			if ( custom.Commands[0].PropAction != "ownership.grant" || SBRequirements.Problem( custom, pins, pins, false ) == "" )
				failures.Add( "The module ID changed access to ownership commands: " + id );
			foreach ( var retired in new List<string> { "on(\"engine.configure\")() {}", "on(\"engine.presets\")() {}", "on(\"engine.safety\")() {}",
				"command \"propowner\"() {perm:\"" + id + ".owner\"; engine.inspectOwner()}" } )
				if ( SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen", module + retired } } ).Program is not null )
					failures.Add( "Retired host entry point remained available to " + id + ": " + retired );
		}
	}

	static void Extensions( List<string> failures )
	{
		var host = SBCompiler.Compile( "module \"metrics\" {} ui.page(\"Performance\"); ui.slot(\"charts\"); ui.end();" );
		var code = "module \"desk\" {} command \"review\"(id:string) { perm:\"desk.review\"; logs.record(\"review\", id) } ";
		var program = SBCompiler.Compile( code + "ui.tab(\"metrics@1.0.0/charts\", \"Daily\"); ui.stat(\"Period\", \"Today\"); ui.end();"
			+ "ui.home(\"Tasks\"); ui.divider(); ui.end(); ui.profileTab(\"Comments\"); ui.button(\"Review\", \"review\"); ui.end();" );
		if ( program.Requires != "metrics" || !program.Capabilities.Contains( "logs.record" ) || !program.Capabilities.Contains( "ui.tab:metrics@1.0.0/charts" )
			|| SBHooks.Problem( program, "metrics", host ) != "" ) failures.Add( "Slot dependency or log capability missing." );
		var tree = SBViewWire.Tree( program, new Dictionary<string, string>() );
		if ( tree.Count != 3 || tree[0].Page || tree[0].Surface != "metrics@1.0.0/charts" || tree[1].Surface != "home"
			|| tree[2].Surface != "profile" || !tree[2].Children[0].ProfileChild || tree[2].Children[0].Command != "desk.review" ) failures.Add( "Contributions leaked into the sidebar or lost their target." );
		host.Version = "1.0.1";
		if ( SBHooks.Problem( program, "metrics", host ) == "" ) failures.Add( "A different module version captured a slot." );
		host.Version = "1.0.0";
		host.Slots.Clear();
		if ( SBHooks.Problem( program, "metrics", host ) == "" ) failures.Add( "A missing UI slot was accepted." );
		foreach ( var surface in new List<string> { "logs", "ranks", "bans", "reports", "players" } )
		{
			var pair = SBCompiler.Compile( code + "ui.tab(\"" + surface + "\", \"History\"); ui.end(); ui.contextAction(\"" + surface + "\", \"Review\", \"review\");" );
			var roots = SBViewWire.Tree( pair, new Dictionary<string, string>() );
			if ( roots.Count != 2 || roots[0].Surface != surface || roots[1].Surface != surface || roots[1].Command != "desk.review" || roots[1].Label != "Review" )
				failures.Add( "Misrouted row action: " + surface );
		}
		foreach ( var body in new List<string> {
			"ui.tab(\"settings\",\"Override\");", "ui.tab(\"home\",\"Override\");", "ui.tab(\"desk@1.0.0/charts\",\"Loop\");",
			"ui.contextAction(\"storage\",\"Credentials\",\"review\");", "ui.contextAction(\"logs\",\"Ban\",\"ban\");",
			"ui.profileTab(\"Evasion\", replace:true);", "ui.profileTab(\"Comments\"); ui.overlay(\"trap\",\"Wait\");",
			"ui.page(\"Test\"); ui.slot(\"charts\"); ui.slot(\"charts\");", "ui.slot(\"charts\");", "ui.remove(\"linked\");",
			"on(\"join\")(p) { logs.record(p.name, \"dynamic\") }", "on(\"join\")(p) { logs.record(\"admin.ban\", \"spoof\") }",
			"command \"bad\"(p:player) { perm:\"desk.check\" } ui.contextAction(\"reports\", \"Review\", \"bad\");" } )
		{
			try { SBCompiler.Compile( code + body ); failures.Add( "Accepted unsafe extension: " + body ); }
			catch ( Exception ) { }
		}
	}
}
