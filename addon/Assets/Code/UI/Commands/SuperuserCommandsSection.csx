/// <summary>The host sends the complete permitted registry. Filter it locally before the shared table pages it.
/// Only pin flags and the last selection go to disk; replay values never leave the current menu session.</summary>
public sealed class SuperuserCommandsSection : SuperuserMenuSection
{
	const string LastKey = "commands/last";
	const string PinKey = "commands/pin/";
	const int RecentLimit = 10;

	Sandbox.UI.Panel _body;
	SuperuserMenuData _data;
	SuperuserSegmented _tabs;
	SuperuserTextField _search;
	Sandbox.UI.Panel _filters;
	SuperuserButton _clear;
	SuperuserButton _reset;
	SuperuserTable _table;
	SuperuserCommandForm _form;
	SuperuserCommandDescriptor _editing;
	bool _built;
	bool _navigated;
	List<SuperuserCommandDescriptor> _snapshot = new List<SuperuserCommandDescriptor>();
	Dictionary<string, SuperuserCommandDescriptor> _commands = new Dictionary<string, SuperuserCommandDescriptor>();
	Dictionary<string, string> _searchText = new Dictionary<string, string>();
	Dictionary<string, string> _modules = new Dictionary<string, string>();
	Dictionary<string, SuperuserButton> _chips = new Dictionary<string, SuperuserButton>();
	HashSet<string> _categories = new HashSet<string>();
	HashSet<string> _pinned = new HashSet<string>();
	List<SuperuserTableRow> _catalog = new List<SuperuserTableRow>();
	List<SuperuserTableRow> _shown = new List<SuperuserTableRow>();
	List<SuperuserTableRow> _recent = new List<SuperuserTableRow>();
	Dictionary<string, List<string>> _replay = new Dictionary<string, List<string>>();
	Dictionary<string, List<string>> _drafts = new Dictionary<string, List<string>>();
	int _serial;
	int _version = -1;
	string _typed = "";
	string _pending = "";
	string _last = "";

	public override string Id() => "commands";
	public override string Title() => SuperuserLocale.Text( "Commands" );
	public override string Icon() => "code";
	public override int Order() => 30;
	public override float PopWidth() => 900f;
	public override float PopHeight() => 560f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.StyleSheet.Load( "/Code/UI/Commands/SuperuserCommands.scss" );
		body.AddClass( "commands" );
		var nav = body.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Add( "all", SuperuserLocale.Text( "All Commands" ), "", "" );
		_tabs.Add( "pinned", SuperuserLocale.Text( "Pinned" ), "", "" );
		_tabs.Add( "recent", SuperuserLocale.Text( "Recent" ), "", "" );
		_tabs.Set( "all", false );
		System.Action<string> switchTab = tab => { Apply( true ); };
		_tabs.Changed = switchTab;
		nav.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Command bar key" ), "commands-bar-name" ) );
		nav.AddChild( new SuperuserCommandBarKeyField() ).Tooltip = "";

		var bar = body.AddChild<Sandbox.UI.Panel>( "commands-bar" );
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Search commands or type a command" ), "", 512 );
		_search.AddClass( "commands-search" );
		System.Func<string, bool> keys = SearchKey;
		_search.Keys = keys;
		_filters = bar.AddChild<Sandbox.UI.Panel>( "commands-filters superuser-scroll" );
		System.Action clear = Clear;
		_clear = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clear filters" ), "ghost", clear ) );
		_clear.AddClass( "hidden" );

		_table = body.AddChild( new SuperuserTable() );
		_table.AddClass( "dense" );
		System.Action<SuperuserTableRowView> syntax = SyntaxCell;
		System.Action<SuperuserTableRowView> category = CategoryCell;
		System.Action<SuperuserTableRowView> actions = ActionsCell;
		_table.AddCustomColumn( SuperuserLocale.Text( "Command" ), 0f, syntax );
		_table.AddColumn( SuperuserLocale.Text( "Description" ), 0f, false, false );
		_table.AddCustomColumn( SuperuserLocale.Text( "Category" ), 0f, category );
		_table.AddCustomColumn( "", 0f, actions );
		_table.SetQuiet( 3 );
		_table.ActivateOnClick = true;
		System.Action<string> activate = key => { Activate( key, false ); };
		_table.RowActivated = activate;
		System.Action reset = Reset;
		_reset = SuperuserEmptyState.Action( _table.ScrollBody, SuperuserLocale.Text( "Clear filters" ), reset );
		_last = SuperuserUiMemory.Get( LastKey, "" );
	}

	public override void Shown()
	{
		// Build runs before the section is attached to its window.
		_data = SuperuserMenuSections.Data( _body );
		_version = -1;
	}

	public override void Hidden()
	{
		_pending = "";
		CloseRunner();
	}

	public override void Update()
	{
		if ( _data is null ) return;
		if ( _form is not null && (!_form.IsOpen || !SuperuserMenuSections.MenuOpen( _body )) ) CloseRunner();
		if ( _version != _data.Version() )
		{
			_version = _data.Version();
			if ( _form is not null ) _form.Refresh();
			if ( Changed() ) Rebuild();
		}
		if ( _pending != "" && _catalog.Count > 0 ) Open( _pending );
		if ( (_search.Text ?? "") != _typed ) Apply( true );
	}

	// Unrelated player/activity updates do not regenerate aliases, argument labels or filter controls.
	bool Changed()
	{
		var commands = _data.Commands();
		if ( !_built || commands.Count != _snapshot.Count ) return true;
		for ( int i = 0; i < commands.Count; i++ )
		{
			var command = commands[i];
			if ( _snapshot[i] != command ) return true;
			var name = command.Name;
			if ( _commands.ContainsKey( name ) != SuperuserMenuCommandPages.Allowed( _data, command ) ) return true;
			if ( !_commands.ContainsKey( name ) ) continue;
			var module = _data.CommandInfo( name ).Module;
			if ( _modules[name] != module || (module != "" && _chips[module].Text != SuperuserMenuCommandPages.GroupTitle( _data, name )) ) return true;
		}
		return false;
	}

	void Rebuild()
	{
		_built = true;
		_snapshot.Clear();
		_snapshot.AddRange( _data.Commands() );
		var old = _commands;
		_commands = new Dictionary<string, SuperuserCommandDescriptor>();
		_catalog.Clear();
		_searchText.Clear();
		_pinned.Clear();
		_filters.DeleteChildren( true );
		_chips.Clear();
		foreach ( var command in SuperuserMenuCommandPages.Ordered( _data, "" ) )
		{
			var name = command.Name;
			var module = _data.CommandInfo( name ).Module;
			_commands[name] = command;
			_searchText[name] = SuperuserMenuCommandPages.SearchText( command );
			if ( SuperuserUiMemory.GetFlag( PinKey + name, false ) ) _pinned.Add( name );
			if ( old.ContainsKey( name ) && _modules[name] == module && SameCommand( old[name], command ) ) old.Remove( name );
			_modules[name] = module;
			var group = Group( name );
			if ( !_chips.ContainsKey( group ) ) AddChip( group, name );
			_catalog.Add( Row( command, name ) );
		}
		// Never re-interpret a saved target or an old draft as arguments for a replacement command.
		foreach ( var name in old.Keys )
		{
			_drafts.Remove( name );
			if ( !_commands.ContainsKey( name ) ) _modules.Remove( name );
		}
		for ( int i = _recent.Count - 1; i >= 0; i-- )
		{
			var name = Name( _recent[i].Key );
			if ( old.ContainsKey( name ) ) ForgetRecent( i );
			else _recent[i] = Row( _commands[name], _recent[i].Key );
		}
		_categories.IntersectWith( _chips.Keys );
		Apply( false );
		if ( _catalog.Count == 0 ) return;
		if ( _pending == "" && _last != "" ) Reveal( _last );
		_last = "";
	}

	static bool SameCommand( SuperuserCommandDescriptor a, SuperuserCommandDescriptor b )
	{
		if ( a == b ) return true;
		if ( a.Permission != b.Permission || a.ExecutionPolicy != b.ExecutionPolicy || a.Syntax() != b.Syntax() ) return false;
		var before = a.Arguments;
		var after = b.Arguments;
		for ( int i = 0; i < before.Count; i++ )
			if ( before[i].Kind != after[i].Kind || before[i].TargetPolicy != after[i].TargetPolicy ) return false;
		return true;
	}

	// Module ids come from the registry. Core commands use the same categories as their audit rows.
	string Group( string name ) => _modules[name] == "" ? ":" + SuperuserLogsRows.Category( "audit", name ) : _modules[name];

	void AddChip( string group, string name )
	{
		var label = group == ":moderation" ? SuperuserLocale.Text( "Moderation" ) : group == ":permissions" ? SuperuserLocale.Text( "Permissions" )
			: group == ":config" ? SuperuserLocale.Text( "Configuration" ) : SuperuserMenuCommandPages.GroupTitle( _data, name );
		System.Action click = () => { Toggle( group ); };
		_chips[group] = SuperuserFilterChip.Add( _filters, label, "", click );
	}

	void Toggle( string group )
	{
		if ( !_categories.Add( group ) ) _categories.Remove( group );
		Apply( true );
	}

	SuperuserTableRow Row( SuperuserCommandDescriptor command, string key )
	{
		var row = new SuperuserTableRow();
		row.Key = key;
		row.Cells.Add( command.Syntax() );
		row.Cells.Add( command.Description );
		row.Cells.Add( _chips[Group( command.Name )].Text );
		row.Cells.Add( "" );
		return row;
	}

	// Each recent invocation has its own key, even if two commands differed only in target.
	static string Name( string key )
	{
		var at = key.IndexOf( ':' );
		return at < 0 ? key : key.Substring( 0, at );
	}

	void Apply( bool reset )
	{
		_typed = _search.Text ?? "";
		var query = Unprefix( _typed ).ToLowerInvariant();
		var filtered = query != "" || _categories.Count > 0;
		_clear.SetClass( "hidden", !filtered );
		foreach ( var id in _chips.Keys ) SuperuserFilterChip.SetActive( _chips[id], _categories.Contains( id ) );
		_shown.Clear();
		var source = _tabs.Value == "recent" ? _recent : _catalog;
		foreach ( var row in source )
		{
			var name = Name( row.Key );
			var pinned = _pinned.Contains( name );
			if ( _tabs.Value == "pinned" && !pinned ) continue;
			if ( _categories.Count > 0 && !_categories.Contains( Group( name ) ) ) continue;
			if ( query != "" && !_searchText[name].Contains( query ) ) continue;
			row.Cells[3] = pinned ? "pin" : "";
			_shown.Add( row );
		}
		_table.Empty = SuperuserLocale.Text( filtered ? "No command matches." : _tabs.Value == "pinned" ? "No pinned commands. Star a command to pin it."
			: _tabs.Value == "recent" ? "No recent commands." : "No commands you can run." );
		_reset.Text = SuperuserLocale.Text( filtered ? "Clear filters" : "All Commands" );
		_reset.SetClass( "hidden", _shown.Count > 0 || (!filtered && _tabs.Value == "all") );
		_table.SetRows( _shown );
		if ( !reset ) return;
		_navigated = false;
		_table.Select( "" );
		_table.Pager.Turn( 0 );
		_table.ScrollBody.ScrollOffset = Vector2.Zero;
	}

	void Clear()
	{
		_search.Text = "";
		_categories.Clear();
		Apply( true );
	}

	void Reset()
	{
		if ( _clear.HasClass( "hidden" ) ) _tabs.Set( "all", false );
		Clear();
	}

	public override bool Back()
	{
		if ( _form is not null && _form.IsOpen ) { CloseRunner(); return true; }
		if ( string.IsNullOrEmpty( _search.Text ) && _categories.Count == 0 ) return false;
		Clear();
		return true;
	}

	/// <summary>The same argument syntax in the command directory and a module's contribution list.</summary>
	public static Sandbox.UI.Label Argument( Sandbox.UI.Panel parent, SuperuserArgumentDescriptor argument )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( "", "commands-arg no-clip-tip" ) );
		ShowArgument( label, argument, null );
		return label;
	}

	static void ShowArgument( Sandbox.UI.Label label, SuperuserArgumentDescriptor argument, string value )
	{
		label.Text = value is null ? "<" + argument.Name + (argument.IsOptional ? "?>" : ">") : SuperuserCommandLine.Quote( value );
		label.SetClass( "optional", value is null && argument.IsOptional );
	}

	void SyntaxCell( SuperuserTableRowView view )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "commands-syntax" );
		var title = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "", "commands-name" ) ) );
		title.AddClass( "no-clip-tip" );
		var pills = new List<Sandbox.UI.Label>();
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) return;
			var name = Name( row.Key );
			title.Text = name;
			var arguments = _commands[name].Arguments;
			var values = _replay.ContainsKey( row.Key ) ? _replay[row.Key] : null;
			var count = values is null ? arguments.Count : values.Count;
			for ( int i = 0; i < count; i++ )
			{
				if ( pills.Count <= i )
				{
					pills.Add( Argument( cell, arguments[i] ) );
					if ( values is null ) continue;
				}
				ShowArgument( pills[i], arguments[i], values is null ? null : values[i] );
				pills[i].RemoveClass( "hidden" );
			}
			for ( int i = count; i < pills.Count; i++ ) pills[i].AddClass( "hidden" );
		};
		view.AddCustomCell( cell, bind );
	}

	void CategoryCell( SuperuserTableRowView view )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "commands-category" );
		System.Action choose = () => { if ( view.Key != "" ) Toggle( Group( Name( view.Key ) ) ); };
		var external = SuperuserAddonMark.Icon( cell, "" );
		var tag = SuperuserTagPill.Add( cell, "", "", choose );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) return;
			var name = Name( row.Key );
			// The column is narrow: the icon carries the mark, so the room is left for the addon's name
			var module = SuperuserAddonMark.Of( _data, _modules[name] );
			var addon = module is not null;
			SuperuserAddonMark.Show( external, module );
			SuperuserTagPill.Set( tag, addon ? SuperuserModulesRules.Title( _data, _modules[name] ) : row.CellAt( 2 ), _modules[name] == "" ? SuperuserLogsRows.Category( "audit", name ) : "config" );
			tag.Tooltip = addon ? row.CellAt( 2 ) : "";
		};
		view.AddCustomCell( cell, bind );
	}

	void ActionsCell( SuperuserTableRowView view )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "commands-actions" );
		SuperuserIconButton pin = null;
		System.Action toggle = () =>
		{
			var key = view.Key;
			Pin( Name( key ) );
			if ( pin.IsValid && view.Key == key ) SuperuserMotion.Pulse( pin, pin.Active );
		};
		pin = cell.AddChild( new SuperuserIconButton( "star", "", "", toggle ) );
		pin.AddClass( "commands-pin" );
		System.Action run = () => { Activate( view.Key, true ); };
		var button = cell.AddChild( new SuperuserButton( SuperuserLocale.Text( "Run" ), "ghost", run ) );
		button.AddClass( "commands-run" );
		button.AddChild( new Sandbox.UI.Label( "\u25B6", "commands-play" ) );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) return;
			var pinned = row.CellAt( 3 ) != "";
			pin.SetIcon( pinned ? "star-filled" : "star" );
			pin.Active = pinned;
		};
		view.AddCustomCell( cell, bind );
	}

	void Pin( string name )
	{
		if ( !_commands.ContainsKey( name ) ) return;
		if ( !_pinned.Add( name ) ) _pinned.Remove( name );
		SuperuserUiMemory.SetFlag( PinKey + name, _pinned.Contains( name ) );
		Apply( false );
	}

	void Reveal( string key )
	{
		for ( int i = 0; i < _shown.Count; i++ )
		{
			if ( _shown[i].Key != key ) continue;
			_table.Pager.Turn( i / SuperuserTable.PageSize );
			_table.Select( key );
			_table.ScrollBody.ScrollIntoView( _table.ViewAt( i % SuperuserTable.PageSize ).Box.Rect );
			return;
		}
	}

	public override void Open( string key )
	{
		if ( string.IsNullOrWhiteSpace( key ) ) return;
		_pending = key;
		if ( !_built || _catalog.Count == 0 || _version != _data.Version() ) return;
		_pending = "";
		_tabs.Set( "all", false );
		Clear();
		Line( key, false );
	}

	void Activate( string key, bool run )
	{
		var name = Name( key );
		if ( !_commands.ContainsKey( name ) ) return;
		var command = _commands[name];
		var replay = _replay.ContainsKey( key ) ? _replay[key] : null;
		_table.Select( key );
		Launch( command, replay, (run && replay is not null) || command.Arguments.Count == 0 );
	}

	void Launch( SuperuserCommandDescriptor command, List<string> values, bool runNow )
	{
		if ( !SuperuserMenuSections.MenuOpen( _body ) || !_data.Commands().Contains( command ) || !SuperuserMenuCommandPages.Allowed( _data, command ) ) return;
		CloseRunner();
		var name = command.Name;
		SuperuserUiMemory.Set( LastKey, name );
		if ( values is null && _drafts.ContainsKey( name ) ) values = _drafts[name];
		System.Action<string, List<string>> executed = ( line, args ) => { Remember( command, args ); };
		_form = SuperuserCommandForm.Open( _body, command, values, executed, runNow );
		_editing = _form is null ? null : command;
	}

	void CloseRunner()
	{
		if ( _form is null ) return;
		var name = _form.CommandName;
		if ( _data.Commands().Contains( _editing ) && SuperuserMenuCommandPages.Allowed( _data, _editing ) )
		{
			var kept = _form.Keep();
			if ( kept is not null ) _drafts[name] = kept;
		}
		_editing = null;
		if ( _form.IsOpen ) _form.Close();
		_form = null;
	}

	void Remember( SuperuserCommandDescriptor command, List<string> values )
	{
		if ( !_data.Commands().Contains( command ) || !SuperuserMenuCommandPages.Allowed( _data, command ) ) return;
		_serial++;
		var key = command.Name + ":" + _serial.ToString();
		_recent.Insert( 0, Row( command, key ) );
		_replay[key] = new List<string>( values );
		if ( _recent.Count > RecentLimit ) ForgetRecent( RecentLimit );
		if ( _tabs.Value == "recent" ) Apply( false );
	}

	void ForgetRecent( int index )
	{
		_replay.Remove( _recent[index].Key );
		_recent.RemoveAt( index );
	}

	static string Unprefix( string line )
	{
		var text = line.Trim();
		return text.StartsWith( "/" ) || text.StartsWith( "!" ) ? text.Substring( 1 ).Trim() : text;
	}

	bool SearchKey( string button )
	{
		if ( button == "up" || button == "down" )
		{
			if ( !_table.Key( button ) ) return false;
			_navigated = true;
			Reveal( _table.Selected );
			return true;
		}
		if ( button != "enter" && button != "pad_enter" ) return false;
		if ( _navigated && _table.Selected != "" && _typed == _search.Text ) Activate( _table.Selected, false );
		else Line( _search.Text ?? "", true );
		return true;
	}

	// Only an exact registered name/alias can run on Enter. The runner validates and confirms this path too.
	void Line( string line, bool quick )
	{
		var parsed = SuperuserTokenizer.Tokenize( Unprefix( line ) );
		if ( !parsed.IsSuccess )
		{
			if ( quick ) Clear();
			SuperuserToasts.Show( _body, parsed.Error, "warn", "", null );
			return;
		}
		var words = parsed.Tokens;
		if ( words.Count == 0 ) return;
		var key = words[0].ToLowerInvariant();
		foreach ( var command in _commands.Values )
		{
			if ( !command.Answers( key ) ) continue;
			if ( quick && words.Count > 1 ) Clear();
			var arguments = command.Arguments;
			var values = new List<string>();
			for ( int i = 1; i < words.Count; i++ )
			{
				if ( i > arguments.Count || string.IsNullOrWhiteSpace( words[i] ) )
				{
					SuperuserToasts.Show( _body, command.Syntax(), "warn", "", null );
					return;
				}
				var argument = arguments[i - 1];
				var value = argument.IsRemainder ? string.Join( " ", words.Skip( i ) ) : words[i];
				if ( argument.Kind == SuperuserArgumentKind.Boolean ) value = value.ToLowerInvariant();
				if ( argument.Kind == SuperuserArgumentKind.Choice )
					foreach ( var choice in argument.Choices )
						if ( string.Equals( choice, value, System.StringComparison.OrdinalIgnoreCase ) ) value = choice;
				values.Add( value );
				if ( argument.IsRemainder ) break;
			}
			Reveal( command.Name );
			var run = quick && (values.Count > 0 || arguments.Count == 0);
			Launch( command, values.Count == 0 ? null : values, run );
			return;
		}
	}
}
