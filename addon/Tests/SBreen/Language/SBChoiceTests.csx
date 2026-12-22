public sealed class SBChoiceTests
{
	// One catalog scan and independent Studio queries normally spread across edits.
	public const int Budget = 30000000;
	SBStudioAssist _assist = new SBStudioAssist();
	Dictionary<string, string> _files = new Dictionary<string, string>();
	List<string> _failures = new List<string>();

	public static string Counts()
	{
		var choices = 0;
		var free = 0;
		var missing = new List<string>();
		foreach ( var spec in SBCatalog.All() )
		{
			for ( int i = 0; i < spec.Keys.Count; i++ )
			{
				if ( spec.Types[i] != "string" ) continue;
				var source = spec.Choices[i];
				if ( source == SBStudioChoices.Free ) free++;
				else if ( source == "" || source == "options" && SBStudioChoices.Options( spec.Name, spec.Keys[i] ) == "" ) missing.Add( spec.Name + ":" + spec.Keys[i] );
				else choices++;
			}
		}
		if ( missing.Count != 0 ) throw new Exception( "Unclassified string arguments: " + string.Join( ", ", missing ) );
		return choices + " choice sources, " + free + " free text";
	}

	public static List<string> Run()
	{
		var test = new SBChoiceTests();
		Counts();
		test._files["main.sbreen"] = "module \"lessons\" {} data player { coins:int=0 @sync(\"owner\") } command \"pay\"() { perm:\"lessons.pay\"; } "
			+ "on(\"start\")(){ timers.after(2,\"salary\"); buffer.push(\"history\",8,\"paid\"); } chat.channel(\"staff\",\"!\")";
		test.Picker();
		test.Options( "gui.surface(\"id\",layer:\"|\")", "hud panel nameplate world" );
		test.Options( "gui.sound(\"|\")", "click hover" );
		test.Options( "units.mass(1,\"|\")", "g kg t oz lb" );
		test.Live();
		test.Insert();
		test.Search();
		test.Drafts();
		return test._failures;
	}

	void Pick( string marked, string query, string source, string expected )
	{
		var text = marked.Replace( "|", "" );
		var caret = marked.IndexOf( '|' );
		_files["draft.sbreen"] = text;
		_assist.Probe( _files, "draft.sbreen", text, caret );
		if ( _assist.Source != source ) _failures.Add( marked + " resolved " + _assist.Source + " not " + source );
		_assist.Pick( _files, "draft.sbreen", text, caret, query );
		if ( _assist.Rows.Count == 0 || _assist.Rows[0].Name != expected ) _failures.Add( marked + " expected " + expected + " got " + (_assist.Rows.Count == 0 ? "no match" : _assist.Rows[0].Name) );
	}

	void Options( string marked, string expected )
	{
		var draft = marked.Replace( "|", "" );
		_files["draft.sbreen"] = draft;
		_assist.Pick( _files, "draft.sbreen", draft, marked.IndexOf( '|' ), "" );
		var options = expected.Split( ' ' ).ToList();
		foreach ( var row in _assist.Rows )
			if ( !options.Remove( row.Name ) ) _failures.Add( "Invalid option " + row.Name + " at " + marked );
		if ( options.Count > 0 ) _failures.Add( "Missing options " + string.Join( ",", options ) + " at " + marked );
	}

	void Picker()
	{
		Pick( "on(\"|\")", "player.death", "game.events", "player.death" );
		Pick( "ui.button(\"Go\",\"|\")", "pa", "game.commands", "pay" );
		Pick( "people.hasPerm(caller, \"|\")", "pay", "game.permissions", "lessons.pay" );
		Pick( "timers.cancel(\"|\")", "sal", "local.timers", "salary" );
		Pick( "buffer.clear(\"|\")", "his", "local.buffer", "history" );
		Pick( "data.get(caller,\"|\")", "co", "player", "coins" );
		Pick( "data player { x:int=0 @sync(\"|\") }", "perm:less", "audience", "perm:lessons.pay" );
		Pick( "gui.sound(\"|\")", "hov", "options", "hover" );
		Pick( "gui.surface(\"id\",layer:\"|\")", "pnael", "options", "panel" );
		if ( _assist.Rows.Count == 0 || !_assist.Rows[0].Sub.Contains( "Did you mean panel?" ) ) _failures.Add( "Missing transposition fix." );
		Pick( "ui.scoreboard(theme:\"|\")", "cus", "options", "custom" );
		Pick( "ui.html(\"\",format:\"|\")", "mark", "options", "markdown" );
		Pick( "math.ease(1,\"|\")", "qua", "options", "quad" );
		Pick( "scene.read(x,\"|\")", "creat", "options", "creator" );
		Pick( "units.speed(1,\"|\")", "km", "options", "km/h" );
		Pick( "color.named(\"|\")", "acc", "game.colours", "accent" );
		Pick( "gui.style(\"title\",\"padding:2px;fo|;gap:4px\")", "font-size", "stylesheet", "font-size:16px" );
		if ( _assist.Rows.Count == 0 || _assist.Rows[0].Key != "\"padding:2px;font-size:16px;gap:4px\"" ) _failures.Add( "A style edit discarded other declarations." );
		Pick( "gui.say(\"message\",\"|\")", "sta", "game.channels", "staff" );
		Pick( "bind.key(\"toggle\",\"|\")", "k", "game.keys", "k" );
	}

	void Live()
	{
		var inventory = _assist.Inventory;
		inventory["game.weapons"] = new List<string> { "other", "mygame.carbine" };
		inventory["game.properties"] = new List<string> { "Other.Lives", "YardHealth.PrivateScore", "YardHealth.Signal" };
		inventory["game.tools"] = new List<string> { "height-tool" };
		inventory["game.sounds"] = new List<string> { "door.sound" };
		inventory["game.panels"] = new List<string> { "panel:myhud" };
		inventory["game.exports"] = new List<string> { "lessons@1.0.0/self", "wallet@2.1.0/balance" };
		inventory["game.keys"] = new List<string> { "escape", "k" };
		inventory["game.ranks"] = new List<string> { "guide" };
		inventory["game.permissions"] = new List<string> { "other.pay", "lessons.audit" };
		Pick( "contact.disarm(\"|\")", "carbine", "game.weapons", "mygame.carbine" );
		Pick( "game.property(caller,\"|\")", "Yard", "game.properties", "YardHealth" );
		Pick( "stats.expose(\"YardHealth\",\"|\")", "Sig", "game.properties", "Signal" );
		Pick( "gui.showIf(\"health\",\"|\")", "belowK", "options", "belowKey" );
		Pick( "game.property(caller,\"YardHealth\",\"|\")", "", "game.properties", "Signal" );
		if ( _assist.Rows.Count != 1 ) _failures.Add( "An unrelated or private property was suggested." );
		Pick( "ui.assetList(\"tools\",\"tools\") on(\"props.tool\")(t) { rule.matches(\"tools\",\"|\", \"tool\") }", "", "game.tools", "height-tool" );
		Pick( "contact.sound(\"|\")", "door", "game.sounds", "door.sound" );
		Pick( "gui.replaces(\"|\")", "myhud", "game.panels", "panel:myhud" );
		Pick( "hooks.read(\"|\")", "wallet", "game.exports", "wallet@2.1.0+/balance" );
		Pick( "hooks.read(\"|\")", "", "game.exports", "wallet@2.1.0+/balance" );
		foreach ( var row in _assist.Rows ) if ( row.Name.StartsWith( "lessons@" ) ) _failures.Add( "A module cannot import itself." );
		Pick( "let exportName = \"|\"", "wallet", "game.all", "wallet@2.1.0+/balance" );
		Pick( "bind.key(\"x\",\"|\")", "", "game.keys", "k" );
		Pick( "styles.get(\"rank\",\"|\")", "", "game.ranks", "guide" );
		Pick( "people.hasPerm(caller,\"|\")", "audit", "game.permissions", "lessons.audit" );
		Pick( "people.hasPerm(caller,\"|\")", "pay", "game.permissions", "lessons.pay" );
		foreach ( var row in _assist.Rows ) if ( row.Name == "other.pay" ) _failures.Add( "Offered another module's permission." );
		inventory["game.weapons"] = new List<string> { "newgame.laser" };
		Pick( "contact.disarm(\"|\")", "", "game.weapons", "newgame.laser" );
	}

	void Search()
	{
		_assist.Inventory["game.sounds"] = new List<string> { "effects/alarm.sound" };
		Pick( "contact.sound(\"|\")", "m", "game.sounds", "effects/alarm.sound" );
		Pick( "contact.sound(\"|\")", "arm.", "game.sounds", "effects/alarm.sound" );
		_assist.Inventory["modules"] = new List<string> { "safe@1.2.0" };
		_assist.Inventory["game.exports"] = new List<string> { "safe@1.2.0/check" };
		Pick( "module \"lessons\" {requires:\"|\"}", "safe@1.2.0", "modules", "safe@1.2.0+" );
		Pick( "hooks.read(\"|\")", "safe@1.2.0/", "game.exports", "safe@1.2.0+/check" );
		Pick( "hooks.read(\"|\")", "safe@1.2.0/check", "game.exports", "safe@1.2.0+/check" );
		if ( _assist.Rows.Count != 2 || _assist.Rows[1].Name != "safe@1.2.0/check" ) _failures.Add( "The exact pin must remain selectable below its compatible range." );
		_assist.Inventory["game.exports"].Add( "safe@1.2.0/tag" );
		Pick( "hooks.read(\"|\")", "safe@1.2.0", "game.exports", "safe@1.2.0+/check" );
		if ( _assist.Rows.Count != 4 || _assist.Rows[1].Name != "safe@1.2.0/check" || _assist.Rows[2].Name != "safe@1.2.0+/tag" || _assist.Rows[3].Name != "safe@1.2.0/tag" )
			_failures.Add( "Each compatible pin and its exact release must stay adjacent across topics." );
		_assist.Inventory["game.commands"] = new List<string> { "later" };
		_assist.InventoryPage = 1;
		Pick( "ui.button(\"Go\",\"|\")", "", "game.commands", "later" );
		if ( _assist.Rows.Count != 1 ) _failures.Add( "A local command repeated on a later host page." );
		_assist.InventoryPage = 0;
	}

	void Drafts()
	{
		Replace( "contact.sound(\"ala|rm); print(\"more\");", "contact.sound(\"effects/alarm.sound\"); print(\"more\");" );
		Replace( "contact.sound(\"ala|); next();", "contact.sound(\"effects/alarm.sound\"); next();" );
		Replace( "contact.sound(\"ala|rm\") // \"", "contact.sound(\"effects/alarm.sound\") // \"" );
		Replace( "contact.sound(\"ala|rm, \", \"next\")", "contact.sound(\"effects/alarm.sound\", \"next\")" );
		var text = "on(\"jo)(p){print(\"next\")}";
		_files["draft.sbreen"] = text;
		_assist.Pick( _files, "draft.sbreen", text, 6, "join" );
		if ( _assist.Rows.Count == 0 || _assist.Rows[0].Key != "\"join\"" || _assist.End != 6 ) _failures.Add( "Repairing an event consumed its existing handler." );
	}

	void Replace( string marked, string expected )
	{
		var text = marked.Replace( "|", "" );
		_files["draft.sbreen"] = text;
		_assist.Pick( _files, "draft.sbreen", text, marked.IndexOf( '|' ), "alarm" );
		if ( _assist.Rows.Count == 0 || text.Substring( 0, _assist.Start ) + _assist.Rows[0].Key + text.Substring( _assist.End ) != expected )
			_failures.Add( "Replacing a missing quote damaged another expression: " + marked );
	}

	void Insert()
	{
		_assist.Inventory["game.events"] = new List<string> { "unregistered.proxy" };
		_files["draft.sbreen"] = "on(\"\")";
		_assist.Pick( _files, "draft.sbreen", _files["draft.sbreen"], 4, "" );
		var events = 0;
		foreach ( var entry in SBCatalog.All() ) if ( entry.Context == "event" ) events++;
		if ( _assist.Rows.Count != events ) _failures.Add( "Event picker must expose every approved event and no unregistered names." );
		var marked = "on(\"gu|\")";
		Pick( marked, "gui.click", "game.events", "gui.click" );
		var draft = marked.Replace( "|", "" );
		var code = draft.Substring( 0, _assist.Start ) + _assist.Rows[0].Key + draft.Substring( _assist.End );
		var program = SBCompiler.Compile( "module \"events\" {} " + code );
		if ( program.Events.Count != 1 || program.Events[0].Args.Count != 2 ) _failures.Add( "Event insertion lost parameters." );
		var value = "a\\b\"c\t\nd";
		_assist.Inventory["game.entities"] = new List<string> { value };
		Pick( "ui.page(\"|\")", "a\\b", "game.all", value );
		var tokens = new SBLexer( _assist.Rows[0].Key ).Scan();
		if ( tokens.Count != 2 || tokens[0].Text != value ) _failures.Add( "Picker must insert a single escaped string." );
		value = "a\"b{tag}";
		_assist.Inventory["game.entities"] = new List<string> { value };
		var greeting = "on(\"start\")(){let name=\"Kai\"; print($\"Hi {name}, welcome |!\")}";
		Pick( greeting, "a\"b", "game.all", value );
		if ( !_assist.Quoted || _assist.Start != greeting.IndexOf( '|' ) || _assist.Start != _assist.End || _assist.Rows[0].Key != _assist.Replacement( value ) )
			_failures.Add( "Free text insertion consumed the surrounding greeting." );
		var updated = greeting.Replace( "|", _assist.Rows[0].Key );
		var hello = SBCompiler.Compile( "module \"hello\" {} " + updated );
		var host = new SBLanguageHost();
		SBVm.Run( hello.Events[0], new Dictionary<string, SBValue>(), host );
		if ( host.Lines.Count != 1 || host.Lines[0] != "Hi Kai, welcome " + value + "!" ) _failures.Add( "Free text insertion changed braces or quotes." );
	}
}
