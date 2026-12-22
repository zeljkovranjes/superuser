/// <summary>Instance-local registrations. A staged or stopped instance cannot affect the live server.</summary>
public sealed class SBPerfHooks
{
	SBWindowLimit _writes = new SBWindowLimit( 16, 1 );
	SBWindowLimit _reads = new SBWindowLimit( 120, 1 );
	public Dictionary<string, SBPerfGauge> Gauges = new Dictionary<string, SBPerfGauge>();
	public Dictionary<string, SBPerfAction> Actions = new Dictionary<string, SBPerfAction>();
	public Dictionary<string, double> Rules = new Dictionary<string, double>();
	public Dictionary<string, SBPerfCost> Hooks = new Dictionary<string, SBPerfCost>();
	public SBPerfCost Total = new SBPerfCost();
	/// <summary>Seconds and ticks of every sample, the common denominator of this module's handlers.</summary>
	public SUPerfTotals Clock = new SUPerfTotals();
	public string Alert = "";
	public double LastFrame;
	public int Frame;

	public void Record( string name, double ms, int frame )
	{
		if ( Frame != frame ) { LastFrame = 0; Frame = frame; }
		LastFrame += ms;
		Total.Record( ms );
		if ( !Hooks.ContainsKey( name ) )
		{
			if ( Hooks.Count >= 64 ) return;
			Hooks[name] = new SBPerfCost();
		}
		Hooks[name].Record( ms );
	}

	public void Roll( double now, double elapsed, int ticks )
	{
		Clock.Add( now, elapsed, ticks, 0 );
		Total.Roll( now );
		foreach ( var cost in Hooks.Values ) cost.Roll( now );
		foreach ( var gauge in Gauges.Values )
		{
			gauge.History.Begin( now );
			gauge.History.Set( 1, gauge.Value );
		}
	}

	public SBValue Call( SBInstance script, string name, List<SBValue> args )
	{
		var key = args[0].Text;
		var now = RealTime.NowDouble;
		if ( name == "profiler.detail" )
		{
			var offset = SuperuserArgumentParser.ReadInteger( args[1].Text );
			var spikes = script.State.Performance.Spikes;
			if ( !_reads.Allow( now ) || offset < 0 || offset >= spikes.Count ) return SBDataValue.Text( "" );
			var spike = spikes[spikes.Count - 1 - (int)offset];
			if ( (key == "likelyOwner" || key == "likelyPile") && (spike["clusters"] as JsonArray).Count > 0 && SUPerfSnapshot.Hidden( script.State, spike["clusters"][0] ) ) return SBDataValue.Text( "" );
			if ( key == "cause" || key == "part" || key == "change" || key == "scanOffsetSec" || key == "likelyPile" || key == "likelyOwner" ) return SBDataValue.Text( spike[key]?.ToString() ?? "" );
			var source = key == "owner" ? "players" : key == "cluster" ? "clusters" : key == "model" ? "models" : key == "module" ? "modules" : "";
			var rows = spike[source] as JsonArray;
			return SBDataValue.Text( rows is null || rows.Count == 0 || SUPerfSnapshot.Hidden( script.State, rows[0] ) ? "" : rows[0][key == "cluster" ? "position" : "name"].ToString() );
		}
		if ( name == "profiler.alert" )
		{
			if ( !_writes.Allow( now ) || key.Length > 80 || key != SBChatText.Clean( key, 80 ) ) return SBDataValue.Bool( false );
			Alert = key;
			return SBDataValue.Bool( true );
		}
		if ( name == "profiler.freeze" ) return SBDataValue.Bool( _writes.Allow( now ) && key.Length <= 128 && SUPerfActions.Freeze( script, key ) );
		if ( name == "profiler.read" )
		{
			var back = SuperuserArgumentParser.ReadInteger( args[1].Text );
			if ( !_reads.Allow( now ) || back < 0 || back >= SUPerfWindow.Capacity || key.Length > 32 ) return SBDataValue.Number( -1 );
			return SBDataValue.Number( Gauges.ContainsKey( key ) ? Gauges[key].History.At( (int)back, 1 ) : script.State.Performance.History.Read( key, (int)back ) );
		}
		if ( key.Length > 24 || !_writes.Allow( now ) ) return SBDataValue.Bool( false );
		if ( name == "profiler.action" )
		{
			var label = args[1].Text;
			var command = args[2].Text;
			if ( (key != "player" && key != "cluster" && key != "model" && key != "module") || string.IsNullOrWhiteSpace( label ) || label.Length > 24 || SBChatText.Clean( label, 24 ) != label || !SuperuserKey.IsValid( command ) ) return SBDataValue.Bool( false );
			var id = key + ":" + command;
			if ( !Actions.ContainsKey( id ) && Actions.Count >= 8 ) return SBDataValue.Bool( false );
			foreach ( var handler in script.Program.Commands )
			{
				if ( handler.QualifiedName != script.Program.Id + "." + command || handler.Args.Count != 1 || handler.Bulk ) continue;
				if ( key == "player" ? handler.Args[0].Type != "player" || !handler.Immunity : handler.Args[0].Type != "string" ) continue;
				Actions[id] = new SBPerfAction { Kind = key, Command = command, Label = label, Handler = handler, Gate = script.Gate };
				return SBDataValue.Bool( true );
			}
			return SBDataValue.Bool( false );
		}
		var value = SuperuserArgumentParser.ReadNumber( args[1].Text );
		if ( !(value >= -1000000000 && value <= 1000000000) ) return SBDataValue.Bool( false );
		if ( name == "profiler.threshold" )
		{
			if ( !SUPerfPolicy.Threshold( key, value ) ) return SBDataValue.Bool( false );
			Rules[key] = value;
			return SBDataValue.Bool( true );
		}
		if ( name != "profiler.metric" || !SBParser.IsId( key ) || SUPerfWindow.Fields.Contains( key ) ) return SBDataValue.Bool( false );
		if ( !Gauges.ContainsKey( key ) )
		{
			if ( Gauges.Count == 4 ) return SBDataValue.Bool( false );
			Gauges[key] = new SBPerfGauge();
		}
		Gauges[key].Value = value;
		return SBDataValue.Bool( true );
	}
}

public sealed class SBPerfGauge
{
	public double Value;
	public SUPerfWindow History = new SUPerfWindow( 2 );
}

public sealed class SBPerfAction
{
	public string Token = Guid.NewGuid().ToString();
	public string Kind;
	public string Label;
	public string Command;
	public string Gate;
	public SBHandler Handler;
}

public sealed class SBPerfCost
{
	SUPerfTotals _costs;
	double _total;
	double _peak;
	int _calls;
	public void Record( double ms )
	{
		_total += ms;
		_calls++;
		if ( ms > _peak ) _peak = ms;
	}
	// A handler that did not run this second leaves no record.
	public void Roll( double now )
	{
		if ( _calls == 0 ) return;
		_costs ??= new SUPerfTotals();
		_costs.Add( now, _total, _calls, _peak );
		_total = 0;
		_peak = 0;
		_calls = 0;
	}
	public JsonObject Row( string name, double budget, SUPerfTotals clock, int seconds, double now )
	{
		var row = new JsonObject();
		var time = clock.Over( seconds, now );
		var cost = _costs?.Over( seconds, now );
		var calls = cost?.Count ?? 0;
		var avg = time.Count > 0 ? (cost?.Total ?? 0) / time.Count : -1;
		row["name"] = JsonValue.Create( name );
		row["instances"] = JsonValue.Create( 1 );
		row["calls"] = JsonValue.Create( calls );
		row["perSec"] = time.Total > 0 ? JsonValue.Create( Math.Round( calls / time.Total, 3 ) ) : null;
		row["avgMs"] = avg < 0 ? null : JsonValue.Create( Math.Round( avg, 5 ) );
		row["peakMs"] = calls > 0 ? JsonValue.Create( Math.Round( cost.Peak, 4 ) ) : null;
		row["budgetPct"] = avg < 0 || budget <= 0 ? null : JsonValue.Create( Math.Round( avg * 100 / budget, 3 ) );
		return row;
	}
}
