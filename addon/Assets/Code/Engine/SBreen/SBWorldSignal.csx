/// <summary>One script's view of the current game. Bind only after the host has installed its adapter.</summary>
public sealed class SBWorldSignal
{
	SBInstance _script;
	SuperuserHost _host;
	SBWorldSignalGame _game;
	SuperuserGameAdapter _adapter;
	SBObservation _trace;
	Dictionary<Guid, string> _bodies;
	string _salt;
	double _until;
	int _published;

	public SBWorldSignal( SBInstance script ) { _script = script; }

	SBWorldSignalGame Current()
	{
		if ( _host is null || !_host.IsValid() || _host.GameObject.IsDestroyed || _host.Scene != Game.ActiveScene )
			_host = SuperuserHost.Find( Game.ActiveScene );
		var host = _host;
		if ( host is null || host.State != _script.State || !host.State.IsReady || host.State.IsMigrated || _script.Failed || host.Scene.IsLoading || !SuperuserHost.IsHostMachine() ) return null;
		if ( _adapter == host.Adapter && _game is not null ) return _game;
		Stop();
		_adapter = host.Adapter;
		_game = _adapter?.ScriptWorld();
		if ( _game is null && SBWorldSignalEngine.Interested( _script ) ) _game = new SBWorldSignalEngine();
		if ( _game is not null ) _game.Start( _script, host );
		return _game;
	}

	public string BodyKey( Guid body )
	{
		_bodies ??= new Dictionary<Guid, string>();
		if ( _bodies.ContainsKey( body ) ) return _bodies[body];
		_salt ??= SuperuserNetworkHash.NewRandom();
		if ( _bodies.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) _bodies.Clear();
		var key = SuperuserNetworkHash.Hash( _salt, body.ToString( "N" ) );
		_bodies[body] = key;
		return key;
	}

	string Detail( string field )
	{
		if ( _script.EventName != "observe.trace" || _trace is null ) return "";
		if ( field == "weapon" ) return _trace.Weapon is null ? "" : Current()?.ObservationKey( _trace.Weapon ) ?? "";
		if ( field == "shot" )
		{
			if ( _trace.Shot == Guid.Empty ) return "";
			_salt ??= SuperuserNetworkHash.NewRandom();
			return SuperuserNetworkHash.Hash( _salt, "shot:" + _trace.Shot.ToString( "N" ) );
		}
		return _trace.Detail( field );
	}

	public SBValue Call( string name, List<SBValue> args, Dictionary<string, SBValue> named )
	{
		if ( name == "observe.detail" ) return SBDataValue.Text( Detail( args[0].Text ) );
		if ( name == "observe.read" && (args[1].Text == "appearance" || args[1].Text == "clothing" || args[1].Text == "scale" || args[1].Text == "scaleRaw"
			|| args[1].Text == "position" || args[1].Text == "rotation" || args[1].Text == "body" || args[1].Text == "facing" || args[1].Text == "graph" || args[1].Text == "animation" || args[1].Text == "outfit") )
			return SBDataValue.Text( SBObservation.Appearance( _script, args[0], args[1].Text ) );
		var game = Current();
		if ( game is null && SBWorldSignalCatalog.Optional( name ) )
		{
			if ( name == "observe.near" || name == "observe.scan" ) return SBDataValue.Int( 0 );
			return name == "combat.tag" ? SBDataValue.Bool( false ) : SBDataValue.Text( "" );
		}
		if ( game is null ) throw new Exception( "World queries require an active game host." );
		return game.Call( name, args );
	}

	public SuperuserCommandResult Execute( string name, List<SBValue> args, Connection caller, string permission )
	{
		var game = Current();
		return game is null ? SuperuserCommandResult.Refused( "unsupported", "World action unavailable." ) : game.Execute( name, args, caller, permission );
	}

	string Recipient( Connection actor, string name )
	{
		if ( !_script.Listens( name ) ) return null;
		var now = RealTime.NowDouble;
		if ( now >= _until ) { _until = now + 1.0; _published = 0; }
		if ( ++_published > 512 ) return null;
		return SBMotion.Visible( _script, actor );
	}

	public void Trace( Connection actor, SBObservation detail, string start, string end, string kind )
	{
		var id = Recipient( actor, "observe.trace" );
		if ( id is null ) return;
		_trace = detail;
		try { _script.Observer( "observe.trace", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( start ), SBDataValue.Text( end ), SBDataValue.Text( kind ) } ); }
		finally { _trace = null; }
	}

	public void Push( Connection actor, GameObject item )
	{
		var id = Recipient( actor, "observe.push" );
		if ( id is null ) return;
		var key = Current()?.ObservationKey( item );
		if ( !string.IsNullOrEmpty( key ) ) _script.Observer( "observe.push", new List<SBValue> { new SBValue( "player", id ), SBDataValue.Text( key ) } );
	}

	public void Tick( float now )
	{
		if ( Current() is null ) Stop();
	}

	public void FlushCombat() => _game?.FlushCombat();
	public void Refresh() => Stop();
	public void Stop()
	{
		_game?.Stop();
		_game = null;
		_adapter = null;
		_host = null;
	}
}
