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
}

public static class SUPerfSnapshot
{
	const string Missing = "Deep pairs = sampled adjacent awake bodies overlapping by more than 2 units (128 probes maximum). Unavailable: actual contact counts, C# and assembly timing, network CPU, external RPCs, managed heap, allocations, GC pauses and collections. Frame = wall interval; script = inclusive sBreen handlers. Physics and scene = elapsed stage times, including hooks. Joints = active joint components. Ragdolls = ModelPhysics estimate. Entity count = non-static roots. Jitter = ping change; loss estimated from connection quality.";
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
		var limited = survey.Limited;
		var info = new JsonObject();
		info["name"] = JsonValue.Create( Networking.MapName ?? "" );
		info["health"] = JsonValue.Create( server.Health );
		info["budgetMs"] = server.Budget > 0 ? JsonValue.Create( Math.Round( server.Budget, 3 ) ) : null;
		info["windowSec"] = JsonValue.Create( seconds );
		info["scanTime"] = JsonValue.Create( survey.Time );
		info["unavailable"] = JsonValue.Create( Missing );
		if ( !report )
		{
			lease.Targets.Clear();
			lease.Actions.Clear();
			lease.Targets[survey.AllSpawns.Token] = survey.AllSpawns;
			data["global"] = JsonValue.Create( survey.AllSpawns.Token );
			data["owned"] = JsonValue.Create( survey.Ownership );
			if ( tab == "physics" )
			{
				var travel = host.Adapter is not null && survey.Ownership;
				if ( host.Adapter is null )
					foreach ( var pawn in host.Scene.GetAllComponents<PlayerController>() )
						if ( pawn.Active && pawn.Network.Owner == lease.Viewer && pawn.GameObject.IsRoot ) { travel = true; break; }
				data["travel"] = JsonValue.Create( travel );
			}
			data["tab"] = JsonValue.Create( tab );
			data["uptime"] = JsonValue.Create( SuperuserHostState.Now() - state.Menu.Started );
			data["now"] = history.Row( 0 );
			data["limit"] = JsonValue.Create( server.SpikeLimit < 0 ? server.Budget * 1.5 : server.SpikeLimit );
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
					point.Add( JsonValue.Create( Math.Round( history.At( i, 3 ), 3 ) ) );
					point.Add( JsonValue.Create( Math.Round( history.At( i, 6 ), 3 ) ) );
					point.Add( JsonValue.Create( Math.Round( history.At( i, 21 ), 3 ) ) );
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
				spikes.Add( spike.DeepClone() );
			}
			data["spikes"] = spikes;
		}
		if ( report || tab == "entities" )
		{
			data["players"] = survey.Rows( survey.Players, report ? 512 : 48, lease );
			data["models"] = survey.Rows( survey.Models, report ? 256 : 32, lease );
			if ( !report && (survey.Players.Count > 48 || survey.Models.Count > 32) ) limited = true;
		}
		if ( report || tab == "physics" )
		{
			data["clusters"] = survey.Rows( survey.Clusters, report ? 1024 : 40, lease );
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
			foreach ( var key in scripts.Projects.Keys )
			{
				if ( !report && modules.Count >= 48 ) { limited = true; break; }
				SBInstance active = null;
				foreach ( var instance in scripts.Active ) if ( instance.Program.Id == key ) active = instance;
				var profiler = active?.Profiler;
				var row = profiler is null ? new JsonObject() : profiler.Total.Row( key, server.Budget );
				row["name"] = JsonValue.Create( key );
				var hooks = new JsonArray();
				if ( profiler is not null )
				{
					foreach ( var name in profiler.Hooks.Keys )
					{
						if ( !report && (hooks.Count >= 8 || ++hookRows > 48) ) { limited = true; break; }
						hooks.Add( profiler.Hooks[name].Row( name, server.Budget ) );
					}
				}
				else row["instances"] = JsonValue.Create( 0 );
				row["hooks"] = hooks;
				if ( !report )
				{
					var target = new SUPerfTarget { Kind = "module", Key = key, Module = active, Project = scripts.Projects[key] };
					lease.Targets[target.Token] = target;
					row["token"] = JsonValue.Create( target.Token );
					row["enabled"] = JsonValue.Create( state.Data.Modules.IsEnabled( key ) );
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
				for ( int j = (n - 1) / stride * stride; n > 0 && j >= 0; j -= stride ) values.Add( JsonValue.Create( gauge.History.At( j, 1 ) ) );
				item["values"] = values;
				custom.Add( item );
			}
			if ( report ) continue;
			foreach ( var kind in hooks.Actions.Keys )
			{
				var action = hooks.Actions[kind];
				if ( !module.Enabled( action.Gate ) || !module.Enabled( action.Handler.Gate ) || !state.Has( lease.Actor, action.Handler.Perm ) ) continue;
				if ( actions.Count >= 12 ) { limited = true; break; }
				var offer = new JsonObject();
				offer["label"] = JsonValue.Create( action.Label );
				offer["kind"] = JsonValue.Create( kind );
				offer["token"] = JsonValue.Create( action.Token );
				lease.Actions.Add( action.Token );
				actions.Add( offer );
			}
		}
		data["custom"] = custom;
		if ( !report ) data["actions"] = actions;
		info["limited"] = JsonValue.Create( limited );
		var summary = new JsonArray();
		summary.Add( info );
		data["summary"] = summary;
		return data;
	}
}
