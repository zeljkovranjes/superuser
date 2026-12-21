/// <summary>Private command results. Actions prepare a line; only Enter in the command bar runs it.</summary>
public sealed class SuperuserCommandBrowser : Sandbox.UI.Panel
{
	const int PageSize = 12;
	SuperuserModal _modal;
	SuperuserUserPickerField _search;
	Sandbox.UI.Label _count;
	Sandbox.UI.Panel _list;
	Sandbox.UI.Panel _detail;
	SuperuserPager _pager;
	SuperuserButton _use;
	List<SuperuserCommandDescriptor> _commands = new List<SuperuserCommandDescriptor>();
	List<SuperuserCommandDescriptor> _matches = new List<SuperuserCommandDescriptor>();
	List<JsonObject> _zones = new List<JsonObject>();
	Sandbox.UI.Panel _selected;
	string _line = "";
	string _query = "";
	string _typed = "";
	bool _areas;
	bool _focusPending = true;
	bool _revealSelection;
	// A saved-shape listing (/propzone list, or any command whose listing names it in "command"), with its own words
	JsonObject _listing;
	string _command = "propzone";
	// A menu section that opens a row's own window ("areas"); "" when rows only prepare commands
	string _section = "";

	public static SuperuserModal Show( Sandbox.UI.Panel parent, SuperuserMenuData data, SuperuserMenuResult result )
	{
		if ( result.State != "ok" ) return null;
		if ( result.BulkCode != "" ) return BulkPreview( parent, result );
		var line = result.Command.TrimStart( '/', '!' ).ToLowerInvariant();
		if ( !line.StartsWith( "help" ) && !line.StartsWith( "propzone" ) && result.Listing is null ) return null;
		var words = SuperuserTokenizer.Tokenize( line ).Tokens;
		if ( words.Count == 0 ) return null;
		var command = ListedCommand( result.Listing );
		var areas = words[0] == command && words.Count >= 2 && words[1] == "list";
		if ( !areas && words[0] != "help" ) return null;
		if ( areas && (result.Listing is null || result.Listing["zones"] is not JsonArray) ) return null;
		var title = areas ? SuperuserMenuHostRows.Text( result.Listing, "title" ) : "Command guide";
		if ( title == "" ) title = "Prop-free zones";
		var subtitle = areas ? SuperuserMenuHostRows.Text( result.Listing, "map" ) : SuperuserLocale.Text( "Commands you can run on this server" );
		var modal = SuperuserModal.Open( parent, "l", SuperuserLocale.Text( title ), subtitle );
		modal.AddClass( "command-directory" );
		modal.StyleSheet.Load( "/Code/UI/CommandBar/SuperuserCommandBrowser.scss" );
		modal.Body.RemoveClass( "superuser-scroll" );
		var browser = modal.Body.AddChild( new SuperuserCommandBrowser() );
		browser.Build( modal, areas ? result.Listing : null );
		if ( areas ) browser.Zones( result.Listing["zones"] as JsonArray );
		else browser.Help( data, words.Count > 1 ? words[1].TrimStart( '/', '!' ) : "" );
		return modal;
	}

	static SuperuserModal BulkPreview( Sandbox.UI.Panel parent, SuperuserMenuResult result )
	{
		var code = result.BulkCode;
		var modal = SuperuserModal.Open( parent, "lg", SuperuserLocale.Text( "Bulk command preview" ), "" );
		var details = Label( modal.Body, result.Text, "modal-text" );
		details.Tokenize = false;
		details.IsRich = false;

		// The footer stays visible while the target list scrolls. Only Enter in the bar sends the command.
		SuperuserButton copy = null;
		System.Action select = () => SuperuserPlayerMenu.CopyBeside( copy, "Confirmation code", code );
		copy = modal.AddAction( SuperuserLocale.Text( "Copy code" ) + ": " + code, "secondary", select );
		var line = result.Command + " " + code;
		if ( line.Length <= SuperuserTokenizer.MaximumTextLength && SuperuserCommandBarKey.Enabled( Game.ActiveScene ) )
		{
			System.Action prepare = () =>
			{
				if ( SuperuserCommandBar.Open( Game.ActiveScene, line ) ) modal.Close();
			};
			modal.AddAction( SuperuserLocale.Text( "Use command" ), "primary", prepare );
		}
		return modal;
	}

	// The command a listing belongs to: its "command", else /propzone (whose listing predates the field)
	static string ListedCommand( JsonObject listing )
	{
		var command = SuperuserMenuHostRows.Text( listing, "command" );
		return SuperuserKey.IsValid( command ) ? command : "propzone";
	}

	// A listing's own wording for a text, else the prop-free zone wording
	static string Word( JsonObject listing, string key, string fallback )
	{
		var text = SuperuserMenuHostRows.Text( listing, key );
		return SuperuserLocale.Text( text == "" ? fallback : text );
	}

	void Build( SuperuserModal modal, JsonObject listing )
	{
		var areas = listing is not null;
		_modal = modal;
		_areas = areas;
		_listing = listing;
		_command = ListedCommand( listing );
		_section = SuperuserMenuHostRows.Text( listing, "section" );
		AddClass( "directory" );
		modal.SetClass( "areas", areas );
		var bar = AddChild<Sandbox.UI.Panel>( "superuser-search-field" );
		SuperuserIcons.Add( bar, "search" );
		_search = bar.AddChild( new SuperuserUserPickerField() );
		_search.AddClass( "superuser-search" );
		_search.MaxLength = 96;
		_search.Placeholder = areas ? Word( listing, "search", "Search zones" ) : SuperuserLocale.Text( "Search commands, aliases or descriptions" );
		System.Func<string, bool> key = Key;
		_search.Keys = key;
		_count = Label( bar, "", "directory-count" );
		var content = AddChild<Sandbox.UI.Panel>( "directory-content" );
		_list = content.AddChild<Sandbox.UI.Panel>( "directory-list superuser-scroll" );
		if ( !areas ) _detail = content.AddChild<Sandbox.UI.Panel>( "directory-detail superuser-scroll" );
		System.Action release = () => { _search.Blur(); };
		modal.Layer.Closed = release;
	}

	bool Key( string button )
	{
		if ( button != "escape" ) return false;
		_modal.Close();
		return true;
	}

	static Sandbox.UI.Label Label( Sandbox.UI.Panel parent, string text, string style )
	{
		var label = parent.AddChild( new Sandbox.UI.Label( text ) );
		label.AddClass( style );
		return label;
	}

	void Help( SuperuserMenuData data, string wanted )
	{
		SuperuserMenuCommand.FillCatalog( data, _commands );
		if ( SuperuserLocale.IsEnabled() ) SuperuserLocalizationCommand.FillCatalog( data, _commands );
		_commands.Sort( ( a, b ) => string.CompareOrdinal( a.Name, b.Name ) );
		_pager = _modal.Footer.AddChild( new SuperuserPager() );
		System.Action<int> turn = page => { Page( page, "" ); };
		_pager.Changed = turn;
		System.Action use = () => { Prepare( _line ); };
		_use = _modal.AddAction( SuperuserLocale.Text( "Use command" ), "primary", use );
		Filter( wanted );
	}

	void Filter( string wanted )
	{
		_matches.Clear();
		var page = 0;
		var query = _query.TrimStart( '/', '!' );
		foreach ( var command in _commands )
		{
			if ( query != "" && !command.Name.Contains( query ) && !command.Description.ToLowerInvariant().Contains( query )
				&& !command.Aliases.Any( alias => alias.Contains( query ) ) ) continue;
			if ( command.Answers( wanted ) ) page = _matches.Count / PageSize;
			_matches.Add( command );
		}
		_count.Text = _matches.Count + " / " + _commands.Count;
		_pager.Set( page, (_matches.Count + PageSize - 1) / PageSize );
		Page( page, wanted );
	}

	void Page( int page, string wanted )
	{
		_list.DeleteChildren( true );
		_list.ScrollOffset = Vector2.Zero;
		_selected = null;
		_detail.DeleteChildren( true );
		_use.SetEnabled( _matches.Count > 0, SuperuserLocale.Text( "Select a command" ) );
		if ( _matches.Count == 0 ) Label( _list, SuperuserLocale.Text( "No matching commands." ), "directory-empty" );
		var first = page * PageSize;
		for ( int i = first; i < _matches.Count && i < first + PageSize; i++ )
			CommandRow( _matches[i], i == first || _matches[i].Answers( wanted ) );
	}

	void CommandRow( SuperuserCommandDescriptor command, bool selected )
	{
		var row = _list.AddChild<Sandbox.UI.Panel>( "directory-command" );
		Label( row, "/" + command.Name, "directory-name" );
		SuperuserIcons.Add( row, "chevron-right" );
		System.Action pick = () => { SelectCommand( row, command ); };
		row.AddEventListener( "onclick", pick );
		if ( selected ) SelectCommand( row, command );
	}

	void SelectCommand( Sandbox.UI.Panel row, SuperuserCommandDescriptor command )
	{
		if ( _selected is not null ) _selected.RemoveClass( "selected" );
		_selected = row;
		_revealSelection = true;
		row.AddClass( "selected" );
		_line = command.Name + " ";
		_detail.DeleteChildren( true );
		_detail.ScrollOffset = Vector2.Zero;
		Label( _detail, "/" + command.Syntax(), "directory-syntax" );
		Label( _detail, SuperuserLocale.Text( command.Description ), "directory-description" );
		var aliases = command.Aliases;
		if ( aliases.Count > 0 ) Label( _detail, SuperuserLocale.Text( "Aliases" ) + ": /" + string.Join( ", /", aliases ), "directory-meta" );
		var arguments = command.Arguments;
		foreach ( var arg in arguments )
		{
			var block = _detail.AddChild<Sandbox.UI.Panel>( "directory-argument" );
			var head = block.AddChild<Sandbox.UI.Panel>( "directory-head" );
			Label( head, arg.Name, "directory-name" );
			Label( head, SuperuserLocale.Text( arg.IsOptional ? "Optional" : "Required" ), "directory-meta" );
			Label( block, SuperuserLocale.Text( arg.Description ), "directory-description" );
			Label( block, SuperuserArgumentParser.Expected( arg ), "directory-meta" );
		}
	}

	void Zones( JsonArray items )
	{
		for ( int i = 0; i < items.Count && i < SuperuserCompletion.MaximumListed; i++ )
			if ( items[i] is JsonObject zone && SuperuserKey.IsValid( SuperuserMenuHostRows.Text( zone, "name" ) ) ) _zones.Add( zone );
		_zones.Sort( ( a, b ) => string.CompareOrdinal( SuperuserMenuHostRows.Text( a, "name" ), SuperuserMenuHostRows.Text( b, "name" ) ) );
		Label( _modal.Footer, SuperuserLocale.Text( "Review the command, then press Enter." ), "directory-note" );
		var command = _command;
		System.Action create = () => { Prepare( command + " edit " ); };
		_pager = _modal.Footer.AddChild( new SuperuserPager() );
		_modal.AddAction( Word( _listing, "create", "New zone" ), "primary", create );
		System.Action<int> turn = ZonePage;
		_pager.Changed = turn;
		ZoneRows();
	}

	// The matching rows from the first page
	void ZoneRows()
	{
		var matching = 0;
		foreach ( var zone in _zones )
			if ( SuperuserMenuHostRows.Text( zone, "name" ).Contains( _query ) ) matching++;
		_pager.Set( 0, Math.Max( 1, (matching + PageSize - 1) / PageSize ) );
		ZonePage( 0 );
	}

	void ZonePage( int page )
	{
		_list.DeleteChildren( true );
		_list.ScrollOffset = Vector2.Zero;
		var shown = 0;
		var first = page * PageSize;
		foreach ( var zone in _zones )
		{
			var name = SuperuserMenuHostRows.Text( zone, "name" );
			if ( !name.Contains( _query ) ) continue;
			if ( shown >= first && shown < first + PageSize ) ZoneRow( zone, name );
			shown++;
		}
		_count.Text = shown + " / " + _zones.Count;
		if ( shown == 0 ) Label( _list, _zones.Count == 0 ? Word( _listing, "empty", "No zones saved on this map. Choose New zone to draw one." ) : Word( _listing, "nomatch", "No matching zones." ), "directory-empty" );
	}

	void ZoneRow( JsonObject zone, string name )
	{
		var row = _list.AddChild<Sandbox.UI.Panel>( "directory-zone" );
		var color = SuperuserMenuHostRows.Text( zone, "color" );
		row.AddChild<Sandbox.UI.Panel>( "directory-color" ).Style.BackgroundColor = SuperuserColours.Parse( color ) ?? Color.White;
		var words = row.AddChild<Sandbox.UI.Panel>( "directory-words" );
		Label( words, name, "directory-name" );
		var points = SuperuserMenuHostRows.Text( zone, "points" );
		var height = SuperuserMenuHostRows.Text( zone, "height" );
		var detail = SuperuserMenuHostRows.Text( zone, "detail" );
		Label( words, detail != "" ? detail : color + "    " + points + " points    " + height + " units high", "directory-meta" );
		if ( _section != "" )
		{
			System.Action open = () => { OpenSection( name ); };
			words.AddEventListener( "onclick", open );
			words.Tooltip = SuperuserLocale.Text( "Open its window" );
		}
		var command = _command;
		System.Action edit = () => { Prepare( command + " edit " + name ); };
		System.Action remove = () => { Prepare( command + " remove " + name ); };
		row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Edit" ), "secondary", edit ) );
		row.AddChild( new SuperuserIconButton( "delete", SuperuserLocale.Text( "Prepare removal" ), "", remove ) );
	}

	// The listing's own window for a row (an area's), in the admin menu, which opens for it
	void OpenSection( string name )
	{
		_modal.Close();
		var scene = Game.ActiveScene;
		if ( scene is null || !SuperuserMenu.OpenIn( scene ) ) return;
		foreach ( var menu in scene.GetAllComponents<SuperuserMenu>() )
			if ( menu.IsValid() && menu.Root is not null ) menu.Root.Go( _section, name );
	}

	void Prepare( string line )
	{
		_modal.Close();
		SuperuserCommandBar.Open( Game.ActiveScene, line );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _focusPending && _search.Box.Rect.Width > 0f && !_modal.Layer.IsClosing )
		{
			_focusPending = false;
			_search.Focus();
		}
		// A /help lookup can select the last row on a page before the list has been laid out.
		if ( _revealSelection && _selected is not null && _selected.Box.Rect.Height > 0f && _list.Box.Rect.Height > 0f )
		{
			_revealSelection = false;
			var view = _list.Box.Rect;
			var row = _selected.Box.Rect;
			var offset = _list.ScrollOffset;
			if ( row.Top < view.Top ) offset.y -= view.Top - row.Top;
			else if ( row.Bottom > view.Bottom ) offset.y += row.Bottom - view.Bottom;
			_list.ScrollOffset = offset;
		}
		var text = _search.Text ?? "";
		if ( text == _typed ) return;
		_typed = text;
		_query = text.Trim().ToLowerInvariant();
		if ( _areas ) ZoneRows();
		else Filter( "" );
	}
}
