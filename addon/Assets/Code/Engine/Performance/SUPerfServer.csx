public sealed class SUPerfServer
{
	public SUPerfWindow History = new SUPerfWindow( SUPerfWindow.Fields.Length );
	public SUPerfSurvey Survey;
	public SUPerfStages Stages = new SUPerfStages();
	public SUPerfNetwork Network = new SUPerfNetwork();
	public List<JsonObject> Spikes = new List<JsonObject>();
	/// <summary>The lasting number of the oldest spike kept.</summary>
	public int FirstSpike;
	public SUPerfShared Shared = new SUPerfShared();
	public int PileNumber;
	public Dictionary<string, SUPerfTarget> ModuleTickets = new Dictionary<string, SUPerfTarget>();
	public string Health = "Healthy";
	public SUPerfDistribution Distribution = new SUPerfDistribution();
	public double ScriptMs;
	public int ClusterSize = 5;
	public double FastSpeed = 750;
	public double ScanSeconds = 3;
	public double Cooldown = 60;
	public SUPerfJob Job;
	public SUPerfLease Transfer;
	public SUPerfExport Report;
	public bool FreezeRequested;
	public SUPerfLease CommandLease;
	public SUPerfTarget CommandTarget;
	public SBInstance CommandModule;
	public SBPerfAction CommandAction;

	public bool Watching( SUPerfLease lease ) => lease.Until > RealTime.NowDouble && _viewers.ContainsKey( lease.Viewer.Id ) && _viewers[lease.Viewer.Id] == lease;
	public string AlertText = "Performance";
	// Seconds of this work in one frame. Twice as long when frames are few, so pages stay current on a slow server.
	double _slice = 0.00025;
	SUPerfTurns _turns = new SUPerfTurns();
	// Refreshed once a second. Nearly every frame ends at this comparison.
	double _limit = SUPerfFrames.DefaultLimit( -1 );
	double _frameAt;
	double _scriptAt;
	double _physicsAt;
	double _spikePhysics;
	double _spikeScript;
	double _measuredScript;
	string _lastReason = "";
	double _criticalUntil;
	double _spikeTime;
	int _badSeconds;
	SUPerfSurvey _scanning;
	SUPerfSurvey _previousScan;
	JsonArray _costs;
	// Spikes still waiting for a scan that began after them.
	readonly List<JsonObject> _captures = new List<JsonObject>();
	double _lastEnd;
	double _longest;
	bool _outside;
	bool _ownerAlerts;
	Queue<SUPerfLease> _publish = new Queue<SUPerfLease>();
	public int Frame;
	public int Ticks;
	public double Budget;
	public double SpikeLimit = -1;
	public double Warning = 100;
	public bool Alerts = true;
	public double LastExport = -60;
	SUPerfFrames _frames = new SUPerfFrames();
	Dictionary<Guid, SUPerfLease> _viewers = new Dictionary<Guid, SUPerfLease>();
	double _start;

	double _captured;
	double _lastAlert = -60;
	bool _pending;
	string _previous = "Healthy";
	double _signal;
	int _signalAwake;

	/// <summary>Whether a scan is older than the next one should ever take. A large map needs several seconds for one.</summary>
	public bool Stale( SUPerfSurvey survey, double now ) => now - survey.Time > ScanSeconds + 3 + survey.Time - survey.Started;
	public void Traffic( string name ) => Network.Traffic( name );
	public void Forget( Connection connection )
	{
		_viewers.Remove( connection.Id );
		Network.Forget( connection.Id );
	}

	public void Request( SuperuserHost host, Connection caller, string verb, string token, int seconds, string action )
	{
		if ( verb is null || token is null || action is null || verb.Length > 24 || token.Length > 40 || action.Length > 40 || !host.State.SpendRequest( caller ) ) return;
		var id = SuperuserHostState.PlayerId( caller );
		if ( id is null || host.State.FindPlayer( id ) != caller ) return;
		Traffic( "RPC · Performance" );
		if ( verb == "close" ) { _viewers.Remove( caller.Id ); return; }
		var lease = _viewers.ContainsKey( caller.Id ) ? _viewers[caller.Id] : null;
		if ( !host.State.Has( id, SuperuserPermissions.PerformanceView ) )
		{
			_viewers.Remove( caller.Id );
			host.State.AuditRefusal( SUPerfPolicy.Refusal( id, verb ), id, caller.DisplayName, "performance", SBChatText.Clean( verb, 24 ), null, "Performance permission required." );
			host.SendProfile( caller, "{}" );
			return;
		}
		if ( verb == "view" )
		{
			if ( token != "overview" && token != "modules" && token != "entities" && token != "physics" && token != "network" && token != "hud" ) return;
			if ( seconds != 60 && seconds != 300 && seconds != 900 ) return;
			if ( lease is null )
			{
				lease = new SUPerfLease { Viewer = caller, Actor = id };
				_viewers[caller.Id] = lease;
				host.State.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, id, caller.DisplayName, "performance", "view", null, "success", "Opened Performance." );
			}
			if ( lease.Tab != token || lease.Hud != (action == "hud" || action == "freshHud") || lease.Seconds != seconds || action == "fresh" || action == "freshHud" )
			{
				lease.Last = null;
				lease.Packet = null;
			}
			lease.Tab = token;
			lease.Hud = action == "hud" || action == "freshHud";
			lease.Seconds = seconds;
			lease.Until = RealTime.NowDouble + 7;
			return;
		}
		SUPerfActions.Run( host, caller, id, lease, verb, token, action );
	}

	/// <summary>How much of the time between updates went to the physics step lately, 0 to 1; -1 when not measured.</summary>
	public double PhysicsShare( double cutoff ) => History.Share( 21, 24, cutoff );

	public void BeginFrame()
	{
		Frame++;
		Stages.Refresh();
		_physicsAt = Stages.PhysicsTotal;
		_scriptAt = ScriptMs;
		_frameAt = RealTime.NowDouble;
	}

	public void Update( SuperuserHost host )
	{
		if ( _pending ) Dispatch( host.State );
		if ( Job is not null ) SUPerfActions.Advance( host );
		if ( Transfer is not null )
		{
			if ( _viewers.ContainsKey( Transfer.Viewer.Id ) && _viewers[Transfer.Viewer.Id] == Transfer ) SUPerfActions.Transfer( host, Transfer );
			else Transfer.Report = null;
			if ( Transfer.Report is null ) Transfer = null;
		}
		var now = RealTime.NowDouble;
		if ( _start == 0 ) { Stages.Attach( host.Scene, this ); _start = now; return; }
		// A struggling server spikes every second. Its spikes share a scan instead of keeping one running all the time.
		if ( _scanning is null && (Survey is null || now - Survey.Time >= Math.Min( 2, ScanSeconds )) && (_captures.Count > 0 || _viewers.Count > 0 && (Survey is null || now - Survey.Time >= ScanSeconds)) )
			_scanning = new SUPerfSurvey( host, now );
		// One spike a frame, so a module that reads spike 0 in its event gets the spike it was told about.
		if ( _captures.Count > 0 && Survey is not null && _captures[0]["at"].GetValue<double>() <= Survey.Started ) Capture( host );
		var stop = now + _slice;
		var turn = _turns.Next( Network.Busy, Report is not null, Survey is not null && (_publishing is not null || _publish.Count > 0), _scanning is not null );
		if ( turn == SUPerfTurns.Connections ) Network.Advance( host.State, now, stop );
		if ( turn == SUPerfTurns.Report ) SUPerfActions.AdvanceReport( host, stop );
		if ( turn == SUPerfTurns.Pages ) Stream( host, now, stop );
		if ( turn != SUPerfTurns.Scan || !_scanning.Advance( host, stop ) ) return;
		_previousScan = Survey;
		Survey = _scanning;
		_scanning = null;
	}

	// The time between frames includes the server's sleep. Only charge the active scene stage.
	public void EndFrame( SuperuserHost host )
	{
		if ( host.State is not null ) host.State.Modules.Settle();
		if ( _frameAt == 0 || _start == 0 ) return;
		var now = RealTime.NowDouble;
		var gap = _lastEnd > 0 ? (_frameAt - _lastEnd) * 1000 : 0;
		_lastEnd = now;
		var ms = (now - _frameAt) * 1000;
		_longest = Math.Max( _longest, gap + ms );
		_frameAt = 0;
		var script = ScriptMs - _scriptAt;
		_measuredScript += script;
		_frames.Add( ms );
		if ( _frames.Waiting >= 64 ) _frames.Flush( Distribution, now );
		// Include sleep in the outside gap; it cannot be attributed to any particular RPC.
		if ( gap > _limit && gap > _captured && SUPerfFrames.Outside( gap, Budget, SpikeLimit ) )
		{
			_outside = true;
			_captured = gap;
			_spikeTime = now;
		}
		if ( ms > _limit && ms > _captured && SUPerfFrames.Spike( ms, Budget, SpikeLimit ) )
		{
			_outside = false;
			_captured = ms;
			_spikeTime = now;
			_spikePhysics = Stages.PhysicsTotal - _physicsAt;
			_spikeScript = script;
			_costs = Costs( host );
		}
		var elapsed = now - _start;
		if ( elapsed < 1 ) return;
		// Before anything can fail: a round that does is tried again in a second, not every frame
		_start = now;
		var target = host.Scene.FixedUpdateFrequency;
		Budget = target > 0 ? 1000.0 / target : -1;
		_frames.Flush( Distribution, now );
		Distribution.Roll( now, _frames );
		if ( _viewers.Count > 0 ) Network.Begin();
		else Network.Idle( now );
		var settings = host.State.Settings.Registry;
		SpikeLimit = settings.Number( SuperuserCoreSettings.Spike );
		Warning = settings.Number( SuperuserCoreSettings.Load );
		_ownerAlerts = settings.Value( SuperuserCoreSettings.Performance ) == "true";
		Alerts = _ownerAlerts;
		Cooldown = settings.Number( SuperuserCoreSettings.AlertPeriod );
		ClusterSize = 5;
		FastSpeed = 750;
		ScanSeconds = 3;
		AlertText = "Performance";
		foreach ( var module in host.State.Modules.Scripts.Active )
		{
			var hooks = module.Profiler;
			if ( hooks is null || module.Failed ) continue;
			hooks.Roll( now, elapsed, Ticks );
			if ( hooks.Rules.ContainsKey( "spikeMs" ) ) SpikeLimit = hooks.Rules["spikeMs"];
			if ( hooks.Rules.ContainsKey( "warningPct" ) ) Warning = hooks.Rules["warningPct"];
			if ( hooks.Rules.ContainsKey( "alerts" ) ) Alerts = _ownerAlerts && hooks.Rules["alerts"] == 1;
			if ( hooks.Rules.ContainsKey( "clusterSize" ) ) ClusterSize = (int)hooks.Rules["clusterSize"];
			if ( hooks.Rules.ContainsKey( "fastSpeed" ) ) FastSpeed = hooks.Rules["fastSpeed"];
			if ( hooks.Rules.ContainsKey( "scanSec" ) ) ScanSeconds = hooks.Rules["scanSec"];
			if ( hooks.Rules.ContainsKey( "cooldownSec" ) ) Cooldown = hooks.Rules["cooldownSec"];
			if ( hooks.Alert != "" ) AlertText = hooks.Alert;
		}
		host.State.Modules.Addons.Roll( now, elapsed, Ticks );
		_limit = SpikeLimit < 0 ? SUPerfFrames.DefaultLimit( Budget ) : SpikeLimit;
		var avg = _frames.Total / _frames.Count;
		var load = SUPerfFrames.Load( _frames.Total, elapsed );
		if ( _captured > 0 )
		{
			if ( _captures.Count == 8 ) Capture( host );
			var spike = MeasuredSpike();
			_lastReason = spike["cause"].ToString();
			_captures.Add( spike );
		}
		History.Begin( now );
		History.Set( 1, Ticks / elapsed );
		History.Set( 2, target );
		History.Set( 3, avg );
		History.Set( 4, _frames.Peak );
		History.Set( 5, _frames.P99() );
		History.Set( 6, _measuredScript / _frames.Count );
		_measuredScript = 0;
		var scanned = Survey is not null && !Stale( Survey, now );
		History.Set( 7, scanned ? Survey.Awake : -1 );
		History.Set( 8, scanned ? Survey.Bodies : -1 );
		History.Set( 9, scanned ? Survey.Entities : -1 );
		History.Set( 10, Network.In );
		History.Set( 11, Network.Out );
		History.Set( 12, _frames.Count / elapsed );
		History.Set( 13, Network.Ping );
		History.Set( 14, _captured );
		History.Set( 15, scanned ? Survey.Props : -1 );
		History.Set( 16, scanned ? Survey.Ragdolls : -1 );
		History.Set( 17, scanned ? Survey.Particles : -1 );
		History.Set( 18, scanned ? Survey.Decals : -1 );
		History.Set( 19, scanned ? Survey.Joints : -1 );
		History.Set( 20, scanned && Survey.Ownership ? Survey.Npcs : -1 );
		History.Set( 21, Stages.PhysicsMs );
		History.Set( 22, Stages.StepMs );
		History.Set( 23, Stages.SceneMs );
		History.Set( 24, elapsed * 1000 / _frames.Count );
		_slice = _frames.Count < 25 * elapsed ? 0.0005 : 0.00025;
		History.Set( 25, !scanned ? -1 : Survey.Limited ? 1 : 0 );
		History.Set( 26, Survey is null ? -1 : now - Survey.Time );
		History.Set( 27, load );
		History.Set( 28, _longest );
		_longest = 0;
		Stages.Clear();
		_previous = Health;
		if ( _captured > 0 ) _criticalUntil = now + 10;
		Health = SUPerfFrames.Health( load, 100, now < _criticalUntil, Warning );
		if ( _previous != Health ) _pending = true;
		_badSeconds = Warning > 0 && load > Warning ? _badSeconds + 1 : 0;
		// The first half minute is the map and players loading in
		var felt = _hitches.Felt( _captured, now );
		if ( Alerts && History.Rolls > 30 && (_badSeconds >= 5 || felt) && now - _lastAlert >= Cooldown )
		{
			_lastAlert = now;
			host.State.TellHolders( host, SuperuserPermissions.PerformanceView, $"{AlertText}: {Health} · {Math.Round( Math.Max( _frames.Peak, _captured ), 1 )} ms peak. " + (_captured > 0 ? _lastReason : "See the timeline.") );
		}
		Ticks = 0;
		_frames.Clear();
		_captured = 0;
		// A round that takes longer than a second is finished, not started over.
		if ( _publishing is not null || _publish.Count > 0 ) return;
		_pages.Clear();
		foreach ( var lease in _viewers.Values ) _publish.Enqueue( lease );
	}

	void Dispatch( SuperuserHostState state )
	{
		_pending = false;
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( _signal > 0 && script.Listens( "profiler.spike" ) ) script.Observer( "profiler.spike", new List<SBValue> { SBDataValue.Number( _signal ), SBDataValue.Int( _signalAwake ) } );
			if ( _previous != Health && script.Listens( "profiler.health" ) ) script.Observer( "profiler.health", new List<SBValue> { SBDataValue.Text( _previous ), SBDataValue.Text( Health ) } );
		}
		_signal = 0;
		_previous = Health;
	}

	JsonObject MeasuredSpike()
	{
		var spike = new JsonObject();
		spike["at"] = JsonValue.Create( _spikeTime );
		spike["ms"] = JsonValue.Create( Math.Round( _captured, 3 ) );
		if ( _outside )
		{
			spike["modules"] = new JsonArray();
			spike["part"] = JsonValue.Create( "outside" );
			spike["cause"] = JsonValue.Create( SUPerfReason.Describe( spike ) );
			return spike;
		}
		// Handed over, not shared: a list stays in its report, even one that an error cut short
		spike["modules"] = _costs ?? new JsonArray();
		_costs = null;
		var game = Math.Max( 0, _captured - _spikeScript - _spikePhysics );
		var window = History.Length( 20 );
		var normalPhysics = Math.Max( 0, History.Bucket( 0, window, 21, false ) );
		var normalScript = Math.Max( 0, History.Bucket( 0, window, 6, false ) );
		var normalGame = Math.Max( 0, History.Bucket( 0, window, 3, false ) - normalPhysics - normalScript );
		spike["physicsMs"] = JsonValue.Create( Math.Round( _spikePhysics, 3 ) );
		spike["scriptMs"] = JsonValue.Create( Math.Round( _spikeScript, 3 ) );
		spike["gameMs"] = JsonValue.Create( Math.Round( game, 3 ) );
		spike["normalPhysicsMs"] = JsonValue.Create( Math.Round( normalPhysics, 3 ) );
		spike["normalScriptMs"] = JsonValue.Create( Math.Round( normalScript, 3 ) );
		spike["normalGameMs"] = JsonValue.Create( Math.Round( normalGame, 3 ) );
		spike["part"] = JsonValue.Create( SUPerfReason.Dominant( _spikePhysics, _spikeScript, game, normalPhysics, normalScript, normalGame ) );
		spike["cause"] = JsonValue.Create( SUPerfReason.Describe( spike ) );
		return spike;
	}

	void Capture( SuperuserHost host )
	{
		var spike = _captures[0];
		_captures.RemoveAt( 0 );
		if ( Survey is null || Survey.Started < spike["at"].GetValue<double>() )
		{
			spike["limited"] = JsonValue.Create( true );
			spike["clusters"] = new JsonArray();
			spike["models"] = new JsonArray();
			spike["players"] = new JsonArray();
			spike["components"] = new JsonArray();
			Store( host, spike, -1 );
			return;
		}
		spike["scanTime"] = JsonValue.Create( Survey.Time );
		spike["scanStart"] = JsonValue.Create( Survey.Started );
		var offset = Survey.Time - spike["at"].GetValue<double>();
		spike["scanOffsetSec"] = JsonValue.Create( Math.Round( offset, 3 ) );
		spike["change"] = _previousScan is null || Survey.Time - _previousScan.Time > 10 || Survey.Limited || _previousScan.Limited ? null : JsonValue.Create( Survey.Entities - _previousScan.Entities );
		spike["models"] = Survey.Rows( Survey.Models, 3 );
		// Its owner may have vanished since the scan began.
		if ( Survey.Clusters.Count > 0 && !Survey.Clusters[0].Hidden( host.State ) && SUPerfReason.LikelyPile( spike["part"].ToString(), Survey.Clusters[0].Awake, Survey.Awake, Survey.Limited, offset ) )
		{
			var pile = Survey.Clusters[0];
			spike["likelyPile"] = JsonValue.Create( pile.Name );
			if ( Survey.Ownership && pile.Primary != "" ) spike["likelyOwner"] = JsonValue.Create( pile.Primary );
		}
		spike["awake"] = JsonValue.Create( Survey.Awake );
		spike["total"] = JsonValue.Create( Survey.Entities );
		spike["limited"] = JsonValue.Create( Survey.Limited );
		spike["clusters"] = Survey.Rows( Survey.Clusters, 3 );
		spike["players"] = Survey.Rows( Survey.Players, 3 );
		spike["components"] = Survey.Rows( Survey.Components, 5 );
		Store( host, spike, Survey.Awake );
	}

	void Store( SuperuserHost host, JsonObject spike, int awake )
	{
		if ( Spikes.Count == 48 ) { Spikes.RemoveAt( 0 ); FirstSpike++; }
		Spikes.Add( spike );
		_signal = spike["ms"].GetValue<double>();
		host.State.Modules.Addons.News.Add( "spike", _signal );
		_signalAwake = awake;
		_pending = true;
		var limited = spike["limited"].GetValue<bool>() ? " · partial survey" : "";
		var context = spike["likelyPile"] is null ? "" : "Likely pile at " + spike["likelyPile"];
		var change = SUPerfReason.Change( spike );
		var around = awake < 0 ? "" : " · Around that time: " + awake + " awake · " + (spike["clusters"] as JsonArray).Count + " clusters · " + spike["total"] + " objects";
		host.State.Activity.Performance( host.State, "Frame spike · " + _signal + " ms · " + spike["cause"] + (context == "" ? "" : " · " + context) + around + (change == "" ? "" : " · " + change) + limited );
	}

	JsonArray Costs( SuperuserHost host )
	{
		var modules = host.State.Modules;
		var profilers = new Dictionary<string, SBPerfHooks>();
		foreach ( var script in modules.Scripts.Active ) if ( script.Profiler is not null ) profilers[script.Program.Id] = script.Profiler;
		foreach ( var entry in modules.Entries() )
			if ( entry.External && entry.IsRunning && modules.Addons.Profiler( entry.Id ) is SBPerfHooks profiler ) profilers[entry.Id] = profiler;
		var names = profilers.Keys.Where( id => profilers[id].Frame == Frame && profilers[id].LastFrame > 0 ).ToList();
		names.Sort( ( a, b ) => profilers[b].LastFrame.CompareTo( profilers[a].LastFrame ) );
		var costs = new JsonArray();
		for ( int i = 0; i < Math.Min( names.Count, 5 ); i++ )
		{
			var cost = new JsonObject();
			cost["name"] = JsonValue.Create( names[i] );
			cost["ms"] = JsonValue.Create( Math.Round( profilers[names[i]].LastFrame, 4 ) );
			costs.Add( cost );
		}
		return costs;
	}

	readonly SUPerfHitches _hitches = new SUPerfHitches();
	readonly List<SUPerfDelivery> _pages = new List<SUPerfDelivery>();
	SUPerfLease _publishing;
	SUPerfDelivery _building;

	void Stream( SuperuserHost host, double now, double stop )
	{
		// No viewer is looked at while a shared page is being prepared. Access is checked again for every message.
		if ( _building is not null && _building.Current( host ) )
		{
			while ( !_building.Done && RealTime.NowDouble < stop ) _building.Advance( host );
			if ( _building.Done ) _building = null;
			return;
		}
		_building = null;
		var lease = _publishing ?? _publish.Dequeue();
		_publishing = null;
		var id = lease.Viewer.Id;
		if ( !_viewers.ContainsKey( id ) || _viewers[id] != lease ) return;
		if ( !lease.Viewer.IsActive || host.State.FindPlayer( lease.Actor ) != lease.Viewer || lease.Until <= now || !host.State.Has( lease.Actor, SuperuserPermissions.PerformanceView ) )
		{
			_viewers.Remove( id );
			if ( lease.Viewer.IsActive ) host.SendProfile( lease.Viewer, "{}" );
			return;
		}
		var details = host.State.Has( lease.Actor, SuperuserPermissions.ModulesView ) || host.State.Has( lease.Actor, SuperuserPermissions.ModulesManage );
		if ( lease.Packet is not null && !(lease.Sending.Current( host ) && lease.Sending.Matches( lease, details )) ) lease.Packet = null;
		if ( lease.Packet is null )
		{
			SUPerfDelivery page = null;
			for ( int i = _pages.Count - 1; i >= 0; i-- )
			{
				var candidate = _pages[i];
				if ( !candidate.Current( host ) ) { _pages.RemoveAt( i ); continue; }
				if ( candidate.Matches( lease, details ) ) { page = candidate; break; }
			}
			if ( page is null )
			{
				_building = new SUPerfDelivery( host, lease, details );
				_pages.Add( _building );
				_publishing = lease;
				return;
			}
			var last = lease.Last;
			var same = last is not null && last.Matches( lease, details ) && last.Hidden == page.Hidden;
			lease.Sending = page;
			lease.Packet = new SUPerfPacket( page.Page, same ? last.Page : null, last is not null && !same, SUPerfSnapshot.Access( host, lease ).ToJsonString() );
		}
		var text = lease.Packet.Next();
		if ( lease.Packet.Done )
		{
			lease.Packet = null;
			lease.Accept( lease.Sending );
		}
		else _publishing = lease;
		host.SendProfile( lease.Viewer, text );
	}
}
