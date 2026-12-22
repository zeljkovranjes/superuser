public sealed class SUPerfServer
{
	public SUPerfWindow History = new SUPerfWindow( SUPerfWindow.Fields.Length );
	public SUPerfSurvey Survey;
	public SUPerfStages Stages = new SUPerfStages();
	public SUPerfNetwork Network = new SUPerfNetwork();
	public List<JsonObject> Spikes = new List<JsonObject>();
	public string Health = "Healthy";
	public SUPerfDistribution Distribution = new SUPerfDistribution();
	public double ScriptMs;
	public int ClusterSize = 5;
	public double FastSpeed = 750;
	public double ScanSeconds = 3;
	public double Cooldown = 60;
	public SUPerfJob Job;
	public SUPerfLease Transfer;
	public bool ReportDetails;
	public bool FreezeRequested;
	public SUPerfLease CommandLease;
	public SUPerfTarget CommandTarget;
	public SBInstance CommandModule;
	public string AlertText = "Performance";
	double _frameAt;
	double _criticalUntil;
	double _spikeTime;
	int _badSeconds;
	SUPerfSurvey _scanning;
	SUPerfSurvey _previousScan;
	JsonArray _costs;
	JsonObject _capture;
	bool _publish;
	public int Frame;
	public int Ticks;
	public double Budget;
	public double SpikeLimit = -1;
	public double Warning = 100;
	public bool Alerts = true;
	public double LastExport = -60;
	SUPerfFrames _frames = new SUPerfFrames();
	Dictionary<Guid, SUPerfLease> _viewers = new Dictionary<Guid, SUPerfLease>();
	List<Guid> _expired = new List<Guid>();
	double _start;

	double _captured;
	double _lastAlert = -60;
	bool _pending;
	string _previous = "Healthy";
	double _signal;
	int _signalAwake;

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
			lease.Tab = token;
			lease.Hud = action == "hud";
			lease.Seconds = seconds;
			lease.Until = RealTime.NowDouble + 7;
			return;
		}
		SUPerfActions.Run( host, caller, id, lease, verb, token, action );
	}

	public void BeginFrame()
	{
		Frame++;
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
		if ( _start == 0 ) { Stages.Attach( host.Scene ); _start = now; return; }
		if ( _scanning is null && (_capture is not null || _captured > 0 || _viewers.Count > 0 && (Survey is null || now - Survey.Time >= ScanSeconds)) )
			_scanning = new SUPerfSurvey( host, now );
		if ( _scanning is not null && _scanning.Advance( host ) )
		{
			_previousScan = Survey;
			Survey = _scanning;
			_scanning = null;
			if ( _capture is not null ) Capture( host );
		}
		if ( _publish && Survey is not null )
		{
			_publish = false;
			if ( _viewers.Count > 0 ) Stream( host, now );
		}
	}

	// The time between frames includes the server's sleep. Only charge the active scene stage.
	public void EndFrame( SuperuserHost host )
	{
		if ( _frameAt == 0 || _start == 0 ) return;
		var now = RealTime.NowDouble;
		var ms = (now - _frameAt) * 1000;
		_frameAt = 0;
		_frames.Add( ms );
		Distribution.Add( ms );
		var target = host.Scene.FixedUpdateFrequency;
		Budget = target > 0 ? 1000.0 / target : -1;
		if ( ms > _captured && SUPerfFrames.Spike( ms, Budget, SpikeLimit ) )
		{
			_captured = ms;
			_spikeTime = now;
			_costs = Costs( host );
		}
		var elapsed = now - _start;
		if ( elapsed < 1 ) return;
		Distribution.Roll( now, _frames );
		if ( _viewers.Count > 0 ) Network.Sample( host.State, elapsed );
		else Network.Idle();
		var scriptTime = 0.0;
		var settings = host.State.Settings.Registry;
		SpikeLimit = settings.Number( SuperuserCoreSettings.Spike );
		Warning = settings.Number( SuperuserCoreSettings.Load );
		Alerts = settings.Value( SuperuserCoreSettings.Performance ) == "true";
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
			scriptTime += hooks.Total.LastTotal;
			if ( hooks.Rules.ContainsKey( "spikeMs" ) ) SpikeLimit = hooks.Rules["spikeMs"];
			if ( hooks.Rules.ContainsKey( "warningPct" ) ) Warning = hooks.Rules["warningPct"];
			if ( hooks.Rules.ContainsKey( "alerts" ) ) Alerts = hooks.Rules["alerts"] == 1;
			if ( hooks.Rules.ContainsKey( "clusterSize" ) ) ClusterSize = (int)hooks.Rules["clusterSize"];
			if ( hooks.Rules.ContainsKey( "fastSpeed" ) ) FastSpeed = hooks.Rules["fastSpeed"];
			if ( hooks.Rules.ContainsKey( "scanSec" ) ) ScanSeconds = hooks.Rules["scanSec"];
			if ( hooks.Rules.ContainsKey( "cooldownSec" ) ) Cooldown = hooks.Rules["cooldownSec"];
			if ( hooks.Alert != "" ) AlertText = hooks.Alert;
		}
		var avg = _frames.Total / _frames.Count;
		History.Begin( now );
		History.Set( 1, Ticks / elapsed );
		History.Set( 2, target );
		History.Set( 3, avg );
		History.Set( 4, _frames.Peak );
		History.Set( 5, _frames.P99 );
		History.Set( 6, scriptTime / _frames.Count );
		var scanned = Survey is not null && now - Survey.Time < ScanSeconds + 3;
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
		History.Set( 25, !scanned ? -1 : Survey.Limited ? 1 : 0 );
		History.Set( 26, scanned ? now - Survey.Time : -1 );
		Stages.Clear();
		_previous = Health;
		if ( _captured > 0 )
		{
			_criticalUntil = now + 10;
			if ( _capture is not null ) Capture( host );
			_capture = new JsonObject();
			_capture["at"] = JsonValue.Create( _spikeTime );
			_capture["ms"] = JsonValue.Create( Math.Round( _captured, 3 ) );
			_capture["modules"] = _costs;
			if ( Survey is not null && Survey.Time >= _spikeTime ) Capture( host );
		}
		Health = SUPerfFrames.Health( avg, Budget, now < _criticalUntil, Warning );
		if ( _previous != Health ) _pending = true;
		_badSeconds = Warning > 0 && avg > Budget * Warning / 100 ? _badSeconds + 1 : 0;
		if ( Alerts && (_badSeconds >= 5 || _captured > 100) && now - _lastAlert >= Cooldown )
		{
			_lastAlert = now;
			host.State.TellHolders( host, SuperuserPermissions.PerformanceView, $"{AlertText}: {Health} · {Math.Round( _frames.Peak, 1 )} ms peak. See the timeline." );
		}
		_start = now;
		Ticks = 0;
		_frames.Clear();
		_captured = 0;
		_publish = _viewers.Count > 0 && scanned;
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

	void Capture( SuperuserHost host )
	{
		var spike = _capture;
		_capture = null;
		if ( Survey is null )
		{
			spike["cause"] = JsonValue.Create( "Survey in progress" );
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
		var delta = _previousScan is null ? 0 : Survey.Entities - _previousScan.Entities;
		spike["change"] = _previousScan is null ? null : JsonValue.Create( delta );
		spike["models"] = Survey.Rows( Survey.Models, 3, null );
		var costs = spike["modules"] as JsonArray;
		var cause = delta >= 10 ? $"{delta} more entities" : costs.Count > 0 && costs[0]["ms"].GetValue<double>() > 2 ? "Busy module: " + costs[0]["name"] :
			Survey.Clusters.Count > 0 ? "Active pile: " + Survey.Clusters[0].Name : "No clear cause";
		spike["cause"] = JsonValue.Create( cause );
		spike["awake"] = JsonValue.Create( Survey.Awake );
		spike["total"] = JsonValue.Create( Survey.Entities );
		spike["limited"] = JsonValue.Create( Survey.Limited );
		spike["clusters"] = Survey.Rows( Survey.Clusters, 3, null );
		spike["players"] = Survey.Rows( Survey.Players, 3, null );
		spike["components"] = Survey.Rows( Survey.Components, 5, null );
		Store( host, spike, Survey.Awake );
	}

	void Store( SuperuserHost host, JsonObject spike, int awake )
	{
		if ( Spikes.Count == 48 ) Spikes.RemoveAt( 0 );
		Spikes.Add( spike );
		_signal = spike["ms"].GetValue<double>();
		_signalAwake = awake;
		_pending = true;
		var limited = spike["limited"].GetValue<bool>() ? " · partial survey" : "";
		host.State.Activity.Performance( host.State, "Frame spike · " + _signal + " ms · " + (spike["awake"]?.ToString() ?? "—") + " awake · " + (spike["clusters"] as JsonArray).Count + " clusters · " + (spike["total"]?.ToString() ?? "—") + " entities · " + spike["cause"] + limited );
	}

	JsonArray Costs( SuperuserHost host )
	{
		var scripts = new List<SBInstance>();
		foreach ( var script in host.State.Modules.Scripts.Active )
			if ( script.Profiler is not null && script.Profiler.Frame == Frame && script.Profiler.LastFrame > 0 ) scripts.Add( script );
		scripts.Sort( ( a, b ) => b.Profiler.LastFrame.CompareTo( a.Profiler.LastFrame ) );
		var costs = new JsonArray();
		for ( int i = 0; i < Math.Min( scripts.Count, 5 ); i++ )
		{
			var cost = new JsonObject();
			cost["name"] = JsonValue.Create( scripts[i].Program.Id );
			cost["ms"] = JsonValue.Create( Math.Round( scripts[i].Profiler.LastFrame, 4 ) );
			costs.Add( cost );
		}
		return costs;
	}

	void Stream( SuperuserHost host, double now )
	{
		foreach ( var lease in _viewers.Values )
		{
			if ( !lease.Viewer.IsActive || host.State.FindPlayer( lease.Actor ) != lease.Viewer || lease.Until <= now || !host.State.Has( lease.Actor, SuperuserPermissions.PerformanceView ) )
			{
				_expired.Add( lease.Viewer.Id );
				if ( lease.Viewer.IsActive ) host.SendProfile( lease.Viewer, "{}" );
				continue;
			}
			var data = SUPerfSnapshot.Build( host, lease, lease.Seconds );
			host.SendProfile( lease.Viewer, data.ToJsonString() );
		}
		foreach ( var key in _expired ) _viewers.Remove( key );
		_expired.Clear();
	}
}
