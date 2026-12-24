/// <summary>Local preferences and the host's permission-filtered settings. Search spans every category without changing its saved folds.</summary>
public sealed class SuperuserSettingsSection : SuperuserMenuSection
{
	const string PeekKey = "menu/peek";
	const string FreezeKey = "menu/freeze";
	const string ReduceMotionKey = "menu/reduce-motion";
	const string CategoryKey = "settings/category";
	const string Local = "local";
	const string ModulePrefix = "module/";

	Sandbox.UI.Panel _body;
	Sandbox.UI.Panel _rail;
	Sandbox.UI.Panel _scroll;
	Sandbox.UI.Panel _column;
	Sandbox.UI.Panel _header;
	Sandbox.UI.Label _title;
	Sandbox.UI.Label _description;
	Sandbox.UI.Panel _external;
	Sandbox.UI.Label _mark, _package;
	Sandbox.UI.Panel _addon;
	string _addonShown = "";
	SuperuserToggle _toggle;
	SuperuserTextField _search;
	SuperuserButton _modifiedOnly;
	SuperuserIconButton _expand;
	SuperuserIconButton _collapse;
	SuperuserStatusMark _empty;
	SuperuserButton _clear;
	SuperuserSettingsGroup _menu;
	SuperuserSharedStats _sharing;
	SuperuserAuroraPalette _palette;
	SuperuserSlider _seed;
	Sandbox.UI.Panel _reveal;
	SuperuserButton _revealCategory;
	Dictionary<string, SuperuserButton> _categories = new Dictionary<string, SuperuserButton>();
	Dictionary<string, SuperuserMenuModule> _modules = new Dictionary<string, SuperuserMenuModule>();
	List<SuperuserSettingsGroup> _groups = new List<SuperuserSettingsGroup>();
	List<SuperuserSettingsItem> _server = new List<SuperuserSettingsItem>();
	List<SuperuserSettingsItem> _watch = new List<SuperuserSettingsItem>();
	string _preferred;
	string _active = Local;
	string _typed = "";
	string[] _terms;
	Vector2 _beforeSearch;
	bool _modified;
	bool _canManage;
	bool _canView;
	int _version = -1;
	int _settingsVersion = -1;

	public override string Id() => "settings";
	public override string Title() => SuperuserLocale.Text( "Settings" );
	public override string Icon() => "settings";
	public override int Order() => 40;
	public override float PopWidth() => 900f;
	public override float PopHeight() => 520f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.AddClass( "settings settings-workspace" );
		body.StyleSheet.Load( "/Code/UI/Settings/SuperuserSettings.scss" );
		_preferred = SuperuserUiMemory.Get( CategoryKey, Local );
		var bar = body.AddChild<Sandbox.UI.Panel>( "settings-toolbar" );
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Search settings, ConVars, or modules…" ), "", 128 );
		_search.AddClass( "settings-search" );
		System.Action modified = () => { Search( !_modified ); };
		_modifiedOnly = SuperuserFilterChip.Add( bar, SuperuserLocale.Text( "Modified only" ), "", modified );
		System.Action expand = () => { Fold( true ); };
		System.Action collapse = () => { Fold( false ); };
		_expand = bar.AddChild( new SuperuserIconButton( "chevron-down", SuperuserLocale.Text( "Expand all" ), "", expand ) );
		_collapse = bar.AddChild( new SuperuserIconButton( "chevron-up", SuperuserLocale.Text( "Collapse all" ), "", collapse ) );

		var panes = body.AddChild<Sandbox.UI.Panel>( "settings-panes" );
		_rail = panes.AddChild<Sandbox.UI.Panel>( "settings-rail superuser-scroll" );
		_scroll = panes.AddChild<Sandbox.UI.Panel>( "settings-content superuser-scroll" );
		_rail.CanDragScroll = false;
		_scroll.CanDragScroll = false;
		_column = _scroll.AddChild<Sandbox.UI.Panel>( "settings-column" );
		_header = _column.AddChild<Sandbox.UI.Panel>( "settings-module-header hidden" );
		var words = _header.AddChild<Sandbox.UI.Panel>( "settings-module-words" );
		_title = words.AddChild( new Sandbox.UI.Label( "", "settings-module-title" ) );
		_external = words.AddChild<Sandbox.UI.Panel>( "external-source" );
		_mark = SuperuserAddonMark.Icon( _external, "" );
		_package = _external.AddChild( new Sandbox.UI.Label( "", "external-package" ) );
		_description = words.AddChild( new Sandbox.UI.Label( "", "settings-module-description" ) );
		_toggle = _header.AddChild( new SuperuserToggle() );
		System.Action<bool> flip = on => { SwitchModule( on ); };
		_toggle.Changed = flip;
		SUNetGate.Over( _toggle, SuperuserMenuSections.Data( body ), "module" );
		_empty = SuperuserEmptyState.Add( _column, SuperuserLocale.Text( "No matching settings" ) );
		_empty.AddClass( "settings-empty hidden" );
		System.Action clear = () => { Back(); };
		_clear = SuperuserEmptyState.Action( _column, SuperuserLocale.Text( "Clear Search" ), clear );
		_clear.AddClass( "settings-clear hidden" );
		BuildLocal();
	}

	void BuildLocal()
	{
		_menu = new SuperuserSettingsGroup( _column, Local, "Core", "Menu", Local, "" );
		_groups.Add( _menu );
		var key = _menu.LocalRow( "menu.key", "Menu key", "key", "Tap to open or close the menu. Function keys are reserved by the game." );
		var field = new SuperuserMenuKeyField();
		key.AddControl( field );
		System.Func<bool> changed = () => field.IsCustomized();
		System.Action reset = () => { field.ResetKey(); };
		key.ChangedWhen = changed;
		key.ResetWith = reset;
		if ( SuperuserLocale.IsEnabled() ) AddLanguage();
		AddToggle( "Command bar shortcut", SuperuserCommandBarKey.EnabledKey, true,
			"Open the command bar with / or your custom key when the server allows it. Chat commands still work when off." );
		AddToggle( "Hide module panels", SBGuiPreferences.Key, false, "Hide custom panels, HUDs and nametags and restore game chat and scores. Type /panels to toggle." );
		AddToggle( "Hold key to peek", PeekKey, true, "Hold the menu key to keep the menu open until released." );
		AddToggle( "Freeze movement while open", FreezeKey, false, "Lock player movement while the menu is open." );
		AddToggle( "Reduce motion", ReduceMotionKey, false, "Use simple fades instead of slide animations." );
		AddAuroraSeed();
		AddToggle( "Shuffle Aurora on open", SuperuserAuroraPalette.ShuffleKey, false,
			"Pick a new pattern and colours each time you open the menu. Turn off to keep the current seed." );
	}

	void AddAuroraSeed()
	{
		var system = SuperuserUiSystem.Current();
		if ( system is null ) return;
		_palette = system.Aurora;
		var row = _menu.LocalRow( "menu.aurora_seed", "Aurora seed", "slider",
			"Set your Home background and menu colours. Click the number to type a seed or shuffle for a new design." );
		_seed = row.AddSlider();
		_seed.Max = SuperuserAuroraPalette.SeedCount - 1;
		_seed.Step = 1f;
		_seed.Decimals = 0;
		_seed.Default = _palette.DefaultSeed;
		ShowSeed();
		System.Action<float> change = value =>
		{
			_palette.Set( (int)MathF.Round( value ) );
			ShowSeed();
		};
		_seed.Changed = change;
		System.Action shuffle = () => { _palette.Shuffle(); ShowSeed(); };
		row.AddControl( new SuperuserButton( SuperuserLocale.Text( "Shuffle" ), "secondary", shuffle ) );
		System.Func<bool> customized = () => _palette.Seed != _palette.DefaultSeed;
		row.ChangedWhen = customized;
	}

	void ShowSeed()
	{
		if ( _seed.Value != _palette.Seed ) _seed.Set( _palette.Seed, false );
		_seed.Knob.Style.BackgroundColor = _palette.Accent;
	}

	void AddLanguage()
	{
		var row = _menu.LocalRow( "menu.language", "Language", "dropdown", "Display language for this admin menu." );
		var dropdown = row.AddDropdown();
		dropdown.Add( "", SuperuserLocale.Format( "Server default ({0})", SuperuserLocale.NativeName( SuperuserLocale.ServerDefault() ), null, null ) );
		var codes = SuperuserLocale.Codes();
		for ( int i = 0; i < codes.Count && i < SuperuserLocale.LanguageCount; i++ )
			dropdown.Add( codes[i], SuperuserLocale.NativeName( codes[i] ) );
		dropdown.Default = "";
		dropdown.Set( SuperuserLocale.OverrideCode(), false );
		System.Action<string> changed = value => { SuperuserLocaleMemory.Set( value == "" ? "default" : value ); };
		dropdown.Changed = changed;
	}

	void AddToggle( string title, string memoryKey, bool fallback, string description )
	{
		var row = _menu.LocalRow( memoryKey, title, "toggle", description );
		var toggle = row.AddToggle();
		toggle.Default = fallback;
		toggle.Set( SuperuserUiMemory.GetFlag( memoryKey, fallback ), false );
		System.Action<bool> changed = on =>
		{
			if ( memoryKey == SBGuiPreferences.Key ) SBGuiPreferences.Set( on, true );
			else if ( memoryKey != ReduceMotionKey ) SuperuserUiMemory.SetFlag( memoryKey, on );
			else
			{
				var root = SuperuserMenuSections.Root( _body );
				if ( root is not null ) root.SetReduceMotion( on );
			}
		};
		toggle.Changed = changed;
	}

	public override void Shown() => _version = -1;
	public override void Hidden() => _sharing?.Hide();

	public override void Update()
	{
		if ( _body is null ) return;
		if ( _seed is not null && _seed.Value != _palette.Seed ) ShowSeed();
		RefreshRows();
		if ( (_search.Text ?? "") != _typed ) Search( _modified );
		if ( _sharing is not null && _sharing.Update() ) Filter();
		var changed = false;
		for ( int i = 0; i < _watch.Count; i++ )
			if ( _watch[i].UpdateMarker() ) changed = true;
		if ( changed && _modified ) Filter();
		if ( _revealCategory is not null && _revealCategory.Box.Rect.Height > 0f )
		{
			_rail.ScrollIntoView( _revealCategory.Box.Rect );
			_revealCategory = null;
		}
		if ( _reveal is not null && _reveal.IsValid() && _reveal.Box.Rect.Height > 0f )
		{
			_scroll.ScrollIntoView( _reveal.Box.Rect );
			SuperuserMotion.Glow( _reveal );
			_reveal = null;
		}
	}

	void RefreshRows()
	{
		var data = SuperuserMenuSections.Data( _body );
		if ( _version == data.Version() ) return;
		_version = data.Version();
		var modules = data.Modules();
		var manage = data.Has( SuperuserPermissions.ModulesManage );
		var view = manage || data.Has( SuperuserPermissions.ModulesView );
		var rebuild = _modules.Count != modules.Count || _canView != view || _settingsVersion < 0
			|| (_sharing is null ? data.IsOwner() && data.Remote is null : !_sharing.Current);
		var refresh = _canManage != manage;
		_canManage = manage;
		_canView = view;
		for ( int i = 0; !rebuild && i < modules.Count; i++ )
		{
			var module = modules[i];
			if ( !_modules.ContainsKey( module.Id ) ) { rebuild = true; break; }
			var old = _modules[module.Id];
			if ( old == module ) continue;
			rebuild = old.Title != module.Title || old.Running != module.Running;
			refresh = true;
			_modules[module.Id] = module;
		}
		var settings = data.Settings();
		var updated = _settingsVersion != data.SettingsVersion || _server.Count != settings.Count;
		_settingsVersion = data.SettingsVersion;
		if ( !rebuild && updated )
		{
			rebuild = _server.Count != settings.Count;
			for ( int i = 0; !rebuild && i < settings.Count; i++ )
				rebuild = _server[i] is null || !_server[i].Refresh( settings[i] );
		}
		if ( rebuild ) BuildServer( settings, modules );
		else if ( refresh || updated && _modified ) Filter();
		else ShowAddon();
	}

	// An external addon's own panel, above its settings. Kept while the same one shows: staff may be typing in it.
	void ShowAddon()
	{
		SBViewWire found = null;
		if ( !Filtering() && _active.StartsWith( ModulePrefix ) )
			foreach ( var view in SuperuserMenuSections.Data( _body ).Views )
				if ( view.Kind == SBViewWire.External && "module/" + view.Module == _active ) found = view;
		var shown = found is null ? "" : found.Snapshot;
		if ( shown == _addonShown ) return;
		_addonShown = shown;
		if ( _addon is not null ) _addon.Delete( true );
		_addon = null;
		if ( found is null ) return;
		// The same surroundings as on a page, so the panel's controls look the same here
		_addon = _column.AddChild<Sandbox.UI.Panel>( "sb-page settings-external" );
		_addon.StyleSheet.Load( SBPage.Sheet );
		_column.SetChildIndex( _addon, _column.GetChildIndex( _header ) + 1 );
		SuperuserAddonMount.Add( _addon, found.Module, found.Arg( "panel", -1, "" ), "" );
	}

	// A module can register both on its own page and on the shared page. Its declared id wins;
	// on the shared page use the longest installed key prefix, not a fixed list of bundled modules.
	string Owner( SuperuserMenuSetting setting )
	{
		if ( setting.Module != "" ) return _modules.ContainsKey( setting.Module ) ? setting.Module : "";
		if ( setting.Section != "settings" && _modules.ContainsKey( setting.Section ) ) return setting.Section;
		var prefix = setting.Key;
		var dot = prefix.LastIndexOf( '.' );
		while ( dot > 0 )
		{
			prefix = prefix.Substring( 0, dot );
			if ( _modules.ContainsKey( prefix ) ) return prefix;
			dot = prefix.LastIndexOf( '.' );
		}
		return "";
	}

	void BuildServer( List<SuperuserMenuSetting> settings, List<SuperuserMenuModule> modules )
	{
		// Stop unregisters a module's settings. Keep its switch reachable, never its old values.
		var registered = new HashSet<string>();
		_modules.Clear();
		for ( int i = 0; i < modules.Count; i++ )
		{
			var module = modules[i];
			_modules[module.Id] = module;
			if ( _canView && !module.Running && _categories.ContainsKey( ModulePrefix + module.Id ) ) registered.Add( module.Id );
		}
		_reveal = null;
		_rail.DeleteChildren( true );
		_categories.Clear();
		_server.Clear();
		for ( int i = _groups.Count - 1; i > 0; i-- )
		{
			_groups[i].Panel.Delete( true );
			_groups.RemoveAt( i );
		}
		SuperuserSectionHeader.Add( _rail, SuperuserLocale.Text( "Core" ) );
		Category( Local, SuperuserLocale.Text( "Menu" ), null );
		foreach ( var view in SuperuserMenuSections.Data( _body ).Views )
			if ( view.Kind == SBViewWire.External && _modules.ContainsKey( view.Module ) ) registered.Add( view.Module );
		var groups = new Dictionary<string, SuperuserSettingsGroup>();
		for ( int i = 0; i < settings.Count; i++ )
		{
			var setting = settings[i];
			var owner = Owner( setting );
			var title = setting.Group != "" ? setting.Group : setting.Section == "settings" ? "Server" : "Settings";
			var category = "";
			var source = "Core";
			if ( owner != "" )
			{
				registered.Add( owner );
				var module = _modules[owner];
				if ( !module.Running )
				{
					_server.Add( null );
					continue;
				}
				category = ModulePrefix + owner;
				source = SuperuserAddonMark.Named( module, module.Title != "" ? module.Title : module.Id );
			}
			else
			{
				var core = setting.Key.StartsWith( "sandbox." ) ? "Sandbox" : title;
				category = "core/" + core;
				if ( !_categories.ContainsKey( category ) ) Category( category, SuperuserLocale.Text( core ), null );
			}
			// The host's category reset is scoped by both Section and Group, even for equal titles.
			var key = category + "\n" + setting.Section + "\n" + title;
			if ( setting.Editor != "" ) key += "\nstudio";
			else if ( setting.ListUI == "rule_list" ) key += "\nrules";
			if ( !groups.ContainsKey( key ) )
			{
				var group = new SuperuserSettingsGroup( _column, category, source, title, setting.Section, setting.Key );
				if ( setting.Editor != "" ) group.Studio( setting );
				groups[key] = group;
				_groups.Add( group );
			}
			_server.Add( groups[key].Register( setting ) );
		}
		var data = SuperuserMenuSections.Data( _body );
		if ( _sharing is not null && !_sharing.Current )
		{
			_sharing.Hide();
			_sharing.Panel.Delete( true );
			_sharing = null;
		}
		if ( data.IsOwner() && data.Remote is null )
		{
			_sharing ??= new SuperuserSharedStats( _column, data );
			Category( SuperuserSharedStats.Category, SuperuserLocale.Text( SuperuserSharedStat.Title ), null );
		}
		if ( registered.Count > 0 ) SuperuserSectionHeader.Add( _rail, SuperuserLocale.Text( "Modules" ) );
		for ( int i = 0; i < modules.Count; i++ )
		{
			var module = modules[i];
			if ( registered.Contains( module.Id ) ) Category( ModulePrefix + module.Id, module.Title != "" ? module.Title : module.Id, module );
		}
		_active = _categories.ContainsKey( _preferred ) ? _preferred : Local;
		// Another server's own settings first, not those of this player's menu
		if ( data.Remote is not null && _active == Local ) _active = _categories.Keys.FirstOrDefault( id => id != Local ) ?? Local;
		_revealCategory = _categories[_active];
		Filter();
	}

	void Category( string id, string title, SuperuserMenuModule module )
	{
		System.Action pick = () => { Select( id ); };
		var button = _rail.AddChild( new SuperuserButton( title, "settings-category", pick ) );
		button.GetChild( 0, false ).AddClass( "settings-name superuser-clip" );
		if ( SuperuserAddonMark.Is( module ) ) SuperuserAddonMark.Icon( button, module.Workshop );
		if ( module is not null ) button.AddChild<Sandbox.UI.Panel>( "settings-state" );
		_categories[id] = button;
	}

	void Select( string id )
	{
		_preferred = id;
		_active = id;
		SuperuserUiMemory.Set( CategoryKey, id );
		_search.Text = "";
		Search( false );
		_scroll.ScrollOffset = Vector2.Zero;
		_revealCategory = _categories[id];
	}

	bool Filtering() => _terms is not null || _modified;

	void Search( bool modified )
	{
		if ( !Filtering() ) _beforeSearch = _scroll.ScrollOffset;
		_typed = _search.Text ?? "";
		var query = _typed.Trim().ToLowerInvariant();
		_terms = query == "" ? null : query.Split( ' ' );
		_modified = modified;
		SuperuserFilterChip.SetActive( _modifiedOnly, modified );
		_reveal = null;
		Filter();
		_scroll.ScrollOffset = Filtering() ? Vector2.Zero : _beforeSearch;
	}

	void Filter()
	{
		var searching = Filtering();
		foreach ( var id in _categories.Keys )
		{
			var button = _categories[id];
			button.SetClass( "active", !searching && id == _active );
			if ( !id.StartsWith( ModulePrefix ) ) continue;
			var module = _modules[id.Substring( ModulePrefix.Length )];
			var state = SuperuserModulesRules.State( module );
			button.SetClass( "enabled", state == "running" );
			button.SetClass( "disabled-module", state == "off" );
			button.SetClass( "errored", state == "failed" );
		}
		var showHeader = !searching && _active.StartsWith( ModulePrefix );
		_header.SetClass( "hidden", !showHeader );
		if ( showHeader )
		{
			var module = _modules[_active.Substring( ModulePrefix.Length )];
			_title.Text = module.Title != "" ? module.Title : module.Id;
			_external.SetClass( "hidden", !module.External );
			SuperuserAddonMark.Show( _mark, module );
			_package.Text = SuperuserAddonMark.Package( module.Workshop );
			var description = SuperuserLocale.Text( module.Description );
			if ( !module.Running ) description = SuperuserModulesRules.StateWords( module ) + (description == "" ? "" : ": " + description);
			_description.Text = description;
			_description.SetClass( "hidden", description == "" );
			_toggle.SetClass( "hidden", !_canManage );
			_toggle.Set( module.Enabled, false );
		}
		ShowAddon();
		_watch.Clear();
		var count = 0;
		for ( int i = 0; i < _groups.Count; i++ )
		{
			var group = _groups[i];
			var visible = (searching || group.Category == _active) && group.Show( _terms, _modified, _watch );
			group.Panel.SetClass( "hidden", !visible );
			if ( visible ) count++;
		}
		if ( _sharing is not null && _sharing.Show( _active == SuperuserSharedStats.Category, _terms, _modified ) ) count++;
		_expand.SetClass( "hidden", searching || count < 2 );
		_collapse.SetClass( "hidden", searching || count < 2 );
		_empty.SetClass( "hidden", !searching || count > 0 );
		_clear.SetClass( "hidden", !searching || count > 0 );
	}

	void Fold( bool open )
	{
		for ( int i = 0; i < _groups.Count; i++ )
			if ( _groups[i].Category == _active ) _groups[i].Panel.RememberOpen( open );
		_scroll.ScrollOffset = Vector2.Zero;
	}

	void SwitchModule( bool on )
	{
		var data = SuperuserMenuSections.Data( _body );
		if ( Filtering() || !_active.StartsWith( ModulePrefix ) ) return;
		var id = _active.Substring( ModulePrefix.Length );
		var module = SuperuserModulesRules.Find( data, id );
		if ( module is null ) return;
		// Show only the authoritative value, including after Cancel or a host refusal.
		_toggle.Set( module.Enabled, false );
		if ( !data.Has( SuperuserPermissions.ModulesManage ) || module.Enabled == on ) return;
		if ( !on )
		{
			var dependents = SuperuserModulesRules.Dependents( data, id, true );
			if ( dependents.Count > 0 )
			{
				var names = new List<string>();
				for ( int i = 0; i < dependents.Count; i++ ) names.Add( dependents[i].Title != "" ? dependents[i].Title : dependents[i].Id );
				System.Action confirm = () =>
				{
					if ( !_body.IsValid() || !data.Has( SuperuserPermissions.ModulesManage ) ) return;
					var current = SuperuserModulesRules.Find( data, id );
					if ( current is not null && current.Enabled ) SuperuserModulesRules.Switch( _body, data, current, false );
				};
				SuperuserModal.Confirm( _body, SuperuserLocale.Format( "Disable {0}?", _title.Text, null, null ),
					SuperuserLocale.Format( "This will also stop {0}.", string.Join( ", ", names ), null, null ), SuperuserLocale.Text( "Disable" ), confirm );
				return;
			}
		}
		SuperuserModulesRules.Switch( _body, data, module, on );
	}

	/// <summary>Palette and log links can arrive before the section's first update.</summary>
	public override void Open( string key )
	{
		if ( _menu is null || string.IsNullOrEmpty( key ) ) return;
		RefreshRows();
		if ( key.StartsWith( ":setting:" ) ) key = key.Substring( 9 );
		if ( _sharing is not null && key == SuperuserSharedStats.Category )
		{
			Select( key );
			_sharing.Panel.SetOpen( true );
			return;
		}
		var words = key.Replace( "menu.", "" ).Replace( '_', ' ' ).ToLowerInvariant();
		for ( int i = 0; i < _groups.Count; i++ )
		{
			var group = _groups[i];
			for ( int j = 0; j < group.Items.Count; j++ )
			{
				var item = group.Items[j];
				if ( item.Key != key && (group != _menu || !item.Row.Title.ToLowerInvariant().Contains( words )) ) continue;
				Select( group.Category );
				group.Panel.SetOpen( true );
				if ( group.Editor is not null )
				{
					group.Editor.Select( key );
					_reveal = group.Panel;
				}
				else _reveal = item.Row;
				return;
			}
		}
	}

	public override bool Back()
	{
		if ( _search is null || !_modified && string.IsNullOrEmpty( _search.Text ) ) return false;
		_search.Blur();
		_search.Text = "";
		Search( false );
		return true;
	}
}

/// <summary>Keep each host reset scope intact. Only build its controls when the category or a search first needs them.</summary>
public sealed class SuperuserSettingsGroup
{
	public string Category;
	public SuperuserPropertySection Panel;
	public List<SuperuserSettingsItem> Items = new List<SuperuserSettingsItem>();
	public SuperuserRuleListEditor Editor;
	bool _lists;
	string _crumb;
	string _words;

	public SuperuserSettingsGroup( Sandbox.UI.Panel column, string category, string source, string title, string section, string key )
	{
		Category = category;
		_crumb = SuperuserLocale.Text( source ) + " › " + SuperuserLocale.Text( title );
		_words = (_crumb + " " + category + " " + source + " " + title + " " + section).ToLowerInvariant();
		Panel = column.AddChild( new SuperuserPropertySection( title, true ) );
		Panel.AsCategory( section, key, true );
	}

	public SuperuserPropertyRow LocalRow( string key, string title, string kind, string description )
	{
		var item = new SuperuserSettingsItem( key, title, description );
		Items.Add( item );
		var row = Panel.Add( new SuperuserPropertyRow( SuperuserLocale.Text( title ), kind ) );
		item.Bind( row, _crumb );
		return row;
	}

	public void Studio( SuperuserMenuSetting setting )
	{
		var notice = Panel.Content.AddChild<Sandbox.UI.Panel>( "settings-studio" );
		var label = notice.AddChild( new Sandbox.UI.Label( "", "settings-studio-notice" ) );
		label.Text = SuperuserLocale.Format( "Now edited in {0}", setting.Editor );
		foreach ( var page in SuperuserMenuSections.Data( Panel ).Views )
		{
			if ( !page.Page || page.Module != setting.Module || !SuperuserMenuSections.Root( Panel ).Allowed( page.Id ) ) continue;
			var id = page.Id;
			System.Action open = () => { SuperuserMenuSections.Go( Panel, id, "" ); };
			notice.AddChild( new SuperuserButton( "Open " + setting.Editor, "primary", open ) ).AddClass( "settings-studio-open" );
			break;
		}
	}

	public SuperuserSettingsItem Register( SuperuserMenuSetting setting )
	{
		var item = new SuperuserSettingsItem( setting.Key, setting.Title, setting.Description );
		item.Setting = setting;
		if ( Items.Count == 0 ) _lists = setting.Editor == "" && setting.ListUI == "rule_list";
		Items.Add( item );
		return item;
	}

	public void BindRow( SuperuserSettingsItem item ) => item.Bind( SuperuserMenuSettingRow.Make( item.Setting, Panel ), _crumb );

	// A rule_list opts in explicitly. Naming an ordinary setting group Lists must not change its controls.
	bool ShowLists( string[] terms, bool modified )
	{
		var tabs = new List<SuperuserRuleListTab>();
		foreach ( var item in Items )
		{
			var setting = item.Setting;
			if ( modified && (!setting.HasDefault || setting.Value == setting.Default) ) continue;
			if ( !item.Matches( terms, _words ) ) continue;
			if ( Editor is null )
			{
				Panel.AddClass( "rule-section" );
				Panel.Content.AddChild( new Sandbox.UI.Label( _crumb, "settings-crumb" ) );
				Editor = Panel.Content.AddChild( new SuperuserRuleListEditor( Panel.Header ) );
				System.Action<string, string, bool> change = (key, entry, add) => { SuperuserMenuSettingRow.ChangeItem( Editor, key, entry, add ); };
				Editor.Edit = change;
				System.Action<string> reset = key => { SuperuserMenuSettingRow.ResetList( Editor, key ); };
				Editor.Reset = reset;
			}
			tabs.Add( item.ListTab( Editor ) );
		}
		if ( tabs.Count == 0 ) return false;
		Panel.SetClass( "searching", terms is not null || modified );
		Editor.SetTabs( tabs );
		return true;
	}

	public bool Show( string[] terms, bool modified, List<SuperuserSettingsItem> watch )
	{
		if ( _lists ) return ShowLists( terms, modified );
		if ( Panel.Rows.Count == 0 )
		{
			var needed = false;
			for ( int i = 0; i < Items.Count; i++ )
			{
				var setting = Items[i].Setting;
				if ( modified && (!setting.HasDefault || setting.Value == setting.Default) ) continue;
				if ( Items[i].Matches( terms, _words ) ) { needed = true; break; }
			}
			if ( !needed ) return false;
			foreach ( var item in Items ) BindRow( item );
		}
		Panel.SetClass( "searching", terms is not null || modified );
		var any = false;
		for ( int i = 0; i < Items.Count; i++ )
		{
			var item = Items[i];
			var match = item.Matches( terms, _words );
			if ( match )
			{
				item.UpdateMarker();
				watch.Add( item );
				if ( modified && !item.Modified ) match = false;
			}
			item.Row.SetClass( "hidden", !match );
			if ( match ) any = true;
		}
		return any;
	}
}

/// <summary>Cached metadata and a single live property row, shared by normal browsing and global results.</summary>
public sealed class SuperuserSettingsItem
{
	public string Key;
	public SuperuserMenuSetting Setting;
	public SuperuserPropertyRow Row;
	public bool Modified;
	SuperuserMenuSettingRow _keeper;
	SuperuserRuleListEditor _editor;
	SuperuserRuleListTab _tab;
	string _description;
	string _words;

	public SuperuserRuleListTab ListTab( SuperuserRuleListEditor editor )
	{
		if ( _tab is not null ) return _tab;
		_editor = editor;
		_tab = new SuperuserRuleListTab();
		_tab.Id = Key;
		_tab.Suggestions = SuperuserMenuSettingRow.Catalog( Setting ) ?? SuperuserListPicker.Find( Key );
		_tab.Label = SuperuserLocale.Text( Setting.Title != "" ? Setting.Title : Key );
		_tab.Description = SuperuserLocale.Text( Setting.Description );
		_tab.Placeholder = SuperuserLocale.Text( Setting.Placeholder != "" ? Setting.Placeholder : "Add item..." );
		_tab.Autocomplete = Setting.Autocomplete;
		_tab.Limit = SuperuserSettingDefinition.ItemLimit( Setting.ListUI, Setting.Catalog );
		_tab.Default = Setting.HasDefault ? Setting.Default : null;
		_tab.Read( Setting.Value );
		return _tab;
	}

	public SuperuserSettingsItem( string key, string title, string description )
	{
		Key = key;
		_description = SuperuserLocale.Text( description );
		_words = (key + " " + title + " " + SuperuserLocale.Text( title ) + " " + description + " " + _description).ToLowerInvariant();
	}

	public bool Matches( string[] terms, string group )
	{
		for ( int i = 0; terms is not null && i < terms.Length; i++ )
			if ( !group.Contains( terms[i] ) && !_words.Contains( terms[i] ) ) return false;
		return true;
	}

	public void Bind( SuperuserPropertyRow row, string crumb )
	{
		Row = row;
		// Compact asset rows keep the native description tooltip instead of adding a second line.
		if ( crumb != "" )
		{
			var label = row.GetChild( 0, false );
			label.Tooltip = "";
			var path = label.AddChild( new Sandbox.UI.Label( crumb, "settings-crumb" ) );
			label.SetChildIndex( path, 0 );
			if ( _description != "" ) label.AddChild( new Sandbox.UI.Label( _description, "settings-description" ) );
		}
		if ( Setting is null ) return;
		if ( !Setting.HasDefault || Setting.Editor != "" )
		{
			System.Func<bool> unknown = () => false;
			row.ChangedWhen = unknown;
		}
		else if ( row.Slider is not null )
		{
			// A wide ConVar range can make the generic track tolerance larger than a whole typed step.
			var slider = row.Slider;
			var places = slider.Decimals == 3 ? 1000.0 : 100.0;
			System.Func<bool> different = () => Math.Round( slider.Value * places ) != Math.Round( slider.Default * places );
			row.ChangedWhen = different;
		}
		for ( int i = 0; i < row.ChildrenCount; i++ )
			if ( row.GetChild( i, false ) is SuperuserMenuSettingRow keeper ) _keeper = keeper;
	}

	public bool UpdateMarker()
	{
		var modified = Row.IsChanged;
		if ( modified == Modified || Row.Slider is not null && Row.Slider.IsDragging ) return false;
		Modified = modified;
		Row.SetClass( "is-modified", modified );
		return true;
	}

	public bool PendingEdit => _keeper is not null && _keeper.PendingEdit;

	public bool Editing
	{
		get
		{
			if ( PendingEdit ) return true;
			if ( Row is not null )
			{
				if ( Row.Slider is not null && Row.Slider.IsDragging || Row.Dropdown is not null && Row.Dropdown.IsOpen ) return true;
				foreach ( var child in Row.Descendants ) if ( child.HasFocus ) return true;
			}
			if ( _editor is not null )
				foreach ( var child in _editor.Descendants )
					if ( child.HasFocus || child is SuperuserSuggestField input && input.Text != "" ) return true;
			return false;
		}
	}

	// Snapshots replace setting records. Only a change to the schema, not a new value, invalidates a control.
	public bool SameDefinition( SuperuserMenuSetting next )
	{
		var old = Setting;
		if ( Key != next.Key || old.Section != next.Section || old.Group != next.Group || old.Kind != next.Kind ||
			old.Title != next.Title || old.Description != next.Description || old.Min != next.Min || old.Max != next.Max ||
			old.Inverted != next.Inverted || old.Excluded != next.Excluded || old.Document != next.Document || old.Editor != next.Editor ||
			old.ListUI != next.ListUI || old.Placeholder != next.Placeholder || old.AllowManualId != next.AllowManualId || old.PickerLayout != next.PickerLayout ||
			old.Step != next.Step || old.HasDefault != next.HasDefault || old.Default != next.Default || old.Catalog != next.Catalog || old.Choices.Count != next.Choices.Count ) return false;
		for ( int i = 0; i < old.Choices.Count; i++ )
			if ( old.Choices[i] != next.Choices[i] ) return false;
		if ( string.Join( "\n", old.Labels ) != string.Join( "\n", next.Labels ) ) return false;
		return true;
	}

	public bool Refresh( SuperuserMenuSetting next )
	{
		if ( !SameDefinition( next ) ) return false;
		Setting = next;
		if ( _keeper is not null ) _keeper.Show( next.Value );
		if ( _tab is not null )
		{
			_tab.Autocomplete = next.Autocomplete;
			_editor.Refresh( _tab, next.Value );
		}
		return true;
	}
}
