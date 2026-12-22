/// <summary>One projection per tab, window and visibility class per publication. Never carries viewer grants.</summary>
public sealed class SUPerfDelivery
{
	public SUPerfLease Content;
	public string Hidden;
	public bool Done;
	public Dictionary<string, string> Parts = new Dictionary<string, string>();
	public static readonly string[] Fields = new string[] { "timeline", "spikes", "global", "owned", "uptime", "now", "limit", "players", "models", "clusters", "network", "commands", "components", "modules", "custom", "summary" };
	JsonObject _data;
	int _field;
	int _count;
	int _step;
	int _next;
	int _spike;
	List<JsonObject> _recent;
	double _at;
	StringBuilder _points;
	StringBuilder _spikes;

	public bool Matches( SUPerfLease viewer, bool details ) => Content.Tab == viewer.Tab && Content.Seconds == viewer.Seconds && Content.Hud == viewer.Hud && Content.Details == details;

	public SUPerfDelivery( SuperuserHost host, SUPerfLease viewer, bool details )
	{
		var perf = host.State.Performance;
		Hidden = host.Vanished;
		Content = new SUPerfLease { Tab = viewer.Tab, Seconds = viewer.Seconds, Hud = viewer.Hud, Details = details };
		_at = perf.History.At( 0, 0 );
		if ( Content.Tab == "overview" )
		{
			_spikes = new StringBuilder( "[" );
			_recent = new List<JsonObject>();
			for ( int i = perf.Spikes.Count - 1; i >= 0 && _recent.Count < 8; i-- )
			{
				if ( perf.Spikes[i]["at"].GetValue<double>() <= _at - Content.Seconds ) break;
				_recent.Add( perf.Spikes[i] );
			}
		}
		if ( Content.Tab != "overview" && Content.Tab != "hud" && !Content.Hud ) return;
		_count = perf.History.Length( Content.Seconds );
		_step = Math.Max( 1, (int)Math.Ceiling( _count / (Content.Tab == "overview" ? 100.0 : 32.0) ) );
		_next = (_count - 1) / _step * _step;
		_points = new StringBuilder( "[" );
	}

	// A history roll or a new vanish list invalidates unfinished work before it can be released.
	public bool Current( SuperuserHost host ) => host.Vanished == Hidden;

	public void Advance( SuperuserHost host )
	{
		var state = host.State;
		var server = state.Performance;
		if ( _points is not null )
		{
			var history = server.History;
			for ( int j = 0; j < 10 && _next >= 0 && _count > 0; j++ )
			{
				var i = _next;
				var n = Math.Min( _step, _count - i );
				if ( _points.Length > 1 ) _points.Append( "," );
				var point = new JsonArray();
				point.Add( JsonValue.Create( Math.Round( history.At( i, 0 ), 3 ) ) );
				point.Add( JsonValue.Create( Math.Round( history.Bucket( i, n, 3, false ), 3 ) ) );
				point.Add( JsonValue.Create( Math.Round( history.Bucket( i, n, 6, false ), 3 ) ) );
				point.Add( JsonValue.Create( Math.Round( history.Bucket( i, n, 21, false ), 3 ) ) );
				point.Add( JsonValue.Create( Math.Round( Math.Max( history.Bucket( i, n, 4, true ), history.Bucket( i, n, 14, true ) ), 3 ) ) );
				_points.Append( point.ToJsonString() );
				_next -= _step;
			}
			if ( _next < 0 || _count == 0 ) { Parts["timeline"] = _points.Append( "]" ).ToString(); _points = null; }
			return;
		}
		if ( _spikes is not null )
		{
			if ( _spike < _recent.Count )
			{
				if ( _spike > 0 ) _spikes.Append( "," );
				var spike = SUPerfSnapshot.SpikeRow( state, _recent[_spike], Content.Details, Content );
				_spikes.Append( spike.ToJsonString() );
				_spike++;
				return;
			}
			Parts["spikes"] = _spikes.Append( "]" ).ToString();
			_spikes = null;
			_recent = null;
		}
		if ( _data is null )
		{
			_data = SUPerfSnapshot.Build( host, Content, Content.Seconds );
			return;
		}
		var bytes = 0;
		while ( _field < Fields.Length && bytes < 1000 )
		{
			var key = Fields[_field++];
			if ( _data[key] is null ) continue;
			var text = _data[key].ToJsonString();
			Parts[key] = text;
			bytes += text.Length;
		}
		if ( _field < Fields.Length ) return;
		_data = null;
		Done = true;
	}

	public string Encode( SUPerfDelivery previous, JsonObject access )
	{
		var same = previous is not null && Matches( previous.Content, previous.Content.Details ) && previous.Hidden == Hidden;
		var text = new StringBuilder( "{\"tab\":\"" + Content.Tab + "\",\"access\":" + access.ToJsonString() );
		if ( same ) text.Append( ",\"delta\":true" );
		else if ( previous is not null ) text.Append( ",\"reset\":true" );
		foreach ( var key in Parts.Keys )
		{
			if ( same && previous.Parts.ContainsKey( key ) && Parts[key] == previous.Parts[key] ) continue;
			text.Append( ",\"" + key + "\":" );
			text.Append( Parts[key] );
		}
		return text.Append( "}" ).ToString();
	}
}
