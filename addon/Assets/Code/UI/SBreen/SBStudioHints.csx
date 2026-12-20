/// <summary>Completion works on unfinished source. Signatures and event argument types come from the compiler,
/// not from a second API list. Token scanning is tolerant, never used to authorize or execute anything.</summary>
public sealed class SBStudioHints
{
	public List<SuperuserSuggestion> Rows = new List<SuperuserSuggestion>();
	public int Start;
	public int End;
	List<SuperuserSuggestion> _catalog = new List<SuperuserSuggestion>();
	Dictionary<string, string> _locals = new Dictionary<string, string>();
	Dictionary<string, string> _settings = new Dictionary<string, string>();
	string _prefix;
	SBSpec _call;
	int _quote;
	string _argument;
	bool _comment;
	List<string> _pins = new List<string>();
	List<string> _fallbacks = new List<string>();
	List<string> _hooks = new List<string>();
	List<string> _labels = new List<string>();
	List<string> _slots = new List<string>();

	public void Inventory( JsonObject reply )
	{
		_pins.Clear();
		_fallbacks.Clear();
		_hooks.Clear();
		_labels.Clear();
		_slots.Clear();
		if ( reply["slots"] is JsonArray slots ) foreach ( var slot in slots ) _slots.Add( slot.GetValue<string>() );
		if ( reply["pins"] is JsonArray pins )
		{
			foreach ( var node in pins )
			{
				var pin = node.GetValue<string>();
				if ( !SBRequirements.IsPin( pin ) ) continue;
				if ( SBRegistryWire.Version( pin.Substring( pin.IndexOf( '@' ) + 1 ) ) ) _pins.Add( pin );
				else _fallbacks.Add( pin );
			}
		}
		if ( reply["hooks"] is JsonArray hooks ) foreach ( var hook in hooks ) _hooks.Add( hook.GetValue<string>() );
		if ( reply["labels"] is JsonArray labels ) foreach ( var label in labels ) _labels.Add( label.GetValue<string>() );
	}

	void AddonHints( List<string> pins, bool presence, bool declared )
	{
		foreach ( var pin in pins )
		{
			if ( Rows.Count >= 12 ) break;
			if ( !pin.Contains( _prefix ) || !presence && !pin.Contains( '/' ) ) continue;
			var detail = declared ? "Release declared by a mounted addon." : "Mounted export.";
			if ( pin.EndsWith( "@tool-v1" ) ) detail = "Tool event contract only. No addon version is pinned.";
			else if ( pin.StartsWith( "weapon/" ) && pin.Contains( "@c" ) ) detail = "Mounted prefab content checksum, not an addon release.";
			Rows.Add( Item( (_quote < 0 ? "\"" : "") + pin + "\"", pin, detail, "word" ) );
		}
	}

	void References( SBStudioProject project, string text, int caret )
	{
		var presence = _argument == "addons.require" || _argument == "addons.available";
		var addon = presence || _argument == "addons.matches" || _argument == "addons.optional";
		var listener = _argument == "on";
		var extension = _argument == "ui.tab" || _argument == "ui.contextAction";
		if ( !addon && !listener && !extension && _argument != "hooks.read" && _argument != "hooks.player" ) return;
		if ( _quote >= 0 )
		{
			Start = _quote + 1;
			_prefix = text.Substring( Start, caret - Start ).ToLowerInvariant();
		}
		End = caret;
		if ( _quote < 0 && End < text.Length && text[End] == '"' ) End++;
		while ( End < text.Length && (SuperuserCodeText.IsWordCharacter( text[End] ) || "@/.-:".IndexOf( text[End] ) >= 0) ) End++;
		if ( End < text.Length && text[End] == '"' ) End++;
		if ( addon )
		{
			AddonHints( _pins, presence, true );
			AddonHints( _fallbacks, presence, false );
			return;
		}

		var open = _quote >= 0 ? "" : "\"";
		if ( listener )
		{
			foreach ( var entry in _catalog )
			{
				if ( entry.Kind != "event" || !Matches( entry.Key ) ) continue;
				Rows.Add( Item( open + entry.Key + "\"", entry.Name, entry.Sub, "word" ) );
			}
		}
		var own = (project.LastGood is null ? project.Id : project.LastGood.Id) + "@";
		if ( extension )
		{
			foreach ( var surface in new List<string> { "logs", "ranks", "bans", "reports", "players" } )
				if ( surface.Contains( _prefix ) ) Rows.Add( Item( open + surface + "\"", surface, "Append to the native panel", "word" ) );
			if ( _argument == "ui.tab" )
				foreach ( var slot in _slots )
				{
					if ( slot.StartsWith( own ) || !slot.Contains( _prefix ) ) continue;
					Rows.Add( Item( open + slot + "\"", slot, "Pin the installed module and use its UI slot", "word" ) );
					if ( Rows.Count >= 12 ) break;
				}
			return;
		}
		var count = 0;
		var references = _argument == "hooks.player" ? _labels : _hooks;
		foreach ( var hook in references )
		{
			if ( hook.StartsWith( own ) ) continue;
			var value = listener ? "hook:" + hook : hook;
			if ( !value.Contains( _prefix ) ) continue;
			Rows.Add( Item( open + value + "\"", value, "Exact installed module version", "word" ) );
			if ( ++count >= 12 ) break;
		}
	}

	public SBStudioHints()
	{
		_catalog.Add( Item( "changelog: \"\"", "changelog: string", "Release notes, up to 1024 characters.", "word" ) );
		_catalog.Add( Item( "description: \"\"", "description: string", "Describe this release, up to 1024 characters.", "word" ) );
		foreach ( var entry in SBCompiler.Signatures() )
		{
			var split = entry.IndexOf( " - " );
			var signature = split < 0 ? entry : entry.Substring( 0, split );
			var doc = split < 0 ? "" : entry.Substring( split + 3 );
			var paren = signature.IndexOf( '(' );
			var key = paren < 0 ? signature : signature.Substring( 0, paren );
			var kind = paren < 0 ? "word" : "call";
			if ( signature.StartsWith( "on(\"" ) )
			{
				key = signature.Split( '"' )[1];
				kind = "event";
			}
			_catalog.Add( Item( key, signature, doc, kind ) );
		}
	}

	static SuperuserSuggestion Item( string key, string name, string doc, string kind )
	{
		var item = new SuperuserSuggestion();
		item.Key = key;
		item.Name = name;
		item.Sub = doc;
		item.Kind = kind;
		return item;
	}

	bool Matches( string key ) => _prefix == "" || key.ToLowerInvariant().StartsWith( _prefix );

	public void Find( SBStudioProject project, string text, int caret )
	{
		Rows.Clear();
		Start = caret;
		while ( Start > 0 && (SuperuserCodeText.IsWordCharacter( text[Start - 1] ) || text[Start - 1] == '.') ) Start--;
		if ( Start > 0 && text[Start - 1] == '@' ) Start--;
		End = SuperuserCodeText.WordEnd( text, caret );
		_prefix = text.Substring( Start, caret - Start ).ToLowerInvariant();
		_locals.Clear();
		_settings.Clear();
		_call = null;
		_comment = false;
		_quote = -1;
		_argument = "";
		Scope( text, Start );
		if ( _comment ) return;
		if ( _quote >= 0 || _argument == "on" || _argument == "ui.tab" || _argument == "ui.contextAction" || _argument == "hooks.read" || _argument == "hooks.player" || _argument == "addons.matches"
			|| _argument == "addons.optional" || _argument == "addons.require" || _argument == "addons.available" )
		{
			References( project, text, caret );
			return;
		}
		if ( caret > 0 && text[caret - 1] == '"' ) return;

		if ( _call is not null && (_call.Context == "view" || _call.Context == "any") )
		{
			for ( int i = 0; i < _call.Keys.Count; i++ )
			{
				var key = _call.Keys[i];
				if ( !Matches( key ) || _call.Context != "view" && i < _call.Positional ) continue;
				Rows.Add( Item( key + ": ", key + ": " + _call.Types[i], _call.Name + (_call.Required[i] ? " · required" : " · optional"), "word" ) );
			}
		}
		var dot = _prefix.LastIndexOf( '.' );
		var receiver = dot > 0 ? text.Substring( Start, dot ) : "";
		if ( receiver == "settings" )
		{
			if ( project.LastGood is not null )
				foreach ( var setting in project.LastGood.Settings )
					if ( !_settings.ContainsKey( setting.Name ) ) _settings[setting.Name] = setting.Type;
			foreach ( var key in _settings.Keys )
				if ( Matches( "settings." + key ) ) Rows.Add( Item( "settings." + key, "settings." + key + ": " + _settings[key], "Module setting", "word" ) );
			return;
		}
		if ( dot < 0 )
			foreach ( var name in _locals.Keys )
				if ( Matches( name ) ) Rows.Add( Item( name, name + ": " + _locals[name], "Local name", "word" ) );

		var alias = _locals.ContainsKey( receiver ) ? _locals[receiver] : "";
		if ( alias == "item" || alias == "context" )
		{
			var fields = alias == "item" ? "id,label,subtitle,thumbnail,icon,category,tags,badge,disabled,meta" : "key,selected";
			foreach ( var field in fields.Split( ',' ) )
			{
				var key = receiver + "." + field;
				if ( !Matches( key ) ) continue;
				var type = alias == "item" ? (field == "meta" ? "metadata" : SBPickerItem.Type( field )) : field == "key" ? "string" : "set";
				Rows.Add( Item( key, key + ": " + type, "Picker " + alias, "word" ) );
			}
			return;
		}
		if ( alias == "" && (receiver == "target" || receiver == "caller" || receiver == "msg.sender") ) alias = "player";
		foreach ( var entry in _catalog )
		{
			if ( entry.Kind == "event" )
			{
				if ( dot < 0 && (Matches( entry.Key ) || Matches( "on" )) ) Rows.Add( entry );
				continue;
			}
			if ( alias == "player" || alias == "msg" )
			{
				if ( !entry.Key.StartsWith( alias + "." ) ) continue;
				var key = receiver + entry.Key.Substring( alias.Length );
				if ( Matches( key ) ) Rows.Add( Item( key, receiver + entry.Name.Substring( alias.Length ), entry.Sub, entry.Kind ) );
			}
			else if ( Matches( entry.Key ) && !_locals.ContainsKey( entry.Key ) ) Rows.Add( entry );
		}
		if ( Rows.Count > SuperuserUiLimits.MostChoices ) Rows.RemoveRange( SuperuserUiLimits.MostChoices, Rows.Count - SuperuserUiLimits.MostChoices );
	}

	// Read declaration names only. In particular, text in a string or a comment cannot offer a fake local.
	void Scope( string text, int end )
	{
		var depth = 0;
		var header = "";
		var previous = "";
		var older = "";
		var third = "";
		var eventArgs = false;
		string[] pickerArgs = null;
		SBSpec listener = null;
		var arg = 0;
		for ( int i = 0; i < end; )
		{
			var c = text[i];
			if ( c <= ' ' ) { i++; continue; }
			var next = TokenEnd( text, i, end );
			if ( c == '/' && i + 1 < end && (text[i + 1] == '/' || text[i + 1] == '*') )
			{
				_comment = next > end || next == end && text[i + 1] == '/';
				i = next;
				continue;
			}
			if ( c == '"' )
			{
				if ( next > end ) { _quote = i; return; }
				if ( _argument == "on" ) listener = SBCatalog.Find( text.Substring( i + 1, next - i - 2 ) );
				_argument = "";
				i = next;
				continue;
			}
			_argument = "";
			var token = text.Substring( i, next - i );
			if ( depth == 0 && (token == "command" || token == "on" || token == "settings") )
			{
				header = token;
				if ( token == "command" ) _locals["caller"] = "player";
			}
			else if ( token == "{" ) { depth++; eventArgs = false; }
			else if ( token == "}" )
			{
				depth = Math.Max( 0, depth - 1 );
				if ( depth == 0 ) { _locals.Clear(); header = ""; listener = null; pickerArgs = null; arg = 0; }
			}
			else if ( token == "(" )
			{
				eventArgs = listener is not null && previous == ")" && depth == 0;
				if ( depth == 0 && third == "picker" && older == "." && SBPickerSpec.Parameters( previous ) != "" )
					pickerArgs = SBPickerSpec.Parameters( previous ).Split( ',' );
				_argument = older == "." ? third + "." + previous : previous;
				_call = SBCatalog.Find( _argument );
			}
			else if ( token == ")" ) { eventArgs = false; _call = null; }
			else if ( token == ":" && previous == "label" && _call is not null && (_call.Name == "ui.chatbox" || _call.Name == "ui.scoreboard") )
				_argument = "hooks.player";
			else if ( SuperuserCodeText.IsWordCharacter( c ) )
			{
				if ( _locals.Count < 64 )
				{
					if ( previous == "let" ) _locals[token] = "local";
					if ( depth == 0 && pickerArgs is not null && arg < pickerArgs.Length ) _locals[token] = pickerArgs[arg++];
					if ( eventArgs && listener is not null && arg < listener.Types.Count ) _locals[token] = listener.Types[arg++];
					if ( previous == ":" && header == "command" && depth == 0 ) _locals[older] = token;
				}
				if ( previous == ":" && header == "settings" && depth == 1 && _settings.Count < 64 ) _settings[older] = token;
			}
			third = older;
			older = previous;
			previous = token;
			i = next;
		}
	}

	static int TokenEnd( string text, int i, int end )
	{
		var c = text[i];
		if ( c == '/' && i + 1 < end && text[i + 1] == '/' ) return SuperuserCodeText.LineEnd( text, i );
		if ( c == '/' && i + 1 < end && text[i + 1] == '*' )
		{
			for ( int p = i + 2; p + 1 < end; p++ )
				if ( text[p] == '*' && text[p + 1] == '/' ) return p + 2;
			return end + 1;
		}
		if ( c == '"' )
		{
			for ( int p = i + 1; p < end; p++ )
			{
				if ( text[p] == '"' ) return p + 1;
				if ( text[p] == '\\' ) p++;
			}
			return end + 1;
		}
		if ( !SuperuserCodeText.IsWordCharacter( c ) ) return i + 1;
		var next = i + 1;
		while ( next < end && SuperuserCodeText.IsWordCharacter( text[next] ) ) next++;
		return next;
	}

	public static int[] Highlight( string text )
	{
		var paint = new int[text.Length];
		for ( int i = 0; i < text.Length; )
		{
			var next = Math.Min( text.Length, TokenEnd( text, i, text.Length ) );
			var c = text[i];
			var kind = 0;
			if ( c == '"' ) kind = 4;
			else if ( c == '/' && next > i + 1 ) kind = 5;
			else if ( c >= '0' && c <= '9' ) kind = 3;
			else if ( SuperuserCodeText.IsWordCharacter( c ) )
			{
				var word = text.Substring( i, next - i );
				if ( word == "module" || word == "command" || word == "settings" || word == "on" || word == "let" || word == "true" || word == "false" ) kind = 1;
				else if ( word == "while" || word == "return" || word == "if" || word == "else" ) kind = 2;
				else if ( next < text.Length && text[next] == '(' ) kind = 6;
				else if ( next < text.Length && text[next] == '.' ) kind = 7;
				else kind = 8;
			}
			if ( kind != 0 ) for ( int p = i; p < next; p++ ) paint[p] = kind;
			i = next;
		}
		return paint;
	}
}
