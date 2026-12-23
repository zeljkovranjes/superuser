/// <summary>Read-only host facts. No script string is ever resolved to a player or to a host member.</summary>
public static class SBDataApi
{
	public static SBValue Call( SBInstance instance, string name, List<SBValue> args )
	{
		if ( name.StartsWith( "text." ) ) return SBDataText.Call( name, args );
		var state = instance.State;
		switch ( name )
		{
			case "server.game": return SBDataValue.Label( Game.Ident );
			case "server.hostname": return SBDataValue.Label( Networking.ServerName );
			case "server.map": return SBDataValue.Label( Networking.MapName );
			case "server.capacity": return SBDataValue.Int( Networking.MaxPlayers );
			case "server.dedicated": return SBDataValue.Bool( Networking.IsDedicatedServer );
			case "server.now": return SBDataValue.Int( SuperuserHostState.Now() );
			case "server.uptime": return SBDataValue.Int( Math.Max( 0L, SuperuserHostState.Now() - state.Menu.Started ) );
			case "server.clock": return SBDataValue.Number( RealTime.NowDouble );
			case "server.rejoining": return SBDataValue.Bool( state.Rejoining );
			case "server.locale": return SBDataValue.Text( SuperuserLocale.ServerDefault() );
			case "metrics.frameMs": return SBDataValue.Number( RealTime.Delta * 1000.0 );
			case "metrics.fps": return SBDataValue.Number( RealTime.Delta > 0f ? 1.0 / RealTime.Delta : 0.0 );
			case "metrics.tickRate": return SBDataValue.Number( Game.ActiveScene.FixedUpdateFrequency );
			case "people.count": return SBDataValue.Int( Roster( instance ).Count );
			case "people.at": return SBDataValue.At( Roster( instance ), args[0] );
			case "people.key": return SBDataValue.PlayerKey( args[0].Text, args[1] );
		}
		return Player( instance, name, args );
	}

	// Build at most once per handler, only on demand. FindPlayer is the host's constant-time online index.
	// Connection.All alone also includes pending arrivals, refused joins and stale connections after migration.
	static List<string> Roster( SBInstance instance )
	{
		instance.People ??= VisibleRoster( instance.State, Actor( instance ) );
		return instance.People;
	}

	public static List<string> VisibleRoster( SuperuserHostState state, string actor )
	{
		var players = new List<string>();
		var count = 0;
		foreach ( var connection in Connection.All )
		{
			if ( ++count > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			var id = SuperuserHostState.PlayerId( connection );
			if ( id is not null && state.FindPlayer( id ) == connection && Visible( state, actor, connection, id ) ) players.Add( id );
		}
		return players;
	}

	public static bool Visible( SuperuserHostState state, string actor, Connection connection, string id )
	{
		if ( connection is null || (!connection.IsActive && !connection.IsHost) ) return false;
		if ( state.Departures.Connected( connection.Id.ToString() ) != id ) return false;
		return !state.Vanish.IsVanished( id ) || Finds( state, actor );
	}

	static bool Finds( SuperuserHostState state, string actor ) => actor is not null && state.Vanish.MayFind( state, actor );

	/// <summary>
	/// Whether vanish hides them; their vanish ends only after every module heard of their leave. A command answers its
	/// caller: one who can't find hidden staff gets what they'd get about someone who is offline.
	/// </summary>
	public static bool Hidden( SBInstance instance, string id )
		=> instance.State.Vanish.IsVanished( id ) && (!instance.IsCommand || Finds( instance.State, Actor( instance ) ));

	static string Actor( SBInstance instance )
	{
		var id = SuperuserHostState.PlayerId( instance.Caller );
		return id is not null && instance.State.FindPlayer( id ) == instance.Caller ? id : null;
	}

	static SBValue Player( SBInstance instance, string name, List<SBValue> args )
	{
		var state = instance.State;
		var id = SBDataValue.Handle( args[0] );
		var connection = state.FindPlayer( id );
		var online = Visible( state, Actor( instance ), connection, id );
		switch ( name )
		{
			case "people.online": return SBDataValue.Bool( online );
			case "metrics.ping": return SBDataValue.Int( online ? Math.Max( 0, (int)connection.Ping ) : 0 );
			case "metrics.packetLoss":
				if ( !online || connection.IsHost || !Networking.IsActive ) return SBDataValue.Number( -1 );
				var hub = SBHub.Find();
				return SBDataValue.Number( hub is null ? -1 : hub.Loss( connection ) );
			case "people.hasPerm":
			case "people.mayAct":
				var key = args[1].Text;
				if ( !online || !SBDataValue.LocalPermission( instance.Program, key ) ) return SBDataValue.Bool( false );
				if ( name == "people.hasPerm" ) return SBDataValue.Bool( state.Has( id, key ) );
				var actor = Actor( instance );
				return SBDataValue.Bool( actor is not null && state.Resolver.MayAct( actor, key, id ).IsAllowed );
		}
		var record = online ? state.Menu.Seen.Player( id ) : null;
		switch ( name )
		{
			case "people.sessionSeconds":
			case "people.playtimeSeconds":
				return SBDataValue.Int( SBDataValue.TimePlayed( record, SuperuserHostState.Now(), name == "people.playtimeSeconds" ) );
			case "people.sessions": return SBDataValue.Int( record is null ? 0 : record.Sessions );
			case "people.firstSeen":
				var viewer = Actor( instance );
				return SBDataValue.Int( record is not null && (viewer == id || state.SeesPlayers( viewer )) && record.First <= SuperuserUtc.MaximumSeconds ? record.First : 0L );
		}
		throw new Exception( "Unknown data operation." );
	}
}
