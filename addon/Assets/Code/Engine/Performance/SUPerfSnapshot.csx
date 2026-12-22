public sealed class SUPerfLease
{
	public string Actor;
	public Connection Viewer;
	public double Until;
	public string Tab;
	public int Seconds;
	public bool Hud;
	public Dictionary<string, SUPerfTarget> Targets = new Dictionary<string, SUPerfTarget>();
	public HashSet<string> Actions = new HashSet<string>();
	public double LastAction;
	public string Confirm;
	public string ConfirmVerb;
	public double ConfirmUntil;
	public SUPerfTarget ConfirmTarget;
	public string Report;
	public string Format;
	public int Cursor;
	public double SendAt;
	Dictionary<string, string> _stable = new Dictionary<string, string>();
	Dictionary<string, double> _until = new Dictionary<string, double>();
	List<string> _expired = new List<string>();
	public SUPerfTarget Resolve( string token, double now ) => _until.ContainsKey( token ) && _until[token] > now ? Targets[token] : null;

	public void Rotate()
	{
		var now = RealTime.NowDouble;
		_stable.Clear();
		foreach ( var key in Targets.Keys )
		{
			if ( _until[key] <= now ) { _expired.Add( key ); continue; }
			var target = Targets[key];
			var identity = target.Kind + ":" + (target.Stable ?? target.Key);
			if ( !_stable.ContainsKey( identity ) || _until[key] > _until[_stable[identity]] ) _stable[identity] = key;
		}
		foreach ( var key in _expired ) { Targets.Remove( key ); _until.Remove( key ); }
		_expired.Clear();
		Actions.Clear();
	}
	public string Offer( SUPerfTarget target )
	{
		var identity = target.Kind + ":" + (target.Stable ?? target.Key);
		var key = _stable.ContainsKey( identity ) ? _stable[identity] : null;
		if ( key is not null )
		{
			var old = Targets[key];
			if ( old.Player != target.Player || old.Module != target.Module || old.Project != target.Project || target.Kind == "cluster" && target != old ) key = null;
		}
		key ??= Guid.NewGuid().ToString();
		_stable[identity] = key;
		Targets[key] = target;
		_until[key] = RealTime.NowDouble + 15;
		return key;
	}
}

public static class SUPerfSnapshot
{
	const string Missing = "Frame = active scene stage. Load = active scene work / elapsed time. Outside spikes are gaps between scene stages, including sleep. Spike game time is the remaining active time after physics and sBreen. P99 resolution: 0.01 ms. Interval includes sleep. Scene = variable updates only. Physics includes stage hooks. Script = exclusive handler time. Module avg = ms per tick; peak = slowest call. Deep pairs = sampled overlaps over 2 units (128 probes). Joints = joint components. Ragdolls estimated from ModelPhysics. Entities = dynamic roots. Jitter = ping change. Loss estimated from connection quality. Unavailable: contact count, C# and assembly time, network CPU, external RPCs, heap, allocations and GC. Spike surveys are nearby samples, not exact-tick attribution.";
	// Never release a cached identity after the player has vanished. Private keys stay on the server.
	public static bool Hidden( SuperuserHostState state, JsonNode row )
	{
		if ( row["subjects"] is JsonArray ids ) foreach ( var id in ids ) if ( state.Vanish.IsVanished( id.ToString() ) ) return true;
		return false;
	}
	public static JsonObject VisibleSpike( SuperuserHostState state, JsonObject spike )
	{
		var copy = spike.DeepClone() as JsonObject;
		CleanRows( state, copy["players"] as JsonArray );
		CleanRows( state, copy["models"] as JsonArray );
		var clusters = copy["clusters"] as JsonArray;
		if ( clusters.Count > 0 && Hidden( state, clusters[0] ) ) { copy.Remove( "likelyOwner" ); copy.Remove( "likelyPile" ); }
		CleanRows( state, clusters );
		return copy;
	}
	static void CleanRows( SuperuserHostState state, JsonArray rows )
	{
		for ( int i = rows.Count - 1; i >= 0; i-- )
		{
			if ( Hidden( state, rows[i] ) ) rows.RemoveAt( i );
			else (rows[i] as JsonObject).Remove( "subjects" );
		}
	}

	public static JsonObject Build( SuperuserHost host, SUPerfLease lease, int seconds )
	{
		var state = host.State;
		var server = state.Performance;
		var survey = server.Survey;
		var history = server.History;
		var report = lease is null;
		var tab = report ? "all" : lease.Tab;
		var count = history.Length( seconds );
		var data = new JsonObject();
		var limited = false;
		var details = report ? server.ReportDetails : state.Has( lease.Actor, SuperuserPermissions.ModulesView ) || state.Has( lease.Actor, SuperuserPermissions.ModulesManage );
		var info = server.Distribution.Stats( seconds );
		info["ownership"] = JsonValue.Create( survey.Ownership ? "Recorded spawns" : "Network owner estimate" );
		info["scanStart"] = JsonValue.Create( survey.Started );
		info["clusterSize"] = JsonValue.Create( server.ClusterSize );
		info["fastSpeed"] = JsonValue.Create( server.FastSpeed );
		info["warningPct"] = JsonValue.Create( server.Warning );
		info["spikeMs"] = JsonValue.Create( server.SpikeLimit < 0 ? SUPerfFrames.DefaultLimit( server.Budget ) : server.SpikeLimit );
		info["name"] = JsonValue.Create( Networking.MapName ?? "" );
		info["health"] = JsonValue.Create( server.Health );
		info["budgetMs"] = server.Budget > 0 ? JsonValue.Create( Math.Round( server.Budget, 3 ) ) : null;
		info["windowSec"] = JsonValue.Create( seconds );
		info["scanTime"] = JsonValue.Create( survey.Time );
		info["stale"] = JsonValue.Create( RealTime.NowDouble - survey.Time > server.ScanSeconds + 3 );
		info["unavailable"] = JsonValue.Create( Missing );
		if ( !report )
		{
			lease.Rotate();
			data["global"] = JsonValue.Create( lease.Offer( survey.AllSpawns ) );
			data["owned"] = JsonValue.Create( survey.Ownership );
			if ( tab == "physics" || tab == "overview" )
			{
				var travel = host.Adapter is not null && host.Adapter.ProfileTravel();
				if ( !travel )
					foreach ( var pawn in host.Scene.GetAllComponents<PlayerController>() )
						if ( pawn.Active && pawn.Network.Owner == lease.Viewer && pawn.GameObject.IsRoot ) { travel = true; break; }
				data["travel"] = JsonValue.Create( travel );
			}
			data["tab"] = JsonValue.Create( tab );
			data["uptime"] = JsonValue.Create( SuperuserHostState.Now() - state.Menu.Started );
			data["now"] = history.Row( 0 );
			data["limit"] = JsonValue.Create( server.SpikeLimit < 0 ? SUPerfFrames.DefaultLimit( server.Budget ) : server.SpikeLimit );
		}
		if ( report || tab == "overview" || tab == "hud" || lease.Hud )
		{
			var timeline = new JsonArray();
			var step = report ? 1 : Math.Max( 1, (int)Math.Ceiling( count / (tab == "overview" ? 100.0 : 32.0) ) );
			for ( int i = (count - 1) / step * step; i >= 0 && count > 0; i -= step )
			{
				if ( report ) timeline.Add( history.Row( i ) );
				else
				{
					var point = new JsonArray();
					point.Add( JsonValue.Create( Math.Round( history.At( i, 0 ), 3 ) ) );
					var n = Math.Min( step, count - i );
					point.Add( JsonValue.Create( Math.Round( history.Bucket( i, n, 3, false ), 3 ) ) );
					point.Add( JsonValue.Create( Math.Round( history.Bucket( i, n, 6, false ), 3 ) ) );
					point.Add( JsonValue.Create( Math.Round( history.Bucket( i, n, 21, false ), 3 ) ) );
					point.Add( JsonValue.Create( Math.Round( Math.Max( history.Bucket( i, n, 4, true ), history.Bucket( i, n, 14, true ) ), 3 ) ) );
					timeline.Add( point );
				}
			}
			data["timeline"] = timeline;
		}
		if ( report || tab == "overview" )
		{
			var spikes = new JsonArray();
			for ( int i = server.Spikes.Count - 1; i >= 0; i-- )
			{
				var spike = server.Spikes[i];
				if ( spike["at"].GetValue<double>() <= history.At( 0, 0 ) - seconds ) break;
				if ( !report && spikes.Count >= 8 ) { limited = true; break; }
				var copy = VisibleSpike( state, spike );
				if ( !details )
				{
					copy["modules"] = new JsonArray();
					copy["cause"] = JsonValue.Create( SUPerfReason.Describe( copy ) );
				}
				if ( !report )
				{
					foreach ( var cluster in copy["clusters"] as JsonArray )
					{
						foreach ( var live in survey.Clusters )
						{
							if ( live.Hidden( state ) || live.Stable != cluster["cell"]?.ToString() ) continue;
							cluster["token"] = JsonValue.Create( lease.Offer( live ) );
							break;
						}
					}
				}
				spikes.Add( copy );
			}
			data["spikes"] = spikes;
		}
		if ( report || tab == "entities" )
		{
			data["players"] = survey.Rows( survey.Players, report ? 512 : 48, lease );
			data["models"] = survey.Rows( survey.Models, report ? 256 : 32, lease );
			if ( report )
			{
				CleanRows( state, data["players"] as JsonArray );
				CleanRows( state, data["models"] as JsonArray );
			}
			if ( !report && (survey.Players.Count > 48 || survey.Models.Count > 32) ) limited = true;
		}
		if ( report || tab == "physics" )
		{
			data["clusters"] = survey.Rows( survey.Clusters, report ? 1024 : 40, lease );
			if ( report ) CleanRows( state, data["clusters"] as JsonArray );
			if ( !report && survey.Clusters.Count > 40 ) limited = true;
		}
		if ( report || tab == "network" )
		{
			if ( report || server.Network.Network.Count <= 64 ) data["network"] = server.Network.Network.DeepClone();
			else
			{
				var peers = new JsonArray();
				for ( int i = 0; i < 64; i++ ) peers.Add( server.Network.Network[i].DeepClone() );
				data["network"] = peers;
				limited = true;
			}
			CleanRows( state, data["network"] as JsonArray );
			data["commands"] = server.Network.Commands.DeepClone();
			if ( server.Network.Limited ) limited = true;
		}
		if ( report || tab == "modules" )
		{
			data["components"] = survey.Rows( survey.Components, report ? 512 : 100, null );
			if ( !report && survey.Components.Count > 100 ) limited = true;
			var modules = new JsonArray();
			var scripts = state.Modules.Scripts;
			var hookRows = 0;
			var sorted = new List<JsonObject>();
			foreach ( var key in scripts.Projects.Keys )
			{

				SBInstance active = null;
				foreach ( var instance in scripts.Active ) if ( instance.Program.Id == key ) active = instance;
				var profiler = active?.Profiler;
				var row = profiler is null ? new JsonObject() : profiler.Total.Row( key, server.Budget, seconds );
				row["name"] = JsonValue.Create( key );
				var hooks = new JsonArray();
				if ( profiler is not null && details )
				{
					foreach ( var name in profiler.Hooks.Keys )
					{
						if ( !report && (hooks.Count >= 8 || ++hookRows > 48) ) { limited = true; break; }
						hooks.Add( profiler.Hooks[name].Row( name, server.Budget, seconds ) );
					}
				}
				if ( profiler is null ) row["instances"] = JsonValue.Create( 0 );
				row["hooks"] = hooks;
				if ( details ) row["enabled"] = JsonValue.Create( state.Data.Modules.IsEnabled( key ) );
				sorted.Add( row );
			}
			sorted.Sort( ( a, b ) => (b["avgMs"]?.GetValue<double>() ?? -1).CompareTo( a["avgMs"]?.GetValue<double>() ?? -1 ) );
			foreach ( var row in sorted )
			{
				if ( !report && modules.Count >= 48 ) { limited = true; break; }
				if ( !report && details )
				{
					var key = row["name"].ToString();
					var target = new SUPerfTarget { Kind = "module", Key = key, Project = scripts.Projects[key] };
					foreach ( var instance in scripts.Active ) if ( instance.Program.Id == key ) target.Module = instance;
					row["token"] = JsonValue.Create( lease.Offer( target ) );
				}
				modules.Add( row );
			}
			data["modules"] = modules;
		}
		var custom = new JsonArray();
		var actions = new JsonArray();
		foreach ( var module in state.Modules.Scripts.Active )
		{
			var hooks = module.Profiler;
			if ( hooks is null || module.Failed ) continue;
			foreach ( var key in hooks.Gauges.Keys )
			{
				if ( !report && custom.Count >= 8 ) { limited = true; break; }
				var gauge = hooks.Gauges[key];
				var item = new JsonObject();
				item["name"] = JsonValue.Create( module.Program.Id + "." + key );
				var values = new JsonArray();
				var n = gauge.History.Length( seconds );
				var stride = report ? 1 : Math.Max( 1, (int)Math.Ceiling( n / 60.0 ) );
				if ( !report && tab != "overview" ) n = Math.Min( n, 1 );
				var times = new JsonArray();
				for ( int j = (n - 1) / stride * stride; n > 0 && j >= 0; j -= stride )
				{
					values.Add( JsonValue.Create( gauge.History.At( j, 1 ) ) );
					times.Add( JsonValue.Create( gauge.History.At( j, 0 ) ) );
				}
				item["times"] = times;
				item["values"] = values;
				custom.Add( item );
			}
			if ( report ) continue;
			foreach ( var kind in hooks.Actions.Keys )
			{
				var action = hooks.Actions[kind];
				if ( action.Kind != (tab == "physics" ? "cluster" : tab == "modules" ? "module" : tab == "entities" ? "player" : "") ) continue;
				if ( !module.Enabled( action.Gate ) || !module.Enabled( action.Handler.Gate ) || !state.Has( lease.Actor, action.Handler.Perm ) ) continue;
				if ( actions.Count >= 12 ) { limited = true; break; }
				var offer = new JsonObject();
				offer["label"] = JsonValue.Create( action.Label );
				offer["kind"] = JsonValue.Create( action.Kind );
				offer["token"] = JsonValue.Create( action.Token );
				lease.Actions.Add( action.Token );
				actions.Add( offer );
			}
		}
		data["custom"] = custom;
		if ( !report ) data["actions"] = actions;
		info["limited"] = JsonValue.Create( survey.Limited );
		info["rowsLimited"] = JsonValue.Create( limited );
		var summary = new JsonArray();
		summary.Add( info );
		data["summary"] = summary;
		return data;
	}
}
