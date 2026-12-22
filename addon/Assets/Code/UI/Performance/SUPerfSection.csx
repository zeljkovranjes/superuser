public sealed class SUPerfSection : SuperuserMenuSection
{
	public override string Id() => "performance";
	public override string Title() => SuperuserLocale.Text( "Performance" );
	public override string Icon() => "timer";
	public override int Order() => 52;
	public override string Permission() => SuperuserPermissions.PerformanceView;
	public override float PopWidth() => 1000f;
	public override float PopHeight() => 660f;
	public SuperuserHost Host;
	public Sandbox.UI.Panel Body;
	public SuperuserMenuData Data;
	public JsonObject Snapshot;
	SuperuserChip _health;
	Sandbox.UI.Label _map;
	Sandbox.UI.Label _notice;
	Sandbox.UI.Label _legend;
	Sandbox.UI.Label _budget;
	Sandbox.UI.Label _custom;
	Sandbox.UI.Label[] _values = new Sandbox.UI.Label[5];
	Sandbox.UI.Label[] _details = new Sandbox.UI.Label[5];
	Sandbox.UI.Panel _meter;
	Sandbox.UI.Panel _canvas;
	Sandbox.UI.Panel _stack;
	Sandbox.UI.Panel _physics;
	Sandbox.UI.Panel _used;
	Sandbox.UI.Panel _inspector;
	SuperuserButton _pause;
	SuperuserButton _hud;
	SuperuserButton _emergency;
	SuperuserButton _export;
	SuperuserSegmented _tabs;
	SuperuserSegmented _seconds;
	SUPerfChart _chart;
	SUPerfTables _tables;
	JsonObject _selected;
	int _revision = -1;
	string _tab = "overview";
	int _window = 60;
	bool _paused;
	bool _pinned;

	public static double Number( JsonNode row, string field ) => row is null || row[field] is null ? -1 : row[field].GetValue<double>();
	public static string Value( JsonNode row, string field ) => row is null || row[field] is null ? "—" : Number( row, field ).ToString( field.EndsWith( "Ms" ) || field == "ms" ? "F2" : field == "ticks" ? "F1" : "F0" );
	public static string Gauges( JsonObject snapshot, bool chart )
	{
		var text = "";
		foreach ( var item in snapshot["custom"] as JsonArray )
		{
			var values = item["values"] as JsonArray;
			if ( values.Count == 0 ) continue;
			if ( text != "" ) text += chart ? "     " : "\n";
			text += item["name"].ToString() + "  " + Math.Round( values[values.Count - 1].GetValue<double>(), 2 );
		}
		return text;
	}

	public override void Build( Sandbox.UI.Panel body )
	{
		Body = body;
		body.StyleSheet.Load( "/Code/UI/Performance/SUPerf.scss" );
		body.AddClass( "perf-page" );
		var header = body.AddChild<Sandbox.UI.Panel>( "perf-head" );
		_health = StatusBadge.Add( header, "Sampling", "pending" );
		_map = SuperuserText.Clip( header.AddChild( new Sandbox.UI.Label( "", "perf-map" ) ) );
		System.Action pause = Pause;
		_pause = header.AddChild( new SuperuserButton( "Pause", "ghost", pause ) );
		_seconds = header.AddChild( new SuperuserSegmented() );
		_seconds.Add( "60", "1m", "", "Last minute" );
		_seconds.Add( "300", "5m", "", "Last five minutes" );
		_seconds.Add( "900", "15m", "", "Last fifteen minutes" );
		_seconds.Set( "60", false );
		System.Action<string> window = key => { _window = key == "900" ? 900 : key == "300" ? 300 : 60; _pinned = false; Watch(); };
		_seconds.Changed = window;
		System.Action hud = ToggleHud;
		_hud = header.AddChild( new SuperuserButton( "HUD Overlay", "secondary", hud ) );
		System.Action export = Export;
		_export = header.AddChild( new SuperuserButton( "Export", "secondary", export ) );
		System.Action emergency = Emergency;
		_emergency = header.AddChild( new SuperuserButton( "Emergency", "ghost", emergency ) );
		_emergency.AddClass( "perf-hidden" );
		var cards = body.AddChild( new MetricStrip() );
		var names = new string[] { "Tickrate", "Frame time", "Physics", "Entities", "Client" };
		for ( int i = 0; i < 5; i++ )
		{
			_values[i] = new Sandbox.UI.Label( "—" );
			var cell = cards.AddMetric( names[i], _values[i] );
			_details[i] = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "", "perf-sub" ) ) );
			if ( i == 1 ) _meter = cell.AddChild<Sandbox.UI.Panel>( "perf-meter" );
		}
		var nav = body.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Add( "overview", "Overview & Timeline", "", "" );
		_tabs.Add( "modules", "Addons & Components", "", "" );
		_tabs.Add( "entities", "Entities & Players", "", "" );
		_tabs.Add( "physics", "Physics & Clusters", "", "" );
		_tabs.Add( "network", "Network & Memory", "", "" );
		_tabs.Set( _tab, false );
		System.Action<string> choose = Choose;
		_tabs.Changed = choose;
		_canvas = body.AddChild<Sandbox.UI.Panel>( "perf-canvas" );
		_notice = SuperuserText.Clip( body.AddChild( new Sandbox.UI.Label( "Waiting for the first host sample…", "perf-notice" ) ) );
		Content();
	}

	public void Choose( string tab )
	{
		if ( _tab == tab ) return;
		_tab = tab;
		_tabs.Set( tab, false );
		Snapshot = null;
		Content();
		Watch();
	}
	public override void Open( string key )
	{
		if ( key == "modules" || key == "entities" || key == "physics" || key == "network" || key == "overview" ) Choose( key );
	}
	void Content()
	{
		_canvas.DeleteChildren( true );
		_chart = null;
		_tables = null;
		if ( _tab != "overview" ) { _tables = new SUPerfTables( this, _canvas, _tab ); return; }
		var left = _canvas.AddChild<Sandbox.UI.Panel>( "perf-main-column" );
		_legend = left.AddChild( new Sandbox.UI.Label( "Frame   /   sBreen   /   Tick budget", "perf-legend" ) );
		_chart = left.AddChild( new SUPerfChart() );
		System.Action<JsonObject> inspect = spike => { _pinned = true; Inspect( spike ); };
		_chart.Inspect = inspect;
		_custom = left.AddChild( new Sandbox.UI.Label( "", "perf-custom" ) );
		_budget = left.AddChild( new Sandbox.UI.Label( "", "perf-budget" ) );
		var bar = left.AddChild<Sandbox.UI.Panel>( "perf-track" );
		_used = bar.AddChild<Sandbox.UI.Panel>( "perf-used" );
		_stack = _used.AddChild<Sandbox.UI.Panel>( "perf-script" );
		_physics = _used.AddChild<Sandbox.UI.Panel>( "perf-physics" );
		_inspector = _canvas.AddChild<Sandbox.UI.Panel>( "perf-inspector superuser-scroll" );
		Inspect( _selected );
	}

	public override void Shown()
	{
		Data = SuperuserMenuSections.Data( Body );
		Host = SuperuserHost.Find( Game.ActiveScene );
		if ( !Host.IsValid() ) return;
		Watch();
	}
	public override void Hidden()
	{
		if ( !Host.IsValid() ) return;
		Host.PerfClient.Panel = false;
		Host.PerfClient.Sync( Host );
	}
	void Watch()
	{
		if ( !Host.IsValid() ) return;
		_paused = false;
		_pause.Text = "Pause";
		var client = Host.PerfClient;
		client.Tab = _tab;
		client.Seconds = _window;
		client.Panel = true;
		client.Sync( Host );
		_revision = -1;
	}
	void Pause()
	{
		_paused = !_paused;
		_pause.Text = _paused ? "Resume" : "Pause";
		if ( !_paused ) Watch();
	}
	public void ToggleHud()
	{
		if ( !Host.IsValid() ) return;
		var client = Host.PerfClient;
		client.Hud = !client.Hud;
		if ( client.Hud )
		{
			var root = SuperuserMenuSections.Root( Body );
			root.AddChild( new SUPerfHud { Menu = root, Host = Host } );
		}
		_hud.Text = client.Hud ? "Hide HUD" : "HUD Overlay";
		client.Sync( Host );
	}

	public override void Update()
	{
		if ( !Host.IsValid() ) { Shown(); return; }
		var client = Host.PerfClient;
		if ( client.Prompt is not null ) { Confirm( client.Prompt ); client.Prompt = null; }
		if ( _tables is not null ) _tables.Filter();
		if ( _paused ) return;
		if ( _revision == client.Revision || client.Snapshot is null || client.Snapshot["tab"].ToString() != _tab ) return;
		_revision = client.Revision;
		Snapshot = client.Snapshot;
		var row = Snapshot["now"];
		var summary = Snapshot["summary"][0];
		var health = summary["health"].ToString();
		_health.Set( SuperuserLocale.Text( health ), health == "Healthy" ? "ok" : health == "Critical" ? "error" : "warn" );
		var minutes = (int)(Number( Snapshot, "uptime" ) / 60);
		var map = summary["name"].ToString();
		_map.Text = (string.IsNullOrWhiteSpace( map ) ? "Server" : map) + $"  ·  {minutes / 60}h {minutes % 60}m";
		_map.Tooltip = _map.Text;
		_export.SetClass( "perf-hidden", !Data.Has( SuperuserPermissions.PerformanceExport ) );
		_emergency.SetClass( "perf-hidden", !Data.Has( SuperuserPermissions.PerformanceEmergency ) || !Snapshot["owned"].GetValue<bool>() );
		var budget = Number( summary, "budgetMs" );
		var avg = Number( row, "frameMs" );
		var script = Number( row, "scriptMs" );
		var delta = Math.Round( Number( row, "ticks" ) - Number( row, "target" ), 1 );
		_values[0].Text = Value( row, "ticks" ) + " / " + Value( row, "target" );
		_details[0].Text = (delta > 0 ? "+" : "") + delta + " ticks/s";
		_values[1].Text = Value( row, "frameMs" ) + " ms";
		_details[1].Text = "Peak " + Value( row, "peakMs" ) + " ms";
		var percent = budget <= 0 ? 0f : (float)Math.Min( 100, avg * 100 / budget );
		_meter.Style.Width = Sandbox.UI.Length.Percent( percent );
		_values[2].Text = Value( row, "stepMs" ) + " ms";
		_details[2].Text = row["awake"] + " / " + row["bodies"] + " awake";
		_values[3].Text = Value( row, "entities" );
		_details[3].Text = row["props"] + " P  " + Value( row, "npcs" ) + " NPC  ~" + row["ragdolls"] + " R";
		_details[3].Tooltip = "P: props · NPC: tracked NPCs · R: estimated ragdolls (ModelPhysics)";
		_values[4].Text = client.Local is null ? "— FPS" : Math.Round( client.Local.At( 0, 1 ) ) + " FPS";
		_details[4].Text = client.Local is null ? "—" : Math.Round( client.Local.At( 0, 2 ) ) + " ms ping";
		var note = summary["limited"].GetValue<bool>() ? "Scan or display limit reached · " : "";
		_notice.Text = SuperuserLocale.Text( note ) + SuperuserLocale.Text( _tab == "network" ? "Superuser requests only · Jitter is ping change · Loss estimated · Heap and GC unavailable" :
			_tab == "modules" ? "Selected window · Peak is slowest call · C# times and allocations unavailable" :
			_tab == "physics" ? "128-unit cells · Deep pairs sampled over 2 units · Contact counts unavailable" :
			_tab == "entities" ? "Cost estimate: share of awake bodies · Ragdolls estimated from ModelPhysics" : "Busy scene time excludes sleep · Pins show the worst spike per second" );
		_notice.Tooltip = _notice.Text + "\n" + summary["unavailable"] + "\n" + SuperuserLocale.Text( "Frame interval" ) + " " + Value( row, "intervalMs" ) + " ms";
		if ( _tables is not null ) { _tables.Refresh(); return; }
		var physics = Math.Max( 0, Number( row, "physicsMs" ) );
		_legend.Text = (_window / 60) + "m   " + SuperuserLocale.Text( "Average" ) + "  " + Value( summary, "avgMs" ) + "     " + SuperuserLocale.Text( "Peak" ) + "  " + Value( summary, "peakMs" ) + "     P99  " + Value( summary, "p99Ms" ) + " ms";
		_chart.Selected = Number( _selected, "at" );
		_chart.Plot( Snapshot );
		_custom.Text = Gauges( Snapshot, true );
		_custom.SetClass( "perf-hidden", _custom.Text == "" );
		_budget.Text = SuperuserLocale.Text( "Physics" ) + " " + Value( row, "physicsMs" ) + "   sBreen " + Value( row, "scriptMs" ) + "   " + SuperuserLocale.Text( "Game code" ) + " " + Math.Max( 0, avg - script - physics ).ToString( "F2" ) + "   " + SuperuserLocale.Text( "Free" ) + " " + (budget > 0 ? Math.Max( 0, budget - avg ).ToString( "F2" ) : "—") + " ms";
		_budget.Tooltip = SuperuserLocale.Text( "Tick budget" ) + " " + Value( summary, "budgetMs" ) + " ms · " + SuperuserLocale.Text( "Variable updates" ) + " " + Value( row, "sceneMs" ) + " ms";
		_used.Style.Width = Sandbox.UI.Length.Percent( percent );
		_stack.Style.Width = Sandbox.UI.Length.Percent( avg > 0 ? (float)Math.Min( 100, script * 100 / avg ) : 0f );
		_physics.Style.Width = Sandbox.UI.Length.Percent( avg > 0 ? (float)Math.Min( 100, physics * 100 / avg ) : 0f );
		var spikes = Snapshot["spikes"] as JsonArray;
		if ( !_pinned && spikes.Count > 0 && Number( _selected, "at" ) != Number( spikes[0], "at" ) ) Inspect( spikes[0] as JsonObject );
		if ( !_pinned && spikes.Count == 0 && _selected is not null ) Inspect( null );
	}

	void Inspect( JsonObject spike )
	{
		_selected = spike;
		_inspector.DeleteChildren( true );
		SectionHeader.Add( _inspector, "Spike inspector" );
		if ( spike is null ) { _inspector.AddChild( new Sandbox.UI.Label( "Select a red timeline pin to inspect a captured frame.", "perf-copy" ) ); return; }
		_inspector.AddChild( new Sandbox.UI.Label( Value( spike, "ms" ) + " ms", "perf-hitch" ) );
		_inspector.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Observed" ) + ": " + spike["cause"], "perf-copy" ) );
		_inspector.AddChild( new Sandbox.UI.Label( Value( spike, "awake" ) + " " + SuperuserLocale.Text( "awake" ) + " · " + Value( spike, "total" ) + " " + SuperuserLocale.Text( "entities" ), "perf-copy" ) );
		if ( spike["limited"].GetValue<bool>() ) _inspector.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Partial survey" ), "perf-copy" ) );
		if ( spike["change"] is not null ) _inspector.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Entity change" ) + ": " + spike["change"], "perf-copy" ) );
		InspectRows( spike, "models", "Top models", "total" );
		InspectRows( spike, "clusters", "Clusters", "awake" );
		InspectRows( spike, "modules", "sBreen · ms", "ms" );
		InspectRows( spike, "components", "C# · instances", "instances" );
		InspectRows( spike, "players", "Owners · entities", "total" );
	}
	void InspectRows( JsonObject spike, string key, string title, string field )
	{
		var items = spike[key] as JsonArray;
		if ( items.Count == 0 ) return;
		SectionHeader.Add( _inspector, title );
		foreach ( var item in items )
		{
			var name = item["name"].ToString();
			var display = key == "components" && name.StartsWith( "Sandbox." ) ? name.Substring( 8 ) : name;
			var label = SuperuserText.Clip( _inspector.AddChild( new Sandbox.UI.Label( Value( item, field ) + "   " + display, "perf-copy" ) ) );
			label.Tooltip = name;
			if ( key == "clusters" && item["primary"] is not null ) _inspector.AddChild( new Sandbox.UI.Label( item["primary"].ToString(), "perf-copy" ) );
			if ( key == "clusters" && item["token"] is not null && Snapshot is not null && Snapshot["travel"]?.GetValue<bool>() == true && Data.Has( SuperuserPermissions.PerformanceAct ) )
			{
				var cell = item["cell"].ToString();
				System.Action travel = () => Travel( cell );
				_inspector.AddChild( new SuperuserButton( SuperuserLocale.Text( "Teleport" ), "secondary", travel ) );
			}
		}
	}

	void Travel( string cell )
	{
		foreach ( var spike in Snapshot["spikes"] as JsonArray )
			foreach ( var item in spike["clusters"] as JsonArray )
				if ( item["cell"]?.ToString() == cell && item["token"] is not null ) { Send( "travel", item["token"].ToString(), "" ); return; }
	}
	public void Send( string verb, string token, string action )
	{
		if ( Host.IsValid() && Snapshot is not null ) Host.ProfileRequest( verb, token, _window, action );
	}
	void Export()
	{
		if ( Snapshot is null ) return;
		var menu = SuperuserContextMenu.OpenAt( Body, Mouse.Position );
		System.Action json = () => Send( "json", Snapshot["global"].ToString(), "" );
		System.Action csv = () => Send( "csv", Snapshot["global"].ToString(), "" );
		menu.AddHeading( SuperuserLocale.Text( "Save on server and here · latest live window" ) );
		menu.Add( "", "JSON", "", true, "", json );
		menu.Add( "", "CSV", "", true, "", csv );
	}
	void Emergency()
	{
		if ( Snapshot is null ) return;
		var menu = SuperuserContextMenu.OpenAt( Body, Mouse.Position );
		System.Action freeze = () => Send( "freezeAll", Snapshot["global"].ToString(), "" );
		System.Action clear = () => Send( "clearEffects", Snapshot["global"].ToString(), "" );
		menu.Add( "", "Freeze all props", "", true, "", freeze );
		menu.Add( "", "Clear ragdolls & decals", "", true, "", clear );
		menu.AddHeading( "Force GC unavailable in addons" );
	}
	void Confirm( JsonObject prompt )
	{
		var verb = prompt["verb"].ToString();
		var title = verb == "freezeAll" ? "Freeze all props" : "Clear ragdolls & decals";
		var modal = SuperuserModal.Open( Body, "sm", title + "?", "" );
		modal.Body.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Checks every recorded player spawn in batches. Held objects, vehicles and protected owners are skipped. This cannot be undone." ), "modal-text" ) );
		System.Action cancel = modal.Close;
		System.Action accept = () => { modal.Close(); Send( verb, "", prompt["confirm"].ToString() ); };
		modal.AddAction( "Cancel", "secondary", cancel );
		modal.AddAction( title, "destructive", accept );
	}
}
