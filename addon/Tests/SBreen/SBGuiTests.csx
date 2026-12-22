public sealed class SBGuiTests : SBHost
{
	const string Player = "76561198000000001";
	const string Other = "76561198000000002";
	const string Header = "module \"surfaceprobe\" {} gui.surface(\"main\",layer:\"hud\",anchor:\"bottom-left\",x:-4,width:560,height:420) ";
	SBGuiDefinition _definition;
	List<SBGuiPush> _pushes = new List<SBGuiPush>();

	public override SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		_pushes.Add( new SBGuiPush( _definition, name, args, named ) );
		return null;
	}

	static SBGuiRun Client( string extra, SBGuiReadout reader )
	{
		var full = SBCompiler.Compile( Header + extra );
		var program = SBCompiler.Compile( full.GuiSource );
		return new SBGuiRun( program, program.Gui.Surfaces["main"], new SBGuiState(), reader );
	}

	public static List<string> Builders()
	{
		var failures = new List<string>();
		var reader = new SBGuiReadout { Count = 1 };
		reader.Players.Add( new SBGuiPlayer { Id = Player } );
		var run = Client( "gui.style(\"ink\",\"color:#faafb0;position:absolute;left:12px\") gui.replaces(\"ammo\") "
			+ "on(\"gui.render\")(s){gui.column(\"\",\"root\") gui.row() gui.icon(\"close\") gui.spacer() gui.avatar(local.at(0)) gui.end() "
			+ "gui.grid(\"\",\"grid\",columns:3) gui.image(\"https://example.org/icon.png\") gui.shape(\"circle\") gui.ring(0.7) gui.end() "
			+ "gui.box(\"ink\",\"grip\",drag:\"move\") gui.progress(2,\"\",\"meter\") gui.end() "
			+ "gui.scroll(\"\",\"history\") if gui.get(\"before\")==\"yes\" {gui.text(\"before\",\"\",\"notice\")} "
			+ "gui.entry(\"draft\",\"stale\",\"ink\",placeholder:\"Type\") gui.button(\"send\",\"Send\") gui.toggle(\"switch\",true) "
			+ "gui.slider(\"qty\",10,0,5) gui.select(\"route\",1,\"public,local\") gui.end() gui.end()}", reader );
		if ( !run.Render( 1 ) || run.Tree.Ordered.Count != 17 || run.Tree.Nodes["grid"].Columns != 3 || run.Tree.Nodes["meter"].Value != 1
			|| run.Tree.Nodes["route"].Choices[1] != "local" || run.Tree.Nodes["qty"].Value != 5 || run.Tree.Nodes["grip"].Drag != "move"
			|| !run.Program.Gui.Replaces.Contains( "ammo" ) || run.Surface.X != -4 ) failures.Add( "Incorrect widget hierarchy, bounds or declaration projection." );
		var field = run.Tree.Nodes["draft"];
		var serial = field.Serial;
		field.Focused = true;
		field.Draft = "typing";
		field.Caret = 2;
		run.Tree.Nodes["history"].Scroll = 147f;
		var steps = run.Steps;
		var allocated = run.Allocated;
		for ( int i = 0; i < 120; i++ ) if ( run.Render( 2 + i ) ) failures.Add( "An idle HUD executed again." );
		if ( steps == 0 || allocated == 0 || run.Renders != 1 || run.Steps != steps || run.Allocated != allocated ) failures.Add( "Idle VM budget changed." );
		run.State.Set( "before", "yes" );
		run.Render( 130 );
		field = run.Tree.Nodes["draft"];
		if ( !field.Focused || field.Text != "typing" || field.Caret != 2 || serial != field.Serial || field.Order != 1 || run.Tree.Created != 1
			|| run.Tree.Nodes["history"].Scroll != 147f || run.Tree.Nodes["notice"].Order != 0 || run.Tree.Nodes["send"].Order != 2 )
			failures.Add( "Inserting a sibling discarded retained native state or order." );
		return failures;
	}

	public static List<string> Events()
	{
		var failures = new List<string>();
		var run = Client( "gui.style(\"on\",\"opacity:1\") gui.style(\"off\",\"opacity:0\") "
			+ "on(\"gui.open\")(s){gui.focus(\"draft\") gui.show(s)} on(\"gui.close\")(s){gui.hide(s) gui.blur()} "
			+ "on(\"gui.tick\")(s,dt){gui.set(\"time\",dt)} on(\"gui.key\")(s,k){gui.set(\"key\",k) gui.refresh(s)} "
			+ "on(\"gui.subject\")(s,p){gui.set(\"who\",local.id(p))} on(\"gui.state\")(k,v){gui.set(k,v)} "
			+ "on(\"gui.chat\")(p,n,c,t){gui.set(\"line\",n+\":\"+c+\":\"+t)} "
			+ "on(\"gui.render\")(s){gui.entry(\"draft\",gui.get(\"input\"))} "
			+ "on(\"gui.change\")(s,id,v){gui.set(\"input\",v) gui.send(\"typed\",v)} "
			+ "on(\"gui.submit\")(s,id,v){gui.say(v) gui.sound(\"click\")} "
			+ "on(\"gui.click\")(s,id){gui.animate(\"draft\",\"on,off\",0.5) gui.run(\"buy\",\"two words\",1)}", new SBGuiReadout() );
		var id = SBDataValue.Text( "main" );
		var text = SBDataValue.Text( "hello" );
		run.Surface.Fps = 10;
		run.Subject = Player;
		run.GestureOpen = true;
		run.Fire( "gui.open", id );
		run.Fire( "gui.key", id, text );
		run.Fire( "gui.state", SBDataValue.Text( "points" ), text );
		run.Fire( "gui.chat", new SBValue( "player", Player ), text, id, text );
		run.Render( 1 );
		if ( run.Focus != "draft" || run.State.Get( "who" ) != "" || run.State.Get( "key" ) != "hello" || run.State.Get( "points" ) != "hello"
			|| run.State.Get( "line" ) != "hello:main:hello" || run.Render( 1.05 ) || !run.Render( 1.25 ) || run.State.Get( "time" ) != "0.25" ) failures.Add( "Client callbacks or FPS schedule incorrect." );
		run.Fire( "gui.change", id, id, text );
		run.Render( 1.29 );
		var entry = run.Tree.Nodes["draft"];
		if ( run.Submit( "draft", "hello" ) || run.Submit( "fake", "hello" ) ) failures.Add( "Unfocused submit." );
		entry.Focused = true;
		if ( run.Submit( "draft", "forged" ) || !run.Submit( "draft", "hello" ) ) failures.Add( "Submit did not require the exact focused draft." );
		run.Fire( "gui.click", id, id );
		run.Render( 1.4 );
		run.Fire( "gui.close", id );
		if ( run.Focus != "" || run.Effects.Count != 7 || run.Effects[0].Kind != "gui.show" || run.Effects[1].Kind != "gui.refresh" || run.Effects[2].Topic != "typed"
			|| run.Effects[3].Value != "hello" || run.Effects[4].Topic != "click" || run.Effects[5].Value != "\"two words\" 1" || run.Effects[6].Kind != "gui.hide"
			|| entry.Animation( 1.5 ) != "on" || entry.Animation( 2 ) != "off" ) failures.Add( "A queued action, token boundary or animation changed." );
		return failures;
	}

	public static List<string> Reads()
	{
		var failures = new List<string>();
		var reader = new SBGuiReadout { Count = 1, Health = 81, Armor = 12, Ammo = 6, Clip = 4, Reserve = 2, Speed = 22.5, Weapon = "tool", Position = "1,2,3",
			LookingAt = Player, Time = 33, Fps = 78, Ping = 9, Width = 800, Height = 640 };
		reader.Players.Add( new SBGuiPlayer { Id = Player, Name = "Ada", Rank = "admin", Team = "red", Kills = 4, Deaths = 7, Ping = 36 } );
		var run = Client( "on(\"gui.render\")(s){let p=local.at(0) "
			+ "gui.text(\"hp:\"+local.health()+\"/\"+local.armor()+\"/\"+local.weapon()+\"/\"+local.ammo()+\"/\"+local.clip()+\"/\"+local.reserve()) "
			+ "gui.text(\"speed:\"+local.speed()+\"/\"+local.position()+\"/\"+local.lookingAt()) "
			+ "gui.text(\"roster:\"+local.players()+\"/\"+local.name(p)+\"/\"+local.id(p)+\"/\"+local.rank(p)+\"/\"+local.team(p)+\"/\"+local.kills(p)+\"/\"+local.deaths(p)+\"/\"+local.ping(p)) "
			+ "gui.text(\"view:\"+local.time()+\"/\"+local.fps()+\"/\"+local.ping()+\"/\"+local.screenWidth()+\"/\"+local.screenHeight())}", reader );
		run.Render( 1 );
		var rows = run.Tree.Ordered;
		if ( rows[0].Text != "hp:81/12/tool/6/4/2" || rows[1].Text != "speed:22.5/1,2,3/" + Player || rows[2].Text != "roster:1/Ada/" + Player + "/admin/red/4/7/36"
			|| rows[3].Text != "view:33/78/9/800/640" ) failures.Add( "Local values or roster handles lost their identity." );
		return failures;
	}

	public static List<string> Messages()
	{
		var failures = new List<string>();
		var program = SBCompiler.Compile( Header + "on(\"gui.message\")(p,topic,value){gui.push(p,topic,value) gui.pushAll(\"public\",value) gui.show(p,\"main\") gui.hide(p,\"main\")} " );
		if ( program.GuiSource.Contains( "gui.message" ) ) failures.Add( "Server message code leaked." );
		var host = new SBGuiTests { _definition = program.Gui };
		var message = SBGuiGrant.Message( Player, "points", Other );
		var locals = new Dictionary<string, SBValue> { ["p"] = message[0], ["topic"] = message[1], ["value"] = message[2] };
		SBVm.Run( program.Events[0], locals, host );
		var pushes = host._pushes;
		if ( pushes.Count != 4 || pushes[0].Player != Player || pushes[0].Key != "points" || pushes[0].Value != Other || pushes[0].Permits( Other, 1 )
			|| !pushes[1].Permits( Other, 1 ) || pushes[1].Permits( Other, 0 ) || pushes[2].Op != 1 || pushes[3].Op != 2 ) failures.Add( "Spoofed payload selected the push recipient." );
		var who = Guid.NewGuid();
		var mask = 1 | SBGuiGrant.Input;
		int checks = 0;
		var grant = new SBGuiGrant { Connection = who, LiveMask = actor => { checks++; return actor == Player ? mask : 0; } };
		grant.Change( mask );
		var version = grant.Version;
		if ( grant.Accept( program.Gui, Guid.NewGuid(), version, Player, "main", "run", "buy", "", 0 ) || grant.Accept( program.Gui, who, version, Player, "spoof", "send", "ok", "", 0 )
			|| grant.Accept( program.Gui, who, version, Player, "main", "send", "a.b", "", 0 ) || grant.Accept( program.Gui, who, version, Player, "main", "send", "ok", "\n", 0 )
			|| grant.Accept( program.Gui, who, version, Other, "main", "run", "buy", "", 0 ) ) failures.Add( "Invalid sender, id, schema or revoked permission accepted." );
		checks = 0;
		for ( int i = 0; i < 20; i++ ) if ( grant.Accept( program.Gui, who, version, Player, "main", "send", "ok", "", 6 ) != (i < 8) ) failures.Add( "GUI request rate limit failed." );
		if ( checks != 8 ) failures.Add( "Rate-limited packets still walked the permission tree." );
		grant.Change( 0 );
		grant.Change( mask );
		if ( grant.Accept( program.Gui, who, version, Player, "main", "run", "buy", "", 12 ) || checks != 8 ) failures.Add( "Regrant accepted or checked an open panel's stale ticket." );
		var transfer = new SBGuiTransfer();
		if ( transfer.Add( version, 0, 2, "a", 1 ) is not null || transfer.Add( who, 1, 2, "b", 2 ) is not null || transfer.Add( version, 1, 2, "c", 3 ) != "ac" ) failures.Add( "Mixed GUI revisions." );
		var peers = new SBGuiPeers();
		peers.Visit( who ); peers.Finish();
		var old = peers.Revision;
		peers.Visit( version ); peers.Finish();
		if ( old == peers.Revision ) failures.Add( "An equal-count reconnect kept the previous connection's lease." );
		var oversized = new SBGuiPush( program.Gui, "gui.pushAll", new List<SBValue> { SBDataValue.Text( "key" ), SBDataValue.Text( "".PadRight( 1025, 'x' ) ) }, null );
		if ( oversized.Value.Length != 1024 || SBGuiGrant.Payload( "key", oversized.Value + "x" ) ) failures.Add( "Oversized GUI push crossed a wire boundary." );
		return failures;
	}

	static void Refuse( List<string> failures, string body, string problem )
	{
		var run = Client( "on(\"gui.render\")(s){" + body + "}", null );
		try { run.Render( 1 ); failures.Add( "Did not reject " + body ); }
		catch ( Exception e ) { if ( !run.Closed || !e.Message.Contains( problem ) ) failures.Add( e.Message ); }
	}

	static void Audience( List<string> failures )
	{
		const string panel = "gui.surface(\"review\",layer:\"panel\",perm:\"surfaceprobe.staff\") ";
		const string render = "on(\"gui.render\")(s){/*private note*/ let/**/label=\"https://example.org/a/*b*/\" // private line\n if s==\"review\" {gui.text(label)}}";
		const string fields = "data server {memo:string=\"secret default\" @sync(\"perm:surfaceprobe.staff\")}";
		const string cmd = "command \"show\"(){perm:\"surfaceprobe.run\"; print(\"secret command\")} ";
		var mixed = SBCompiler.Compile( Header + panel + fields + cmd + render );
		var projected = mixed.GuiSource;
		if ( projected.Contains( "private note" ) || projected.Contains( "private line" ) || projected.Contains( "surfaceprobe.staff" )
			|| projected.Contains( "surfaceprobe.run" ) || projected.Contains( "secret default" ) || projected.Contains( "secret command" ) ) failures.Add( "GUI projection exposed non-client text." );
		try { SBCompiler.Compile( Header + "gui.replaces(\"scoreboard\") " + panel ); failures.Add( "A public HUD claimed the staff scoreboard." ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "Say which panel replaces scoreboard" ) ) failures.Add( e.Message ); }
		var board = SBCompiler.Compile( Header + "gui.replaces(\"scoreboard\",surface:\"review\") " + panel );
		if ( SBCompiler.Compile( SBGuiSource.Filter( board, 1 ) ).Gui.Replaces.Contains( "scoreboard" ) ) failures.Add( "Staff replacement leaked into public projection." );
		var limited = SBCompiler.Compile( SBGuiSource.Filter( mixed, 1 ) );
		if ( limited.Gui.Surfaces.ContainsKey( "review" ) || !limited.Gui.Surfaces.ContainsKey( "main" ) ) failures.Add( "Denied surface declaration was sent." );
		var publicCode = SBCompiler.Compile( projected );
		if ( !projected.Contains( "https://example.org/a/*b*/" ) || publicCode.Gui.Surfaces.Count != 2 || mixed.Gui.Surfaces["review"].Perm != "surfaceprobe.staff" )
			failures.Add( "Client projection damaged a literal or host permission." );
		foreach ( var expression in new string[] { "gui.push(p,\"memo\",\"confidential\")", "gui.pushAll(\"memo\",\"confidential\")" } )
		{
			try { SBCompiler.Compile( Header + panel + "on(\"gui.message\")(p,k,v){" + expression + "}" ); failures.Add( "Ambiguous staff push accepted." ); }
			catch ( Exception error ) { if ( !error.Message.Contains( "Say which panel" ) ) failures.Add( error.Message ); }
		}
		var scoped = SBCompiler.Compile( Header + panel + "on(\"gui.message\")(p,k,v){gui.push(p,k,v,surface:\"review\") gui.pushAll(k,v,surface:\"review\") gui.pushAll(k,1,surface:\"main\")}" );
		var host = new SBGuiTests { _definition = scoped.Gui };
		var message = SBGuiGrant.Message( Player, "memo", "staff only" );
		SBVm.Run( scoped.Events[0], new Dictionary<string, SBValue> { ["p"] = message[0], ["k"] = message[1], ["v"] = message[2] }, host );
		var pushes = host._pushes;
		var lease = new SBGuiGrant();
		lease.Change( 3 );
		var version = lease.Version;
		if ( !pushes[0].Permits( Player, lease.Mask ) || !pushes[1].Permits( Other, lease.Mask ) || pushes[0].Permits( Other, lease.Mask ) ) failures.Add( "Scoped targeting failed." );
		lease.Change( 1 );
		if ( lease.Version == version || pushes[0].Permits( Player, lease.Mask ) || pushes[1].Permits( Other, lease.Mask ) || !pushes[2].Permits( Other, lease.Mask ) )
			failures.Add( "Public viewer kept the old version, received staff data or lost public pushes." );
		var image = SBCompiler.Compile( Header + "on(\"gui.render\")(s){gui.image(\"https://example.org/a.png\")}" );
		if ( !image.Capabilities.Contains( "domain:example.org" ) ) failures.Add( "Missing image domain capability." );
	}

	static void Switches( List<string> failures )
	{
		foreach ( var area in new string[] { "chat", "scoreboard", "hud" } )
		{
			var target = area == "hud" ? "ammo" : area;
			var definition = SBCompiler.Compile( Header + "gui.replaces(\"" + target + "\") on(\"gui.chat\")(p,n,c,m){}" ).Gui;
			var lease = new SBGuiGrant();
			lease.Change( 1 );
			var open = lease.Version;
			var active = SBGuiPolicy.Visible( definition, area != "hud", true, area != "chat", area != "scoreboard", true, true );
			if ( active || !lease.Change( active ? 1 : 0 ) || lease.Mask != 0 ) failures.Add( area + " remained visible after override revoked." );
			active = SBGuiPolicy.Visible( definition, true, true, true, true, true, true );
			if ( !active || !lease.Change( active ? 1 : 0 ) || lease.Version == open ) failures.Add( area + " did not acquire a new display lease." );
			if ( SBGuiPolicy.Visible( definition, true, false, true, true, true, true ) != (area != "hud") ) failures.Add( "Wrong stock override for " + area );
		}
	}

	public static List<string> Security()
	{
		var failures = new List<string>();
		Audience( failures );
		Switches( failures );
		failures.AddRange( SBGuiSafetyTests.Run() );
		if ( !SBGuiCss.Allowed( "grid-template-columns", "90px 1fr auto" ) || SBGuiCss.Allowed( "grid-template-rows", "1fr -8fr" ) ) failures.Add( "Invalid grid bounds." );
		Refuse( failures, "while true {continue}", "budget" );
		Refuse( failures, "gui.column()", "gui.end" );
		Refuse( failures, "gui.end()", "gui.end" );
		Refuse( failures, "gui.entry(\"x\",\"\") gui.button(\"x\",\"Play\")", "Duplicate" );
		Refuse( failures, "let i=0 while i<97 {gui.spacer() i=i+1}", "tree limit" );
		Refuse( failures, "let i=0 while i<13 {gui.box() i=i+1}", "tree limit" );
		foreach ( var css in new string[] { "background:url(https://evil.org)", "@import 'x'", "color:#ffffff} .admin {opacity:0", "opacity:NaN", "pointer-events:all", "filter:blur(100px)", "font-family:evil", "transform:scale(Infinity)", "z-index:1000", "width:1000000px", "background-image:var(--remote)" } )
		{
			try { SBGuiCss.Parse( css ); failures.Add( "Allowed " + css ); }
			catch ( Exception ) { continue; }
		}
		var good = SBGuiCss.Parse( "font-family:Roboto Mono;transform:translate(10px, 50%) rotate(-60deg);transition:opacity 200ms ease-out;backdrop-filter:blur(6px);background:linear-gradient(to right, #112233, #445566);box-shadow:0 2px 6px #00000080" );
		if ( !good.ContainsKey( "background-image" ) || good.Count != 6 ) failures.Add( "Valid CSS lost." );
		var attack = SBCompiler.Compile( Header + "command \"x\"(t:player){perm:\"surfaceprobe.x\",immunity:true bans.ban(t,\"perm\",\"x\")} on(\"gui.click\")(s,id){gui.run(\"x\",local.id(local.at(0)))}" );
		if ( !SBGuiPolicy.Review( attack.Commands[0] ) || SBGuiPolicy.SameTargets( new List<string> { Player }, new List<string> { Other } ) ) failures.Add( "Hostile GUI skipped review or retargeted an approval." );
		var safe = SBCompiler.Compile( Header + "command \"show\"(){perm:\"surfaceprobe.show\"; print(\"opened\")}" );
		var staged = SBCompiler.Compile( Header + "command \"halt\"(){perm:\"surfaceprobe.halt\"; immunity:true; bans.ban(caller,\"5m\",\"reason\")}" );
		if ( SBGuiPolicy.Review( safe.Commands[0] ) || !SBGuiPolicy.Review( staged.Commands[0] ) ) failures.Add( "Wrong approval rule for a no-player command." );
		foreach ( var call in new string[] { "ui.text(\"a\")", "gui.run(\"x\")", "gui.say(\"x\")", "gui.pushAll(\"a\",1)", "gui.image(\"http://localhost/file\")", "gui.avatar(\"76561198000000001\")" } )
		{
			try { SBCompiler.Compile( Header + "on(\"gui.render\")(s){" + call + "}" ); failures.Add( "Unsafe GUI call: " + call ); }
			catch ( Exception ) { continue; }
		}
		return failures;
	}

	public static List<string> Run()
	{
		var failures = Builders();
		failures.AddRange( Events() );
		failures.AddRange( Reads() );
		failures.AddRange( Messages() );
		failures.AddRange( Security() );
		return failures;
	}
}
