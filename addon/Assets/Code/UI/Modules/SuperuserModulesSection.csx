/// <summary>One stable, host-paged directory underneath a single module inspector.</summary>
public sealed class SuperuserModulesSection : SuperuserMenuSection
{
	const string DetailMemory = "modules/detail";
	Sandbox.UI.Panel _body;
	public Sandbox.UI.Panel Body => _body;
	SuperuserSegmented _tabs;
	Sandbox.UI.Panel _errors;
	Sandbox.UI.Label _total;
	Sandbox.UI.Label _failed;
	SuperuserTextField _search;
	SuperuserButton _local;
	SuperuserButton _registryChip;
	SuperuserButton _sBreen;
	SuperuserButton _external;
	SuperuserSegmented _modes;
	SBDocs _docs;
	Sandbox.UI.Panel _installed;
	Sandbox.UI.Panel _registryTab;
	Sandbox.UI.Panel _studioTab;
	Sandbox.UI.Panel _new;
	SBStudio _studio;
	SBRegistry _registry;
	bool _owner;
	SuperuserButton _configured;
	SuperuserButton _clear;
	Sandbox.UI.Panel _rowsPanel;
	SuperuserStatusMark _empty;
	SuperuserButton _reset;
	SuperuserPager _pager;
	Sandbox.UI.Panel _drawer;
	SuperuserModulesDetail _detail;
	List<SuperuserModulesRow> _rows = new List<SuperuserModulesRow>();
	Dictionary<string, string> _settings = new Dictionary<string, string>();
	SuperuserMenuQuery _query = new SuperuserMenuQuery();
	string _typed = "";
	string _source = "";
	bool _hasSettings;
	float _searchDue;
	bool _restore = true;
	int _shownVersion = -1;
	int _settingsVersion = -1;
	int _access = -1;
	int _stamp = -1;
	int _count = -1;
	int _errorCount = -1;
	bool _manage;
	bool _canSettings;

	public string OpenModule { get; private set; } = "";
	public string DisplayTitle( string id ) => SuperuserModulesRules.Title( SuperuserMenuSections.Data( _body ), id );
	public override string Id() => "modules";
	public override string Title() => SuperuserLocale.Text( "Modules" );
	public override string Icon() => "module";
	public override int Order() => 60;
	public override string Permission() => SuperuserPermissions.ModulesManage + "|" + SuperuserPermissions.ModulesView;
	public override float PopWidth() => 900f;
	public override float PopHeight() => 520f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.StyleSheet.Load( "/Code/UI/Players/SuperuserPlayers.scss" );
		body.StyleSheet.Load( "/Code/UI/Modules/SuperuserModules.scss" );
		body.AddClass( "modules" );
		var top = body.AddChild<Sandbox.UI.Panel>( "ui-nav module-modes" );
		_modes = top.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_modes.AddClass( "tabs" );
		_modes.Add( "installed", SuperuserLocale.Text( "Installed" ), "", "" );
		_registryTab = _modes.Add( "registry", SuperuserLocale.Text( "Registry" ), "", "" );
		_studioTab = _modes.Add( "studio", "Studio", "", "" );
		_modes.Add( "docs", "Docs", "", "" );
		_modes.Set( "installed", false );
		System.Action<string> switchMode = mode => Mode( mode, "" );
		_modes.Changed = switchMode;
		System.Action create = () => Mode( "studio", ":new" );
		_new = SuperuserIconButton.Plus( top, create );
		Access( SBClient.Allowed( body ) );
		var list = body.AddChild<Sandbox.UI.Panel>( "players-list modules-list" );
		_installed = list;
		var nav = list.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_total = _tabs.Add( "all", SuperuserLocale.Text( "All" ), "", "" ).AddChild( new Sandbox.UI.Label( "", "players-count" ) );
		_tabs.Add( "running", SuperuserLocale.Text( "Enabled" ), "", "" );
		_tabs.Add( "off", SuperuserLocale.Text( "Disabled" ), "", "" );
		_errors = _tabs.Add( "failed", SuperuserLocale.Text( "Errored" ), "", "" );
		_failed = _errors.AddChild( new Sandbox.UI.Label( "", "players-count modules-error-count" ) );
		_tabs.Set( "all", false );
		System.Action<string> choose = value => Ask( 0 );
		_tabs.Changed = choose;

		var bar = list.AddChild<Sandbox.UI.Panel>( "players-bar" );
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Module, author or command" ), "", SuperuserMenuQuery.MostSearch );
		_search.AddClass( "players-search" );
		System.Func<string, bool> enter = key =>
		{
			if ( key != "enter" && key != "pad_enter" ) return false;
			Ask( 0 );
			return true;
		};
		_search.Keys = enter;
		System.Action local = () => Source( "local" );
		System.Action registry = () => Source( "registry" );
		System.Action configured = () => { _hasSettings = !_hasSettings; Ask( 0 ); };
		_local = SuperuserFilterChip.Add( bar, SuperuserLocale.Text( "Local" ), "", local );
		_registryChip = SuperuserFilterChip.Add( bar, SuperuserLocale.Text( "Registry" ), "", registry );
		System.Action sBreen = () => Source( "modules" );
		System.Action external = () => Source( SuperuserAddonMark.Source );
		_sBreen = SuperuserFilterChip.Add( bar, "sBreen", "", sBreen );
		_external = SuperuserFilterChip.Add( bar, SuperuserLocale.Text( "Steam Workshop" ), SuperuserLocale.Text( SuperuserAddonMark.Explained ), external );
		_configured = SuperuserFilterChip.Add( bar, SuperuserLocale.Text( "Has Settings" ), "", configured );
		System.Action clear = Clear;
		_clear = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clear filters" ), "ghost module-link hidden", clear ) );

		var table = list.AddChild<Sandbox.UI.Panel>( "superuser-table dense modules-table" );
		var header = table.AddChild<Sandbox.UI.Panel>( "table-header" );
		Header( header, "Module", "modules-named" );
		Header( header, "Source / Author", "modules-origin" );
		Header( header, "Footprint", "modules-added" );
		Header( header, "", "modules-settings" );
		Header( header, "On", "modules-switch" );
		_rowsPanel = table.AddChild<Sandbox.UI.Panel>( "table-body superuser-scroll" );
		_empty = SuperuserEmptyState.Add( _rowsPanel, "" );
		_reset = SuperuserEmptyState.Action( _rowsPanel, SuperuserLocale.Text( "Clear filters" ), clear );
		_pager = table.AddChild( new SuperuserPager() );
		System.Action<int> turn = Ask;
		_pager.Changed = turn;
		_query.List = "modules";
		Ask( 0 );
	}

	static void Header( Sandbox.UI.Panel parent, string title, string kind )
	{
		var cell = parent.AddChild<Sandbox.UI.Panel>( "header-cell " + kind );
		if ( title != "" ) cell.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( title ), "header-title" ) );
	}

	bool Filtered() => _tabs.Value != "all" || _source != "" || _hasSettings || !string.IsNullOrWhiteSpace( _search.Text );

	void Source( string source )
	{
		_source = _source == source ? "" : source;
		Ask( 0 );
	}

	void Clear()
	{
		_tabs.Set( "all", false );
		_source = "";
		_hasSettings = false;
		_search.Text = "";
		Ask( 0 );
	}

	void Ask( int number )
	{
		_typed = _search.Text ?? "";
		_searchDue = 0f;
		_query.Search = _typed.Trim();
		_query.Key = _tabs.Value + ":" + _source + (_hasSettings ? ":settings" : "");
		_query.Page = number;
		SuperuserFilterChip.SetActive( _local, _source == "local" );
		SuperuserFilterChip.SetActive( _registryChip, _source == "registry" );
		SuperuserFilterChip.SetActive( _sBreen, _source == "modules" );
		SuperuserFilterChip.SetActive( _external, _source == SuperuserAddonMark.Source );
		SuperuserFilterChip.SetActive( _configured, _hasSettings );
		_clear.SetClass( "hidden", !Filtered() );
		_rowsPanel.ScrollOffset = Vector2.Zero;
		_shownVersion = -1;
		_stamp = -1;
	}

	void Access( bool owner )
	{
		_owner = owner;
		_registryTab.SetClass( "hidden", !owner );
		_studioTab.SetClass( "hidden", !owner );
		_new.SetClass( "hidden", !owner );
		if ( owner || _installed is null ) return;
		if ( _modes.Value != "docs" ) Mode( "installed", "" );
		if ( _studio is not null ) { _studio.Delete( true ); _studio = null; }
		if ( _registry is not null ) { _registry.Delete( true ); _registry = null; }
		if ( _detail is not null ) _detail.Suspend();
	}

	public void Mode( string mode, string id )
	{
		if ( mode != "installed" && mode != "docs" && !SBClient.Allowed( _body ) ) mode = "installed";
		if ( _drawer is not null ) Open( "" );
		_search.Blur();
		_modes.Set( mode, false );
		_installed.SetClass( "hidden", mode != "installed" );
		if ( mode == "docs" && _docs is null ) _docs = _body.AddChild( new SBDocs( null ) );
		if ( _docs is not null ) _docs.SetClass( "hidden", mode != "docs" );
		if ( mode != "registry" && _registry is not null ) _registry.Close();
		if ( mode != "studio" && _studio is not null ) { _studio.Close(); _studio.AddClass( "hidden" ); }
		if ( mode == "studio" )
		{
			if ( _studio is null ) _studio = _body.AddChild( new SBStudio() );
			_studio.Open( id );
		}
		else if ( mode == "registry" )
		{
			if ( _registry is null ) _registry = _body.AddChild( new SBRegistry() );
			_registry.Open( id );
		}
		else { _stamp = -1; _shownVersion = -1; }
	}

	public override void Shown()
	{
		_shownVersion = -1;
		_stamp = -1;
		if ( _modes.Value != "installed" ) Mode( _modes.Value, "" );
		if ( !_restore ) return;
		_restore = false;
		var saved = SuperuserUiMemory.Get( DetailMemory, "" );
		if ( saved != "" && SuperuserModulesRules.Find( SuperuserMenuSections.Data( _body ), saved ) is not null ) Open( saved );
	}

	public override void Hidden()
	{
		if ( _detail is not null ) _detail.Suspend();
		if ( _studio is not null ) _studio.Close();
		if ( _registry is not null ) _registry.Close();
	}

	public override void Update()
	{
		if ( _body is null ) return;
		var data = SuperuserMenuSections.Data( _body );
		var owner = SBClient.Allowed( _body );
		if ( _owner != owner ) Access( owner );
		if ( _modes.Value != "installed" ) return;
		if ( _drawer is null )
		{
			var text = _search.Text ?? "";
			if ( text != _typed ) { _typed = text; _searchDue = RealTime.Now + 0.15f; }
			if ( _searchDue > 0f && RealTime.Now >= _searchDue ) Ask( 0 );
			if ( !_search.HasFocus && Input.Keyboard.Down( "ctrl" ) && Input.Keyboard.Pressed( "f" ) && !SuperuserLayer.AnyOpen( SuperuserLayer.Host( _body ) ) ) _search.Focus();
		}
		if ( _shownVersion != data.Version() )
		{
			_shownVersion = data.Version();
			var manage = data.Has( SuperuserPermissions.ModulesManage );
			var settings = SuperuserMenuSections.Root( _body ).Allowed( "settings" );
			var refresh = _access != data.LogAccessVersion || _manage != manage || _canSettings != settings || _settingsVersion != data.SettingsVersion;
			_access = data.LogAccessVersion;
			_manage = manage;
			_canSettings = settings;
			if ( refresh )
			{
				IndexSettings( data );
				_body.SetClass( "modules-read-only", !manage );
				_configured.SetClass( "hidden", !settings );
				if ( !settings && _hasSettings ) { _hasSettings = false; Ask( 0 ); }
			}
			Counts( data.Modules() );
			var page = data.Page( _query );
			if ( page.State == "ok" && _query.Page >= page.Pages ) Ask( page.Pages - 1 );
			else if ( refresh || _stamp != page.Stamp ) ShowRows( page );
			if ( _detail is not null ) _detail.Pulse( data );
		}
	}

	void Counts( List<SuperuserMenuModule> modules )
	{
		if ( _count != modules.Count ) { _count = modules.Count; _total.Text = _count.ToString(); }
		var failed = 0;
		for ( int i = 0; i < modules.Count; i++ )
			if ( SuperuserModulesRules.State( modules[i] ) == "failed" ) failed++;
		if ( failed == _errorCount ) return;
		_errorCount = failed;
		_failed.Text = failed.ToString();
		_errors.SetClass( "hidden", failed == 0 );
		_errors.SetClass( "disabled", failed == 0 );
		if ( failed == 0 && _tabs.Value == "failed" ) _tabs.Set( "all", true );
	}

	// Pool no more than a page of rows. The scroll offset survives opening and closing an inspector.
	void ShowRows( SuperuserMenuPage page )
	{
		_stamp = page.Stamp;
		var loading = page.State == "pending";
		var failed = page.State == "failed";
		var count = loading || failed ? 0 : page.Items.Count;
		for ( int i = 0; i < count; i++ )
		{
			if ( i == _rows.Count ) _rows.Add( _rowsPanel.AddChild( new SuperuserModulesRow( this, i ) ) );
			_rows[i].Show( page.Items[i] as SuperuserMenuModule );
		}
		for ( int i = count; i < _rows.Count; i++ ) _rows[i].AddClass( "hidden" );
		_empty.SetClass( "hidden", count != 0 );
		_empty.Loading( loading );
		_empty.SetClass( "error", failed );
		if ( count == 0 ) _empty.Text = failed ? page.Problem : SuperuserLocale.Text( loading ? "Loading…" : Filtered() ? "No matching modules" : "No modules are installed" );
		_reset.SetClass( "hidden", count != 0 || loading || !Filtered() );
		_pager.Set( _query.Page, Math.Max( 1, page.Pages ) );
		_pager.SetClass( "hidden", page.Pages <= 1 || loading || failed );
	}

	void IndexSettings( SuperuserMenuData data )
	{
		_settingsVersion = data.SettingsVersion;
		_settings.Clear();
		if ( !_canSettings ) return;
		foreach ( var setting in data.Settings() )
			if ( setting.Module != "" && !_settings.ContainsKey( setting.Module ) ) _settings[setting.Module] = setting.Key;
	}

	public bool CanConfigure( string id )
	{
		var root = SuperuserMenuSections.Root( _body );
		if ( !root.Allowed( "settings" ) || !_settings.ContainsKey( id ) || root.Data.SettingsVersion != _settingsVersion ) return false;
		var module = SuperuserModulesRules.Find( root.Data, id );
		return module is not null && module.Running;
	}

	public void Configure( string id )
	{
		if ( CanConfigure( id ) ) SuperuserMenuSections.Go( _body, "settings", _settings[id] );
	}

	public bool CanSwitch( string id ) => SuperuserKey.IsValid( id ) && SuperuserMenuSections.Data( _body ).Has( SuperuserPermissions.ModulesManage );

	public void Switched( string id, bool on )
	{
		var data = SuperuserMenuSections.Data( _body );
		var module = SuperuserModulesRules.Find( data, id );
		if ( module is null || !CanSwitch( id ) || module.Enabled == on ) return;
		SuperuserModulesRules.Switch( _body, data, module, on );
	}

	public override void Open( string key )
	{
		if ( _body is null ) return;
		_restore = false;
		var root = SuperuserMenuSections.Root( _body );
		var data = root.Data;
		if ( key == ":studio" || key == ":new" || key == ":registry" ) { Mode( key == ":registry" ? "registry" : "studio", key == ":new" ? key : "" ); return; }
		if ( !string.IsNullOrEmpty( key ) && _modes.Value != "installed" ) Mode( "installed", "" );
		if ( (key ?? "").StartsWith( ":setting:" ) )
		{
			var setting = SuperuserModulesDetail.Setting( data.Settings(), key.Substring( 9 ) );
			if ( setting is not null && root.Allowed( "settings" ) ) root.Go( "settings", setting.Key );
			return;
		}
		var module = string.IsNullOrEmpty( key ) || key == ":list" ? null : SuperuserModulesRules.Find( data, key );
		var next = module is null ? "" : module.Id;
		if ( next == OpenModule ) return;
		if ( _drawer is not null )
		{
			_detail.Suspend();
			_drawer.Delete( module is not null );
			_drawer = null;
			_detail = null;
		}
		OpenModule = next;
		SuperuserUiMemory.Set( DetailMemory, next );
		if ( module is not null )
		{
			_search.Blur();
			_drawer = _body.AddChild<Sandbox.UI.Panel>( "players-drawer" );
			System.Action close = () => Open( "" );
			_drawer.AddChild<Sandbox.UI.Panel>( "drawer-shade" ).AddEventListener( "onclick", close );
			_detail = _drawer.AddChild( new SuperuserModulesDetail( this, module ) );
		}
		if ( root.Rail is not null ) root.Rail.LayoutEntries();
		_shownVersion = -1;
	}

	public override bool Back()
	{
		if ( _body is null ) return false;
		if ( _modes.Value == "studio" && _studio is not null && _studio.Back() ) return true;
		if ( _modes.Value == "registry" && _registry is not null && _registry.Back() ) return true;
		if ( _modes.Value != "installed" ) { Mode( "installed", "" ); return true; }
		if ( _detail is not null && _detail.Reading ) { _detail.Suspend(); return true; }
		if ( _drawer is not null ) { Open( "" ); return true; }
		if ( !Filtered() ) return false;
		Clear();
		return true;
	}
}
