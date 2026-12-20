/// <summary>The visible view drives the shared host feeds. The pinned HUD keeps its own refresh cadence.</summary>
public sealed class SuperuserPerformanceSection : SuperuserMenuSection
{
	public const string Styles = "/Modules/Performance/UI/SuperuserPerformance.scss";
	Sandbox.UI.Panel _body;
	SuperuserMenuData _data;
	SuperuserSegmented _tabs;
	SuperuserSegmented _views;
	Sandbox.UI.Panel _main;
	Sandbox.UI.Panel _entities;
	Sandbox.UI.Panel _diagnostics;
	Sandbox.UI.Panel _modules;
	SuperuserTextField _search;
	SuperuserButton _live;
	SuperuserButton _pin;
	SuperuserButton _export;
	SuperuserIconButton _settings;
	SuperuserWindow _overlay;
	SuperuserPerformanceFeed _stats = new SuperuserPerformanceFeed( SuperuserPerformanceModule.Stats, 0.95f );
	SuperuserPerformanceOverview _overview = new SuperuserPerformanceOverview();
	SuperuserPerformanceActivity _activity = new SuperuserPerformanceActivity();
	SuperuserPerformanceProps _props = new SuperuserPerformanceProps();
	SuperuserPerformanceModules _costs = new SuperuserPerformanceModules();
	float _next;
	float _exportUntil;
	int _version = -1;
	int _access = -1;
	bool _owners;
	bool _paused;
	bool _viewChanged;
	string _typed = "";
	string _query = "";
	float _searchDue;

	public override string Id() => "performance";
	public override string Title() => SuperuserLocale.Text( "Performance" );
	public override string Icon() => "timer";
	public override int Order() => 46;
	public override string Permission() => SuperuserPerformanceModule.View;
	public override string Module() => "performance";
	public override float PopWidth() => 850f;
	public override float PopHeight() => 620f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.AddClass( "server-performance" );
		body.StyleSheet.Load( Styles );
		var header = body.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = header.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Add( "overview", SuperuserLocale.Text( "Overview" ), "", "" );
		_tabs.Add( "entities", SuperuserLocale.Text( "Entities & Owners" ), "", "" );
		_tabs.Set( "overview", false );
		System.Action<string> change = value => Choose();
		_tabs.Changed = change;
		System.Action pause = () => Pause( !_paused );
		_live = FilterChip.Add( header, "LIVE", "", pause );
		_live.AddClass( "perf-live" );
		System.Action pin = Pin;
		_pin = FilterChip.Add( header, SuperuserLocale.Text( "Overlay" ), "", pin );
		_pin.AddClass( "perf-pin" );
		System.Action export = Export;
		_export = header.AddChild( new SuperuserButton( SuperuserLocale.Text( "Export" ), "ghost", export ) );
		System.Action settings = () =>
		{
			if ( Allowed() && SuperuserMenuSections.Root( _body ).Allowed( "modules" ) )
				SuperuserMenuSections.Go( _body, "modules", "performance" );
		};
		_settings = header.AddChild( new SuperuserIconButton( "settings", "", "", settings ) );
		_main = body.AddChild<Sandbox.UI.Panel>( "perf-page perf-overview superuser-scroll" );
		_main.CanDragScroll = false;
		System.Action viewAll = () =>
		{
			_search.Text = "";
			_views.Set( _overview.ShowingPlayers ? "players" : "modules", false );
			_tabs.Set( "entities", true );
		};
		_overview.Build( _main, viewAll );
		_activity.Build( _main );
		_entities = body.AddChild<Sandbox.UI.Panel>( "perf-page hidden" );
		var bar = _entities.AddChild<Sandbox.UI.Panel>( "perf-tools perf-filter" );
		_search = SearchInput.Plain( bar, SuperuserLocale.Text( "Player, model, class or addon" ), "", SuperuserMenuQuery.MostSearch );
		_views = bar.AddChild( new SuperuserSegmented() );
		_views.Add( "players", SuperuserLocale.Text( "By Player" ), "", "" );
		_views.Add( "models", SuperuserLocale.Text( "By Model / Class" ), "", "" );
		_views.Add( "modules", SuperuserLocale.Text( "Addons / Modules" ), "", "" );
		_views.Set( "players", false );
		_views.Changed = change;
		_diagnostics = _entities.AddChild<Sandbox.UI.Panel>( "perf-page" );
		_props.Build( _diagnostics );
		_modules = _entities.AddChild<Sandbox.UI.Panel>( "perf-page hidden" );
		System.Action clear = () => { _search.Text = ""; };
		_costs.Build( _modules, clear );
	}

	bool Allowed() => _data is not null && _data.Has( Permission() ) && SuperuserPerformanceFeed.Running( _data, Module() );

	void Choose()
	{
		var overview = _tabs.Value == "overview";
		var modules = _views.Value == "modules";
		_main.SetClass( "hidden", !overview );
		_entities.SetClass( "hidden", overview );
		_diagnostics.SetClass( "hidden", modules );
		_modules.SetClass( "hidden", !modules );
		_props.Hidden();
		_typed = _search.Text ?? "";
		_query = _typed.Trim();
		if ( !overview && !modules )
		{
			_props.Shown();
			_props.Select( _views.Value == "models", _query );
		}
		_viewChanged = true;
		Pause( false );
	}

	void Pause( bool paused )
	{
		_paused = paused;
		_live.Text = paused ? SuperuserLocale.Text( "Paused" ) : "LIVE";
		_live.SetClass( "paused", paused );
		_overview.Paused( paused );
		_next = 0f;
	}

	public override void Shown()
	{
		_data = SuperuserMenuSections.Data( _body );
		_version = -1;
		_stats.Reset( "" );
		Choose();
	}

	public override void Hidden()
	{
		_props.Hidden();
		if ( _exportUntil > 0f ) EndExport( "Export cancelled: Performance closed.", false );
	}

	public override bool Back()
	{
		if ( _tabs.Value == "overview" || string.IsNullOrEmpty( _search.Text ) ) return false;
		_search.Text = "";
		return true;
	}

	public override void Update()
	{
		var now = RealTime.Now;
		var overview = _tabs.Value == "overview";
		var modules = !overview && _views.Value == "modules";
		var props = !overview && !modules;
		if ( _version != _data.Version() )
		{
			_version = _data.Version();
			if ( !Allowed() )
			{
				Hidden();
				_body.SetClass( "perf-denied", true );
				return;
			}
			_body.SetClass( "perf-denied", false );
			_settings.SetClass( "hidden", !SuperuserMenuSections.Root( _body ).Allowed( "modules" ) );
			var owners = _data.Has( "propprotection.owner" ) && SuperuserPerformanceFeed.Running( _data, "propprotection" );
			if ( _access != _data.LogAccessVersion || owners != _owners )
			{
				_access = _data.LogAccessVersion;
				_owners = owners;
				_overview.Access( owners );
				_activity.Reset();
				_costs.Reset();
				Pause( false );
				_viewChanged = true;
			}
			_props.CleanupAccess( owners && _data.Has( "propprotection.clean" ) );
			_activity.PurgeAccess( _data.Has( SuperuserPerformanceModule.Purge ) );
		}
		if ( _body.HasClass( "perf-denied" ) ) return;
		if ( !overview )
		{
			var typed = _search.Text ?? "";
			if ( _typed != typed )
			{
				_typed = typed;
				_searchDue = typed == "" ? now : now + 0.16f;
			}
			if ( _searchDue > 0f && now >= _searchDue )
			{
				_searchDue = 0f;
				_query = _typed.Trim();
				if ( props ) _props.Select( _views.Value == "models", _query );
				Pause( false );
			}
		}
		if ( props ) _props.Update( _paused );
		if ( now < _next ) return;
		_next = now + 0.25f;
		FilterChip.SetActive( _pin, _overlay is not null && _overlay.IsValid() && !_overlay.IsMinimised );
		if ( _paused ) return;
		var exporting = _exportUntil > 0f;
		var models = props && _views.Value == "models";
		if ( !props || models || exporting )
		{
			var changed = _stats.Update( _data );
			if ( changed || _viewChanged )
			{
				if ( overview ) _overview.Show( _stats );
				if ( models ) _props.ShowClasses( _stats.First );
			}
		}
		if ( overview || exporting )
		{
			_overview.Update( _data, _owners );
			if ( _activity.Open || exporting ) _activity.Timeline( _data, _owners, _stats.First );
		}
		if ( modules || exporting ) _costs.Update( _data, _query, _stats.First, modules );
		_viewChanged = false;
		if ( exporting ) Save( _owners );
	}

	void Pin()
	{
		if ( !Allowed() ) return;
		if ( _overlay is not null && _overlay.IsValid() )
		{
			if ( _overlay.IsMinimised )
			{
				_overlay.ToggleMinimised();
				_overlay.SetPinned( true );
			}
			else _overlay.Delete( true );
		}
		else
		{
			_overlay = new SuperuserWindow( "Performance", "superuser/windows/perf-overlay.json", 300, 104, 320, 114, false );
			System.Action close = () => { _overlay.Delete( true ); };
			_overlay.AddClose( close );
			_overlay.Body.AddChild( new SuperuserPerformanceOverlay( _overlay, _data ) );
			SuperuserMenuSections.Adopt( _body, _overlay );
			_overlay.SetPinned( true );
		}
		_next = 0f;
	}

	void Export()
	{
		if ( !Allowed() || _exportUntil > 0f ) return;
		Pause( false );
		_exportUntil = RealTime.Now + 12f;
		_export.Text = SuperuserLocale.Text( "Saving…" );
		_export.SetEnabled( false, "" );
		_live.SetEnabled( false, "" );
	}

	void Save( bool owners )
	{
		if ( !_data.Has( SuperuserPerformanceModule.View ) ) { EndExport( "Performance access was revoked.", false ); return; }
		if ( _stats.First is null || !_overview.Ready( owners ) || !_activity.Ready( owners ) || !_costs.Ready )
		{
			if ( RealTime.Now > _exportUntil ) EndExport( "The host did not return all diagnostics in time.", false );
			return;
		}
		var report = new JsonObject();
		report["server"] = JsonValue.Create( _data.Server().Name );
		report["map"] = JsonValue.Create( _data.Server().Map );
		report["host"] = JsonNode.Parse( _stats.First.ToJsonString() );
		report["notes"] = JsonValue.Create( "UTC seconds. History newest first: [average FPS, worst frame ms, peak awake]. Loss counts unreliable round trips without a response in one sample. Component prefixes estimate footprint, not CPU or memory." );
		_overview.Report( report, owners );
		_activity.Report( report, owners );
		_costs.Report( report );
		if ( owners ) report["viewedPropPages"] = _props.Report();
		var path = "superuser/performance/" + DateTime.UtcNow.ToString( "yyyyMMdd-HHmmss-fff" ) + ".json";
		try
		{
			FileSystem.Data.CreateDirectory( "superuser/performance" );
			FileSystem.Data.WriteAllText( path, report.ToJsonString() );
			EndExport( "Saved to data/" + path, true );
		}
		catch ( Exception e ) { EndExport( "Couldn't save report: " + e.Message, false ); }
	}

	void EndExport( string text, bool ok )
	{
		_exportUntil = 0f;
		_export.Text = SuperuserLocale.Text( "Export" );
		_export.SetEnabled( true, "" );
		_live.SetEnabled( true, "" );
		SuperuserToasts.Show( _body, text, ok ? "ok" : "error", "", null );
	}
}
