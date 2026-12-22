/// <summary>Local measurements never become a claimed host value. One renewable subscription covers both surfaces.</summary>
public sealed class SUPerfClient
{
	public JsonObject Snapshot;
	public JsonObject Prompt;
	public int Revision;
	public bool Active;
	public bool Hud;
	public bool Panel;
	public string Tab = "overview";
	public int Seconds = 60;
	public SUPerfWindow Local;
	double _renew;
	double _started;
	int _frames;
	StringBuilder _report;

	public void Reset()
	{
		Active = false;
		Panel = false;
		Hud = false;
		Snapshot = null;
		Prompt = null;
		_report = null;
		Revision++;
	}

	public void Sync( SuperuserHost host )
	{
		var was = Active;
		Active = Panel || Hud;
		if ( !Active )
		{
			if ( was ) host.ProfileRequest( "close", "", 0, "" );
			Reset();
			return;
		}
		var now = RealTime.NowDouble;
		if ( !was ) { _started = now; _frames = 0; }
		_renew = now + 3;
		host.ProfileRequest( "view", Panel ? Tab : "hud", Panel ? Seconds : 60, !was || Snapshot is null ? (Hud ? "freshHud" : "fresh") : Hud ? "hud" : "" );
	}

	public void Update( SuperuserHost host )
	{
		var now = RealTime.NowDouble;
		if ( now >= _renew ) Sync( host );
		_frames++;
		if ( now - _started < 1 ) return;
		Local ??= new SUPerfWindow( 3 );
		Local.Begin( now );
		Local.Set( 1, _frames / (now - _started) );
		Local.Set( 2, Connection.Local is null ? -1 : (double)Connection.Local.Ping );
		_started = now;
		_frames = 0;
	}

	public void Receive( string json )
	{
		if ( !Active ) return;
		var packet = JsonNode.Parse( json ) as JsonObject;
		if ( packet.ContainsKey( "highlight" ) )
		{
			var points = Json.Deserialize<List<Vector3>>( packet["highlight"].ToString() );
			foreach ( var point in points ) Game.ActiveScene.DebugOverlay.Sphere( new Sphere( point, 36f ), Color.Yellow, 10f, overlay: true );
			return;
		}
		if ( packet.ContainsKey( "part" ) )
		{
			var offset = packet["offset"].GetValue<int>();
			if ( offset == 0 ) _report = new StringBuilder();
			if ( _report is null || _report.Length != offset ) return;
			var part = packet["part"].ToString();
			if ( part.Length > 8192 || offset + part.Length > SUPerfReport.MaximumBytes ) { _report = null; return; }
			_report.Append( part );
			if ( packet["end"].GetValue<bool>() )
			{
				var format = packet["format"].ToString() == "csv" ? "csv" : "json";
				try
				{
					FileSystem.Data.CreateDirectory( "superuser/exports" );
					FileSystem.Data.WriteAllText( "superuser/exports/latest." + format, _report.ToString() );
				}
				catch ( Exception error ) { Log.Warning( "Performance report: " + error.Message ); }
				_report = null;
			}
			return;
		}
		if ( packet.ContainsKey( "confirm" ) ) { Prompt = packet; return; }
		if ( packet.Count == 0 ) { Reset(); return; }
		if ( packet["tab"].ToString() != (Panel ? Tab : "hud") ) { Snapshot = null; return; }
		if ( packet.ContainsKey( "delta" ) )
		{
			if ( Snapshot is null || Snapshot["tab"].ToString() != packet["tab"].ToString() ) { Snapshot = null; _renew = 0; return; }
			// Keep a paused page immutable even while new snapshots are received.
			foreach ( var key in SUPerfDelivery.Fields )
				if ( packet[key] is null && Snapshot[key] is not null ) packet[key] = Snapshot[key].DeepClone();
		}
		var access = packet["access"];
		packet["actions"] = access["actions"].DeepClone();
		if ( access["travel"] is not null ) packet["travel"] = access["travel"].DeepClone();
		if ( access["offersLimited"] is not null ) packet["offersLimited"] = JsonValue.Create( true );
		packet.Remove( "access" );
		Snapshot = packet;
		Revision++;
	}
}
