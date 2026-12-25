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
	SuperuserStatusMark _wait;
	SuperuserChip _health;
	Sandbox.UI.Label _map;
	Sandbox.UI.Label _notice;
	Sandbox.UI.Panel _legend;
	Sandbox.UI.Panel _stats;
	Sandbox.UI.Panel _budgetKeys;
	Sandbox.UI.Panel _aside;
	Sandbox.UI.Label _age;
	Sandbox.UI.Label _budget;
	Sandbox.UI.Panel _custom;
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
	public static string Value( JsonNode row, string field ) => row is null || row[field] is null ? "—" : Number( row, field ).ToString( field.EndsWith( "Ms" ) || field == "ms" ? "F2" : field == "ticks" || field == "perSec" || field == "budgetPct" ? "F1" : "F0" );
	public static string L( string text ) => SuperuserLocale.Text( text );
	public static string Format( string text, string a, string b = null, string c = null ) => SuperuserLocale.Format( text, a, b, c );
	public static void Gauges( JsonObject snapshot, Sandbox.UI.Panel strip, bool chart )
	{
		strip.DeleteChildren( true );
		var index = 8;
		foreach ( var item in snapshot["custom"] as JsonArray )
		{
			if ( item["value"] is null ) continue;
			var value = item["value"].GetValue<double>().ToString( "F2" );
			SUPerfChart.Chip( strip, index++, item["name"].ToString(), chart ? value + " · " + L( "own scale" ) : value );
		}
		strip.SetClass( "perf-hidden", index == 8 );
	}

	public override void Build( Sandbox.UI.Panel body )
	{
		Body = body;
		body.StyleSheet.Load( "/Code/UI/Performance/SUPerf.scss" );
		body.AddClass( "perf-page perf-waiting" );
		_wait = SuperuserStatusMark.Waiting( body, "perf-wait" );
		var header = body.AddChild<Sandbox.UI.Panel>( "perf-head" );
		_health = SuperuserStatusBadge.Add( header, "", "" );
		_map = SuperuserText.Clip( header.AddChild( new Sandbox.UI.Label( "", "perf-map" ) ) );
		System.Action pause = Pause;
		_pause = header.AddChild( new SuperuserButton( L( "Pause" ), "ghost", pause ) );
		_seconds = header.AddChild( new SuperuserSegmented() );
		_seconds.Add( "60", "1m", "", L( "Last minute" ) );
		_seconds.Add( "300", "5m", "", L( "Last five minutes" ) );
		_seconds.Add( "900", "15m", "", L( "Last fifteen minutes" ) );
		_seconds.Set( "60", false );
		System.Action<string> window = key => { _window = key == "900" ? 900 : key == "300" ? 300 : 60; _pinned = false; Watch(); };
		_seconds.Changed = window;
		System.Action hud = ToggleHud;
		_hud = header.AddChild( new SuperuserButton( L( "HUD Overlay" ), "secondary", hud ) );
		System.Action export = Export;
		_export = header.AddChild( new SuperuserButton( L( "Export" ), "secondary", export ) );
		System.Action emergency = Emergency;
		_emergency = header.AddChild( new SuperuserButton( L( "Emergency" ), "ghost", emergency ) );
		_emergency.AddClass( "perf-hidden" );
		var cards = body.AddChild( new SuperuserMetricStrip() );
		var names = new string[] { "Tickrate", "Frame time", "Physics", "Entities", "Your game" };
		for ( int i = 0; i < 5; i++ )
		{
			_values[i] = new Sandbox.UI.Label( "—" );
			var cell = cards.AddMetric( L( names[i] ), _values[i] );
			if ( i == 3 ) cell.AddClass( "perf-entities" );
			_details[i] = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "", "perf-sub" ) ) );
			if ( i == 1 ) _meter = cell.AddChild<Sandbox.UI.Panel>( "perf-meter" );
		}
		var nav = body.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Add( "overview", L( "Overview & Timeline" ), "", "" );
		_tabs.Add( "modules", L( "Addons & Components" ), "", "" );
		_tabs.Add( "entities", L( "Entities & Players" ), "", "" );
		_tabs.Add( "physics", L( "Physics & Clusters" ), "", "" );
		_tabs.Add( "network", L( "Network & Memory" ), "", "" );
		_tabs.Set( _tab, false );
		System.Action<string> choose = Choose;
		_tabs.Changed = choose;
		_canvas = body.AddChild<Sandbox.UI.Panel>( "perf-canvas" );
		_notice = SuperuserText.Clip( body.AddChild( new Sandbox.UI.Label( "", "perf-notice" ) ) );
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
		_stats = left.AddChild<Sandbox.UI.Panel>( "perf-strip" );
		_legend = left.AddChild<Sandbox.UI.Panel>( "perf-strip" );
		_custom = left.AddChild<Sandbox.UI.Panel>( "perf-strip" );
		_chart = left.AddChild( new SUPerfChart() );
		System.Action<JsonObject> inspect = spike => { _pinned = true; Inspect( spike ); };
		_chart.Inspect = inspect;
		_budget = left.AddChild( new Sandbox.UI.Label( "", "perf-budget" ) );
		var bar = left.AddChild<Sandbox.UI.Panel>( "perf-track" );
		_used = bar.AddChild<Sandbox.UI.Panel>( "perf-used" );
		_stack = _used.AddChild<Sandbox.UI.Panel>( "perf-script" );
		_physics = _used.AddChild<Sandbox.UI.Panel>( "perf-physics" );
		_used.Style.BackgroundColor = SUPerfChart.Ink( 5 );
		_stack.Style.BackgroundColor = SUPerfChart.Ink( 2 );
		_physics.Style.BackgroundColor = SUPerfChart.Ink( 3 );
		bar.Style.BackgroundColor = SUPerfChart.Ink( 7 );
		_budgetKeys = left.AddChild<Sandbox.UI.Panel>( "perf-strip" );
		_aside = _canvas.AddChild<Sandbox.UI.Panel>( "perf-inspector" );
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
		_pause.Text = L( "Pause" );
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
		_pause.Text = L( _paused ? "Resume" : "Pause" );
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
		_hud.Text = L( client.Hud ? "Hide HUD" : "HUD Overlay" );
		client.Sync( Host );
	}

	public override void Update()
	{
		if ( !Host.IsValid() ) { Shown(); return; }
		var client = Host.PerfClient;
		if ( client.Prompt is not null ) { Confirm( client.Prompt ); client.Prompt = null; }
		if ( _tables is not null ) _tables.Filter();
		if ( _paused && client.Snapshot is not null && client.Snapshot["reset"] is null ) return;
		if ( _paused ) { _paused = false; _pause.Text = L( "Pause" ); _pinned = false; }
		if ( _revision == client.Revision || client.Snapshot is null || client.Snapshot["tab"].ToString() != _tab ) return;
		_revision = client.Revision;
		Snapshot = client.Snapshot;
		if ( _wait is not null )
		{
			_wait.Delete( true );
			_wait = null;
			Body.RemoveClass( "perf-waiting" );
		}
		var row = Snapshot["now"];
		var summary = Snapshot["summary"][0];
		var health = summary["health"].ToString();
		_health.Set( SuperuserLocale.Text( health ), health == "Healthy" ? "ok" : health == "Critical" ? "error" : "warn" );
		var minutes = (int)(Number( Snapshot, "uptime" ) / 60);
		var map = summary["name"].ToString();
		_map.Text = (string.IsNullOrWhiteSpace( map ) ? L( "Server" ) : map) + $"  ·  {minutes / 60}h {minutes % 60}m";
		_map.Tooltip = _map.Text;
		_export.SetClass( "perf-hidden", !Data.Has( SuperuserPermissions.PerformanceExport ) );
		_emergency.SetClass( "perf-hidden", !Data.Has( SuperuserPermissions.PerformanceEmergency ) || !Snapshot["owned"].GetValue<bool>() );
		var budget = Number( summary, "budgetMs" );
		var avg = Number( row, "frameMs" );
		var script = Number( row, "scriptMs" );
		var delta = Math.Round( Number( row, "ticks" ) - Number( row, "target" ), 1 );
		_values[0].Text = Value( row, "ticks" ) + " / " + Value( row, "target" );
		_details[0].Text = Math.Abs( delta ) <= 0.5 ? L( "On target" ) : Format( delta < 0 ? "{0} below target" : "{0} above target", Math.Abs( delta ).ToString( "F1" ) );
		_values[1].Text = Value( row, "frameMs" ) + " ms";
		_details[1].Text = L( "Peak" ) + " " + Value( row, "peakMs" ) + " ms";
		var load = Number( row, "loadPct" );
		var percent = (float)Math.Clamp( load, 0, 100 );
		_meter.Style.Width = Sandbox.UI.Length.Percent( percent );
		_values[2].Text = Value( row, "stepMs" ) + " ms";
		_details[2].Text = Value( row, "awake" ) + " / " + Value( row, "bodies" ) + " " + L( "awake" );
		_values[3].Text = Value( row, "entities" );
		_details[3].Text = Format( "{0} props · {1} NPCs · {2} ragdolls", Value( row, "props" ), Value( row, "npcs" ), Value( row, "ragdolls" ) );
		_details[3].Tooltip = _details[3].Text + " · " + L( "Ragdolls estimated from ModelPhysics" );
		_values[4].Text = client.Local is null ? "— FPS" : Math.Round( client.Local.At( 0, 1 ) ) + " FPS";
		_details[4].Text = client.Local is null ? "—" : Math.Round( client.Local.At( 0, 2 ) ) + " ms " + L( "ping" );
		var note = summary["limited"].GetValue<bool>() ? L( "Partial count: too many objects to scan at once." ) + " " : "";
		if ( summary["rowsLimited"].GetValue<bool>() || Snapshot["offersLimited"] is not null ) note += L( "Only the top rows are shown." ) + " ";
		var shown = Snapshot[_tab == "overview" ? "spikes" : "clusters"] as JsonArray;
		var found = _tab == "overview" ? Number( Snapshot, "spikesTotal" ) : Number( Snapshot, "clustersTotal" );
		if ( shown is not null && found > shown.Count ) note += Format( _tab == "overview" ? "Showing the {0} newest of {1} spikes." : "Showing the {0} largest of {1} clusters.", shown.Count.ToString(), found.ToString() ) + " ";
		if ( summary["stale"].GetValue<bool>() ) note += L( "Counts are out of date." ) + " ";
		_notice.Text = note + (_tab == "network" ? L( "Shows Superuser traffic only. s&box doesn't share memory data with addons." ) :
			_tab == "modules" ? L( "s&box doesn't let addons time C# components, so only their counts are shown." ) :
			_tab == "physics" ? Format( "A cluster is {0} or more moving objects close together, or objects that are very fast or overlapping.", Value( summary, "clusterSize" ) ) :
			_tab == "entities" ? L( "Physics share is each player's part of all moving objects." ) : L( "Click a red marker to see what was happening during that spike." ));
		_notice.Tooltip = _notice.Text + "\n" + L( "Frame interval" ) + " " + Value( row, "intervalMs" ) + " ms";
		if ( _tables is not null ) { _tables.Refresh(); return; }
		var physics = Math.Max( 0, Number( row, "physicsMs" ) );
		var game = Math.Max( 0, avg - script - physics );
		_stats.DeleteChildren( true );
		SUPerfChart.Chip( _stats, 0, (_window / 60) + "m", "" );
		SUPerfChart.Chip( _stats, 0, "Average", Value( summary, "avgMs" ) + " ms" );
		SUPerfChart.Chip( _stats, 0, "Peak", Value( summary, "peakMs" ) + " ms" );
		SUPerfChart.Chip( _stats, 0, "P99", Value( summary, "p99Ms" ) + " ms" );
		_legend.DeleteChildren( true );
		SUPerfChart.Chip( _legend, 1, "Frame", Value( row, "frameMs" ) );
		SUPerfChart.Chip( _legend, 4, "Peak", Value( row, "peakMs" ) );
		SUPerfChart.Chip( _legend, 3, "Physics", Value( row, "physicsMs" ) );
		SUPerfChart.Chip( _legend, 2, "sBreen", Value( row, "scriptMs" ) );
		SUPerfChart.Chip( _legend, 5, "Game code", game.ToString( "F2" ) );
		SUPerfChart.Chip( _legend, 6, "Budget", Value( summary, "budgetMs" ) );
		Gauges( Snapshot, _custom, true );
		var used = budget * load / 100;
		_budget.Text = Format( "Server work: {0} of {1} ms ({2}%)", budget > 0 ? used.ToString( "F2" ) : "—", Value( summary, "budgetMs" ), load.ToString( "F0" ) );
		_budget.Tooltip = L( "Busy time per target tick. Game code is the remaining scene work." );
		_budgetKeys.DeleteChildren( true );
		var perTick = budget > 0 && avg > 0 ? used / avg : 0;
		SUPerfChart.Chip( _budgetKeys, 2, "sBreen", (script * perTick).ToString( "F2" ) + " ms" );
		SUPerfChart.Chip( _budgetKeys, 3, "Physics", (physics * perTick).ToString( "F2" ) + " ms" );
		SUPerfChart.Chip( _budgetKeys, 5, "Game code", (game * perTick).ToString( "F2" ) + " ms" );
		SUPerfChart.Chip( _budgetKeys, 7, "Free", (budget > 0 ? Math.Max( 0, budget - used ).ToString( "F2" ) : "—") + " ms" );
		_used.Style.Width = Sandbox.UI.Length.Percent( percent );
		_stack.Style.Width = Sandbox.UI.Length.Percent( avg > 0 ? (float)Math.Min( 100, script * 100 / avg ) : 0f );
		_physics.Style.Width = Sandbox.UI.Length.Percent( avg > 0 ? (float)Math.Min( 100, physics * 100 / avg ) : 0f );
		var spikes = Snapshot["spikes"] as JsonArray;
		JsonObject selected = spikes.Count > 0 ? spikes[spikes.Count - 1] as JsonObject : null;
		if ( _pinned )
		{
			selected = null;
			foreach ( var spike in spikes ) if ( Number( _selected, "at" ) == Number( spike, "at" ) ) selected = spike as JsonObject;
			if ( selected is null ) _pinned = false;
		}
		if ( Number( selected, "at" ) != Number( _selected, "at" ) || selected is not null && (selected["players"] as JsonArray).Count != (_selected["players"] as JsonArray).Count ) Inspect( selected );
		UpdateAge();
		_chart.Selected = Number( _selected, "at" );
		_chart.Plot( Snapshot );
	}

	void UpdateAge()
	{
		if ( _selected is null || Snapshot is null ) return;
		var age = Math.Round( Math.Max( 0, Number( Snapshot["now"], "time" ) - Number( _selected, "at" ) ) );
		_age.Text = Format( "{0} ms spike · {1} s ago", Math.Round( Number( _selected, "ms" ) ).ToString(), age.ToString() );
	}

	void Inspect( JsonObject spike )
	{
		_selected = spike;
		_aside.DeleteChildren( true );
		SuperuserSectionHeader.Add( _aside, L( "Spike inspector" ) );
		if ( spike is null ) { _aside.AddChild( new Sandbox.UI.Label( L( "Select a red marker to inspect a frame." ), "perf-copy" ) ); return; }
		_age = _aside.AddChild( new Sandbox.UI.Label( "", "perf-hitch" ) );
		UpdateAge();
		_aside.AddChild( new Sandbox.UI.Label( SUPerfReason.Describe( spike ), "perf-copy" ) );
		_inspector = _aside.AddChild( new SUPerfContextPanel() );
		SuperuserSectionHeader.Add( _inspector, L( "Around that time" ) );
		if ( spike["scanOffsetSec"] is null ) { _inspector.AddChild( new Sandbox.UI.Label( L( "Scan unavailable" ), "perf-copy" ) ); return; }
		_inspector.AddChild( new Sandbox.UI.Label( Format( "Scanned {0} s after the spike", Number( spike, "scanOffsetSec" ).ToString( "F1" ) ), "perf-copy" ) );
		if ( spike["likelyPile"] is not null ) _inspector.AddChild( new Sandbox.UI.Label( SUPerfReason.Context( spike ), "perf-copy" ) );
		if ( spike["change"] is not null ) _inspector.AddChild( new Sandbox.UI.Label( SUPerfReason.Change( spike ), "perf-copy" ) );
		_inspector.AddChild( new Sandbox.UI.Label( Value( spike, "awake" ) + " " + L( "awake" ) + " · " + Value( spike, "total" ) + " " + L( "entities" ), "perf-copy" ) );
		if ( spike["limited"].GetValue<bool>() ) _inspector.AddChild( new Sandbox.UI.Label( L( "Partial count: too many objects to scan at once." ), "perf-copy" ) );
		InspectRows( spike, "players", "Owners · entities", "total" );
		InspectRows( spike, "clusters", "Clusters", "awake" );
		InspectRows( spike, "models", "Top models", "total" );
		InspectRows( spike, "modules", "Modules · ms", "ms" );
		InspectRows( spike, "components", "C# · instances", "instances" );
	}
	void InspectRows( JsonObject spike, string key, string title, string field )
	{
		var items = spike[key] as JsonArray;
		if ( items.Count == 0 ) return;
		SuperuserSectionHeader.Add( _inspector, L( title ) );
		foreach ( var item in items )
		{
			var name = item["name"].ToString();
			var display = key == "components" && name.StartsWith( "Sandbox." ) ? name.Substring( 8 ) : name;
			var line = Value( item, field ) + " · " + display;
			if ( key == "clusters" ) line = Value( item, "awake" ) + " " + L( "awake" ) + (item["primary"] is null ? "" : " · " + item["primary"]) + " · " + Format( "at {0}", name );
			var label = _inspector.AddChild( new Sandbox.UI.Label( line, "perf-copy" ) );
			label.Tooltip = name;
			if ( key == "clusters" && Snapshot is not null && Snapshot["cells"]?[item["cell"].ToString()] is not null && Snapshot["travel"]?.GetValue<bool>() == true && Data.Has( SuperuserPermissions.PerformanceAct ) )
			{
				var cell = item["cell"].ToString();
				System.Action travel = () => Travel( cell );
				_inspector.AddChild( new SuperuserButton( L( "Teleport" ), "secondary", travel ) );
			}
		}
	}

	void Travel( string cell )
	{
		var token = Snapshot["cells"]?[cell];
		if ( token is not null ) Send( "travel", token.ToString(), "" );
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
		menu.Add( "", L( "Freeze all props" ), "", true, "", freeze );
		menu.Add( "", L( "Clear ragdolls & decals" ), "", true, "", clear );
		menu.AddHeading( L( "Force GC unavailable in addons" ) );
	}
	void Confirm( JsonObject prompt )
	{
		var verb = prompt["verb"].ToString();
		if ( verb == "custom" ) { SBGuiReview.InPerformance( prompt ); return; }
		var title = L( verb == "freezeAll" ? "Freeze all props" : "Clear ragdolls & decals" );
		var modal = SuperuserModal.Open( Body, "sm", title + "?", "" );
		modal.Body.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Checks every recorded player spawn in batches. Held objects, vehicles and protected owners are skipped. This cannot be undone." ), "modal-text" ) );
		System.Action cancel = modal.Close;
		System.Action accept = () => { modal.Close(); Send( verb, "", prompt["confirm"].ToString() ); };
		modal.AddAction( L( "Cancel" ), "secondary", cancel );
		modal.AddAction( title, "destructive", accept );
	}
}

/// <summary>Wait for the new inspector's first layout before jumping, including in a paused or popped-out page.</summary>
public sealed class SUPerfContextPanel : Sandbox.UI.Panel
{
	float _lastHeight = -1;
	int _settled;
	public SUPerfContextPanel() { AddClass( "perf-detail superuser-scroll" ); }
	public override void Tick()
	{
		base.Tick();
		if ( _settled >= 3 || Box.Rect.Height <= 0 ) return;
		// The first layout can still have zero overflow. The engine anchors additions at the end.
		var height = ScrollSize.y;
		if ( height <= 0 ) return;
		_settled = height == _lastHeight ? _settled + 1 : 0;
		_lastHeight = height;
		ScrollTo( Vector2.Zero );
	}
}
