public static class SBPlatformLanguageTests
{
	const string Header = "module \"lessons\" {}\n";
	const string Start = "on(\"start\")() { ";
	const string Data = "data player { score:int = 0 @sync(\"owner\") secret:string = \"hidden\" } data server { enabled:bool = true @sync(\"everyone\") } ";
	const string Table = "table \"houses\" { owner:string @index price:number } ";

	static void Deny( List<string> failures, string source, string reason )
	{
		var files = new Dictionary<string, string>();
		files["main.sbreen"] = Header + source;
		var result = SBCompiler.Project( files );
		foreach ( var item in result.Diagnostics )
			if ( item.Severity == "error" && item.Line == 2 && item.Column > 0 && item.Message.Contains( reason ) && result.Program is null ) return;
		failures.Add( "Missing located refusal: " + reason + " for " + source );
	}

	public static List<string> Legacy()
	{
		var failures = new List<string>();
		var legacy = SBCompiler.Compile( Header + "settings { fn:int=2 } command \"mute\"(who:player, for:duration) { perm:\"lessons.mute\"; let break=1; break=2; let continue=break; print(continue+settings.fn); print(for) }" );
		if ( legacy.MinSuperuser != SBProgram.Baseline ) failures.Add( "Legacy identifiers were mistaken for new control flow." );
		var eventProgram = SBCompiler.Compile( Header + Start + "let break=1; let continue=break+1; let for=continue+2; let fn=for+3; print(fn) }" );
		var host = new SBLanguageHost();
		SBVm.Run( eventProgram.Events[0], new Dictionary<string, SBValue>(), host );
		if ( host.Lines.Count != 1 || host.Lines[0] != "7" || eventProgram.MinSuperuser != SBProgram.Baseline ) failures.Add( "Legacy locals were treated as reserved words." );
		var joined = "a" + (char)8204 + "b" + (char)8205 + "c";
		var labels = SBCompiler.Compile( "module \"lessons\" {title:\"" + joined + "\"} settings { x:int=1 @label(\"" + joined + "\") } ui.page(\"" + joined + "\") ui.end()" );
		if ( labels.Title != joined || labels.Settings[0].Label != joined || labels.MinSuperuser != SBProgram.Baseline ) failures.Add( "Legacy labels lost a joining character." );
		Deny( failures, "ui.page(\"A" + (char)8203 + "B\") ui.end()", "hidden direction" );
		Deny( failures, "ui.page(\"A" + (char)65279 + "B\") ui.end()", "hidden direction" );
		return failures;
	}

	public static List<string> Control()
	{
		var failures = new List<string>();
		Flow( failures );
		Hints( failures );
		var sign = SBCompiler.Compile( Header + Start + "fn sign(n:int):int{if n<0{return 0-1}else if n==0{return 0}else{return 1}} print(sign(1)); print(sign(0)); print(sign(-1)) }" );
		var host = new SBLanguageHost();
		SBVm.Run( sign.Events[0], new Dictionary<string, SBValue>(), host );
		if ( string.Join( ",", host.Lines ) != "1,0,-1" ) failures.Add( "Terminal if/else paths lost their return values." );
		Deny( failures, Start + "fn sign(n:int):int{if n<0{return 0-1}else if n==0{return 0}} }", "every path" );
		var program = SBCompiler.Compile( Header + Start + "fn step(n:int):int { return n+1 } let total=0; for i in 0..100000 { total+=step(i); continue } }" );
		try
		{
			SBVm.Run( program.Events[0], new Dictionary<string, SBValue>(), new SBLanguageHost() );
			failures.Add( "Range and local calls escaped the handler budget." );
		}
		catch ( Exception error ) { if ( !error.Message.Contains( "budget" ) ) failures.Add( error.Message ); }
		return failures;
	}

	static void Hints( List<string> failures )
	{
		Deny( failures, Start + "for (i in 0..3) {} }", "without parentheses" );
		Deny( failures, Start + "for i of 0..3 {} }", "for i in" );
		Deny( failures, Start + "foreach x in list {} }", "for i in" );
		Deny( failures, Start + "if false {} elseif true {} }", "else if" );
		Deny( failures, Start + "var n=0 }", "let name" );
		Deny( failures, Start + "let i=1; i++ }", "i += 1" );
		Deny( failures, Start + "let i=1; i -= 1 }", "subtract" );
		Deny( failures, Start + "print($\"{text.upper(\"a\")}\") }", "quotes" );
		Deny( failures, Start + "let n=2; for i in 0..n/2 {} }", "text.integer" );
		SBCompiler.Compile( Header + Start + "let n=5; for i in 0..text.integer(text.string(math.floor(n/2))) { print(i) } }" );
		if ( SBCaseHost.Evaluate( "text.integer(text.string(math.floor(5/2)))" ) != "2" ) failures.Add( "The range conversion example was incorrect." );
	}

	static void Flow( List<string> failures )
	{
		var code = Start + "fn twice(n:int):int { return n+n } fn next(n:int):int { return twice(n)+1 } "
			+ "let total = 0; let end = 6; for i in 0..end { end = 1; if i == 1 { continue } else if i == 4 { break } else { total += next(i) } } "
			+ "let i = 0; while i < 5 { i += 1; if i == 1 { continue } for j in 0..3 { if j == 1 { break } total += 1 } if i == 3 { break } } "
			+ "let line = \"score\"; line += $\": {total} ({twice(total)+1})\"; print(line); }";
		var program = SBCompiler.Compile( Header + code );
		var host = new SBLanguageHost();
		SBVm.Run( program.Events[0], new Dictionary<string, SBValue>(), host );
		if ( host.Lines.Count != 1 || host.Lines[0] != "score: 15 (31)" || program.MinSuperuser != "0.1.17" ) failures.Add( "Range, branch, local call or interpolation returned the wrong value." );
		var old = SBCompiler.Compile( Header + Start + "let n=1; print($\"{n}\") }" );
		if ( old.MinSuperuser != SBProgram.Baseline ) failures.Add( "Existing interpolation now requires a new build." );
		Deny( failures, Start + "break }", "enclosing" );
		Deny( failures, Start + "continue }", "enclosing" );
		Deny( failures, Start + "for i in 1.5..2 {} }", "integer" );
		Deny( failures, Start + "for i in 1..false {} }", "integer" );
		Deny( failures, Start + "for i in 1..3 { i += 1 } }", "Assign only" );
		Deny( failures, Start + "for i in 1..3 {} print(i) }", "Undeclared" );
		Deny( failures, Start + "if true {} else if 1 {} }", "boolean" );
		Deny( failures, Start + "let x=0; x += \"s\" }", "Assignment" );
		Deny( failures, Start + "fn f():int { return f() } }", "recurse" );
		Deny( failures, Start + "fn f():int { return g() } fn g():int { return f() } }", "not available" );
		Deny( failures, Start + "fn f():int { if true { return 1 } } }", "Finish" );
		Deny( failures, Start + "fn f():int { return false } }", "must return" );
		Deny( failures, Start + "fn f(x:int):int { return x } print(f(true)) }", "positional" );
		Deny( failures, Start + "fn f():int { return 0 } f() }", "not used" );
		Deny( failures, Start + "fn f():string { return kv.get(\"x\") } }", "not available" );
		Deny( failures, Start + "let x=1; fn f():int { return x } }", "Undeclared" );
		Deny( failures, Start + "if false { fn f():int { return 1 } } }", "directly" );
		Deny( failures, Start + "print($\"{1); print(2}\") }", "one expression" );
		Deny( failures, Start + "print($\"{}\") }", "interpolation" );
		Deny( failures, Start + "print($\"{engine.Run()}\") }", "not available" );
		Deny( failures, Start + "print($\"76561199{100000001}\") }", "Steam" );
		Deny( failures, Start + "prnit(1) }", "Did you mean print?" );
	}

	static void Storage( List<string> failures )
	{
		var code = Data + Table + "on(\"join\")(p) { let score = data.add(p,\"score\",1); if data.server(\"enabled\") { print(score + 1) } "
			+ "let price = db.get(\"houses\", 1, \"price\"); db.set(\"houses\",1,\"price\",price+2.5) }";
		var program = SBCompiler.Compile( Header + code );
		if ( program.Events[0].Body[0].Children[0].Type != "int" || program.Events[0].Body[2].Children[0].Type != "number" || !program.Data.Field( "houses", "owner" ).Indexed ) failures.Add( "Lost schema-bound types or index." );
		foreach ( var capability in "table:houses data:player.score:owner data:player.secret:host data:server.enabled:everyone".Split( ' ' ) )
			if ( !program.Capabilities.Contains( capability ) ) failures.Add( "Missing schema capability " + capability );
		Deny( failures, "data client { bad:int=0 }", "data server" );
		Deny( failures, "data player { bad:player=0 }", "number" );
		Deny( failures, "data server { bad:int=0 @index }", "sync" );
		Deny( failures, "data player { x:bool=true x:bool=false }", "unique" );
		Deny( failures, "data player { x:int=1 @sync(\"perm:other.read\") }", "Sync to" );
		Deny( failures, "data player { x:int=1 @sync(\"public\") }", "Sync to" );
		Deny( failures, "table \"player\" { x:int }", "table names" );
		Deny( failures, "table \"x\" { bad:int @sync(\"owner\") }", "index" );
		Deny( failures, Data + Start + "data.addServer(\"enabled\",1) }", "numeric" );
		Deny( failures, Data + Start + "data.setServer(\"enabled\",1) }", "expects bool" );
		Deny( failures, Data + Start + "data.server(\"enablde\") }", "Did you mean enabled" );
		Deny( failures, Data + Start + "sync.set(\"score\",1) }", "shadow" );
		Deny( failures, Table + Start + "let t=\"houses\"; db.insert(t) }", "literal table" );
		Deny( failures, Table + Start + "db.insert(\"other\") }", "Unknown table" );
		Deny( failures, Table + Start + "let c=\"price\"; db.get(\"houses\",1,c) }", "literal column" );
		Deny( failures, Table + Start + "db.set(\"houses\",1,\"price\",false) }", "expects number" );
		Deny( failures, Table + Start + "db.find(\"houses\",\"owner\",42) }", "expects string" );
	}

	static void Client( List<string> failures )
	{
		var render = "on(\"gui.render\")(s) { ";
		var surface = "gui.surface(\"coins\",layer:\"hud\") ";
		var program = SBCompiler.Compile( Header + surface + render + "if sync.server(\"enabled\") { gui.text(sync.get(\"score\") + 1) } } "
			+ Data + "data player { title:string=\"officer\" @sync(\"perm:lessons.staff\") } " + Table + "on(\"gui.message\")(p,t,v) { gui.show(p,\"coins\") }" );
		var client = SBCompiler.Compile( program.GuiSource );
		if ( client.Events.Count != 1 || client.Events[0].Name != "gui.render" || !client.Gui.Surfaces.ContainsKey( "coins" ) || client.Data.Field( "player", "score" ).Kind != "int" ) failures.Add( "Invalid client projection." );
		foreach ( var word in "secret hidden officer staff houses gui.message".Split( ' ' ) ) if ( program.GuiSource.Contains( word ) ) failures.Add( "Leaked " + word );
		Deny( failures, Data + render + "sync.get(\"secret\") }", "@sync" );
		Deny( failures, Data + render + "data.server(\"enabled\") }", "not available" );
		Deny( failures, render + "ui.page(\"x\") }", "not available" );
		Deny( failures, render + "gui.say(\"x\") }", "not available" );
		Deny( failures, render + "gui.send(\"topic\",1) }", "not available" );
		Deny( failures, "settings { x:int=1 } " + render + "gui.text(settings.x) }", "settings" );
		Deny( failures, "on(\"gui.click\")(s,id) { gui.text(1) }", "not available" );
		Deny( failures, "on(\"gui.message\")(p,t,v) { players.kick(p,v) }", "not available" );
		Deny( failures, "ui.page(\"Admin\") " + surface, "admin view" );
		Deny( failures, Start + "sync.get(\"score\") }", "not available" );
		Deny( failures, Start + "gui.show(\"x\") }", "requires player" );
		Deny( failures, Start + "exports.answer(\"x\",\"x\") }", "not available" );
		Deny( failures, Start + "let x=\"other@1.0.0+/topic\"; exports.call(x,\"\") }", "literal hook" );
		Deny( failures, "bind.key(\"x\",\"escape\",\"Menu\")", "reserved" );
		Deny( failures, "menu.tab(\"Tab\",\"missing\")", "panel" );
		Deny( failures, "menu.context(\"Inspect\",\"other\")", "this module" );
	}

	static void Versions( List<string> failures )
	{
		var page = Header + "ui.page(\"Settings\") ui.end()";
		var binding = "bind.key(\"radio\",\"k\",\"Show radio\")";
		if ( SBCompiler.Compile( page ).MinSuperuser != SBProgram.Baseline ) failures.Add( "A legacy view raised the minimum build." );
		if ( SBCompiler.Compile( Header + binding ).MinSuperuser != SBProgram.Platform ) failures.Add( "A platform view lost its minimum build." );

		// Exercise a later view without registering a test declaration in the shipped catalog.
		var view = SBCatalog.Find( "ui.page" );
		var original = view.Since;
		try
		{
			view.Since = "0.1.19";
			if ( SBCompiler.Compile( page + " " + binding ).MinSuperuser != "0.1.19" ) failures.Add( "A later view was downgraded by an older declaration." );
		}
		finally { view.Since = original; }

		foreach ( var clause in new List<string> { "if true {} else if false {}", "let n=0; n+=1", "while false { break }", "while false { continue }",
			"for i in 0..1 {}", "fn f():int{return 1}", "let n=2; print($\"{n+1}\")", "exports.has(\"town@1.0.0/price\")" } )
			if ( SBCompiler.Compile( Header + Start + clause + " }" ).MinSuperuser != SBProgram.Platform ) failures.Add( "Missing upgrade requirement: " + clause );
		var target = SBCompiler.Compile( Header + "on(\"join\")(p){ exports.callFor(\"town@1.0.0/price\",p,\"\") }" );
		if ( string.Join( ",", target.Needs["town"] ) != "answerFor:price" ) failures.Add( "Player-targeted calls need answerFor, not answer." );
		var imports = SBCompiler.Compile( Header + "on(\"hook:town@1.0.0+/arrived\")(v){ exports.call(\"town@1.0.0+/price\",v) } on(\"exports.request\")(m,t,v){ exports.answer(\"price\",v) }" );
		if ( imports.MinSuperuser != SBProgram.Platform || string.Join( ",", imports.Needs["town"] ) != "answer:price,emit:arrived" || string.Join( ",", imports.Promises ) != "answer:price,exports:price" )
			failures.Add( "Missing or unsorted dependencies and promises." );
		var review = SBCompiler.Compile( Header + "command \"remove\"(p:player) { perm:\"lessons.remove\"; immunity:true; if false { players.kick(p,\"bye\") } }" );
		if ( !review.Commands[0].ReviewAction || string.Join( ",", review.Commands[0].ReviewOperations ) != "players.kick" ) failures.Add( "Unreachable moderation did not trigger command review." );
	}

	static void Boundaries( List<string> failures )
	{
		var files = new Dictionary<string, string>();
		files["main.sbreen"] = Header + "// /* not a block";
		files["a.sbreen"] = "on(\"start\")(){print(\"/*\")}\n  /*";
		files["b.sbreen"] = "unreviewed(); */";
		var result = SBCompiler.Project( files );
		if ( result.Program is not null || result.Diagnostics.Count != 1 || result.Diagnostics[0].File != "a.sbreen" || result.Diagnostics[0].Line != 2 || result.Diagnostics[0].Column != 3 )
			failures.Add( "A cross-file block comment was allowed or attributed to the wrong place." );
		files["a.sbreen"] += " local */";
		files["b.sbreen"] = "/* ok */";
		if ( SBCompiler.Project( files ).Program is null ) failures.Add( "Quoted comment punctuation was mistaken for a file boundary." );
		var hidden = ((char)8203).ToString() + (char)8238;
		Deny( failures, "ui.page(\"System" + hidden + "\") ui.end()", "hidden direction" );
		Deny( failures, "settings { caption:string=\"System" + hidden + "\" } ui.page(settings.caption) ui.end()", "hidden direction" );
		Deny( failures, "settings { x:int=1 @label(\"Hidden" + hidden + "\") }", "hidden direction" );
		files.Clear();
		files["main.sbreen"] = "module \"lessons\" {title:\"System" + hidden + "\"}";
		if ( SBCompiler.Project( files ).Program is not null ) failures.Add( "Hidden text in a module title." );
	}

	static void Projection( List<string> failures )
	{
		var original = Header + "data player { score:int=1 @sync(\"owner\") }\n"
			+ "gui.surface(\"staff\", layer:\"panel\", perm:\"lessons.staff\")\n"
			+ "on(\"start\")(){\n print(\"secret\")\n}\n"
			+ "gui.surface(\"hud\", layer:\"hud\")\n"
			+ "on(\"gui.render\")(s){\n // left out\n  gui.text(1 / 0)\n}";
		var authored = SBCompiler.Compile( original );
		var projected = SBCompiler.Compile( SBGuiSource.Filter( authored, 2 ) );
		var draw = new SBGuiRun( projected, projected.Gui.Surfaces["hud"], new SBGuiState(), null );
		try { draw.Render( 1.0 ); failures.Add( "Expected a located GUI error." ); }
		catch ( Exception ex ) { if ( !ex.Message.Contains( "hud / gui.render: 10:" ) ) failures.Add( "Unexpected client location: " + ex.Message ); }
		var files = new Dictionary<string, string>();
		files["main.sbreen"] = Header + "gui.surface(perm:\"lessons.staff\",id:\"hidden\",layer:\"panel\") "
			+ "gui.surface(\"lobby\",layer:\"hud\") gui.surface(\"office\",perm:(\"lessons.staff\"),layer:\"panel\") "
			+ "gui.replaces(\"chat\",surface:\"office\") on(\"gui.chat\")(sender,name,channel,text) { gui.set(\"last\",text) } "
			+ "data player { points:int=12 @sync(\"owner\") } "
			+ "on(\"gui.render\")(s){ let/**/n=3; gui.text($\"x {n/*secret*/+1}\") gui.image(\"https://Icons.Example.org:443/pic.png\") }";
		var result = SBCompiler.Project( files );
		var host = result.Program;
		if ( host is null || result.Diagnostics.Count != 1 || result.Diagnostics[0].Severity != "warning" || !result.Diagnostics[0].Message.Contains( "Players can read panel code" ) )
		{
			failures.Add( "Warn exactly once about permissioned panel source." );
			return;
		}
		if ( !host.Capabilities.Contains( "domain:icons.example.org" ) ) failures.Add( "Undisclosed image domain." );
		var code = SBGuiSource.Filter( host, 2 );
		var visible = SBCompiler.Compile( code );
		if ( visible.Gui.Surfaces.Count != 1 || !visible.Gui.Surfaces.ContainsKey( "lobby" ) || visible.Gui.Replaces.Contains( "chat" )
			|| code.Contains( "secret" ) || code.Contains( "hidden" ) || code.Contains( "office" ) || code.Contains( "lessons.staff" ) )
			failures.Add( "Private declarations or comments crossed a surface boundary." );
		var office = SBCompiler.Compile( SBGuiSource.Filter( host, 4 ) );
		if ( office.Gui.ChatSurface != "office" || office.Gui.Surfaces.Count != 1 || office.Data.Player["points"].Initial().Text != "0" )
			failures.Add( "Scoped chat or zeroed sync schema dropped from an authorized projection." );
		if ( SBGuiSource.Filter( host, 7 ) != host.GuiSource || SBCompiler.Compile( host.GuiSource ).Gui.Surfaces.Count != 3 )
			failures.Add( "Full GUI projection changed visible declarations." );
	}

	public static List<string> Run()
	{
		var failures = Control();
		failures.AddRange( Legacy() );
		Versions( failures );
		Storage( failures );
		Client( failures );
		Boundaries( failures );
		Projection( failures );
		return failures;
	}
}
