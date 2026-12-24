/// <summary>Fixed search and tool browser, a scrolling tree of core pages and favorites, then the locale switcher.</summary>
public sealed class SuperuserMenuRail : Sandbox.UI.Panel
{
	const string RecentKey = "rail/recent";
	const int MostRecent = 8;
	System.Action<string> _pick;
	SuperuserMenuRoot _root;
	SuperuserMenuSlot _modules;
	Sandbox.UI.Panel _entries;
	SuperuserUserPickerField _search;
	SuperuserStatusMark _empty;
	string _typed = "";
	string _query = "";
	Vector2 _beforeSearch;
	SuperuserMenuTool _first;
	Sandbox.UI.Panel _reveal;
	Dictionary<string, Sandbox.UI.Panel> _bands = new Dictionary<string, Sandbox.UI.Panel>();
	Dictionary<string, int> _next = new Dictionary<string, int>();
	Dictionary<string, int> _notices = new Dictionary<string, int>();
	List<SuperuserMenuTool> _sections = new List<SuperuserMenuTool>();
	List<SuperuserMenuTool> _extras = new List<SuperuserMenuTool>();
	HashSet<string> _represented = new HashSet<string>();
	List<string> _recent = new List<string>();
	string _current = "";
	string _selected = "";
	string _visited = "";
	int _version = -1;

	public int Revision { get; private set; }
	public bool HasModules => _modules is not null && _modules.Allowed;
	public string Selected => _selected;

	public SuperuserMenuRail( System.Action<string> pick )
	{
		_pick = pick;
		AddClass( "menu-rail" );
		var ids = SuperuserUiMemory.Get( RecentKey, "" ).Split( ',' );
		for ( int i = 0; i < ids.Length && i < MostRecent; i++ )
			if ( ids[i] != "" && !_recent.Contains( ids[i] ) ) _recent.Add( ids[i] );
		var top = AddChild<Sandbox.UI.Panel>( "rail-top" );
		System.Action palette = Palette;
		System.Func<string, bool> key = Key;
		var iconTip = SuperuserLocale.Text( "Search sections, players, commands and settings" ) + " (Ctrl+K)";
		_search = SuperuserSearchInput.Compact( top, SuperuserLocale.Text( "Search" ), iconTip, palette, key );

		var tools = top.AddChild<Sandbox.UI.Panel>( "rail-entry rail-launcher" );
		SuperuserIcons.Add( tools, "module" ).AddClass( "rail-icon" );
		SuperuserText.Clip( tools.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "All tools" ) ) ) ).AddClass( "rail-name" );
		SuperuserIcons.Add( tools, "chevron-right" ).AddClass( "rail-chevron" );
		System.Action browse = Browse;
		tools.AddEventListener( "onclick", browse );
		_entries = AddChild<Sandbox.UI.Panel>( "rail-entries superuser-scroll" );
		_empty = SuperuserEmptyState.Add( _entries, SuperuserLocale.Text( "Nothing matches" ) );
		_empty.AddClass( "rail-empty hidden" );
		if ( SuperuserLocale.IsEnabled() ) AddChild( new SuperuserLocaleSwitcher() );
	}

	public void FocusSearch() => _search.Focus();
	public bool Searching => _search.HasFocus;

	bool Key( string key )
	{
		if ( key == "escape" ) return ClearSearch();
		if ( key != "enter" && key != "pad_enter" ) return false;
		Filter();
		if ( _query != "" && _first is not null ) Visit( _first );
		return true;
	}

	public bool ClearSearch()
	{
		if ( !_search.HasFocus && string.IsNullOrEmpty( _search.Text ) ) return false;
		_search.Blur();
		_search.Text = "";
		Filter();
		return true;
	}

	void Filter()
	{
		var text = _search.Text ?? "";
		if ( text == _typed ) return;
		_typed = text;
		var query = text.Trim().ToLowerInvariant();
		if ( _query == query ) return;
		if ( _query == "" ) _beforeSearch = _entries.ScrollOffset;
		_query = query;
		_entries.SetClass( "filtering", query != "" );
		_reveal = null;
		_entries.ScrollOffset = query == "" ? _beforeSearch : Vector2.Zero;
		LayoutEntries();
	}

	void Palette()
	{
		var root = SuperuserMenuSections.Root( this );
		if ( root is not null ) root.TogglePalette();
	}

	void Browse()
	{
		var root = SuperuserMenuSections.Root( this );
		if ( root is not null ) SuperuserToolBrowser.Open( root, _typed.Trim() );
	}

	/// <summary>Keep the sections' own grouping and order. The management page belongs with server administration.</summary>
	public void Fill( List<SuperuserMenuSlot> slots )
	{
		foreach ( var items in _bands.Values ) items.Parent.Delete( true );
		_bands.Clear();
		_next.Clear();
		_sections.Clear();
		_extras.Clear();
		_modules = null;
		_selected = "";
		Band( "Favorites" );
		for ( int i = 0; i < slots.Count; i++ )
		{
			var tool = new SuperuserMenuTool( slots[i], null );
			_sections.Add( tool );
			if ( tool.Id == "modules" ) _modules = tool.Slot;
			Band( tool.Group );
		}
		Band( "Modules" ).AddClass( "rail-packages" );
		Mark( "", slots );
	}

	Sandbox.UI.Panel Band( string group )
	{
		if ( _bands.ContainsKey( group ) ) return _bands[group];
		var band = _entries.AddChild<Sandbox.UI.Panel>( "rail-band" );
		if ( group != "" )
		{
			var key = "rail/" + group;
			band.SetClass( "folded", SuperuserUiMemory.GetFlag( key, false ) );
			var header = SuperuserSectionHeader.Toggle( band, SuperuserLocale.Text( group ), false );
			header.AddClass( "rail-group" );
			System.Action toggle = () =>
			{
				var folded = !band.HasClass( "folded" );
				band.SetClass( "folded", folded );
				SuperuserUiMemory.SetFlag( key, folded );
			};
			header.AddEventListener( "onclick", toggle );
		}
		var items = band.AddChild<Sandbox.UI.Panel>( "rail-items" );
		_bands[group] = items;
		return items;
	}

	Sandbox.UI.Panel AddEntry( Sandbox.UI.Panel parent, SuperuserMenuTool tool )
	{
		var entry = parent.AddChild<Sandbox.UI.Panel>( "rail-entry" );
		SuperuserIcons.Add( entry, tool.Icon ).AddClass( "rail-icon" );
		SuperuserText.Clip( entry.AddChild( new Sandbox.UI.Label( tool.Title ) ) ).AddClass( "rail-name" );
		if ( tool.Module != "" ) entry.AddChild( new Sandbox.UI.Label( "EXT", "rail-ext" ) );
		SuperuserIcons.Add( entry, "window-restore" ).AddClass( "rail-popped" );
		System.Action click = () => { Visit( tool ); };
		entry.AddEventListener( "onclick", click );
		if ( !tool.Detail ) tool.Slot.RailEntry = entry;
		return entry;
	}

	/// <summary>Called after access, section or window changes, including before the main window joins the tree.</summary>
	public void Mark( string current, List<SuperuserMenuSlot> slots )
	{
		_current = current;
		_represented.Clear();
		for ( int i = 0; i < _sections.Count; i++ )
			if ( _sections[i].Slot.Allowed && _sections[i].Module != "" ) _represented.Add( _sections[i].Module );
		_version = -1;
		Sync();
		LayoutEntries();
	}

	// Snapshot, not the management table's current page. Never offer a stopped module as a tool, or a second
	// shortcut for a package already represented by an allowed section. Multiple distinct sections survive.
	bool Sync()
	{
		if ( _root is null ) _root = SuperuserMenuSections.Root( this );
		if ( _root is null || _version == _root.Data.Version() ) return false;
		_version = _root.Data.Version();
		var modules = _root.Data.Modules();
		var count = 0;
		var changed = false;
		for ( int i = 0; HasModules && i < modules.Count && i < SuperuserModulesRules.MostModules; i++ )
		{
			var package = modules[i];
			if ( !package.Running || !package.Sidebar || _represented.Contains( package.Id ) ) continue;
			var title = package.Title != "" ? package.Title : package.Id;
			if ( count >= _extras.Count || _extras[count].Module != package.Id || _extras[count].Title != title )
			{
				TrimExtras( count );
				_extras.Add( new SuperuserMenuTool( _modules, package ) );
				changed = true;
			}
			count++;
		}
		if ( count != _extras.Count )
		{
			TrimExtras( count );
			changed = true;
		}
		_notices.Clear();
		foreach ( var problem in _root.Data.Problems() )
		{
			var id = problem.Section;
			if ( id == "" ) continue;
			// A stopped module has no shortcut. Its notice stays with the management page.
			if ( id == "modules" )
				for ( int i = 0; i < _extras.Count; i++ )
					if ( _extras[i].Module == problem.Key ) { id = _extras[i].Id; break; }
			_notices[id] = _notices.ContainsKey( id ) ? _notices[id] + 1 : 1;
		}
		for ( int i = 0; i < _sections.Count; i++ )
		{
			_sections[i].ShowAlerts( _notices );
			_sections[i].ShowSource( _root.Data );
		}
		for ( int i = 0; i < _extras.Count; i++ ) _extras[i].ShowAlerts( _notices );
		return changed;
	}

	void TrimExtras( int count )
	{
		for ( int i = _extras.Count - 1; i >= count; i-- )
		{
			if ( _extras[i].Entry is not null ) _extras[i].Entry.Delete( true );
			_extras.RemoveAt( i );
		}
	}

	public override void Tick()
	{
		base.Tick();
		if ( Sync() ) LayoutEntries();
		if ( _typed != _search.Text ) Filter();
		// Root.Go selects a section, then opens the requested detail. Record the final destination only.
		if ( _visited != "" )
		{
			if ( _root is not null && _root.IsOpen ) Remember( _visited );
			_visited = "";
		}
		if ( _reveal is null || !_reveal.IsValid() || _reveal.Box.Rect.Height <= 0f ) return;
		_entries.ScrollIntoView( _reveal.Box.Rect.Grow( 0f, 6f * ScaleToScreen ) );
		_reveal = null;
	}

	public void LayoutEntries()
	{
		Revision++;
		var active = _current;
		var detail = "";
		if ( HasModules && _modules.Section is SuperuserModulesSection page ) detail = page.OpenModule;
		for ( int i = 0; i < _extras.Count; i++ )
			if ( _current == "modules" && _extras[i].Module == detail ) active = _extras[i].Id;
		foreach ( var name in _bands.Keys )
		{
			_next[name] = 0;
			var band = _bands[name].Parent;
			band.AddClass( "hidden" );
			band.RemoveClass( "selected" );
		}
		_first = null;
		for ( int i = 0; i < _sections.Count; i++ ) Place( _sections[i], active, detail );
		for ( int i = 0; i < _extras.Count; i++ ) Place( _extras[i], active, detail );
		_empty.SetClass( "hidden", _query == "" || _first is not null );
		_selected = active;
	}

	void Place( SuperuserMenuTool tool, string active, string detail )
	{
		var current = tool.Id == active;
		var popped = tool.Slot.PoppedOut && (!tool.Detail || tool.Module == detail);
		var unavailable = !tool.Slot.Allowed && tool.Slot.Unavailable != "";
		if ( !tool.Slot.Allowed && !unavailable )
		{
			if ( tool.Entry is not null ) tool.Entry.AddClass( "hidden" );
			return;
		}
		var group = tool.Favorite ? "Favorites" : tool.Group;
		var items = _bands[group];
		var band = items.Parent;
		if ( tool.Entry is null )
		{
			tool.Entry = AddEntry( items, tool );
			tool.ShowAlerts( _notices );
			if ( _root is not null ) tool.ShowSource( _root.Data );
		}
		var entry = tool.Entry;
		var moved = entry.Parent != items;
		if ( moved ) entry.Parent = items;
		// Restore discovery order when access changes or a favorite moves back.
		var index = _next[group];
		_next[group] = index + 1;
		if ( entry.SiblingIndex != index ) items.SetChildIndex( entry, index );
		var match = _query == "" || tool.Match( _query ) >= 0;
		entry.SetClass( "hidden", !match );
		if ( match )
		{
			band.RemoveClass( "hidden" );
			if ( _first is null || band.SiblingIndex < _first.Entry.Parent.Parent.SiblingIndex ) _first = tool;
		}
		entry.SetClass( "current", current && !popped );
		entry.SetClass( "popped", popped );
		entry.SetClass( "unavailable", unavailable );
		entry.Tooltip = unavailable ? SuperuserLocale.Text( tool.Slot.Unavailable ) : popped ? tool.Hint() : "";
		if ( !current ) return;
		band.AddClass( "selected" );
		if ( !match || active == _selected && !moved ) return;
		// Navigation can reveal the header, but only the admin changes the saved fold.
		_reveal = _query == "" && band.HasClass( "folded" ) ? band : entry;
		if ( active != _selected && _root is not null && _root.IsOpen && !tool.Slot.Broken ) _visited = active;
	}

	public void Visit( SuperuserMenuTool tool )
	{
		if ( !tool.Slot.Allowed ) return;
		if ( tool.Detail ) SuperuserMenuSections.Go( this, "modules", tool.Module );
		else if ( tool.Id == "modules" ) SuperuserMenuSections.Go( this, "modules", ":list" );
		else if ( _pick is not null ) _pick( tool.Id );
		if ( !tool.Slot.Broken && (tool.Slot.PoppedOut || _current == tool.Slot.Id) )
		{
			_visited = "";
			Remember( tool.Id );
		}
	}

	void Remember( string id )
	{
		if ( _recent.Count > 0 && _recent[0] == id ) return;
		_recent.Remove( id );
		_recent.Insert( 0, id );
		if ( _recent.Count > MostRecent ) _recent.RemoveAt( MostRecent );
		SuperuserUiMemory.Set( RecentKey, string.Join( ",", _recent ) );
	}

	/// <summary>Rank exact hits before prefixes, then substrings. With no query, recently used tools and favorites lead.</summary>
	public void Find( string query, List<SuperuserMenuTool> results )
	{
		if ( Sync() ) LayoutEntries();
		results.Clear();
		for ( int i = 0; i < _sections.Count; i++ ) Include( _sections[i], query, results );
		for ( int i = 0; i < _extras.Count; i++ ) Include( _extras[i], query, results );
		results.Sort( ( a, b ) => a.Rank != b.Rank ? a.Rank - b.Rank : a.Order - b.Order );
	}

	void Include( SuperuserMenuTool tool, string query, List<SuperuserMenuTool> results )
	{
		if ( !tool.Slot.Allowed ) return;
		var match = tool.Match( query );
		if ( match < 0 ) return;
		tool.Recent = _recent.IndexOf( tool.Id );
		var priority = tool.Recent >= 0 ? tool.Recent : tool.Favorite ? 8 : tool.Module != "" ? 9 : 10;
		tool.Order = results.Count;
		tool.Rank = match * 16 + priority;
		results.Add( tool );
	}
}
