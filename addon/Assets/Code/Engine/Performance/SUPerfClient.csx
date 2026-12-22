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

	public void Reset()
	{
		Active = false;
		Panel = false;
		Hud = false;
		Snapshot = null;
		Prompt = null;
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
		host.ProfileRequest( "view", Panel ? Tab : "hud", Panel ? Seconds : 60, Hud ? "hud" : "" );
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
		if ( packet.ContainsKey( "confirm" ) ) { Prompt = packet; return; }
		if ( packet.Count == 0 ) { Reset(); return; }
		if ( packet["tab"].ToString() != (Panel ? Tab : "hud") ) return;
		Snapshot = packet;
		Revision++;
	}
}
