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
	public double LastFrame;
	public int Frame;

	public void Record( string name, double started, double end, int frame )
	{
		var ms = (end - started) * 1000.0;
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

	public void Roll( double now )
	{
		Total.Roll();
		foreach ( var cost in Hooks.Values ) cost.Roll();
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
			if ( (key != "player" && key != "cluster" && key != "module") || string.IsNullOrWhiteSpace( label ) || label.Length > 24 || SBChatText.Clean( label, 24 ) != label || !SuperuserKey.IsValid( command ) ) return SBDataValue.Bool( false );
			foreach ( var handler in script.Program.Commands )
			{
				if ( handler.QualifiedName != script.Program.Id + "." + command || handler.Args.Count != 1 || handler.Bulk ) continue;
				if ( key == "player" ? handler.Args[0].Type != "player" || !handler.Immunity : handler.Args[0].Type != "string" ) continue;
				Actions[key] = new SBPerfAction { Command = command, Label = label, Handler = handler, Gate = script.Gate };
				return SBDataValue.Bool( true );
			}
			return SBDataValue.Bool( false );
		}
		var value = SuperuserArgumentParser.ReadNumber( args[1].Text );
		if ( !(value >= 0 && value <= 1000000000) ) return SBDataValue.Bool( false );
		if ( name == "profiler.threshold" )
		{
			if ( !SUPerfPolicy.Threshold( key, value ) ) return SBDataValue.Bool( false );
			Rules[key] = value;
			return SBDataValue.Bool( true );
		}
		if ( name != "profiler.metric" || !SBParser.IsId( key ) || SUPerfWindow.Fields.Contains( key ) ) return SBDataValue.Bool( false );
		if ( !Gauges.ContainsKey( key ) )
		{
			if ( Gauges.Count == 2 ) return SBDataValue.Bool( false );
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
	public string Label;
	public string Command;
	public string Gate;
	public SBHandler Handler;
}

public sealed class SBPerfCost
{
	public double Total;
	public double Peak;
	public int Calls;
	public double LastTotal;
	double Recorded;
	public void Record( double ms )
	{
		Total += ms;
		Calls++;
		if ( ms > Peak ) Peak = ms;
	}
	public void Roll()
	{
		LastTotal = Total;
		Recorded += Total;
		Total = 0;
	}
	public JsonObject Row( string name, double budget )
	{
		var row = new JsonObject();
		row["name"] = JsonValue.Create( name );
		row["calls"] = JsonValue.Create( Calls );
		row["instances"] = JsonValue.Create( 1 );
		var avg = Calls == 0 ? 0 : (Recorded + Total) / Calls;
		row["avgMs"] = Calls == 0 ? null : JsonValue.Create( Math.Round( avg, 4 ) );
		row["peakMs"] = Calls == 0 ? null : JsonValue.Create( Math.Round( Peak, 4 ) );
		row["budgetPct"] = Calls == 0 || budget <= 0 ? null : JsonValue.Create( Math.Round( avg * 100 / budget, 2 ) );
		return row;
	}
}
