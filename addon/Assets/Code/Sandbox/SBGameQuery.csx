/// <summary>Read-only Sandbox data. Never return native handles, scene paths, or a hidden player's presence.</summary>
public static class SBGameQuery
{
	static SBValue Flag( bool value ) => new SBValue( "bool", value ? "true" : "false" );
	static SBValue Count( int value ) => new SBValue( "int", value.ToString() );
	static SBValue Number( float value ) => new SBValue( "number", float.IsFinite( value ) ? SuperuserArgumentParser.Format( value ) : "0" );

	public static SBValue Call( SBInstance instance, string name, List<SBValue> args )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		var adapter = host is null ? null : host.Adapter as SuperuserSandboxAdapter;
		if ( adapter is null || host.State != instance.State || !SuperuserHost.IsHostMachine() || !instance.State.IsReady )
			throw new Exception( "No active Sandbox host." );
		var actions = adapter.Actions;
		if ( name == "game.map" ) return MapName( adapter.Scene );
		if ( name == "game.mapKey" ) return SBDataValue.Text( SuperuserReplayMap.Fingerprint( adapter.Scene ) );
		if ( name == "game.pendingMap" ) return new SBValue( "string", actions is null ? "" : actions.PendingMap );
		if ( name == "game.mapSeconds" ) return Count( actions is null ? 0 : actions.MapSeconds );
		if ( name == "game.lockSeconds" ) return Count( actions is null ? 0 : actions.LockSeconds );
		if ( args.Count == 0 || args[0].Kind != "player" || !SuperuserSteamId.IsValid( args[0].Text ) ) throw new Exception( "Player handle required." );
		var id = args[0].Text;
		var connection = instance.State.FindPlayer( id );
		if ( connection is not null && instance.State.Vanish.IsVanished( id ) )
		{
			var actor = SuperuserHostState.PlayerId( instance.Caller );
			if ( actor is null || !instance.State.Vanish.MayFind( instance.State, actor ) ) connection = null;
		}
		if ( name == "game.propCount" || name == "game.frozenPropCount" )
			return Count( connection is null ? 0 : adapter.Props.Count( adapter.Scene, connection, name == "game.frozenPropCount" ) );
		if ( name == "game.seated" ) return Flag( connection is not null && adapter.IsSeated( connection ) );
		var body = connection is null ? null : Player.FindForConnection( connection );
		var alive = body is not null && body.Health >= 1f;
		switch ( name )
		{
			case "game.alive": return Flag( alive );
			case "game.health": return Number( alive ? body.Health : 0f );
			case "game.maxHealth": return Number( alive ? body.MaxHealth : 0f );
			case "game.armor": return Number( alive ? body.Armour : 0f );
			case "game.maxArmor": return Number( alive ? body.MaxArmour : 0f );
			case "game.spawnProtected": return Flag( alive && body.IsSpawnProtected );
			case "game.god": return Flag( alive && ((body.PlayerData is not null && body.PlayerData.IsGodMode) || (actions is not null && actions.Find( body, "god" ) is not null)) );
			case "game.frozen": return Flag( alive && actions is not null && actions.Find( body, "freeze" ) is not null );
			case "game.jailed": return Flag( alive && actions is not null && actions.Find( body, "jail" ) is not null );
			case "game.movement": return Number( alive ? Movement( body, actions, args[1].Text ) : 0f );
		}
		throw new Exception( "Unknown gameplay query." );
	}

	static float Movement( Player body, SBGameActions actions, string stat )
	{
		var controller = body.Controller;
		if ( controller is null || !controller.IsValid() ) return 0f;
		var index = SBGameMovement.Index( stat );
		if ( index >= 0 )
		{
			var hold = actions is null ? null : actions.Find( body, "movement" );
			return hold is null ? SBGameMovement.Read( controller, index ) : hold.Movement.Value( controller, index );
		}
		if ( controller.Body is null || !controller.Body.IsValid() ) return 0f;
		var velocity = controller.Body.Velocity;
		switch ( stat )
		{
			case "speed": return velocity.Length;
			case "horizontal": return velocity.WithZ( 0f ).Length;
			case "vx": return velocity.x;
			case "vy": return velocity.y;
			case "vz": return velocity.z;
		}
		throw new Exception( "Unknown movement stat." );
	}

	// Many maps, Flatgrass included, are scenes without a map package. Give their name, never a file path.
	static SBValue MapName( Scene scene )
	{
		var map = CurrentMap( scene );
		if ( map != "" ) return new SBValue( "string", map );
		map = Networking.MapName;
		if ( string.IsNullOrEmpty( map ) || map.Contains( '/' ) || map.Contains( '\\' ) ) map = scene.Name ?? "";
		return SBDataValue.Label( map );
	}

	static string CurrentMap( Scene scene )
	{
		var found = "";
		var seen = 0;
		foreach ( var loader in scene.GetAllComponents<MapInstance>() )
		{
			if ( ++seen > 32 ) return "";
			if ( !SBGameMapTarget.Valid( loader.MapName ) ) continue;
			if ( loader.UseMapFromLaunch ) return loader.MapName;
			if ( found == "" ) found = loader.MapName;
		}
		return found;
	}
}
