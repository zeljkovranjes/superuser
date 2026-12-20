/// <summary>Host callback timings and the component census describe different workloads. Never attribute a class prefix's objects to a callback.</summary>
public sealed class SuperuserPerformanceModules
{
	SuperuserPerformanceFeed _resources = new SuperuserPerformanceFeed( SuperuserPerformanceModule.Resources, 2f );
	SuperuserPerformanceFeed _timings = new SuperuserPerformanceFeed( SuperuserPerformanceModule.Timings, 2f );
	SuperuserTable _modules;
	SuperuserTable _groups;
	Sandbox.UI.Label _scope;
	Sandbox.UI.Label _census;
	Sandbox.UI.Panel _costBlock;
	Sandbox.UI.Panel _groupBlock;
	Sandbox.UI.Panel _empty;
	SuperuserStatusMark _message;
	List<SuperuserTableRow> _rows = new List<SuperuserTableRow>();
	List<SuperuserTableRow> _addons = new List<SuperuserTableRow>();
	Dictionary<string, JsonObject> _measured = new Dictionary<string, JsonObject>();
	Dictionary<string, string> _settings = new Dictionary<string, string>();
	int _settingsVersion = -1;
	int _count = -1;
	string _search;
	double _budget;
	bool _stale;

	public void Build( Sandbox.UI.Panel body, System.Action clear )
	{
		_costBlock = body.AddChild<Sandbox.UI.Panel>( "perf-cost-block" );
		var heading = SectionHeader.Add( _costBlock, SuperuserLocale.Text( "Module callbacks" ) );
		_scope = SuperuserText.Clip( heading.AddChild( new Sandbox.UI.Label( "", "perf-note" ) ) );
		_modules = _costBlock.AddChild( new SuperuserTable() );
		_modules.AddClass( "dense perf-costs" );
		_modules.AddColumn( SuperuserLocale.Text( "Module" ), 0f, true, false );
		System.Action<SuperuserTableRowView> state = view => BuildStateCell( view );
		_modules.AddCustomColumn( SuperuserLocale.Text( "Status" ), 90f, state );
		_modules.AddColumn( "Avg ms", 86f, true, true );
		System.Action<SuperuserTableRowView> budget = view => BuildBudgetCell( view );
		_modules.AddCustomColumn( SuperuserLocale.Text( "Tick budget" ), 126f, budget );
		_modules.AddColumn( "Peak ms", 86f, true, true );
		_modules.AddColumn( SuperuserLocale.Text( "Calls" ), 76f, true, true );
		System.Action<SuperuserTableRowView> settings = view => BuildSettingsCell( view );
		_modules.AddCustomColumn( "", 86f, settings );
		for ( int i = 2; i < 6; i++ ) _modules.SetQuiet( i );
		_modules.SortBy( 2, true );
		_groupBlock = body.AddChild<Sandbox.UI.Panel>( "perf-cost-block perf-groups" );
		var groups = SectionHeader.Add( _groupBlock, SuperuserLocale.Text( "Addon footprints" ) );
		_census = SuperuserText.Clip( groups.AddChild( new Sandbox.UI.Label( "", "perf-note" ) ) );
		_groups = _groupBlock.AddChild( new SuperuserTable() );
		_groups.AddClass( "dense" );
		_groups.AddColumn( SuperuserLocale.Text( "Class prefix" ), 0f, true, false );
		_groups.AddColumn( SuperuserLocale.Text( "Components" ), 128f, true, true );
		_groups.AddColumn( SuperuserLocale.Text( "Objects" ), 98f, true, true );
		_groups.AddColumn( SuperuserLocale.Text( "Awake" ), 86f, true, true );
		for ( int i = 1; i < 4; i++ ) _groups.SetQuiet( i );
		_groupBlock.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Top 20 class prefixes. Objects can overlap; component counts do not measure CPU time." ), "perf-note" ) );
		_empty = body.AddChild<Sandbox.UI.Panel>( "perf-cost-empty hidden" );
		_message = EmptyState.Add( _empty, "" );
		EmptyState.Action( _empty, SuperuserLocale.Text( "Clear search" ), clear );
	}

	static void BuildStateCell( SuperuserTableRowView view )
	{
		var cell = new Sandbox.UI.Panel();
		var badge = StatusBadge.Add( cell, "", "" );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is not null ) badge.Set( row.CellAt( 1 ), row.ToneAt( 1 ) );
		};
		view.AddCustomCell( cell, bind );
	}

	void BuildBudgetCell( SuperuserTableRowView view )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "perf-budget" );
		var bar = cell.AddChild<Sandbox.UI.Panel>( "perf-track" );
		var fill = bar.AddChild<Sandbox.UI.Panel>( "perf-fill" );
		var label = cell.AddChild( new Sandbox.UI.Label( "" ) );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) return;
			label.Text = row.CellAt( 3 );
			var value = Percent( row.Key );
			bar.SetClass( "hidden", value < 0 );
			fill.Style.Width = Sandbox.UI.Length.Percent( (float)Math.Clamp( value, 0.0, 100.0 ) );
			fill.SetClass( "warn", value >= 60 );
			fill.SetClass( "error", value > 85 );
		};
		view.AddCustomCell( cell, bind );
	}

	void BuildSettingsCell( SuperuserTableRowView view )
	{
		System.Action open = () =>
		{
			var root = SuperuserMenuSections.Root( view );
			if ( root is null || !root.Allowed( "settings" ) || !_settings.ContainsKey( view.Key ) ) return;
			var data = root.Data;
			var key = _settings[view.Key];
			if ( data.Has( SuperuserPerformanceModule.View ) && SuperuserPerformanceFeed.Running( data, view.Key )
				&& SuperuserModulesDetail.Setting( data.Settings(), key ) is not null ) root.Go( "settings", key );
		};
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "perf-settings-cell" );
		var button = cell.AddChild( new SuperuserButton( SuperuserLocale.Text( "Settings" ), "ghost perf-link", open ) );
		System.Action<SuperuserTableRow> bind = row => button.SetClass( "hidden", row is null || row.CellAt( 6 ) == "" );
		view.AddCustomCell( cell, bind );
	}

	public void Reset()
	{
		_settingsVersion = -1;
		_timings.Reset( "" );
		_resources.Reset( "" );
		_measured.Clear();
		_stale = true;
	}

	public void Update( SuperuserMenuData data, string search, JsonObject stats, bool visible )
	{
		if ( _resources.Update( data ) ) _stale = true;
		if ( visible && _timings.Update( data ) ) _stale = true;
		if ( !visible ) return;
		var budget = stats is null || stats["budgetMs"] is null ? 0.0 : stats["budgetMs"].GetValue<double>();
		var modules = data.Modules();
		var settings = _settingsVersion != data.SettingsVersion || _count != modules.Count;
		if ( !_stale && !settings && _search == search && _budget == budget ) return;
		_stale = false;
		_budget = budget;
		if ( settings )
		{
			_count = modules.Count;
			_settingsVersion = data.SettingsVersion;
			IndexSettings( data );
		}
		if ( _search != search )
		{
			_search = search;
			_modules.Pager.Set( 0, _modules.Pager.Count );
			_groups.Pager.Set( 0, _groups.Pager.Count );
		}
		var needle = search.ToLowerInvariant();
		ShowModules( modules, needle );
		ShowGroups( _resources.First, needle );
		var empty = _rows.Count == 0 && _addons.Count == 0 && needle != "";
		_costBlock.SetClass( "hidden", empty || _rows.Count == 0 && _addons.Count != 0 );
		_groupBlock.SetClass( "hidden", empty || _addons.Count == 0 && _resources.First is not null );
		_empty.SetClass( "hidden", !empty );
		if ( empty ) _message.Text = _resources.First is not null ? SuperuserLocale.Text( "No matching modules or addon groups" )
			: SuperuserLocale.Text( "No matching modules" ) + "  /  " + (_resources.Problem != "" ? _resources.Problem : SuperuserLocale.Text( "Scanning addons…" ));
	}

	void IndexSettings( SuperuserMenuData data )
	{
		_settings.Clear();
		if ( !SuperuserMenuSections.Root( _modules ).Allowed( "settings" ) ) return;
		foreach ( var setting in data.Settings() )
		{
			var id = setting.Section;
			if ( id == "settings" )
			{
				var dot = setting.Key.IndexOf( '.' );
				if ( dot < 1 ) continue;
				id = setting.Key.Substring( 0, dot );
			}
			if ( !_settings.ContainsKey( id ) ) _settings[id] = setting.Key;
		}
	}

	double Percent( string id ) => _budget > 0 && _measured.ContainsKey( id ) ? 100.0 * _measured[id]["avg"].GetValue<double>() / _budget : -1.0;

	void ShowModules( List<SuperuserMenuModule> modules, string needle )
	{
		_measured.Clear();
		var timings = _timings.First;
		if ( timings is not null )
		{
			foreach ( var item in timings["modules"] as JsonArray )
				if ( item["calls"].GetValue<int>() > 0 ) _measured[item["id"].ToString()] = item as JsonObject;
		}
		_scope.Text = timings is null ? _timings.Problem : _measured.Count == 0 ? SuperuserLocale.Text( "Waiting for callbacks" )
			: SuperuserLocale.Text( "Wall time per host callback" ) + "  /  " + timings["seconds"] + " s";
		_rows.Clear();
		foreach ( var module in modules )
		{
			var id = module.Id;
			var title = module.Title != "" ? module.Title : id;
			if ( needle != "" && !title.ToLowerInvariant().Contains( needle ) && !id.Contains( needle ) ) continue;
			var row = new SuperuserTableRow();
			row.Key = id;
			row.Cells.Add( title );
			row.Cells.Add( module.Running ? SuperuserLocale.Text( "Running" ) : module.Problem != "" ? SuperuserLocale.Text( "Failed" ) : SuperuserLocale.Text( "Off" ) );
			row.Tones.Add( "" );
			row.Tones.Add( SuperuserModulesRules.Tone( module ) );
			var measured = module.Running && _measured.ContainsKey( id );
			var reading = measured ? _measured[id] : null;
			var percent = measured ? Percent( id ) : -1.0;
			row.Cells.Add( measured ? Ms( reading["avg"].GetValue<double>() ) : "—" );
			row.Cells.Add( percent < 0 ? "—" : percent < 0.1 && percent > 0 ? "<0.1%" : percent.ToString( "0.0" ) + "%" );
			row.Cells.Add( measured ? Ms( reading["peak"].GetValue<double>() ) : "—" );
			row.Cells.Add( measured ? reading["calls"].ToString() : "—" );
			row.Cells.Add( module.Running && _settings.ContainsKey( id ) ? _settings[id] : "" );
			for ( int i = 0; i < 6; i++ )
				row.SortKeys.Add( i < 2 ? row.Cells[i] : !measured ? "" : i == 2 || i == 4 ? reading[i == 2 ? "avg" : "peak"].GetValue<double>().ToString( "0000000.000000" ) : row.Cells[i].PadLeft( 12, '0' ) );
			_rows.Add( row );
		}
		_modules.SetRows( _rows );
	}

	static string Ms( double value ) => value < 0.001 && value > 0 ? "<0.001" : value.ToString( "0.000" );

	void ShowGroups( JsonObject result, string needle )
	{
		_addons.Clear();
		_groups.Empty = result is not null ? SuperuserLocale.Text( "No matching addon groups" )
			: _resources.Problem != "" ? _resources.Problem : SuperuserLocale.Text( "Scanning addons…" );
		_census.Text = "";
		if ( result is not null )
		{
			_census.Text = "Props  " + result["props"] + "    Ragdolls  " + result["ragdolls"] + "    Vehicles  " + result["vehicles"]
				+ "    Players  " + result["players"] + "    Components  " + result["components"] + (result["partial"].GetValue<bool>() ? " (partial)" : "");
			foreach ( var item in result["groups"] as JsonArray )
			{
				var key = item["group"].ToString();
				if ( needle != "" && !key.ToLowerInvariant().Contains( needle ) ) continue;
				var row = new SuperuserTableRow();
				row.Key = key;
				row.Cells.Add( key );
				row.Cells.Add( item["components"].ToString() );
				row.Cells.Add( item["objects"].ToString() );
				row.Cells.Add( item["awake"].ToString() );
				row.SortKeys.Add( key );
				for ( int i = 1; i < 4; i++ ) row.SortKeys.Add( row.Cells[i].PadLeft( 10, '0' ) );
				_addons.Add( row );
			}
		}
		_groups.SetRows( _addons );
	}

	public bool Ready => _resources.First is not null;

	public void Report( JsonObject report )
	{
		report["resources"] = JsonNode.Parse( _resources.First.ToJsonString() );
		if ( _timings.First is not null ) report["hostCallbackTimingsMs"] = JsonNode.Parse( _timings.First.ToJsonString() );
	}
}
