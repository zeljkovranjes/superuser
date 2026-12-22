public sealed class SBCompletionTests
{
	// More than fifty independent caret requests, each one well below a frame's script budget.
	public const int Budget = 80000000;
	const string Command = "command \"test\"(p:player) { perm:\"lessons.view\"; ";
	const string Host = "on(\"start\")() { ";
	const string Render = "on(\"gui.render\")(surface) { ";
	const string Click = "on(\"gui.click\")(surface,id) { ";
	Dictionary<string, string> _files = new Dictionary<string, string>();
	SBStudioAssist _assist = new SBStudioAssist();
	List<string> _failures = new List<string>();

	public static List<string> Run()
	{
		var test = new SBCompletionTests();
		test._files["main.sbreen"] = "module \"lessons\" {} settings { percent:int=10 paths:string=\"\" } command \"pay\"() { perm:\"lessons.pay\"; } "
			+ "command \"promote\"(p:player) { perm:\"lessons.promote\"; } "
			+ "data player { coins:int=0 @sync(\"owner\") private:int=0 } data server { round:int=0 @sync(\"everyone\") } "
			+ "table \"houses\" { price:number owner:string @index } table \"cars\" { model:string } "
			+ "gui.surface(\"wallet\",layer:\"panel\") gui.style(\"accent\",\"color:red\") bind.key(\"show\",\"k\",\"Show\")";
		test._assist.Inventory["hooks"] = new List<string> { "town@1.0.0/read" };
		test.Contexts();
		test.Grammar();
		test.Edits();
		test.Partitions();
		test.Quotes();
		test.Parameters();
		test.Snippets();
		return test._failures;
	}

	void Find( string marked )
	{
		var text = marked.Replace( "|", "" );
		_files["view.sbreen"] = text;
		_assist.Find( _files, "view.sbreen", text, marked.IndexOf( '|' ) );
	}

	void Expect( string marked, string key, bool present = true )
	{
		Find( marked );
		foreach ( var item in _assist.Rows ) if ( item.Key == key || key.EndsWith( "\"" ) && item.Key == "\"" + key )
		{
			if ( !present ) _failures.Add( "Invalid suggestion " + key + " at " + marked );
			return;
		}
		if ( present ) _failures.Add( "Missing " + key + " at " + marked );
	}

	void Contexts()
	{
		Expect( Command + "players.ki|", "players.kick" );
		Expect( Host + "players.ki|", "players.kick", false );
		Expect( Render + "gui.te|", "gui.text" );
		Expect( Render + "gui.se|", "gui.send", false );
		Expect( Render + "ui.pa|", "ui.page", false );
		Expect( Render + "data.g|", "data.get", false );
		Expect( Render + "local.h|", "local.health" );
		Expect( Click + "gui.se|", "gui.send" );
		Expect( Click + "gui.sa|", "gui.say", false );
		Expect( "on(\"gui.submit\")(s,id,v) { gui.sa|", "gui.say" );
		Expect( "on(\"gui.message\")(p,t,v){ gui.pu|", "gui.push" );
		Expect( "on(\"gui.message\")(p,t,v){ gui.te|", "gui.text", false );
		Expect( "on(\"props.batch\")(n) { rule.de|", "rule.deny" );
		Expect( "on(\"chat.send\")(m) { m.setS|", "m.setSegments" );
		Expect( "on(\"join\")(who:player){ who.na|", "who.name" );
		Expect( Command + "p.ra|", "p.rank" );
		Expect( Command + "caller.na|", "caller.name" );
		Expect( Command + "settings.pe|", "settings.percent" );
		Expect( Render + "settings.pe|", "settings.percent", false );
		Expect( Host + "let running=1; run|", "running" );
		Expect( Host + "if true { let hidden=1; } hid|", "hidden", false );
		Expect( Host + "for index in 0..1 { ind|", "index" );
		Expect( Host + "for index in 0..1 { if true { bre|", "break" );
		Expect( Host + "while true { con|", "continue" );
		Expect( Host + "while true { break } con|", "continue", false );
		Expect( Host + "if true { f|", "fn", false );
		Expect( Host + "fn twice(n:int):int { return n+n } let n=twi|", "twice" );
		Expect( Host + "fn twice(n:int):int { kv.ge|", "kv.get", false );
		Expect( Host + "prnit|", "print" );
		Expect( Host + "mth.sqr|", "math.sqrt" );
		Expect( Host + "// pri|", "print", false );
		Expect( Host + "/* let secret */ sec|", "secret", false );
		Expect( "broken( ; \n" + Render + "gui.te|", "gui.text" );
		Expect( "ui.page(\"A\"); gui.su|", "gui.surface", false );
		Expect( "ui.page(\"A\"); ui.end(); gui.su|", "gui.surface" );
	}

	void Grammar()
	{
		Expect( "data |", "player" );
		Expect( "data se|", "server" );
		Expect( "settings { speed:|", "enum" );
		Expect( "settings { speed:|", "player", false );
		Expect( "data server { active:|", "bool" );
		Expect( "data player { name:|", "enum", false );
		Expect( "table \"log\" { count:|", "int" );
		Expect( "command \"run\"(p:|)", "player" );
		Expect( "command \"run\"(p:player, time:d|)", "duration" );
		Expect( Host + "fn count(n:|", "number" );
		Expect( Host + "fn count(n:int):|", "int" );
		Expect( Host + "fn count(n:int):|", "let", false );
		Expect( "data player { points:int=1 @|", "@sync" );
		Expect( "data player { points:int=1 @|", "@index", false );
		Expect( "table \"log\" { points:int @|", "@index" );
		Expect( "table \"log\" { points:int @|", "@sync", false );
		Expect( "settings { active:bool=true @|", "@inverted" );
		Expect( "settings { active:bool=true @|", "@range", false );
		Expect( "settings { subtitle:string=\"\" @|", "@document" );
		Expect( "module \"lessons\" {title:\"Test\", |}", "version: " );
		Expect( "module \"lessons\" {title:\"Test\", |}", "title: ", false );
		Expect( "module \"lessons\" { | description:\"Test\"}", "description: ", false );
		Expect( "module \"lessons\" {enabled:|}", "true" );
		Expect( Host + "for i |", "in" );
		Expect( Host + "for i in 0..peop|", "people.count" );
		Expect( Host + "let x=|", "let", false );
		Expect( Host + "let x=pri|", "print", false );
		Expect( Host + "if |", "if", false );
		Expect( Host + "print(|)", "for", false );
		Expect( Host + "print(|)", "true" );
		Expect( Render + "let p=local.at(0); p.|", "p.name", false );
		Expect( "on(\"gui.subject\")(s,p){ p.|", "p.rank", false );
		Expect( Render + "gui.text($\"Health {local.he|}\")", "local.health" );
		Expect( Host + "let score=1; print($\"{{ok}} {sco|}\")", "score" );
		Expect( Host + "let score=1; print($\"{{sco|}}\")", "score", false );
		Expect( Host + "print($\"{le|}\")", "let", false );
	}

	void Edits()
	{
		Find( Host + "prnit|" );
		if ( _assist.Rows.Count == 0 || _assist.Prefix( _assist.Rows[0] ) ) _failures.Add( "A typo should not intercept Enter." );
		Find( Host + "pri|" );
		if ( _assist.Rows.Count == 0 || !_assist.Prefix( _assist.Rows[0] ) ) _failures.Add( "A prefix should accept Enter." );
		Find( "module \"lessons\" {version:\"1.0.1\", |}" );
		if ( _assist.Rows.Count == 0 || _assist.Prefix( _assist.Rows[0] ) ) _failures.Add( "An empty prefix should insert a newline." );
		Expect( Render + "gui.te| /* tr */ } " + Host + "print(1) }", "gui.text" );
		Expect( Render + "gui.tex| /* tr */ } " + Host + "print(1) }", "gui.text" );
		Expect( Render + "gui.tex /* tr| */ } " + Host + "print(1) }", "true", false );
		Expect( Render + "gui.tex /* tr */ } " + Host + "pri|(1) }", "print" );
		Expect( "settings { points:string=\"\" } ui.assetList(\"poi|\")", "points\"" );
		Expect( "settings { points:int=1 } ui.assetList(\"poi|\")", "points\"", false );
		Expect( "gui.surface(\"news\",layer:\"p|\")", "panel\"" );
		Expect( "gui.surface(\"news\",layer:\"pa|\")", "panel\"" );
		Expect( "gui.surface(\"news\",layer:\"panel\") " + Click + "gui.show(\"new|\")", "news\"" );
		Find( "gui.surface(\"notices|\",layer:\"panel\") " + Click + "gui.show(\"new\")" );
		Expect( "gui.surface(\"notices\",layer:\"panel\") " + Click + "gui.show(\"new|\")", "news\"", false );
	}

	void Partitions()
	{
		var first = "command \"alpha\"() { perm:\"lessons.alpha\"; /* " + new string( 'a', 2200 ) + " */ }\n";
		var second = "command \"bravo\"() { perm:\"lessons.bravo\"; /* " + new string( 'b', 2200 ) + " */ }\n";
		var draft = first + second + "ui.button(\"Do\",\"al|\")";
		Expect( draft, "\"alpha\"" );
		if ( _assist.Start != draft.IndexOf( '|' ) - 3 || _assist.End != draft.IndexOf( '|' ) + 1 )
			_failures.Add( "Replacement offsets must stay relative to the entire file." );
		Find( first.Replace( "alpha\"", "alpine|\"" ) + second + "ui.button(\"Do\",\"al\")" );
		Expect( first.Replace( "alpha\"", "alpine\"" ) + second + "ui.button(\"Do\",\"al|\")", "\"alpine\"" );
		Expect( first + second + Render + "gui.te|", "gui.text" );
		Expect( first.Replace( "*/ }", " " ) + second.Replace( "*/ }", " " ) + Render + "gui.te|", "gui.text", false );
		Expect( first + second + Render + "gui.te|", "gui.text" );
	}

	void Quotes()
	{
		Expect( "on(\"gui.ren|\")", "on(\"gui.render\")(surface) {\n\t\n}" );
		Expect( "on(\"gui.ren|", "on(\"gui.render\")(surface) {\n\t\n}" );
		Expect( "on(\"hook:tow|\")", "on(\"hook:town@1.0.0+/read\")(value) {\n\t\n}" );
		Expect( "on(\"gui.ren|\")(s) { gui.text(s) }", "\"gui.render\"" );
		Expect( Host + "exports.call(\"town|\",\"\")", "town@1.0.0+/read\"" );
		if ( _assist.Rows[0].Key != "\"town@1.0.0+/read\"" ) _failures.Add( "Compatible pin not ranked first." );
		Expect( "ui.button(\"Pay\",\"pa|\")", "pay\"" );
		Expect( "ui.page(\"A\",perm:\"les|\")", "lessons.pay\"" );
		Expect( Command + "hasPerm(\"le|\")", "lessons.pay\"" );
		Expect( "ui.assetList(\"p|\")", "paths\"" );
		Expect( "ui.assetList(\"p|\")", "percent\"", false );
		Expect( "ui.playerAction(\"Do\",\"p|\")", "promote\"" );
		Expect( "ui.playerAction(\"Do\",\"p|\")", "pay\"", false );
		Expect( "menu.bar(\"M\",\"Do\",\"p|\")", "promote\"", false );
		Expect( "menu.context(\"Do\",\"p|\",kind:\"player\")", "promote\"" );
		Expect( "menu.context(\"Do\",\"p|\")", "promote\"", false );
		Expect( Command + "data.get(p,\"co|\")", "coins\"" );
		Expect( Command + "data.server(\"r|\")", "round\"" );
		Expect( Render + "sync.get(\"c|\")", "coins\"" );
		Expect( Render + "sync.get(\"p|\")", "private\"", false );
		Expect( Render + "sync.server(\"r|\")", "round\"" );
		Expect( Host + "db.insert(\"h|\")", "houses\"" );
		Expect( Host + "db.get(\"houses\",db.id(\"houses\",0),\"pr|\")", "price\"" );
		Expect( Host + "db.find(\"houses\",\"m|\")", "model\"", false );
		Expect( Click + "gui.show(\"w|\")", "wallet\"" );
		Expect( Render + "gui.text(1,\"ac|\")", "accent\"" );
		Expect( Render + "gui.icon(\"hea|\")", "heart\"" );
		Expect( "gui.surface(\"x\",anchor:\"bo|\")", "bottom-left\"" );
		Expect( "gui.surface(\"x\",layer:\"pa|\")", "panel\"" );
		Expect( "gui.surface(\"x\",key:\"sh|\")", "show\"" );
		Expect( "gui.replaces(\"sco|\")", "scoreboard\"" );
		Expect( "data player { x:int=0 @sync(\"ow|\") }", "owner\"" );
		Expect( "menu.context(\"Do\",\"pay\",kind:\"pl|\")", "player\"" );
		Expect( "settings { mode:enum(\"small\",\"tall\")=\"ta|\" }", "\"tall\"" );
		Expect( "command \"arrange\"(size:enum(\"small\",\"tall\")){perm:\"lessons.pay\";} " + Click + "gui.run(\"arrange\",\"ta|\")", "\"tall\"" );
	}

	void Parameters()
	{
		Expect( "gui.surface(\"x\",la|)", "layer: " );
		Expect( "gui.surface(\"x\",layer:\"hud\",la|)", "layer: ", false );
		Expect( "gui.surface(\"x\",i|)", "id: ", false );
		Expect( "gui.surface(\"x\",a|,anchor:\"top\")", "anchor: ", false );
		Find( Host + "math.clamp(math.abs(1), |)" );
		if ( !_assist.Signature.Contains( "【min:number】" ) ) _failures.Add( "Nested call lost the outer parameter." );
		Find( "gui.surface(\"x\",fps:|)" );
		if ( !_assist.Signature.Contains( "【fps?:int】" ) ) _failures.Add( "Named argument not highlighted." );
		Find( Host + "fn greet(n:string,days:int):string { return n } let x=greet(\"Kai\", |)" );
		if ( !_assist.Signature.Contains( "【days:int】" ) ) _failures.Add( "Local function signature not highlighted." );
		Find( Host + "fn twice(n:int):int { return n+n } print($\"{twice(|)}\")" );
		if ( !_assist.Signature.Contains( "【n:int】" ) ) _failures.Add( "Local function signature lost in interpolation." );
		Find( "on(\"gui.re|nd\")" );
		if ( _assist.Start != 0 || _assist.End != 14 ) _failures.Add( "Replace the incomplete event header, including its closing parenthesis." );
	}

	void Snippets()
	{
		foreach ( var key in "command,event,data field,HUD,panel,chatbox,scoreboard,nametag,keybind,C menu entry".Split( ',' ) )
		{
			Expect( key.Substring( 0, 2 ) + "|", key );
			var snippet = new SBStudioSnippet( SBStudioSnippet.Template( key, "lessons" ), "\t" );
			if ( snippet.Stops.Count < 2 || snippet.Stops.Count % 2 != 0 || snippet.Stops[1] <= snippet.Stops[0] ) _failures.Add( "Invalid stops: " + key );
			try { SBCompiler.Compile( "module \"lessons\" {}\n" + snippet.Text ); }
			catch ( Exception error ) { _failures.Add( key + ": " + error.Message ); }
		}
	}

	// Time an already opened project, as Studio does for successive edits in the active file.
	public static double Time()
	{
		var assist = new SBStudioAssist();
		var files = new Dictionary<string, string>();
		var main = new StringBuilder();
		main.Append( "module \"lessons\" {}\n" );
		var caret = 0;
		var line = "  print(\"report line of text \" + text.string(math.max(1, 2)));\n";
		for ( int j = 0; main.Length + 1024 < SBCompiler.MaximumBytes; j++ )
		{
			if ( j == 55 )
			{
				main.Append( "gui.surface(\"hud\",layer:\"hud\")\n" + Render + "gui.te" );
				caret = main.Length;
				main.Append( " }\n" );
			}
			main.Append( "command \"report_" + j + "\"(p:player, n:int) { perm:\"lessons.report\";\n  let total = n;\n" );
			for ( int k = 0; k < 12; k++ ) main.Append( line );
			main.Append( "}\n" );
		}
		var text = main.ToString() + new string( ' ', SBCompiler.MaximumBytes - main.Length - 1 );
		var alternate = text.Insert( caret, "x" );
		files["main.sbreen"] = alternate;
		var first = text.IndexOf( "perm:" ) + 6;
		var last = text.LastIndexOf( "print(" ) + 6;
		var before = text.Insert( first, " " );
		var after = text.Insert( last, " " );
		if ( SBCompiler.Join( files ).Length != SBCompiler.MaximumBytes ) throw new Exception( "Timing fixture must fill the project." );
		assist.Find( files, "main.sbreen", text, caret );
		var start = DateTime.UtcNow.Ticks;
		for ( int i = 0; i < 12; i++ )
		{
			// Insert and delete in a permission literal, a GUI name and a call argument.
			var inserting = i % 2 == 0;
			var place = (i / 2) % 3;
			var edit = !inserting ? text : place == 0 ? before : place == 1 ? alternate : after;
			var at = place == 0 ? first : place == 1 ? caret : last;
			assist.Find( files, "main.sbreen", edit, at + (inserting && place == 1 ? 1 : 0) );
			if ( place == 0 && assist.Source != "game.permissions" ) throw new Exception( "Permission index lost." );
			if ( place == 1 && (assist.Rows.Count == 0 || assist.Rows[0].Key != "gui.text" || assist.Start != caret - 6) ) throw new Exception( "No matching GUI completion." );
			if ( place == 2 && !assist.Signature.StartsWith( "print(" ) ) throw new Exception( "Signature lost." );
		}
		return (DateTime.UtcNow.Ticks - start) / 120000.0;
	}
}
