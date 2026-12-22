public sealed class SUPerfPeer
{
	public double At;
	public double Sent;
	public double Received;
	public double Ping;
	public string Raw;
	public string Name;
}

public sealed class SUPerfConnection
{
	public string Id;
	public JsonObject Row;
}

/// <summary>A few connections a frame: reading one costs more than the rest of a sample, and a full server has a hundred.</summary>
public sealed class SUPerfNetwork
{
	Dictionary<Guid, SUPerfPeer> _peers = new Dictionary<Guid, SUPerfPeer>();
	Dictionary<string, int> _traffic = new Dictionary<string, int>();
	public double In = -1;
	public double Out = -1;
	public double Ping = -1;
	public List<SUPerfConnection> Connections = new List<SUPerfConnection>();
	public List<JsonObject> Commands = new List<JsonObject>();
	public bool Limited;
	List<Connection> _waiting;
	List<SUPerfConnection> _rows;
	int _next;
	double _since;
	double _in;
	double _out;
	double _ping;
	bool _known;
	public void Forget( Guid id ) => _peers.Remove( id );
	public void Traffic( string name )
	{
		// Neither the logs nor staff chat announce these to everyone, so the request table must not either.
		if ( name == "vanish" || name == "unvanish" ) return;
		if ( _traffic.ContainsKey( name ) ) _traffic[name]++;
		else if ( _traffic.Count < 128 ) _traffic[name] = 1;
	}

	public void Idle( double now )
	{
		_peers.Clear();
		_traffic.Clear();
		_waiting = null;
		// A page can be built before the first pass after a pause ends. It must not list players who have left.
		Connections = new List<SUPerfConnection>();
		Commands = new List<JsonObject>();
		Limited = false;
		_since = now;
		Ping = -1;
		In = -1;
		Out = -1;
	}

	public void Begin()
	{
		if ( _waiting is not null ) return;
		_waiting = Connection.All.ToList();
		_rows = new List<SUPerfConnection>();
		_next = 0;
		_in = 0;
		_out = 0;
		_ping = 0;
		_known = true;
	}

	public bool Busy => _waiting is not null;
	public void Advance( SuperuserHostState state, double now, double stop )
	{
		while ( _next < _waiting.Count && RealTime.NowDouble < stop ) Read( state, _waiting[_next++], now );
		if ( _next < _waiting.Count ) return;
		_waiting = null;
		Connections = _rows;
		Ping = _rows.Count == 0 ? -1 : _ping / _rows.Count;
		In = _known && _rows.Count > 0 ? _in : -1;
		Out = _known && _rows.Count > 0 ? _out : -1;
		Limited = _traffic.Count >= 128;
		Commands = new List<JsonObject>();
		foreach ( var name in _traffic.Keys.OrderByDescending( x => _traffic[x] ).ToList() )
		{
			var row = new JsonObject();
			row["name"] = JsonValue.Create( name );
			row["perSec"] = JsonValue.Create( Math.Round( _traffic[name] / Math.Max( 0.1, now - _since ), 2 ) );
			Commands.Add( row );
		}
		_traffic.Clear();
		_since = now;
	}

	void Read( SuperuserHostState state, Connection player, double now )
	{
		if ( player.IsHost || !player.IsActive ) return;
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null || state.FindPlayer( id ) != player || state.Vanish.IsVanished( id ) ) return;
		if ( !_peers.ContainsKey( player.Id ) ) _peers[player.Id] = new SUPerfPeer();
		var peer = _peers[player.Id];
		if ( peer.Raw != player.DisplayName )
		{
			peer.Raw = player.DisplayName;
			peer.Name = SBChatText.Clean( peer.Raw, 48 );
		}
		// ConnectionStats itself is serializable; its members are not on the Breen allowlist.
		var stats = JsonNode.Parse( Json.Serialize( player.Stats ) ) as JsonObject;
		var sent = (double)player.MessagesSent;
		var received = (double)player.MessagesRecieved;
		var ping = (double)player.Ping;
		var elapsed = peer.At > 0 ? now - peer.At : 0;
		var row = new JsonObject();
		row["name"] = JsonValue.Create( peer.Name );
		row["pingMs"] = JsonValue.Create( ping );
		row["jitterMs"] = elapsed > 0 ? JsonValue.Create( Math.Abs( ping - peer.Ping ) ) : null;
		row["sentPerSec"] = elapsed > 0 && sent >= peer.Sent ? JsonValue.Create( Math.Round( (sent - peer.Sent) / elapsed, 1 ) ) : null;
		row["receivedPerSec"] = elapsed > 0 && received >= peer.Received ? JsonValue.Create( Math.Round( (received - peer.Received) / elapsed, 1 ) ) : null;
		peer.Sent = sent;
		peer.Received = received;
		peer.Ping = ping;
		peer.At = now;
		_ping += ping;
		var incoming = stats["InBytesPerSecond"].GetValue<double>() / 1024;
		var outgoing = stats["OutBytesPerSecond"].GetValue<double>() / 1024;
		var quality = stats["ConnectionQuality"].GetValue<double>();
		// Loopback reports an entirely empty transport record even while message counters advance.
		var known = incoming > 0 || outgoing > 0 || quality > 0;
		if ( !known ) _known = false;
		_in += incoming;
		_out += outgoing;
		row["inKBs"] = known ? JsonValue.Create( Math.Round( incoming, 2 ) ) : null;
		row["outKBs"] = known ? JsonValue.Create( Math.Round( outgoing, 2 ) ) : null;
		row["lossEstimatePct"] = known && quality >= 0 && quality <= 1 ? JsonValue.Create( Math.Round( (1 - quality) * 100, 2 ) ) : null;
		_rows.Add( new SUPerfConnection { Id = id, Row = row } );
	}
}
