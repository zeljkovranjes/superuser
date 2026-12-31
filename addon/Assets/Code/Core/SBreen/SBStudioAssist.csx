/// <summary>Studio's engine-free completion engine. Re-index changed files, not the compiled program.
/// Broken drafts and declarations before or after the current file use the same scope rules.</summary>
public sealed class SBStudioAssist
{
	public List<SBStudioChoice> Rows = new List<SBStudioChoice>();
	public int Start;
	public int End;
	public string Signature = "";
	public string Module = "";
	public string Source = "";
	public string Query = "";
	public int InventoryPage;
	public Dictionary<string, List<string>> Inventory = new Dictionary<string, List<string>>();
	Dictionary<string, SBStudioDraft> _files = new Dictionary<string, SBStudioDraft>();
	SBStudioScope _scope;
	SBChecker _checker = new SBChecker( null, null );
	string _prefix;
	bool _quoted;
	bool _fragment;
	bool _interpolated;
	public bool Quoted => _quoted;
	bool _eventStub;
	bool _unfinished;
	string _leading;
	string _trailing;
	bool _picking;
	int Limit => _picking ? 1024 : 64;
	HashSet<string> _offered = new HashSet<string>();
	Dictionary<string, List<SBSpec>> _families;
	const string Icons = "add arrow-left ban check chevron-down chevron-left chevron-right chevron-up close code copy delete download edit eye eye-off filter flag frame globe help home inbox lock message mic-off moderation module more paste person pop-out redo remove reply report reset restore save search settings sort star star-filled strike superuser-mark thumbs-down thumbs-up timer undo unlock upload warning wifi-off window-maximize window-minimize window-pin window-restore wireless bell fly grid heart heart-filled height map";

	SBStudioDraft Sources( Dictionary<string, string> files, string active, string text, int caret )
	{
		// Adding, removing or renaming one file shouldn't discard every other file's index.
		var removed = _files.Count > files.Count;
		if ( !removed ) foreach ( var old in _files.Keys ) if ( !files.ContainsKey( old ) ) { removed = true; break; }
		if ( removed ) foreach ( var old in _files.Keys.ToList() ) if ( !files.ContainsKey( old ) ) _files.Remove( old );
		Module = "";
		foreach ( var path in files.Keys )
		{
			var source = path == active ? text : files[path];
			if ( !_files.ContainsKey( path ) || !_files[path].Update( source, path == active ? caret : 0 ) )
				_files[path] = new SBStudioDraft( source );
			if ( _files[path].Module != "" ) Module = _files[path].Module;
		}
		return _files[active];
	}

	public void Probe( Dictionary<string, string> files, string active, string text, int caret )
	{
		Rows.Clear();
		_offered.Clear();
		_picking = false;
		_scope = null;
		_eventStub = _unfinished = _fragment = _interpolated = _quoted = false;
		Signature = Query = Source = _leading = _trailing = "";
		var draft = Sources( files, active, text, caret );
		var file = draft.At( caret );
		Locate( file, caret - draft.Offset );
		Start += draft.Offset;
		End += draft.Offset;
	}

	void Locate( SBStudioSource file, int caret )
	{
		Start = End = caret;
		if ( file.InComment( caret ) ) return;
		var text = file.Text;
		var token = file.Before( caret );
		var word = file.At( token );
		_quoted = word.StartsWith( "\"" ) && (caret < file.Starts[token] + word.Length || (caret == file.Starts[token] + word.Length && (word.Length == 1 || !word.EndsWith( "\"" ))));
		_interpolated = _quoted && file.At( token - 1 ) == "$";
		var hole = _interpolated ? Hole( text, file.Starts[token] + 1, caret ) : -1;
		if ( hole >= 0 ) _quoted = false;
		if ( _quoted )
		{
			Start = file.Starts[token];
			End = Start + word.Length;
			_unfinished = MissingQuote( text, Start, End, caret );
			if ( _unfinished ) End = SuperuserCodeText.WordEnd( text, caret );
		}
		else
		{
			while ( Start > 0 && (SuperuserCodeText.IsWordCharacter( text[Start - 1] ) || text[Start - 1] == '.' && (Start < 2 || text[Start - 2] != '.')) ) Start--;
			if ( Start > 0 && text[Start - 1] == '@' ) Start--;
			End = SuperuserCodeText.WordEnd( text, caret );
		}
		var begin = _quoted ? Start + 1 : Start;
		Query = text.Substring( begin, caret - begin );
		var cursor = file.Before( Start );
		_scope = new SBStudioScope( file, hole >= 0 ? token - 2 : cursor, hole < 0 ? null : text.Substring( hole, Start - hole ).Replace( "\\\"", "\"" ) );
		Signature = _scope.Signature;
		if ( hole >= 0 ) { _prefix = Query.ToLowerInvariant(); return; }
		var previous = file.At( cursor );
		if ( _quoted || previous == "(" || previous == ":" || previous == "[" || previous == "," || previous == "=" ) Source = Resolve( file, cursor );
		if ( _quoted && Source == "" ) Source = "game.all";
		if ( Source == "game.events" ) EventRange( file, cursor, token );
		if ( _quoted && Source == "game.all" && word.Length > (_unfinished ? 1 : 2) )
		{
			_fragment = true;
			Start = End = caret;
			Query = _prefix = "";
		}
		QueryRange( word, caret );
	}

	static int Hole( string text, int start, int caret )
	{
		var hole = -1;
		var quoted = false;
		for ( int i = start; i < caret; i++ )
		{
			var c = text[i];
			if ( hole < 0 )
			{
				if ( c != '{' ) continue;
				if ( i + 1 < caret && text[i + 1] == '{' ) { i++; continue; }
				hole = i + 1;
			}
			else if ( c == '\\' && i + 1 < caret && text[++i] == '"' ) quoted = !quoted;
			else if ( !quoted && c == '}' ) hole = -1;
		}
		return hole;
	}

	void QueryRange( string word, int caret )
	{
		if ( Source == "modules" || Source == "style" && _scope.Key == "frames" || Source == "local.buffer" && _scope.Key == "keys" || Source == "actions" || Source == "stylesheet" )
		{
			var delimiter = Source == "stylesheet" ? ';' : ',';
			var split = Query.LastIndexOf( delimiter ) + 1;
			if ( Source == "actions" ) split = Math.Max( split, Query.LastIndexOf( ':' ) + 1 );
			while ( split < Query.Length && Query[split] == ' ' ) split++;
			_leading = Query.Substring( 0, split );
			Query = Query.Substring( split );
			if ( _quoted && !_unfinished )
			{
				var tail = word.IndexOf( delimiter, caret - Start );
				if ( tail >= 0 ) _trailing = word.Substring( tail, word.Length - tail - 1 );
			}
		}
		_prefix = Query.ToLowerInvariant();
	}

	// In a broken draft the lexer can mistake the opening quote of the next argument
	// for this one's closing quote. Never delete that argument or following statements.
	static bool MissingQuote( string text, int start, int end, int caret )
	{
		if ( end <= start + 1 || text[end - 1] != '"' ) return true;
		var line = SuperuserCodeText.LineEnd( text, caret );
		var pending = true;
		var delimiter = false;
		for ( int i = start + 1; i < line; i++ )
		{
			var c = text[i];
			if ( pending && c == '\\' ) { i++; continue; }
			if ( c == '"' ) pending = !pending;
			else if ( !pending && c == '/' && i + 1 < line && text[i + 1] == '/' ) break;
			else if ( i >= caret && i < end && (c == ',' || c == ')' || c == ';' || c == '}' || c == ']') ) delimiter = true;
		}
		return pending && (delimiter || end == line);
	}

	string Resolve( SBStudioSource file, int cursor )
	{
		if ( _scope.Slot == 0 && _scope.Name == "on" ) return "game.events";
		if ( _scope.Name == "sync" ) return "audience";
		if ( _scope.Name == "group" ) return "local.settingsGroup";
		if ( file.At( cursor ) == "=" )
		{
			if ( file.At( cursor - 1 ) == "duration" ) return "duration";
			if ( file.At( cursor - 1 ) == "map" ) return "game.maps";
			if ( file.At( cursor - 1 ) == ")" )
			{
				var open = cursor - 2;
				while ( open > 0 && cursor - open < 256 && file.At( open ) != "(" ) open--;
				if ( file.At( open - 1 ) == "enum" ) return "default.enum";
			}
		}
		if ( _scope.Call is not null && _scope.Slot >= 0 && _scope.Key != "" )
		{
			if ( _scope.First == "rank" && _scope.Key == "key" && _scope.Name.StartsWith( "styles." ) ) return "game.ranks";
			if ( _scope.Name == "rule.matches" && _scope.Key == "value" )
			{
				foreach ( var draft in _files.Values )
					foreach ( var part in draft.Parts )
						if ( part.Assets.ContainsKey( _scope.First ) ) return part.Assets[_scope.First];
			}
			var source = _scope.Call.Choices[_scope.Slot];
			return source == SBStudioChoices.Free ? "game.all" : source;
		}
		if ( file.At( cursor ) == ":" )
		{
			var field = file.At( cursor - 1 );
			if ( field == "perm" ) return "game.permissions";
			if ( field == "requires" ) return "modules";
			if ( field == "ident" ) return "game.addons";
		}
		if ( file.At( cursor ) == "[" && file.At( cursor - 2 ) == "permissions" ) return "grants";
		return "";
	}

	void EventRange( SBStudioSource file, int cursor, int token )
	{
		if ( _unfinished )
		{
			var text = file.Text;
			var nextChar = End;
			while ( nextChar < text.Length && (text[nextChar] == ' ' || text[nextChar] == '\t') ) nextChar++;
			if ( nextChar < text.Length && text[nextChar] == ',' ) return;
			var close = nextChar < text.Length && text[nextChar] == ')';
			var rest = close ? nextChar + 1 : nextChar;
			while ( rest < text.Length && (text[rest] == ' ' || text[rest] == '\t') ) rest++;
			if ( rest < text.Length && (text[rest] == '(' || text[rest] == '{') ) return;
			_eventStub = true;
			Start = file.Starts[cursor - 1];
			if ( close ) End = nextChar + 1;
			return;
		}
		var next = _quoted ? token + 1 : cursor + 1;
		var closed = file.At( next ) == ")";
		var after = file.At( closed ? next + 1 : next );
		if ( after == "(" || after == "{" || after == "," ) return;
		_eventStub = true;
		Start = file.Starts[cursor - 1];
		if ( closed ) End = file.Starts[next] + 1;
	}

	public void Pick( Dictionary<string, string> files, string active, string text, int caret, string query )
	{
		Probe( files, active, text, caret );
		if ( Source == "" ) return;
		_prefix = query.ToLowerInvariant();
		_picking = true;
		Literals();
	}

	public void Find( Dictionary<string, string> files, string active, string text, int caret )
	{
		Probe( files, active, text, caret );
		if ( _scope is null ) return;
		_checker.Context( _scope.Event, _scope.Command, _scope.Picker );
		if ( _quoted || Source == "game.events" || Source == "pins" || Source == "labels" || Source == "slots" || Source == "game.exports" )
		{
			if ( Source != "" && Source != "game.all" ) Literals();
			return;
		}
		if ( _scope.Grammar != "" ) { Grammar(); return; }
		if ( _scope.Call is not null ) Arguments();
		if ( _prefix.StartsWith( "settings." ) && _scope.Settings ) { Names( "settings", false ); return; }
		if ( _scope.Handler ) Locals();
		else if ( _scope.Call is null ) TopLevel();
		if ( _scope.Call is null || _scope.Call.Context != "view" ) Catalog( !_scope.Handler );
	}

	int Rank( string key )
	{
		if ( _prefix.Length == 0 ) return 0;
		if ( key.StartsWith( _prefix, System.StringComparison.OrdinalIgnoreCase ) ) return key.Length == _prefix.Length ? 0 : 1;
		if ( _prefix.Length < 2 || _prefix.EndsWith( "." ) )
			return _picking && key.IndexOf( _prefix, System.StringComparison.OrdinalIgnoreCase ) >= 0 ? 3 : -1;
		if ( SBCompiler.Typo( _prefix, key ) ) return 2;
		if ( key.IndexOf( _prefix, System.StringComparison.OrdinalIgnoreCase ) >= 0 ) return 3;
		var p = 0;
		foreach ( char c in key )
		{
			if ( char.ToLowerInvariant( c ) != _prefix[p] ) continue;
			if ( ++p == _prefix.Length ) return 4;
		}
		return -1;
	}

	void Offer( string key, string name, string detail, string kind, int score )
	{
		if ( score < 0 || Rows.Count == Limit && Rows[Limit - 1].Score <= score ) return;
		if ( !_offered.Add( key ) ) return;
		var i = Rows.Count;
		while ( i > 0 && Rows[i - 1].Score > score ) i--;
		if ( Rows.Count == Limit )
		{
			_offered.Remove( Rows[Limit - 1].Key );
			Rows.RemoveAt( Limit - 1 );
		}
		Rows.Insert( i, new SBStudioChoice { Key = key, Name = name, Sub = detail, Kind = kind, Score = score } );
	}

	public static string Quote( string value ) => SBLexer.Quote( value );

	public bool Prefix( SBStudioChoice choice ) => Query.Length > 0 && choice.Name.StartsWith( Query, System.StringComparison.OrdinalIgnoreCase );

	public string Replacement( string value )
	{
		if ( _interpolated ) value = value.Replace( "{", "{{" ).Replace( "}", "}}" );
		var quoted = Quote( _leading + value + _trailing );
		return _fragment ? quoted.Substring( 1, quoted.Length - 2 ) : quoted;
	}

	void Literal( string value, string help, int bonus = 0, string group = "", int pairedRank = -2 )
	{
		if ( _picking && InventoryPage > 0 && group == "" ) return;
		var score = pairedRank == -2 ? Rank( value ) : pairedRank;
		if ( score < 0 || value == "" || value.Length > 2048 || SBLexer.HasIdentity( value ) ) return;
		foreach ( var c in value ) if ( char.IsControl( c ) && c != '\n' && c != '\r' && c != '\t' ) return;
		if ( Source == "actions" && !_leading.TrimEnd().EndsWith( ":" ) ) value += ":" + value;
		var replacement = Replacement( value );
		if ( _eventStub )
		{
			var spec = SBCatalog.Find( value );
			var args = spec is null ? "value" : string.Join( ", ", spec.Keys );
			replacement = "on(" + replacement + ")(" + args + ") {\n\t\n}";
		}
		if ( score == 2 ) help = "Did you mean " + value + "? " + help;
		Offer( replacement, value, help, group == "" ? Source : group, score * 4 + bonus );
	}

	void Words( string choices )
	{
		foreach ( var word in choices.Split( ' ' ) ) Literal( word, _scope.Name + " · " + _scope.Key );
	}

	void Names( string group, bool literal, string prefix = "" )
	{
		foreach ( var draft in _files.Values )
		foreach ( var file in draft.Parts )
		{
			if ( !file.Names.ContainsKey( group ) ) continue;
			var names = file.Names[group];
			foreach ( var key in names.Keys )
			{
				if ( group == "command" && !Command( file, key ) ) continue;
				if ( group == "settings" && literal && StringSetting() && names[key] != "string" ) continue;
				if ( group == "permission" && Module != "" && !key.StartsWith( Module + "." ) ) continue;
				if ( literal ) Literal( prefix + key, names[key] );
				else Offer( "settings." + key, "settings." + key + ": " + names[key], "Module setting", "word", Rank( "settings." + key ) );
			}
		}
	}

	bool StringSetting() => _scope.Name == "ui.assetList" || _scope.Name == "ui.asset_picker" || _scope.Name == "ui.rule_list" || _scope.Name == "ui.domainStatus";

	bool Command( SBStudioSource file, string name )
	{
		var first = file.FirstTypes[name];
		switch ( _scope.Name )
		{
			case "ui.playerAction": return first == "player";
			case "ui.contextAction": return first == "string" || first == "player" && _scope.First == "players";
			case "menu.bar": return first == "";
			case "menu.context": return first == "" || _scope.TargetKind == "player" && first == "player" && file.Arities[name] == 1;
		}
		return true;
	}

	void Installed( string group, string prefix )
	{
		if ( !Inventory.ContainsKey( group ) ) return;
		foreach ( string value in Inventory[group] )
		{
			if ( value.StartsWith( Module + "@" ) ) continue;
			var slash = value.IndexOf( '/' );
			var pin = slash < 0 ? value : value.Substring( 0, slash );
			var stem = prefix + pin.TrimEnd( '+' );
			var suffix = value.Substring( pin.Length );
			var exact = stem + suffix;
			var range = stem + "+" + suffix;
			var a = Rank( exact );
			var b = Rank( range );
			var rank = a < 0 ? b : b < 0 ? a : Math.Min( a, b );
			if ( rank < 0 ) continue;
			Literal( range, "This release or newer within the same major version", 0, group, rank );
			Literal( exact, "Exact release", 0, group, rank );
		}
	}

	void Literals()
	{
		var name = _scope.Name;
		switch ( Source )
		{
			case "options": Words( SBStudioChoices.Options( name, _scope.Key ) ); return;
			case "duration": Words( "5m 15m 1h 1d perm" ); return;
			case "command.argument": Names( "enum:" + _scope.First + ":" + _scope.Slot, true ); return;
			case "default.enum": foreach ( var value in _scope.EnumValues() ) Literal( value, "Declared option" ); return;
			case "grants": Words( "ui.web_view http.read" ); return;
			case "tone": Words( "success warning danger info muted" ); return;
			case "editor.keys": Words( "B G H I J K L M N P U X Z Tab Ctrl+Z Ctrl+R" ); return;
			case "stylesheet": Stylesheet(); return;
			case "game.properties": Properties(); return;
			case "game.keys": Keys(); break;
			case "game.colours": Colours(); break;
			case "local.font": Literal( "Gothic A1", "Default chat font" ); Words( "Inter Roboto Poppins Arial Consolas" ); Names( Source, true ); return;
			case "audience": Words( "owner staff everyone none" ); Names( "permission", true, "perm:" ); return;
			case "actions": Names( "command", true ); return;
			case "column": Names( "column:" + _scope.First, true ); return;
			case "sync:visible": Names( "sync:server", true ); Names( "sync:player", true ); return;
			case "slots":
				Words( "logs ranks bans reports players" );
				if ( name == "ui.tab" ) Installed( "slots", "" );
				return;
			case "modules": case "labels": Installed( Source, "" ); return;
			case "pins":
				if ( Inventory.ContainsKey( "pins" ) ) foreach ( var pin in Inventory["pins"] )
					if ( pin.Contains( '/' ) || name == "addons.require" || name == "addons.available" ) Literal( pin, "Mounted addon or content export", 0, "pins" );
				return;
			case "game.exports": Installed( "hooks", "" ); Installed( Source, "" ); return;
			case "game.events":
				Installed( "hooks", "hook:" );
				if ( _picking && Inventory.ContainsKey( "hooks" ) && !Inventory.ContainsKey( "game.events" ) ) return;
				foreach ( SBSpec spec in SBCatalog.All() ) if ( spec.Context == "event" ) Literal( spec.Name, spec.Signature );
				break;
			case "game.panels":
				if ( !Inventory.ContainsKey( Source ) ) Words( "chat scoreboard nameplates vitals ammo inventory killfeed notices toolinfo pickups ownerlabel hints" );
				break;
			case "game.permissions": Names( "permission", true ); break;
			case "game.commands":
				Names( "command", true );
				if ( name == "ui.playerAction" || name == "ui.contextAction" || name == "gui.run" || name.StartsWith( "menu." ) ) return;
				break;
			case "game.settings": Names( "settings", true ); if ( StringSetting() ) return; break;
			case "game.icons":
				Words( Icons );
				if ( name == "preview.icon" ) Words( "play pause skip-previous skip-next" );
				break;
			case "game.actions": Words( "snap map details undo redo" ); if ( name == "editor.key" ) Words( "primary secondary wheel confirm cancel noclip" ); break;
			case "game.all":
				foreach ( var group in Inventory.Keys )
				{
					if ( group.StartsWith( "game.exports" ) ) Installed( group, "" );
					else if ( group.StartsWith( "game." ) ) Live( group );
				}
				return;
			default: Names( Source, true ); break;
		}
		Live( Source );
	}

	void Properties()
	{
		if ( !Inventory.ContainsKey( Source ) ) return;
		foreach ( var path in Inventory[Source] )
		{
			var split = path.LastIndexOf( '.' );
			if ( split < 1 ) continue;
			var component = path.Substring( 0, split );
			var property = path.Substring( split + 1 );
			if ( !SBMenuField.Allowed( component ) || !SBMenuField.Allowed( property ) ) continue;
			if ( _scope.Key == "component" ) Literal( component, path, 0, Source );
			else if ( component == (_scope.Name == "stats.expose" ? _scope.First : _scope.Second) ) Literal( property, path, 0, Source );
		}
	}

	void Stylesheet()
	{
		// Each selection is a complete declaration. The same validator as compilation
		// filters the samples so unsupported styles cannot be offered after an update.
		var samples = "background-color:#191a1e;color:#ffffff;font-size:16px;font-family:Inter;font-weight:600;text-align:center;letter-spacing:1px;white-space:nowrap;text-overflow:ellipsis"
			+ ";line-height:20px;text-stroke:1px #112233"
			+ ";position:absolute;left:0;right:0;top:0;bottom:0;width:100%;min-width:0;max-width:100%;height:auto;min-height:0;max-height:100%"
			+ ";margin:4px;padding:8px;gap:4px;row-gap:4px;column-gap:4px;display:flex;grid-template-columns:1fr 1fr;grid-template-rows:1fr 1fr"
			+ ";flex-direction:column;flex-grow:1;flex-shrink:0;flex-wrap:wrap;flex-basis:auto;align-items:center;align-self:center;justify-content:center;overflow:hidden"
			+ ";opacity:0.9;border:1px solid #ffffff;border-color:#ffffff;border-radius:8px;box-shadow:0 2px 6px #00000066;text-shadow:0 1px 2px #00000088"
			+ ";background-image:linear-gradient(to right,#191a1e,#22242a);backdrop-filter:blur(4px);filter:blur(2px);transform:scale(1.1);transition:opacity 0.2s";
		foreach ( var item in samples.Split( ';' ) )
		{
			var key = item.Substring( 0, item.IndexOf( ':' ) );
			if ( _leading.Contains( key + ":" ) || _trailing.Contains( key + ":" ) ) continue;
			if ( SBGuiCss.Allowed( key, item.Substring( key.Length + 1 ) ) ) Literal( item, "GUI style · " + key );
		}
	}

	void Keys()
	{
		if ( Inventory.ContainsKey( Source ) ) return;
		if ( _scope.Key == "wheelKey" )
		{
			foreach ( var c in "abcdefghijklmnopqrstuvwxyz0123456789" ) if ( c != 'y' && c != 'u' ) Literal( c.ToString(), "Chat wheel shortcut" );
			for ( int i = 1; i <= 12; i++ ) Literal( "f" + i, "Chat wheel shortcut" );
			return;
		}
		foreach ( var c in "abcdefghijklmnopqrstuvwxyz0123456789[]-=" )
			if ( SBBindKeys.Allowed( c.ToString() ) ) Literal( c.ToString(), "Permitted module key" );
		for ( int i = 0; i <= 9; i++ ) Literal( "kp_" + i, "Numeric keypad" );
		Words( "home end pgup pgdn del pause" );
	}

	void Colours()
	{
		if ( _scope.Name == "color.named" && _scope.Key == "name" )
		{
			Words( "accent window surface well selected text muted on_light success ok warning warn danger info permissions config moderation black white red green blue yellow cyan pink orange purple gray grey gold teal violet magenta transparent" );
			return;
		}
		if ( _scope.Name.StartsWith( "chat." ) ) Words( "accent text muted info ok green warn amber danger red permissions config moderation" );
		Words( "#79D9CC #121316 #191A1E #22242A #303239 #F0F1F3 #A9ADB6 #4CC27E #E0A84A #E0584A #91C9FF #FFFFFF #000000" );
	}

	void Live( string group )
	{
		if ( !Inventory.ContainsKey( group ) ) return;
		foreach ( var value in Inventory[group] )
		{
			if ( Source == "game.permissions" && Module != "" && !value.StartsWith( Module + "." ) ) continue;
			if ( Source == "game.events" )
			{
				var spec = SBCatalog.Find( value );
				if ( spec is null || spec.Context != "event" ) continue;
			}
			if ( Source == "game.keys" && _scope.Name == "bind.key" && !SBBindKeys.Allowed( value.ToLowerInvariant() ) ) continue;
			Literal( value, group + " · current game", 0, group );
		}
	}

	void Arguments()
	{
		if ( _scope.Named ) return;
		var spec = _scope.Call;
		for ( int i = spec.Context == "view" ? 0 : spec.Positional; i < spec.Keys.Count; i++ )
		{
			var key = spec.Keys[i];
			if ( _scope.Supplied.Contains( key ) ) continue;
			var score = Rank( key );
			if ( score >= 0 ) Offer( key + ": ", key + ": " + spec.Types[i], spec.Required[i] ? "Required" : "Optional", "word", score );
		}
	}

	void Locals()
	{
		foreach ( var name in _scope.Locals.Keys )
		{
			var type = _scope.Locals[name];
			Offer( name, name + ": " + type, "Local name", "word", Rank( name ) );
			if ( !_prefix.StartsWith( name.ToLowerInvariant() + "." ) ) continue;
			var fields = type == "item" ? "id label subtitle thumbnail icon category tags badge disabled meta" : type == "context" ? "key selected"
				: type == "msg" ? "sender text channel segments sender.id sender.name sender.rank" : type == "player" && !_scope.Client ? "id name rank" : "";
			if ( fields != "" ) foreach ( var field in fields.Split( ' ' ) )
			{
				var key = name + "." + field;
				Offer( key, key, type + " field", "word", Rank( key ) );
			}
		}
		foreach ( var name in _scope.Functions ) Offer( name, name + "(…)", "Local function", "call", Rank( name ) );
		var language = "true false";
		if ( !_scope.Expression )
		{
			language += " let if else while for return";
			if ( _scope.InLoop ) language += " break continue";
			if ( _scope.CanDefine ) language += " fn";
		}
		foreach ( var key in language.Split( ' ' ) ) Offer( key, key, "Language", "word", Rank( key ) );
	}

	void Grammar()
	{
		var where = _scope.Grammar;
		var types = "int number bool string";
		var words = "";
		switch ( where )
		{
			case "scope": words = "player server"; break;
			case "range": words = "in"; break;
			case "primitive": words = types; break;
			case "setting": words = types + " enum"; break;
			case "argument": words = types + " enum player duration map"; break;
			case "bool": words = "true false"; break;
			case "metadata": words = "title version author description changelog enabled sidebar permissions requires required_addons"; break;
			case "data": words = "@sync"; break;
			case "table": words = "@index"; break;
			case "value": return;
			default:
				words = "@label @description @group @advanced";
				if ( where == "settings:string" ) words += " @document";
				if ( where == "settings:bool" ) words += " @inverted";
				if ( where == "settings:int" || where == "settings:number" ) words += " @range";
				break;
		}
		foreach ( var key in words.Split( ' ' ) )
		{
			if ( _scope.Supplied.Contains( key ) ) continue;
			var call = key.StartsWith( "@" ) && key != "@index" || key == "enum";
			Offer( where == "metadata" ? key + ": " : key, key, "Language", call ? "call" : "word", Rank( key ) );
		}
	}

	void TopLevel()
	{
		foreach ( var name in "command,event,data field,HUD,panel,chatbox,scoreboard,nametag,keybind,C menu entry".Split( ',' ) )
		{
			var score = Rank( name );
			if ( score < 0 || _scope.Admin && (name == "HUD" || name == "panel" || name == "chatbox" || name == "scoreboard" || name == "nametag" || name == "keybind") ) continue;
			Offer( name, name + " · snippet", "Tab moves to the next field; Shift+Tab goes back.", "snippet", score );
		}
		foreach ( var key in "module settings data table on when".Split( ' ' ) )
			Offer( key, key, "Declaration", "word", Rank( key ) );
	}

	IEnumerable<SBSpec> Candidates()
	{
		var dot = _prefix.IndexOf( '.' );
		if ( dot < 1 ) return SBCatalog.All();
		var family = _prefix.Substring( 0, dot );
		if ( _scope.Locals.ContainsKey( family ) && _scope.Locals[family] == "msg" ) family = "msg";
		if ( _families is null )
		{
			_families = new Dictionary<string, List<SBSpec>>();
			foreach ( var item in SBCatalog.All() )
			{
				var end = item.Name.IndexOf( '.' );
				if ( end < 1 ) continue;
				var key = item.Name.Substring( 0, end ).ToLowerInvariant();
				if ( !_families.ContainsKey( key ) ) _families[key] = new List<SBSpec>();
				_families[key].Add( item );
			}
		}
		if ( _families.ContainsKey( family ) ) return _families[family];
		return SBCatalog.All(); // fuzzy match a misspelled namespace
	}

	void Catalog( bool top )
	{
		foreach ( SBSpec spec in Candidates() )
		{
			var listener = spec.Context == "event";
			if ( top != (listener || spec.Context == "view") ) continue;
			if ( _scope.Expression && spec.Result == "void" ) continue;
			if ( top && _scope.Admin && spec.Name.StartsWith( "gui." ) && !listener ) continue;
			var key = spec.Name;
			if ( !top && key.StartsWith( "msg." ) )
			{
				var alias = "";
				foreach ( var local in _scope.Locals.Keys ) if ( _scope.Locals[local] == "msg" ) alias = local;
				if ( alias == "" ) continue;
				key = alias + key.Substring( 3 );
			}
			var score = Rank( key );
			if ( score < 0 && listener && _prefix == "on" ) score = 1;
			if ( score < 0 || !top && (!_checker.Allowed( spec ) || _scope.Function && !SBChecker.Functional( spec )) ) continue;
			var rank = 5 + score * 4 + (listener ? 2 : spec.Context == "pure" ? 1 : 0);
			if ( Rows.Count == Limit && rank >= Rows[Limit - 1].Score ) continue;
			var actual = SBChecker.Overload( spec, _scope.Event );
			var split = actual.Signature.IndexOf( " - " );
			var name = actual.Signature.Substring( 0, split );
			if ( key != spec.Name ) name = key + name.Substring( spec.Name.Length );
			var help = score == 2 ? "Did you mean " + key + "? " : "";
			Offer( key, name, help + actual.Signature.Substring( split + 3 ), listener ? "event" : "call", rank );
		}
	}
}
