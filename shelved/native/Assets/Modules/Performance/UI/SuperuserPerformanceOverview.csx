/// <summary>The section drives all reads. While paused the chart can still inspect the last displayed sample.</summary>
public sealed class SuperuserPerformanceOverview
{
	const int Points = 60;
	Sandbox.UI.Panel _body;
	List<Sandbox.UI.Label> _numbers = new List<Sandbox.UI.Label>();
	List<Sandbox.UI.Label> _notes = new List<Sandbox.UI.Label>();
	Sandbox.UI.Label _fps;
	Sandbox.UI.Label _network;
	SuperuserPerformanceFeed _history = new SuperuserPerformanceFeed( SuperuserPerformanceModule.History, 0.95f );
	SuperuserSegmented _metric;
	SuperuserSegmented _spans;
	Sandbox.UI.Label _target;
	Sandbox.UI.Label _start;
	Sandbox.UI.Label _range;
	Sandbox.UI.Panel _line;
	List<Sandbox.UI.Panel> _bars = new List<Sandbox.UI.Panel>();
	int[] _values = new int[Points];
	JsonObject _chart;
	double _budget;
	int _sample = -1;
	string _bounds = "";
	string _unit = "";
	SuperuserPerformanceFeed _owners = new SuperuserPerformanceFeed( "propprotection.owners", 1.9f );
	SuperuserPerformanceFeed _resources = new SuperuserPerformanceFeed( SuperuserPerformanceModule.Resources, 2f );
	Sandbox.UI.Label _ranking;
	SuperuserStatusMark _empty;
	List<SuperuserPerformanceLeader> _leaders = new List<SuperuserPerformanceLeader>();
	bool _allowed;
	bool _players;
	public bool ShowingPlayers => _players;

	public void Build( Sandbox.UI.Panel body, System.Action viewAll )
	{
		_body = body;
		body.AddClass( "perf-overview" );
		var metrics = body.AddChild( new MetricStrip() );
		Meter( metrics, "Frame Time" );
		Meter( metrics, "Tickrate" );
		Meter( metrics, "Physics Awake" );
		Meter( metrics, "Entities" );
		BuildChart( body.AddChild<Sandbox.UI.Panel>( "perf-timeline" ) );

		var preview = body.AddChild<Sandbox.UI.Panel>( "perf-leaders" );
		var header = SectionHeader.Add( preview, SuperuserLocale.Text( "Top Offenders" ) );
		_ranking = SuperuserText.Clip( header.AddChild( new Sandbox.UI.Label( "", "perf-ranking" ) ) );
		var link = header.AddChild( new SuperuserButton( SuperuserLocale.Text( "View All" ), "ghost", viewAll ) );
		SuperuserIcons.Add( link, "chevron-right" );
		for ( int i = 0; i < 3; i++ ) _leaders.Add( preview.AddChild( new SuperuserPerformanceLeader( i + 1 ) ) );
		_empty = EmptyState.Add( preview, SuperuserLocale.Text( "Waiting for host" ) );
		_empty.Clip();
		var footer = body.AddChild<Sandbox.UI.Panel>( "perf-vitals" );
		_fps = SuperuserText.Clip( footer.AddChild( new Sandbox.UI.Label( "" ) ) );
		_network = SuperuserText.Clip( footer.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Waiting for host" ) ) ) );
	}

	void Meter( MetricStrip metrics, string name )
	{
		var number = new Sandbox.UI.Label( "–" );
		var cell = metrics.AddMetric( SuperuserLocale.Text( name ), number );
		_numbers.Add( number );
		_notes.Add( SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "", "metric-note" ) ) ) );
	}

	void BuildChart( Sandbox.UI.Panel card )
	{
		var header = card.AddChild<Sandbox.UI.Panel>( "perf-plot-tools" );
		_metric = header.AddChild( new SuperuserSegmented() );
		_metric.Add( "ms", SuperuserLocale.Text( "Frame Time" ), "", "" );
		_metric.Add( "fps", "FPS", "", "" );
		_metric.Add( "awake", SuperuserLocale.Text( "Awake" ), "", "" );
		_metric.Set( "ms", false );
		System.Action<string> metric = value => { Plot(); };
		_metric.Changed = metric;
		_target = SuperuserText.Clip( header.AddChild( new Sandbox.UI.Label( "", "perf-budget" ) ) );
		_spans = header.AddChild( new SuperuserSegmented() );
		_spans.AddClass( "perf-windows" );
		_spans.Add( "1", "1m", "", "" );
		_spans.Add( "5", "5m", "", "" );
		_spans.Add( "15", "15m", "", "" );
		_spans.Set( "1", false );
		System.Action<string> span = key => { _history.Reset( key ); _chart = null; Plot(); };
		_spans.Changed = span;
		_history.Reset( "1" );
		var chart = card.AddChild<Sandbox.UI.Panel>( "perf-plot" );
		for ( int i = Points - 1; i >= 0; i-- ) AddSample( chart, i );
		_line = chart.AddChild<Sandbox.UI.Panel>( "perf-budget-line" );
		for ( int i = 0; i < Points; i++ ) _line.AddChild<Sandbox.UI.Panel>( "dash" );
		var axis = card.AddChild<Sandbox.UI.Panel>( "perf-axis" );
		_start = axis.AddChild( new Sandbox.UI.Label( "" ) );
		_range = SuperuserText.Clip( axis.AddChild( new Sandbox.UI.Label( "", "perf-readout" ) ) );
		axis.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Latest" ) ) );
		Plot();
	}

	public void Paused( bool paused )
	{
		_spans.SetClass( "locked", paused );
	}

	// Hit-test the full column, even for zero and absent samples. Scrub in the axis, not a tooltip.
	void AddSample( Sandbox.UI.Panel chart, int age )
	{
		var slot = chart.AddChild<Sandbox.UI.Panel>( "perf-column" );
		_bars.Add( slot.AddChild<Sandbox.UI.Panel>( "perf-fill" ) );
		System.Action enter = () => { _sample = age; Readout(); };
		System.Action leave = () => { if ( _sample == age ) { _sample = -1; Readout(); } };
		slot.AddEventListener( "onmouseover", enter );
		slot.AddEventListener( "onmouseout", leave );
	}

	void Readout()
	{
		var scrub = _sample >= 0 && _chart is not null;
		_range.SetClass( "scrubbing", scrub );
		if ( !scrub ) { _range.Text = _bounds; return; }
		var step = _chart["seconds"].GetValue<int>();
		var age = _sample * step;
		var reading = _values[_sample] < 0 ? SuperuserLocale.Text( "No sample" ) : _values[_sample] + _unit;
		_range.Text = age + "–" + (age + step) + "s ago  ·  " + reading;
	}

	void Plot()
	{
		var values = _chart is null ? null : _chart["buckets"] as JsonArray;
		var index = _metric.Value == "fps" ? 0 : _metric.Value == "ms" ? 1 : 2;
		var budget = index == 1 && _budget > 0.0;
		_unit = index == 0 ? " FPS avg" : index == 1 ? " ms peak" : " awake peak";
		_start.Text = "−" + _spans.Value + "m";
		_target.Text = budget ? "target " + _budget.ToString( "0.0" ) + " ms" : "";
		var high = 0;
		var low = int.MaxValue;
		for ( int i = 0; i < Points; i++ )
		{
			var point = values is not null && i < values.Count ? values[i] as JsonArray : null;
			var value = point is null || point.Count == 0 ? -1 : point[index].GetValue<int>();
			_values[i] = value;
			if ( value < 0 ) continue;
			low = Math.Min( low, value );
			high = Math.Max( high, value );
		}
		_bounds = low == int.MaxValue ? _history.Problem : (low == high ? "" : low + "–") + high + _unit;
		if ( _bounds == "" ) _bounds = SuperuserLocale.Text( "Waiting for samples" );
		// The host buckets already contain the longest frame, not the average. The line and
		// columns share a zero baseline and a single scale even when a spike dwarfs the target.
		var scale = Math.Max( high * 1.05, budget ? _budget * 1.25 : 1.0 );
		_line.SetClass( "hidden", !budget );
		if ( budget ) _line.Style.Bottom = Sandbox.UI.Length.Percent( (float)(100.0 * _budget / scale) );
		for ( int i = 0; i < Points; i++ )
		{
			var bar = _bars[Points - i - 1];
			var value = _values[i];
			// A measured zero gets a baseline mark; a missing interval stays entirely blank.
			bar.Style.Height = Sandbox.UI.Length.Percent( (float)(100.0 * Math.Max( value, 0 ) / scale) );
			bar.SetClass( "measured", value >= 0 );
			bar.SetClass( "over-budget", budget && value > _budget );
		}
		Readout();
	}

	static void Tone( Sandbox.UI.Label label, bool ok, bool warning, bool danger )
	{
		label.SetClass( "ok", ok );
		label.SetClass( "warn", warning );
		label.SetClass( "danger", danger );
	}

	public void Show( SuperuserPerformanceFeed stats )
	{
		var item = stats.First;
		var budget = item is null ? 0.0 : item["budgetMs"].GetValue<double>();
		if ( _budget != budget ) { _budget = budget; Plot(); }
		if ( item is null )
		{
			foreach ( var label in _numbers ) { label.Text = "–"; Tone( label, false, false, false ); }
			foreach ( var note in _notes ) note.Text = "";
			_fps.Text = "";
			_network.Text = stats.Problem == "" ? SuperuserLocale.Text( "Collecting first sample" ) : stats.Problem;
			return;
		}
		var ms = item["ms"].GetValue<double>();
		_numbers[0].Text = ms.ToString( "0.0" ) + " ms";
		_notes[0].Text = "avg " + item["averageMs"].GetValue<double>().ToString( "0.0" ) + " ms" + (budget > 0 ? " · target " + budget.ToString( "0.0" ) + " ms" : "");
		Tone( _numbers[0], ms < budget * 0.60, budget > 0 && ms >= budget * 0.60 && ms <= budget * 0.85, budget > 0 && ms > budget * 0.85 );
		var tps = item["tps"].GetValue<double>();
		var target = budget > 0 ? Math.Round( 1000.0 / budget, 1 ) : 0.0;
		_numbers[1].Text = tps.ToString( "0.0" ) + " TPS";
		_notes[1].Text = target > 0 ? "target " + target.ToString( "0.#" ) + " TPS" : "";
		Tone( _numbers[1], false, tps < target && tps >= target * 0.85, tps < target * 0.85 );
		var awake = item["awake"].GetValue<int>();
		var limit = item["awakeLimit"].GetValue<int>();
		_numbers[2].Text = awake.ToString();
		_notes[2].Text = "of " + item["dynamic"].ToString() + " dynamic" + (item["alertBodies"].GetValue<int>() > 0 ? " · alert >" + limit : "");
		Tone( _numbers[2], false, limit > 0 && awake >= limit * 0.8 && awake <= limit, limit > 0 && awake > limit );
		_numbers[3].Text = item["entities"].ToString();
		_notes[3].Text = item["dynamic"].ToString() + " dynamic · " + item["npcs"].ToString() + " NPCs";
		_fps.Text = item["fps"].ToString() + " FPS · 60s avg " + item["average"].ToString() + " · worst " + item["worst"].ToString() + " ms";
		_fps.SetClass( "warn", item["fps"].GetValue<int>() < item["alertFps"].GetValue<int>() );
		var sent = item["probes"].GetValue<int>();
		var loss = sent > 0 ? Math.Round( 100.0 * item["lost"].GetValue<int>() / sent, 1 ) + "%" : "–";
		var ping = item["peers"].GetValue<int>() == 0 ? "No remote peers" : "Ping " + item["ping"].ToString() + " ms";
		_network.Text = "In " + Rate( item, "inBps" ) + " · Out " + Rate( item, "outBps" ) + " · " + ping + " · Probe loss " + loss;
	}

	static string Rate( JsonObject item, string name ) => Math.Round( item[name].GetValue<int>() / 1024.0, 1 ) + " KiB/s";

	public void Access( bool owners )
	{
		if ( _allowed == owners ) return;
		_allowed = owners;
		if ( owners ) return;
		_owners.Reset( "" );
		Fill( false );
	}

	public void Update( SuperuserMenuData data, bool owners )
	{
		Access( owners );
		if ( _history.Update( data ) ) { _chart = _history.First; Plot(); }
		var changed = owners && _owners.Update( data );
		var players = owners && _owners.First is not null;
		// Don't start a scene census while waiting for the initial owner page.
		if ( !players && (!owners || _owners.Page is not null) ) changed = _resources.Update( data ) || changed;
		if ( changed || players != _players ) Fill( players );
	}

	void Fill( bool players )
	{
		_players = players;
		var waiting = _allowed && _owners.Page is null;
		var census = players || waiting ? null : _resources.First;
		var groups = census is null ? null : census["groups"] as JsonArray;
		var count = players ? _owners.Page.Items.Count : groups is null ? 0 : groups.Count;
		var root = SuperuserMenuSections.Root( _body );
		var profiles = players && root is not null && root.Allowed( "players" );
		_ranking.Text = count == 0 ? "" : players ? "Players by props" : census["partial"].GetValue<bool>() ? "Add-ons by components · partial" : "Add-ons by components";
		_empty.SetClass( "hidden", count > 0 );
		if ( count == 0 )
		{
			if ( waiting ) _empty.Text = _owners.Problem;
			else if ( census is not null ) _empty.Text = SuperuserLocale.Text( "No player props or add-on groups to show" );
			else _empty.Text = _resources.Problem != "" ? _resources.Problem : SuperuserLocale.Text( "Scanning active components…" );
		}
		for ( int i = 0; i < _leaders.Count; i++ )
		{
			if ( i >= count ) _leaders[i].Clear();
			else if ( players ) _leaders[i].Player( _owners.Page.Items[i] as JsonObject, profiles );
			else _leaders[i].Group( groups[i] as JsonObject );
		}
	}

	public bool Ready( bool owners ) => _history.First is not null && (!owners || _owners.Page is not null);

	public void Report( JsonObject report, bool owners )
	{
		report["history"] = JsonNode.Parse( _history.First.ToJsonString() );
		if ( owners ) report["topOwners"] = _owners.Rows();
	}
}

/// <summary>Three pooled preview rows. Both feeds are ranked and permission-filtered by the host.</summary>
public sealed class SuperuserPerformanceLeader : Sandbox.UI.Panel
{
	SuperuserAvatar _avatar;
	Sandbox.UI.Label _name;
	SuperuserChip _status;
	Sandbox.UI.Label _detail;
	Sandbox.UI.Label _total;
	Sandbox.UI.Label _awake;

	public SuperuserPerformanceLeader( int rank )
	{
		AddClass( "activity-row perf-leader hidden" );
		SetClass( "alt", rank == 2 );
		AddChild( new Sandbox.UI.Label( "#" + rank, "activity-time" ) );
		_avatar = AddChild( new SuperuserAvatar() );
		_name = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "activity-actor" ) ) );
		_status = StatusBadge.Add( this, "", "" );
		_detail = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "activity-detail" ) ) );
		_total = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "leader-total" ) ) );
		_awake = SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", "leader-awake" ) ) );
		System.Action open = () => { if ( _avatar.SteamId != "" ) SuperuserMenuSections.PlayerWindow( this, _avatar.SteamId ); };
		AddEventListener( "onclick", open );
	}

	public void Clear()
	{
		AddClass( "hidden" );
		_avatar.Show( "" );
		_name.Text = "";
		_detail.Text = "";
		_status.Set( "", "" );
		_total.Text = "";
		_awake.Text = "";
	}

	public void Player( JsonObject item, bool profiles )
	{
		RemoveClass( "hidden" );
		SetClass( "interactive", profiles );
		_avatar.Show( item["id"].ToString() );
		_name.Text = item["name"].ToString();
		var online = item["online"].GetValue<bool>();
		_status.Set( online ? "Online" : "Offline", online ? "ok" : "muted" );
		_detail.Text = item["topModel"].ToString();
		_total.Text = item["props"].ToString() + " props";
		_awake.Text = item["awake"].ToString() + " awake";
	}

	public void Group( JsonObject item )
	{
		RemoveClass( "hidden" );
		RemoveClass( "interactive" );
		_avatar.ShowIcon( "module" );
		_name.Text = item["group"].ToString();
		_status.Set( "Add-on", "muted" );
		_detail.Text = item["objects"].ToString() + " objects";
		_total.Text = item["components"].ToString() + " components";
		_awake.Text = item["awake"].ToString() + " awake";
	}
}
