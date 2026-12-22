/// <summary>Chart points and spikes already encoded for every viewer. Only what is new since the last second is encoded again.</summary>
public sealed class SUPerfShared
{
	Dictionary<string, SUPerfTrace> _traces = new Dictionary<string, SUPerfTrace>();
	Dictionary<string, string> _spikes = new Dictionary<string, string>();
	string _hidden = "";

	public SUPerfTrace Trace( string name, SUPerfWindow source, int seconds, int points, bool frames )
	{
		var key = name + ":" + seconds + ":" + points;
		if ( _traces.ContainsKey( key ) && _traces[key].Uses( source ) ) return _traces[key];
		if ( _traces.Count >= 128 ) _traces.Clear();
		return _traces[key] = new SUPerfTrace( source, seconds, points, frames );
	}

	public string Spike( SuperuserHost host, int number, bool details )
	{
		var spikes = host.State.Performance.Spikes;
		// Names in a spike depend on who is vanished right now.
		if ( _hidden != host.Vanished || _spikes.Count >= 128 ) { _spikes.Clear(); _hidden = host.Vanished; }
		var key = number + (details ? "+" : "");
		if ( !_spikes.ContainsKey( key ) ) _spikes[key] = SUPerfSnapshot.SpikeRow( host.State, spikes[number - host.State.Performance.FirstSpike], details ).ToJsonString();
		return _spikes[key];
	}
}

/// <summary>One page per tab, window and visibility class per second. Never carries viewer grants.</summary>
public sealed class SUPerfDelivery
{
	const int MostSpikes = 8;
	public SUPerfLease Content;
	public string Hidden;
	public bool Done;
	public SUPerfPage Page = new SUPerfPage();
	SUPerfSource _source;
	SUPerfSurvey _survey;
	List<string> _logs = new List<string>();
	List<SUPerfTrace> _traces = new List<SUPerfTrace>();
	string[] _tables;
	int _table;
	SUPerfLog _rows;
	int _spike = -1;
	bool _opened;

	public bool Matches( SUPerfLease viewer, bool details ) => Content.Tab == viewer.Tab && Content.Seconds == viewer.Seconds && Content.Hud == viewer.Hud && Content.Details == details;

	/// <summary>A new vanish list invalidates the page before it can be released.</summary>
	public bool Current( SuperuserHost host ) => host.Vanished == Hidden;

	public SUPerfDelivery( SuperuserHost host, SUPerfLease viewer, bool details )
	{
		var state = host.State;
		var server = state.Performance;
		Hidden = host.Vanished;
		Content = new SUPerfLease { Tab = viewer.Tab, Seconds = viewer.Seconds, Hud = viewer.Hud, Details = details };
		Page.Tab = viewer.Tab;
		_survey = server.Survey;
		_source = new SUPerfSource( state, Content, Content.Seconds, details );
		_tables = (viewer.Tab == "entities" ? "players,models" : viewer.Tab == "physics" ? "clusters" : viewer.Tab == "network" ? "network,commands" : viewer.Tab == "modules" ? "components,modules" : "").Split( ',' );
		var overview = viewer.Tab == "overview";
		if ( !overview && viewer.Tab != "hud" && !viewer.Hud ) return;
		_logs.Add( "timeline" );
		_traces.Add( server.Shared.Trace( "timeline", server.History, viewer.Seconds, overview ? 100 : 32, true ) );
		var gauges = new JsonArray();
		foreach ( var module in state.Modules.Scripts.Active )
		{
			var hooks = module.Profiler;
			if ( hooks is null || module.Failed ) continue;
			foreach ( var key in hooks.Gauges.Keys )
			{
				if ( gauges.Count >= SUPerfSource.MostGauges ) { _source.Limited = true; break; }
				var name = module.Program.Id + "." + key;
				var gauge = new JsonObject();
				gauge["name"] = JsonValue.Create( name );
				gauge["value"] = hooks.Gauges[key].History.Count == 0 ? null : JsonValue.Create( hooks.Gauges[key].History.At( 0, 1 ) );
				gauges.Add( gauge );
				if ( !overview ) continue;
				_logs.Add( "gauge:" + name );
				_traces.Add( server.Shared.Trace( "gauge:" + name, hooks.Gauges[key].History, viewer.Seconds, 60, false ) );
			}
		}
		Page.Values["custom"] = gauges.ToJsonString();
	}

	/// <summary>One bounded step: a chart point, a spike, a table row or the page's single values.</summary>
	public void Advance( SuperuserHost host )
	{
		var server = host.State.Performance;
		if ( _traces.Count > 0 )
		{
			if ( !_traces[0].Advance() ) return;
			Page.Logs[_logs[0]] = _traces[0].Log();
			_logs.RemoveAt( 0 );
			_traces.RemoveAt( 0 );
			return;
		}
		if ( Content.Tab == "overview" && !Page.Values.ContainsKey( "cells" ) ) { Spikes( host, server ); return; }
		if ( _table < _tables.Length && _tables[_table] != "" )
		{
			if ( _rows is null )
			{
				_rows = new SUPerfLog();
				Page.Logs[_tables[_table]] = _rows;
				_source.Begin( _tables[_table] );
			}
			if ( !_source.Next() ) { _rows = null; _table++; }
			else if ( _source.Row is not null ) _rows.Items.Add( _source.Row.ToJsonString() );
			return;
		}
		if ( !_opened )
		{
			_opened = true;
			Page.Values["global"] = "\"" + Content.Offer( _survey.AllSpawns ) + "\"";
			Page.Values["owned"] = _survey.Ownership ? "true" : "false";
			Page.Values["uptime"] = (SuperuserHostState.Now() - host.State.Menu.Started).ToString();
			Page.Values["now"] = server.History.Row( 0 ).ToJsonString();
			// Counting a pile that was left out because its owner vanished would give them away.
			if ( Content.Tab == "physics" ) Page.Values["clustersTotal"] = (_survey.Clusters.Count <= SUPerfSource.MostClusters ? Page.Logs["clusters"].Items.Count : _survey.Clusters.Count( x => !x.Hidden( host.State ) )).ToString();
			return;
		}
		Page.Values["summary"] = "[" + SUPerfSnapshot.Summary( server, _survey, Content.Seconds, false, _source.Limited ).ToJsonString() + "]";
		Done = true;
	}

	// The newest eight, oldest first, and where each of their piles can be found now.
	void Spikes( SuperuserHost host, SUPerfServer server )
	{
		var spikes = server.Spikes;
		if ( _spike < 0 )
		{
			var cutoff = server.History.At( 0, 0 ) - Content.Seconds;
			var total = 0;
			for ( int i = spikes.Count - 1; i >= 0 && spikes[i]["at"].GetValue<double>() > cutoff; i-- ) total++;
			Page.Values["spikesTotal"] = total.ToString();
			_spike = server.FirstSpike + spikes.Count - Math.Min( total, MostSpikes );
			Page.Logs["spikes"] = new SUPerfLog { First = _spike };
			return;
		}
		// A new spike can push the oldest out while this page is being prepared.
		if ( _spike >= server.FirstSpike && _spike < server.FirstSpike + spikes.Count && Page.Logs["spikes"].Items.Count < MostSpikes )
		{
			Page.Logs["spikes"].Items.Add( server.Shared.Spike( host, _spike, Content.Details ) );
			_spike++;
			return;
		}
		var cells = new JsonObject();
		for ( int i = Math.Max( 0, Page.Logs["spikes"].First - server.FirstSpike ); i < spikes.Count; i++ )
			foreach ( var cluster in spikes[i]["clusters"] as JsonArray )
			{
				var cell = cluster["cell"].ToString();
				if ( _survey.Cells.ContainsKey( cell ) && !_survey.Cells[cell].Hidden( host.State ) ) cells[cell] = JsonValue.Create( Content.Offer( _survey.Cells[cell] ) );
			}
		Page.Values["cells"] = cells.ToJsonString();
	}
}
