/// <summary>
/// The command palette (Ctrl+K): one field at the top of the screen that finds sections, players, commands and
/// settings as you type, and runs a command line. Typed "/kick " (or a command's name and a space), it completes the
/// arguments (<see cref="SuperuserCompletion"/>: players, durations, choices) and shows the usage; Enter runs the
/// line on the host (a pending toast, then its answer). Picking a section, player or setting goes there; picking a
/// command starts its line. Escape (or a click outside) closes it.
/// </summary>
public sealed class SuperuserMenuPalette : Sandbox.UI.Panel
{
	const int MostPerKind = 5;
	const int MostSections = 12;
	List<SuperuserMenuTool> _tools = new List<SuperuserMenuTool>();
	int _revision = -1;
	int _accessVersion;
	int _settingsVersion;

	SuperuserMenuRoot _root;
	SuperuserSuggestField _field;
	Sandbox.UI.Label _hint;
	List<SuperuserPlayerCandidate> _candidates = new List<SuperuserPlayerCandidate>();
	int _candidatesVersion = -1;
	List<SuperuserCommandDescriptor> _catalog = new List<SuperuserCommandDescriptor>();
	int _catalogVersion = -1;
	int _catalogLocale = -1;

	/// <summary>Opens the palette over <paramref name="root"/> with the field focused.</summary>
	public static void Open( SuperuserMenuRoot root )
	{
		var layer = SuperuserLayer.Open( root, true );
		layer.AddClass( "palette-layer" );
		var palette = layer.AddChild( new SuperuserMenuPalette( root ) );
		System.Action closed = palette.Dismiss;
		layer.Closed = closed;
		palette.FocusField();
	}

	/// <summary>Closes the open palette; false when none is open.</summary>
	public static bool CloseOpen( Sandbox.UI.Panel root )
	{
		foreach ( var child in root.Children )
		{
			var layer = child as SuperuserLayer;
			if ( layer is null || layer.IsClosing || !layer.HasClass( "palette-layer" ) ) continue;
			layer.Close();
			return true;
		}
		return false;
	}

	public SuperuserMenuPalette( SuperuserMenuRoot root )
	{
		_root = root;
		AddClass( "menu-palette" );
		// The hint sits above the field: the suggestions open under it
		_hint = AddChild( new Sandbox.UI.Label( "" ) );
		_hint.AddClass( "palette-hint" );
		ShowHint( "" );
		_field = AddChild( new SuperuserSuggestField( SuperuserLocale.Text( "Go to a section, player, command or setting" ) ) );
		// Command text only in tooltips (UI rule)
		_field.Tooltip = SuperuserLocale.Text( "Start with / to run a command: /kick, /ban …" );
		_field.AddClass( "palette-field" );
		_field.Limit( 256 );
		_field.Empty = SuperuserLocale.Text( "Nothing matches" );
		System.Action<string> asked = Ask;
		_field.Asked = asked;
		System.Action<SuperuserSuggestion> picked = Pick;
		_field.Picked = picked;
		System.Action<string> entered = Enter;
		_field.Entered = entered;
		System.Action escape = () => { CloseOpen( _root ); };
		_field.Escaped = escape;
	}

	public void FocusField() => _field.FocusField();

	void Dismiss()
	{
		_field.Close();
		_field.BlurField();
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_field.IsOpen || _root.Rail is null ) return;
		if ( _revision != _root.Rail.Revision || _accessVersion != _root.Data.LogAccessVersion || _settingsVersion != _root.Data.SettingsVersion )
			_field.Lookup( _field.Text.TrimStart() );
	}

	void ShowHint( string text )
	{
		_hint.Text = text != "" ? text : SuperuserLocale.Text( "↑ ↓ to choose, Enter to pick, Esc to close" );
	}

	// The field asks for its text (trimmed); a command line is read untrimmed, so "kick " completes the next argument
	void Ask( string typed )
	{
		var data = _root.Data;
		var items = new List<SuperuserSuggestion>();
		var line = _field.Text ?? "";
		_field.EnterPicks = true;
		var query = typed.Trim().ToLowerInvariant();
		var rail = _root.Rail;
		_tools.Clear();
		if ( rail is not null && !line.StartsWith( "/" ) ) rail.Find( query, _tools );
		_revision = rail is null ? -1 : rail.Revision;
		_accessVersion = data.LogAccessVersion;
		_settingsVersion = data.SettingsVersion;
		// A real multi-word title such as Area Manager wins over a bare command of the same first word.
		// Slash syntax and the trailing space after a command still always request argument completion.
		var title = query.Contains( " " ) && _tools.Count > 0 && _tools[0].Match( query ) <= 1;
		if ( !title && IsCommandLine( line, data ) ) CompleteLine( line, data, items );
		else
		{
			ShowHint( "" );
			Find( query, data, items );
		}
		_field.Show( typed, items );
	}

	// "/anything", or a known command's name followed by a space
	bool IsCommandLine( string line, SuperuserMenuData data )
	{
		if ( line.StartsWith( "/" ) ) return true;
		var space = line.IndexOf( ' ' );
		if ( space <= 0 ) return false;
		var name = line.Substring( 0, space ).ToLowerInvariant();
		var commands = Catalog( data );
		for ( int i = 0; i < commands.Count && i < SuperuserCompletion.MaximumCommands; i++ )
			if ( commands[i].Answers( name ) ) return true;
		return false;
	}

	// A builder command (/propzone, /area): Enter runs the typed line instead of picking a saved name
	bool NamesSaved( string hint, SuperuserMenuData data )
	{
		var space = hint.IndexOf( ' ' );
		var name = space < 0 ? hint : hint.Substring( 0, space );
		var commands = Catalog( data );
		for ( int i = 0; i < commands.Count && i < SuperuserCompletion.MaximumCommands; i++ )
		{
			SuperuserCommandDescriptor command = commands[i];
			if ( command.Name == name ) return SuperuserCompletion.TakesSavedName( command, 1 );
		}
		return false;
	}

	void CompleteLine( string line, SuperuserMenuData data, List<SuperuserSuggestion> items )
	{
		var result = SuperuserCompletion.Suggest( line, line.Length, Catalog( data ), Candidates( data ) );
		var usage = result.Hint != "" ? "/" + result.Hint : SuperuserLocale.Text( "Type a command; Enter runs it" );
		ShowHint( result.ArgumentHint != "" ? usage + "    " + result.ArgumentHint : usage );
		var before = line.Substring( 0, Math.Clamp( result.ReplaceStart, 0, line.Length ) );
		var menuKey = result.ArgumentIndex == 1 && SuperuserMenuCommand.IsMenuLine( line );
		var language = result.ArgumentIndex == 0 && SuperuserLocale.IsEnabled() && SuperuserLocalizationCommand.IsLanguageLine( line );
		if ( result.Hint.StartsWith( "help " ) || (result.ArgumentIndex >= 0 && NamesSaved( result.Hint, data )) )
			_field.EnterPicks = false;
		for ( int i = 0; i < result.Suggestions.Count; i++ )
		{
			var item = new SuperuserSuggestion();
			item.Kind = "complete";
			item.Name = result.Suggestions[i];
			item.Key = before + result.Suggestions[i];
			item.Icon = result.ArgumentIndex < 0 ? "code" : "chevron-right";
			item.Sub = result.ArgumentIndex < 0 ? Description( data, result.Suggestions[i] )
				: menuKey ? SuperuserMenuCommand.KeyHint( result.Suggestions[i] )
				: language ? SuperuserLocalizationCommand.LanguageHint( result.Suggestions[i] ) : "";
			if ( item.Sub == "" && result.ArgumentIndex >= 0 ) item.Sub = SuperuserCompletion.HintFor( line, Catalog( data ), result.ArgumentIndex, result.Suggestions[i] );
			items.Add( item );
		}
	}

	string Description( SuperuserMenuData data, string name )
	{
		var commands = Catalog( data );
		for ( int i = 0; i < commands.Count && i < SuperuserCompletion.MaximumCommands; i++ )
			if ( commands[i].Answers( name ) ) return commands[i].Description;
		return "";
	}

	List<SuperuserCommandDescriptor> Catalog( SuperuserMenuData data )
	{
		var version = data.Version();
		var locale = SuperuserLocale.Version();
		if ( version != _catalogVersion || locale != _catalogLocale )
		{
			_catalogVersion = version;
			_catalogLocale = locale;
			SuperuserMenuCommand.FillCatalog( data, _catalog );
			if ( SuperuserLocale.IsEnabled() ) SuperuserLocalizationCommand.FillCatalog( data, _catalog );
		}
		return _catalog;
	}

	// Who completion may name: the players online, remade only when the data changed
	List<SuperuserPlayerCandidate> Candidates( SuperuserMenuData data )
	{
		var version = data.Version();
		if ( version == _candidatesVersion ) return _candidates;
		_candidatesVersion = version;
		_candidates.Clear();
		var players = data.Players();
		for ( int i = 0; i < players.Count; i++ ) _candidates.Add( new SuperuserPlayerCandidate( players[i].SteamId, players[i].Name ) );
		return _candidates;
	}

	// Sections first, then players, commands and settings, each kind's best few
	void Find( string typed, SuperuserMenuData data, List<SuperuserSuggestion> items )
	{
		for ( int i = 0; i < _tools.Count && i < MostSections; i++ )
		{
			var tool = _tools[i];
			var sub = typed == "" && tool.Recent >= 0 && !tool.Slot.PoppedOut ? SuperuserLocale.Text( "Recent" ) : tool.Hint();
			items.Add( Item( "section", tool.Id, tool.Title, sub, tool.Icon ) );
		}
		if ( _tools.Count > MostSections )
			items.Add( Item( "browse", typed, SuperuserLocale.Text( "All tools" ), _tools.Count.ToString(), "module" ) );
		if ( typed == "" ) return;
		FindPlayers( typed, data, items );
		FindCommands( typed, data, items );
		FindSettings( typed, data, items );
	}

	void FindPlayers( string typed, SuperuserMenuData data, List<SuperuserSuggestion> items )
	{
		if ( !_root.Allowed( "players" ) ) return;
		var players = data.Players();
		var found = 0;
		for ( int i = 0; i < players.Count && found < MostPerKind; i++ )
		{
			var player = players[i];
			if ( !Matches( player.Name, typed ) && !player.SteamId.StartsWith( typed ) ) continue;
			var sub = (player.RankTitle != "" ? player.RankTitle + "   " : "") + player.SteamId;
			var item = Item( "player", player.SteamId, player.Name, sub, "person" );
			item.Picture = "avatar:" + player.SteamId;
			items.Add( item );
			found++;
		}
	}

	void FindCommands( string typed, SuperuserMenuData data, List<SuperuserSuggestion> items )
	{
		var commands = Catalog( data );
		var found = 0;
		for ( int i = 0; i < commands.Count && i < SuperuserCompletion.MaximumCommands && found < MostPerKind; i++ )
		{
			var command = commands[i];
			if ( !Matches( command.Name, typed ) ) continue;
			items.Add( Item( "command", command.Name, "/" + command.Name, command.Description, "code" ) );
			found++;
		}
	}

	void FindSettings( string typed, SuperuserMenuData data, List<SuperuserSuggestion> items )
	{
		var settings = data.Settings();
		var found = 0;
		for ( int i = 0; i < settings.Count && found < MostPerKind; i++ )
		{
			var setting = settings[i];
			var title = SuperuserLocale.Text( setting.Title );
			if ( !Matches( title, typed ) && !Matches( setting.Title, typed ) && !Matches( setting.Key, typed ) ) continue;
			items.Add( Item( "setting:" + setting.Section, setting.Key, title, SuperuserLocale.Text( setting.Group ) + "   " + setting.Value, "settings" ) );
			found++;
		}
	}

	static bool Matches( string text, string typed ) => typed == "" || (text ?? "").ToLowerInvariant().Contains( typed );

	static SuperuserSuggestion Item( string kind, string key, string name, string sub, string icon )
	{
		var item = new SuperuserSuggestion();
		item.Kind = kind;
		item.Key = key;
		item.Name = name;
		item.Sub = sub;
		item.Icon = (icon ?? "") != "" ? icon : "frame";
		return item;
	}

	void Pick( SuperuserSuggestion item )
	{
		var kind = item.Kind ?? "";
		if ( kind == "command" ) Continue( "/" + item.Key + " " );
		else if ( kind == "complete" ) Continue( (item.Key.StartsWith( "/" ) ? "" : "/") + item.Key + " " );
		else if ( kind == "section" )
		{
			for ( int i = 0; i < _tools.Count; i++ )
			{
				if ( _tools[i].Id != item.Key ) continue;
				CloseOpen( _root );
				_root.Rail.Visit( _tools[i] );
				return;
			}
		}
		else if ( kind == "browse" )
		{
			CloseOpen( _root );
			SuperuserToolBrowser.Open( _root, item.Key );
		}
		else if ( kind == "player" ) Leave( "players", item.Key );
		else if ( kind.StartsWith( "setting:" ) )
		{
			var section = kind.Substring( 8 );
			if ( _root.Rail is not null && _root.Rail.HasModules && SuperuserModulesRules.Find( _root.Data, section ) is not null )
				Leave( "modules", ":setting:" + item.Key );
			else Leave( section, item.Key );
		}
	}

	// The line goes on: the field keeps it and the keyboard, the hint names the next argument
	void Continue( string line )
	{
		_field.Text = line;
		_field.FocusField();
		_field.Lookup( line );
	}

	void Leave( string section, string key )
	{
		var root = _root;
		CloseOpen( root );
		root.Go( section, key );
	}

	// Enter with no row picked: a command line runs; anything else stays for picking
	void Enter( string text )
	{
		if ( !IsCommandLine( (text ?? "") + " ", _root.Data ) ) return;
		if ( !text.StartsWith( "/" ) && text.Contains( " " ) && _tools.Count > 0 && _tools[0].Match( text.ToLowerInvariant() ) == 0 )
		{
			CloseOpen( _root );
			_root.Rail.Visit( _tools[0] );
			return;
		}
		var line = text.StartsWith( "/" ) ? text.Substring( 1 ).Trim() : text.Trim();
		if ( line == "" ) return;
		var root = _root;
		CloseOpen( root );
		root.Run( line );
	}
}
