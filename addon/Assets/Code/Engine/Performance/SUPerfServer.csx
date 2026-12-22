public sealed class SUPerfServer
{
	public SUPerfWindow History = new SUPerfWindow( SUPerfWindow.Fields.Length );
	public SUPerfSurvey Survey;
	public SUPerfStages Stages = new SUPerfStages();
	public SUPerfNetwork Network = new SUPerfNetwork();
	public List<JsonObject> Spikes = new List<JsonObject>();
	public string Health = "Healthy";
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
	double _last;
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

	public void Update( SuperuserHost host )
	{
		// Events run on a later update, outside both the sampler and snapshot construction.
		if ( _pending ) Dispatch( host.State );
		var now = RealTime.NowDouble;
		if ( _start == 0 ) { Stages.Attach( host.Scene ); _start = now; _last = now; return; }
		var ms = (now - _last) * 1000;
		_last = now;
		_frames.Add( ms );
		var target = host.Scene.FixedUpdateFrequency;
		Budget = target > 0 ? 1000.0 / target : -1;
		if ( _captured == 0 && SUPerfFrames.Spike( ms, Budget, SpikeLimit ) ) Capture( host, ms, now );
		Frame++;
		var elapsed = now - _start;
		if ( elapsed < 1 ) return;
		if ( Survey is null || now - Survey.Time >= 3 ) Survey = new SUPerfSurvey( host, now );
		Network.Sample( host.State, elapsed );
		var scriptTime = 0.0;
		SpikeLimit = -1;
		Warning = 100;
		Alerts = true;
		foreach ( var module in host.State.Modules.Scripts.Active )
		{
			var hooks = module.Profiler;
			if ( hooks is null || module.Failed ) continue;
			hooks.Roll( now );
			scriptTime += hooks.Total.LastTotal;
			if ( hooks.Rules.ContainsKey( "spikeMs" ) ) SpikeLimit = hooks.Rules["spikeMs"];
			if ( hooks.Rules.ContainsKey( "warningPct" ) ) Warning = hooks.Rules["warningPct"];
			if ( hooks.Rules.ContainsKey( "alerts" ) ) Alerts = hooks.Rules["alerts"] == 1;
		}
		var avg = _frames.Total / _frames.Count;
		History.Begin( now );
		History.Set( 1, Ticks / elapsed );
		History.Set( 2, target );
		History.Set( 3, avg );
		History.Set( 4, _frames.Peak );
		History.Set( 5, _frames.P99 );
		History.Set( 6, scriptTime / _frames.Count );
		History.Set( 7, Survey.Awake );
		History.Set( 8, Survey.Bodies );
		History.Set( 9, Survey.Entities );
		History.Set( 10, Network.In );
		History.Set( 11, Network.Out );
		History.Set( 12, _frames.Count / elapsed );
		History.Set( 13, Network.Ping );
		History.Set( 14, _captured );
		History.Set( 15, Survey.Props );
		History.Set( 16, Survey.Ragdolls );
		History.Set( 17, Survey.Particles );
		History.Set( 18, Survey.Decals );
		History.Set( 19, Survey.Joints );
		History.Set( 20, Survey.Ownership ? Survey.Npcs : -1 );
		History.Set( 21, Stages.PhysicsMs );
		History.Set( 22, Stages.StepMs );
		History.Set( 23, Stages.SceneMs );
		Stages.Clear();
		_previous = Health;
		Health = SUPerfFrames.Health( avg, Budget, _captured > 0, Warning );
		_signal = _captured;
		_signalAwake = Survey.Awake;
		_pending = _previous != Health || _signal > 0;
		if ( Alerts && Health != "Healthy" && now - _lastAlert >= 60 )
		{
			_lastAlert = now;
			host.State.TellHolders( host, SuperuserPermissions.PerformanceView, $"Performance: {Health} · {Math.Round( _frames.Peak, 1 )} ms peak. See the timeline." );
		}
		_start = now;
		Ticks = 0;
		_frames.Clear();
		_captured = 0;
		if ( _viewers.Count > 0 ) Stream( host, now );
	}

	void Dispatch( SuperuserHostState state )
	{
		_pending = false;
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( _signal > 0 && script.Listens( "profiler.spike" ) ) script.Observer( "profiler.spike", new List<SBValue> { SBDataValue.Number( _signal ), SBDataValue.Int( _signalAwake ) } );
			if ( _previous != Health && script.Listens( "profiler.health" ) ) script.Observer( "profiler.health", new List<SBValue> { SBDataValue.Text( _previous ), SBDataValue.Text( Health ) } );
		}
	}

	void Capture( SuperuserHost host, double ms, double now )
	{
		// Coalesce a sustained hitch into its first crossing per sample; never rescan every frame.
		_captured = ms;
		Survey = new SUPerfSurvey( host, now );
		var spike = new JsonObject();
		spike["at"] = JsonValue.Create( now );
		spike["ms"] = JsonValue.Create( Math.Round( ms, 3 ) );
		spike["awake"] = JsonValue.Create( Survey.Awake );
		spike["total"] = JsonValue.Create( Survey.Entities );
		spike["limited"] = JsonValue.Create( Survey.Limited );
		spike["clusters"] = Survey.Rows( Survey.Clusters, 3, null );
		spike["players"] = Survey.Rows( Survey.Players, 3, null );
		spike["components"] = Survey.Rows( Survey.Components, 5, null );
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
		spike["modules"] = costs;
		if ( Spikes.Count == 48 ) Spikes.RemoveAt( 0 );
		Spikes.Add( spike );
		host.State.Activity.Performance( host.State, $"Frame spike · {Math.Round( ms, 1 )} ms · {Survey.Awake} awake · {Survey.Clusters.Count} clusters · {Survey.Entities} entities" );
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
