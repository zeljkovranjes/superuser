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
	public SUPerfPacket Packet;
	public SUPerfDelivery Sending;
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

	public static JsonObject Summary( SUPerfServer server, SUPerfSurvey survey, int seconds, bool report, bool limited )
	{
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
		info["stale"] = JsonValue.Create( server.Stale( survey, RealTime.NowDouble ) );
		info["limited"] = JsonValue.Create( survey.Limited );
		info["rowsLimited"] = JsonValue.Create( limited );
		if ( report ) info["unavailable"] = JsonValue.Create( Missing );
		return info;
	}

	public static JsonObject SpikeRow( SuperuserHostState state, JsonObject spike, bool details )
	{
		var copy = VisibleSpike( state, spike );
		if ( details ) return copy;
		copy["modules"] = new JsonArray();
		copy["cause"] = JsonValue.Create( SUPerfReason.Describe( copy ) );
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
