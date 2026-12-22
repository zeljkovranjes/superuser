public sealed class SUPerfPeer
{
	public double Sent;
	public double Received;
	public double Ping;
	public bool Started;
}

public sealed class SUPerfNetwork
{
	Dictionary<Guid, SUPerfPeer> _peers = new Dictionary<Guid, SUPerfPeer>();
	Dictionary<string, int> _traffic = new Dictionary<string, int>();
	public double In;
	public double Out;
	public double Ping;
	public JsonArray Network;
	public JsonArray Commands;
	public bool Limited;
	public void Forget( Guid id ) => _peers.Remove( id );
	public void Traffic( string name )
	{
		if ( _traffic.ContainsKey( name ) ) _traffic[name]++;
		else if ( _traffic.Count < 128 ) _traffic[name] = 1;
	}

	public void Idle()
	{
		_peers.Clear();
		_traffic.Clear();
		Ping = -1;
		In = -1;
		Out = -1;
	}
	public void Sample( SuperuserHostState state, double elapsed )
	{
		In = 0;
		Out = 0;
		Ping = 0;
		Network = new JsonArray();
		var complete = true;
		foreach ( var player in Connection.All )
		{
			if ( player.IsHost || !player.IsActive ) continue;
			var id = SuperuserHostState.PlayerId( player );
			if ( id is null || state.FindPlayer( id ) != player || state.Vanish.IsVanished( id ) ) continue;
			if ( !_peers.ContainsKey( player.Id ) ) _peers[player.Id] = new SUPerfPeer();
			var peer = _peers[player.Id];
			// ConnectionStats itself is serializable; its members are not on the Breen allowlist.
			var stats = JsonNode.Parse( Json.Serialize( player.Stats ) ) as JsonObject;
			var sent = (double)player.MessagesSent;
			var received = (double)player.MessagesRecieved;
			var ping = (double)player.Ping;
			var row = new JsonObject();
			var subjects = new JsonArray();
			subjects.Add( JsonValue.Create( id ) );
			row["subjects"] = subjects;
			row["name"] = JsonValue.Create( SBChatText.Clean( player.DisplayName, 48 ) );
			row["pingMs"] = JsonValue.Create( ping );
			row["jitterMs"] = peer.Started ? JsonValue.Create( Math.Abs( ping - peer.Ping ) ) : null;
			row["sentPerSec"] = peer.Started && sent >= peer.Sent ? JsonValue.Create( Math.Round( (sent - peer.Sent) / elapsed, 1 ) ) : null;
			row["receivedPerSec"] = peer.Started && received >= peer.Received ? JsonValue.Create( Math.Round( (received - peer.Received) / elapsed, 1 ) ) : null;
			peer.Sent = sent;
			peer.Received = received;
			peer.Ping = ping;
			peer.Started = true;
			Ping += ping;
			var incoming = stats["InBytesPerSecond"].GetValue<double>() / 1024;
			var outgoing = stats["OutBytesPerSecond"].GetValue<double>() / 1024;
			var quality = stats["ConnectionQuality"].GetValue<double>();
			// Loopback reports an entirely empty transport record even while message counters advance.
			var known = incoming > 0 || outgoing > 0 || quality > 0;
			if ( !known ) complete = false;
			In += incoming;
			Out += outgoing;
			row["inKBs"] = known ? JsonValue.Create( Math.Round( incoming, 2 ) ) : null;
			row["outKBs"] = known ? JsonValue.Create( Math.Round( outgoing, 2 ) ) : null;
			row["lossEstimatePct"] = known && quality >= 0 && quality <= 1 ? JsonValue.Create( Math.Round( (1 - quality) * 100, 2 ) ) : null;
			Network.Add( row );
		}
		Ping = Network.Count == 0 ? -1 : Ping / Network.Count;
		if ( !complete || Network.Count == 0 ) { In = -1; Out = -1; }
		Limited = _traffic.Count >= 128;
		Commands = new JsonArray();
		var names = _traffic.Keys.ToList();
		names.Sort( ( a, b ) => _traffic[b] - _traffic[a] );
		foreach ( var name in names )
		{
			var row = new JsonObject();
			row["name"] = JsonValue.Create( name );
			row["perSec"] = JsonValue.Create( Math.Round( _traffic[name] / elapsed, 2 ) );
			Commands.Add( row );
		}
		_traffic.Clear();
	}
}
