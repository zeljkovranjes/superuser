/// <summary>Transient host observations. Endpoint hashes are salted per instance and never cross into a script.</summary>
public sealed class SBMotionPeers
{
	const int Capacity = 1024;
	SBInstance _script;
	bool _arrivals;
	bool _sessions;
	string _salt;
	Dictionary<Guid, string> _keys = new Dictionary<Guid, string>();
	Dictionary<Guid, string> _online = new Dictionary<Guid, string>();
	Dictionary<string, double> _departed = new Dictionary<string, double>();
	Dictionary<Guid, string> _groups = new Dictionary<Guid, string>();
	HashSet<string> _distinct = new HashSet<string>();
	string[] _accounts;
	string[] _endpoints;
	double[] _times;
	double[] _gaps;
	int _next;
	int _count;
	List<Connection> _pending = new List<Connection>();
	Dictionary<Guid, int> _requests = new Dictionary<Guid, int>();

	public SBMotionPeers( SBInstance script )
	{
		_script = script;
		var caps = script.Program.Capabilities;
		_sessions = caps.Contains( "peers.session" );
		if ( caps.Contains( "peers.accounts" ) ) _salt = SuperuserNetworkHash.NewRandom();
		_arrivals = _salt is not null || caps.Contains( "peers.joins" ) || caps.Contains( "peers.returns" );
		if ( !_arrivals ) return;
		_accounts = new string[Capacity];
		_endpoints = new string[Capacity];
		_times = new double[Capacity];
		_gaps = new double[Capacity];
	}

	// A start handler can ask before the players already here are replayed. The key it got must stay the same.
	string Session( Connection player )
	{
		if ( !_keys.ContainsKey( player.Id ) )
		{
			if ( _keys.Count >= Capacity ) return "";
			_keys[player.Id] = Guid.NewGuid().ToString( "N" );
		}
		return _keys[player.Id];
	}

	public void Join( Connection player )
	{
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null || _online.ContainsKey( player.Id ) || _online.Count >= Capacity ) return;
		_online[player.Id] = id;
		if ( _sessions ) Session( player );
		if ( !_arrivals || _script.State.Vanish.IsVanished( id ) ) return;
		if ( _salt is not null )
		{
			var address = SuperuserNetworkHash.Address( player.Address );
			if ( SuperuserNetworkHash.IsPublic( address ) ) _groups[player.Id] = SuperuserNetworkHash.Hash( _salt, address );
		}
		if ( _script.State.Rejoining ) return;
		var now = RealTime.NowDouble;
		_accounts[_next] = id;
		_endpoints[_next] = _groups.ContainsKey( player.Id ) ? _groups[player.Id] : null;
		_times[_next] = now;
		_gaps[_next] = _departed.ContainsKey( id ) ? now - _departed[id] : -1;
		_departed.Remove( id );
		_next = (_next + 1) % Capacity;
		if ( _count < Capacity ) _count++;
	}

	public void Leave( Connection player )
	{
		var key = player.Id;
		if ( _arrivals && _online.ContainsKey( key ) )
		{
			if ( _departed.Count >= Capacity )
			{
				var oldest = "";
				foreach ( var id in _departed.Keys ) if ( oldest == "" || _departed[id] < _departed[oldest] ) oldest = id;
				_departed.Remove( oldest );
			}
			_departed[_online[key]] = RealTime.NowDouble;
		}
		_online.Remove( key );
		_keys.Remove( key );
		_groups.Remove( key );
		if ( _requests.Remove( key ) ) _pending.Remove( player );
	}

	// Before the request limiter, so don't invoke the VM here or do work proportional to the request stream.
	public void Request( Connection player )
	{
		if ( !_script.ListensAfterRun( "peers.request" ) || !_online.ContainsKey( player.Id ) ) return;
		if ( !_requests.ContainsKey( player.Id ) )
		{
			_pending.Add( player );
			_requests[player.Id] = 1;
		}
		else if ( _requests[player.Id] < int.MaxValue ) _requests[player.Id]++;
	}

	public void Flush()
	{
		for ( int i = 0; i < 4 && _pending.Count > 0 && !_script.Failed; i++ )
		{
			var player = _pending[0];
			_pending.RemoveAt( 0 );
			var count = _requests[player.Id];
			_requests.Remove( player.Id );
			var id = SBMotion.Visible( _script, player );
			if ( id is not null && _script.Listens( "peers.request" ) )
				_script.Event( "peers.request", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Int( count ) } );
		}
	}

	public SBValue Query( string name, Connection player, string id, List<SBValue> args )
	{
		if ( name == "peers.host" ) return SBDataValue.Bool( player is not null && player.IsHost );
		if ( name == "peers.canSpawn" ) return SBDataValue.Bool( player is not null && player.CanSpawnObjects );
		if ( name == "peers.session" ) return SBDataValue.Text( player is null ? "" : Session( player ) );
		if ( player is null ) return SBDataValue.Int( 0 );
		if ( name == "peers.immunity" ) return SBDataValue.Int( _script.State.Resolver.Immunity( id ) );
		var count = 0;
		if ( name == "peers.connections" )
		{
			var scanned = 0;
			foreach ( var other in Connection.All )
			{
				if ( ++scanned > Capacity ) break;
				if ( (other.IsActive || other.IsHost) && _script.State.Departures.Connected( other.Id.ToString() ) == id ) count++;
			}
			return SBDataValue.Int( count );
		}
		var accounts = name == "peers.accounts";
		if ( accounts && (!_groups.ContainsKey( player.Id ) || !SBMotion.PrivateRead( _script )) ) return SBDataValue.Int( 0 );
		var since = RealTime.NowDouble - Math.Clamp( SBMotion.Read( args[1] ), 0.0, 3600.0 );
		var gap = name == "peers.returns" ? SBMotion.Read( args[2] ) : -1;
		if ( accounts ) _distinct.Clear();
		for ( int back = 0; back < _count; back++ )
		{
			var index = (_next + Capacity - 1 - back) % Capacity;
			if ( _times[index] < since ) break;
			if ( accounts )
			{
				if ( _endpoints[index] == _groups[player.Id] && !_script.State.Vanish.IsVanished( _accounts[index] ) ) _distinct.Add( _accounts[index] );
			}
			else if ( _accounts[index] == id && (name == "peers.joins" || _gaps[index] >= 0 && _gaps[index] <= gap) ) count++;
		}
		return SBDataValue.Int( accounts ? _distinct.Count : count );
	}
}
