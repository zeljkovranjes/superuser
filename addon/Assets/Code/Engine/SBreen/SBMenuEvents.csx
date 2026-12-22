/// <summary>Host observations, never commands. Only sample a player list while there are active subscribers.</summary>
public sealed class SBMenuEvents
{
	public bool WatchChat;
	bool _use;
	bool _vehicles;
	bool _props;
	double _next;
	SuperuserHostState _state;
	Dictionary<SBInstance, string> _states = new Dictionary<SBInstance, string>();
	Dictionary<Guid, GameObject> _rides = new Dictionary<Guid, GameObject>();
	Dictionary<SBInstance, SBWindowLimit> _limits = new Dictionary<SBInstance, SBWindowLimit>();
	SBWindowLimit _all = new SBWindowLimit( 256, 1 );
	Dictionary<Guid, SBWindowLimit> _presses = new Dictionary<Guid, SBWindowLimit>();
	Dictionary<SBInstance, SBWindowLimit> _useLimits = new Dictionary<SBInstance, SBWindowLimit>();
	SBWindowLimit _allUses = new SBWindowLimit( 256, 1 );

	public void Frame( SuperuserHost host )
	{
		_state = host.State;
		var sample = RealTime.NowDouble >= _next;
		if ( sample )
		{
			_next = RealTime.NowDouble + 0.1;
			Subscriptions( host.Adapter );
			if ( _props && host.Adapter.IsValid() ) host.Adapter.ScriptPropEvents( this );
		}
		if ( !_use && (!sample || !_vehicles) ) return;
		var seen = 0;
		foreach ( var player in Connection.All )
		{
			if ( ++seen > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			if ( player.IsDedicatedServer || !player.IsActive && !player.IsHost ) continue;
			if ( _use && player.Pressed( "use" ) )
			{
				if ( !_presses.ContainsKey( player.Id ) ) _presses[player.Id] = new SBWindowLimit( 8, 1 );
				if ( _presses[player.Id].Allow( RealTime.NowDouble ) ) Emit( "player.use", player, null, null );
			}
			if ( sample && _vehicles && host.Adapter.IsValid() ) Vehicle( host.Adapter, player );
		}
	}

	void Subscriptions( SuperuserGameAdapter adapter )
	{
		_use = false;
		_vehicles = false;
		WatchChat = false;
		var props = false;
		string phase = null;
		foreach ( var script in _state.Modules.Scripts.Active )
		{
			if ( script.Failed ) continue;
			_use |= script.Listens( "player.use" );
			_vehicles |= script.Listens( "vehicle.enter" ) || script.Listens( "vehicle.exit" );
			WatchChat |= script.Listens( "chat.typing" );
			props |= script.Listens( "prop.removed" );
			if ( !script.Listens( "game.state" ) ) { _states.Remove( script ); continue; }
			phase ??= adapter.IsValid() ? adapter.ScriptGameState() : Game.IsPaused ? "paused" : "playing";
			if ( !SBParser.IsId( phase ) || _states.ContainsKey( script ) && _states[script] == phase || !Budget( script ) ) continue;
			_states[script] = phase;
			script.Observer( "game.state", new List<SBValue> { SBDataValue.Text( phase ) } );
		}
		if ( !_use ) _presses.Clear();
		if ( !_vehicles ) _rides.Clear();
		if ( _props && !props && adapter.IsValid() ) adapter.ScriptPropEvents( null );
		_props = props;
	}

	void Vehicle( SuperuserGameAdapter adapter, Connection player )
	{
		var next = adapter.ScriptVehicle( player );
		if ( !next.IsValid() || next.IsDestroyed ) next = null;
		var old = _rides.ContainsKey( player.Id ) ? _rides[player.Id] : null;
		if ( next == old ) return;
		if ( old is not null ) Emit( "vehicle.exit", player, old.IsValid() && !old.IsDestroyed ? old : null, null );
		if ( next is null ) _rides.Remove( player.Id );
		else
		{
			_rides[player.Id] = next;
			Emit( "vehicle.enter", player, next, null );
		}
	}

	public void Typing( SBMenuPeer peer, Connection player, bool typing )
	{
		var previous = peer.TypingUntil > 0;
		peer.TypingUntil = typing ? RealTime.NowDouble + 6.0 : 0.0;
		if ( previous != typing ) Emit( "chat.typing", player, null, SBDataValue.Bool( typing ) );
	}

	public void Removed( Connection owner, string name ) => Emit( "prop.removed", owner, null, SBDataValue.Label( name ) );

	bool Budget( SBInstance script, bool use = false )
	{
		var limits = use ? _useLimits : _limits;
		if ( !limits.ContainsKey( script ) ) limits[script] = new SBWindowLimit( 64, 1 );
		return limits[script].Allow( RealTime.NowDouble );
	}

	void Emit( string name, Connection player, GameObject subject, SBValue extra )
	{
		if ( player is null ) return;
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null || _state.FindPlayer( id ) != player || _state.Vanish.IsVanished( id ) ) return;
		var use = name == "player.use";
		if ( !(use ? _allUses : _all).Allow( RealTime.NowDouble ) ) return;
		var args = new List<SBValue> { new SBValue( "player", id ) };
		if ( extra is not null ) args.Add( extra );
		foreach ( var script in _state.Modules.Scripts.Active )
		{
			if ( !script.Listens( name ) || !Budget( script, use ) ) continue;
			var before = script.Subject;
			script.Subject = subject;
			try { script.Observer( name, args ); }
			finally { script.Subject = before; }
		}
	}

	public void Disconnect( Connection player ) { _rides.Remove( player.Id ); _presses.Remove( player.Id ); }
	public void Forget( SBInstance script ) { _states.Remove( script ); _limits.Remove( script ); _useLimits.Remove( script ); }
}
