/// <summary>Reads one table a step at a time, for a page (with a lease) or a report (without), so neither fills a frame on a large server.</summary>
public sealed class SUPerfSource
{
	public const int MostClusters = 128;
	public const int MostHooks = 8;
	public const int MostGauges = 8;
	SuperuserHostState _state;
	SUPerfServer _server;
	SUPerfSurvey _survey;
	SUPerfLease _lease;
	int _seconds;
	bool _details;
	string _section;
	int _at;
	int _end;
	List<JsonObject> _spikes;
	List<SUPerfConnection> _connections;
	List<JsonObject> _commands;
	List<string> _keys;
	List<JsonObject> _rows;
	List<string> _hooks;
	List<JsonObject> _costs;
	SBPerfHooks _profiler;
	List<string> _names;
	List<SBPerfGauge> _gauges;
	JsonArray _times;
	JsonArray _values;
	int _back;
	public JsonObject Row;
	public bool Limited;

	public SUPerfSource( SuperuserHostState state, SUPerfLease lease, int seconds, bool details )
	{
		_state = state;
		_server = state.Performance;
		_survey = _server.Survey;
		_lease = lease;
		_seconds = seconds;
		_details = details;
	}

	public void Begin( string section )
	{
		_section = section;
		_at = 0;
		var history = _server.History;
		if ( section == "timeline" ) { _end = history.Rolls; _at = _end - history.Length( _seconds ); }
		if ( section == "spikes" ) _spikes = _server.Spikes.ToList();
		if ( section == "network" ) _connections = _server.Network.Connections;
		if ( section == "commands" )
		{
			_commands = _server.Network.Commands;
			if ( _server.Network.Limited ) Limited = true;
		}
		if ( section == "modules" )
		{
			_keys = _state.Modules.Scripts.Projects.Keys.ToList();
			foreach ( var entry in _state.Modules.Entries() ) if ( entry.External && entry.IsRunning ) _keys.Add( entry.Id );
			_rows = new List<JsonObject>();
		}
		if ( section == "custom" )
		{
			_names = new List<string>();
			_gauges = new List<SBPerfGauge>();
			foreach ( var module in _state.Modules.Scripts.Active )
				if ( module.Profiler is not null && !module.Failed )
					foreach ( var key in module.Profiler.Gauges.Keys ) { _names.Add( module.Program.Id + "." + key ); _gauges.Add( module.Profiler.Gauges[key] ); }
		}
	}

	/// <summary>False once the table has ended. Row stays null for an entry that was left out or is not finished.</summary>
	public bool Next()
	{
		Row = null;
		switch ( _section )
		{
			case "summary":
				if ( _at++ == 0 ) Row = SUPerfSnapshot.Summary( _server, _survey, _seconds, _lease is null, Limited );
				return Row is not null;
			case "timeline":
				if ( _at >= _end ) return false;
				var back = _server.History.Rolls - 1 - _at++;
				if ( back < _server.History.Count ) Row = _server.History.Row( back );
				return true;
			case "spikes":
				if ( _at >= _spikes.Count ) return false;
				var spike = _spikes[_spikes.Count - 1 - _at++];
				if ( spike["at"].GetValue<double>() > _server.History.At( 0, 0 ) - _seconds ) Row = SUPerfSnapshot.SpikeRow( _state, spike, _details );
				return true;
			case "players": return Target( _survey.Players, _survey.Players.Count );
			case "models": return Target( _survey.Models, _survey.Models.Count );
			case "clusters": return Target( _survey.Clusters, _lease is null ? _survey.Clusters.Count : Math.Min( MostClusters, _survey.Clusters.Count ) );
			case "components": return Component();
			case "network":
				if ( _at >= _connections.Count ) return false;
				var player = _connections[_at++];
				if ( !_state.Vanish.IsVanished( player.Id ) ) Row = player.Row;
				return true;
			case "commands":
				if ( _at >= _commands.Count ) return false;
				Row = _commands[_at++];
				return true;
			case "modules": return Module();
			case "custom": return Gauge();
		}
		return false;
	}

	bool Target( List<SUPerfTarget> targets, int count )
	{
		if ( _at >= count ) return false;
		var target = targets[_at++];
		if ( !target.Hidden( _state ) && (target.Kind != "player" || target.Player.IsActive) ) Row = target.Row( _survey.Ownership, _survey.Awake, _lease?.Offer( target ) );
		return true;
	}

	bool Component()
	{
		if ( _at >= _survey.Components.Count ) return false;
		var component = _survey.Components[_at++];
		Row = new JsonObject();
		Row["name"] = JsonValue.Create( component.Name );
		Row["instances"] = JsonValue.Create( component.Total );
		return true;
	}

	// One module or handler a call, then the finished rows, busiest first.
	bool Module()
	{
		var scripts = _state.Modules.Scripts;
		var now = _server.History.At( 0, 0 );
		if ( _at < _keys.Count )
		{
			var key = _keys[_at];
			if ( _hooks is null )
			{
				_profiler = null;
				foreach ( var instance in scripts.Active ) if ( instance.Program.Id == key ) _profiler = instance.Profiler;
				_profiler ??= _state.Modules.Addons.Profiler( key );
				_hooks = _details && _profiler is not null ? _profiler.Hooks.Keys.ToList() : new List<string>();
				_costs = new List<JsonObject>();
				return true;
			}
			if ( _costs.Count < _hooks.Count )
			{
				var name = _hooks[_costs.Count];
				_costs.Add( _profiler.Hooks[name].Row( name, _server.Budget, _profiler.Clock, _seconds, now ) );
				return true;
			}
			var row = _profiler is null ? new JsonObject() : _profiler.Total.Row( key, _server.Budget, _profiler.Clock, _seconds, now );
			row["name"] = JsonValue.Create( key );
			if ( _profiler is null ) row["instances"] = JsonValue.Create( 0 );
			var most = _lease is null ? _costs.Count : MostHooks;
			if ( _costs.Count > most ) row["hooksTotal"] = JsonValue.Create( _costs.Count );
			var hooks = new JsonArray();
			foreach ( var cost in _costs.OrderByDescending( x => x["avgMs"]?.GetValue<double>() ?? -1 ).Take( most ).ToList() ) hooks.Add( cost );
			row["hooks"] = hooks;
			var external = !scripts.Projects.ContainsKey( key );
			if ( external ) row["external"] = JsonValue.Create( _state.Modules.Entry( key )?.Package ?? "" );
			if ( _details ) row["enabled"] = JsonValue.Create( external || _state.Data.Modules.IsEnabled( key ) );
			_rows.Add( row );
			_hooks = null;
			_at++;
			if ( _at == _keys.Count ) _rows = _rows.OrderByDescending( x => x["avgMs"]?.GetValue<double>() ?? -1 ).ToList();
			return true;
		}
		var index = _at - _keys.Count;
		if ( index >= _rows.Count ) return false;
		_at++;
		var id = _rows[index]["name"].ToString();
		if ( !scripts.Projects.ContainsKey( id ) )
		{
			// An external addon: shown, but turned on and off only in Modules, where an owner reads what it is
			if ( _state.Modules.Addons.Profiler( id ) is not null ) Row = _rows[index];
			return true;
		}
		Row = _rows[index];
		if ( _lease is null || !_details ) return true;
		var target = new SUPerfTarget { Kind = "module", Key = id, Project = scripts.Projects[id] };
		foreach ( var instance in scripts.Active ) if ( instance.Program.Id == id ) target.Module = instance;
		var last = _server.ModuleTickets.ContainsKey( id ) ? _server.ModuleTickets[id] : null;
		if ( last is not null && last.Project == target.Project && last.Module == target.Module ) target.Ticket = last.Ticket;
		Row["token"] = JsonValue.Create( _lease.Offer( target ) );
		_server.ModuleTickets[id] = target;
		return true;
	}

	// 64 samples a call.
	bool Gauge()
	{
		if ( _at >= _gauges.Count ) return false;
		var history = _gauges[_at].History;
		if ( _times is null )
		{
			_times = new JsonArray();
			_values = new JsonArray();
			_back = history.Length( _seconds ) - 1;
		}
		for ( int i = 0; i < 64 && _back >= 0; i++, _back-- )
		{
			_times.Add( JsonValue.Create( history.At( _back, 0 ) ) );
			_values.Add( JsonValue.Create( history.At( _back, 1 ) ) );
		}
		if ( _back >= 0 ) return true;
		Row = new JsonObject();
		Row["name"] = JsonValue.Create( _names[_at++] );
		Row["times"] = _times;
		Row["values"] = _values;
		_times = null;
		return true;
	}
}
