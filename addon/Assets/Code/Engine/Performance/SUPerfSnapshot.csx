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
	public bool Details;
	public SUPerfDelivery Last;
	Dictionary<string, SUPerfTarget> _prior;
	double _priorUntil;
	public SUPerfTarget Resolve( string token, double now )
	{
		if ( Targets.ContainsKey( token ) ) return Targets[token];
		return _prior is not null && now < _priorUntil && _prior.ContainsKey( token ) ? _prior[token] : null;
	}
	public void Accept( SUPerfDelivery page )
	{
		_prior = Targets;
		_priorUntil = RealTime.NowDouble + 4;
		Targets = page.Content.Targets;
		Last = page;
	}
	public string Offer( SUPerfTarget target )
	{
		target.Ticket ??= Guid.NewGuid().ToString();
		Targets[target.Ticket] = target;
		return target.Ticket;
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
		var details = report ? server.ReportDetails : lease.Details;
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
		if ( report ) info["unavailable"] = JsonValue.Create( Missing );
		if ( !report )
		{
			data["global"] = JsonValue.Create( lease.Offer( survey.AllSpawns ) );
			data["owned"] = JsonValue.Create( survey.Ownership );
			data["tab"] = JsonValue.Create( tab );
			data["uptime"] = JsonValue.Create( SuperuserHostState.Now() - state.Menu.Started );
			data["now"] = history.Row( 0 );
			data["limit"] = JsonValue.Create( server.SpikeLimit < 0 ? SUPerfFrames.DefaultLimit( server.Budget ) : server.SpikeLimit );
		}
		if ( report )
		{
			var timeline = new JsonArray();
			for ( int i = count - 1; i >= 0; i-- ) timeline.Add( history.Row( i ) );
			data["timeline"] = timeline;
			var spikes = new JsonArray();
			for ( int i = server.Spikes.Count - 1; i >= 0; i-- )
			{
				var spike = server.Spikes[i];
				if ( spike["at"].GetValue<double>() <= history.At( 0, 0 ) - seconds ) break;
				spikes.Add( SpikeRow( state, spike, details, null ) );
			}
			data["spikes"] = spikes;
		}
		if ( report || tab == "entities" )
		{
			data["players"] = survey.Rows( survey.Players, survey.Players.Count, lease );
			data["models"] = survey.Rows( survey.Models, survey.Models.Count, lease );
			if ( report )
			{
				CleanRows( state, data["players"] as JsonArray );
				CleanRows( state, data["models"] as JsonArray );
			}
		}
		if ( report || tab == "physics" )
		{
			data["clusters"] = survey.Rows( survey.Clusters, survey.Clusters.Count, lease );
			if ( report ) CleanRows( state, data["clusters"] as JsonArray );
		}
		if ( report || tab == "network" )
		{
			data["network"] = server.Network.Network.DeepClone();
			CleanRows( state, data["network"] as JsonArray );
			data["commands"] = server.Network.Commands.DeepClone();
			if ( server.Network.Limited ) limited = true;
		}
		if ( report || tab == "modules" )
		{
			data["components"] = survey.Rows( survey.Components, survey.Components.Count, null );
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
		}
		data["custom"] = custom;
		if ( !report && tab == "overview" && server.Spikes.Count > 8 && server.Spikes[server.Spikes.Count - 9]["at"].GetValue<double>() > history.At( 0, 0 ) - seconds ) limited = true;
		info["limited"] = JsonValue.Create( survey.Limited );
		info["rowsLimited"] = JsonValue.Create( limited );
		var summary = new JsonArray();
		summary.Add( info );
		data["summary"] = summary;
		return data;
	}

	public static JsonObject SpikeRow( SuperuserHostState state, JsonObject spike, bool details, SUPerfLease lease )
	{
		var survey = state.Performance.Survey;
		var copy = VisibleSpike( state, spike );
		if ( !details )
		{
			copy["modules"] = new JsonArray();
			copy["cause"] = JsonValue.Create( SUPerfReason.Describe( copy ) );
		}
		if ( lease is not null )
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
		return copy;
	}

	public static JsonObject Access( SuperuserHost host, SUPerfLease lease )
	{
		var data = new JsonObject();
		var tab = lease.Tab;
		var state = host.State;
		var actions = new JsonArray();
		lease.Actions.Clear();
		if ( tab == "physics" || tab == "overview" )
		{
			var travel = host.Adapter is not null && host.Adapter.ProfileTravel();
			if ( !travel )
				foreach ( var pawn in host.Scene.GetAllComponents<PlayerController>() )
					if ( pawn.Active && pawn.Network.Owner == lease.Viewer && pawn.GameObject.IsRoot ) { travel = true; break; }
			data["travel"] = JsonValue.Create( travel );
		}
		data["actions"] = actions;
		if ( tab != "entities" && tab != "modules" && tab != "physics" ) return data;
		foreach ( var module in state.Modules.Scripts.Active )
		{
			var hooks = module.Profiler;
			if ( hooks is null || module.Failed ) continue;
			foreach ( var kind in hooks.Actions.Keys )
			{
				var action = hooks.Actions[kind];
				if ( tab == "entities" ? action.Kind != "player" && action.Kind != "model" : action.Kind != (tab == "physics" ? "cluster" : "module") ) continue;
				if ( !module.Enabled( action.Gate ) || !module.Enabled( action.Handler.Gate ) || !state.Has( lease.Actor, action.Handler.Perm ) ) continue;
				if ( actions.Count >= 12 ) { data["offersLimited"] = JsonValue.Create( true ); break; }
				var offer = new JsonObject();
				offer["label"] = JsonValue.Create( action.Label );
				offer["kind"] = JsonValue.Create( action.Kind );
				offer["token"] = JsonValue.Create( action.Token );
				lease.Actions.Add( action.Token );
				actions.Add( offer );
			}
		}
		return data;
	}
}
