/// <summary>Per-host gameplay state. Only the caller-bound, audited world dispatcher can start an action.</summary>
public sealed class SBGameActions
{
	const int MaximumHolds = 32;
	const int MaximumEffects = 128;
	List<SBGameHold> _holds = new List<SBGameHold>();
	float _checkHolds;
	float _nextCleanup;
	float _nextMove;
	float _nextMap;
	SBGameMap _map;
	Guid _lockCaller;
	string _lockModule;
	float _lockUntil;

	public string PendingMap => _map is null ? "" : _map.Ident;
	public int MapSeconds => _map is null ? 0 : _map.Remaining;
	public int LockSeconds => _lockModule is null ? 0 : Math.Max( 0, (int)MathF.Ceiling( _lockUntil - RealTime.Now ) );

	public SuperuserCommandResult Run( SuperuserSandboxAdapter adapter, SuperuserHostState state, Connection caller, string module, string verb, Connection target, string value )
	{
		if ( caller is null || Connection.Find( caller.Id ) != caller || string.IsNullOrEmpty( module ) )
			return SuperuserCommandResult.Refused( "denied", "Original caller and script required." );
		if ( verb == "mapcountdown" || verb == "mapcancel" ) return Map( adapter, caller, module, verb, value );
		if ( verb == "lock" || verb == "unlock" ) return Gate( state, caller, module, verb, value );
		if ( target is null || Connection.Find( target.Id ) != target ) return SuperuserCommandResult.Refused( "notfound", "That player is no longer online." );
		var self = caller == target;
		if ( self ? !SBSelfPolicy.Allows( verb ) : Protected( adapter, state, target ) ) return SuperuserCommandResult.Refused( "denied", "That player is protected." );
		if ( verb == "cleanprops" || verb == "freezeprops" )
		{
			if ( RealTime.Now < _nextCleanup ) return SuperuserCommandResult.Refused( "conflict", "Wait a second before changing props again." );
			_nextCleanup = RealTime.Now + 1f;
			return verb == "freezeprops" ? adapter.Props.Freeze( adapter.Scene, target ) : SBGameProps.Clear( adapter.Scene, target );
		}

		var player = Player.FindForConnection( target );
		if ( self && player is not null && SBSelfPolicy.Escapes( verb ) && Held( adapter, player, target ) )
			return SuperuserCommandResult.Refused( "conflict", "You can't do this while you are being held." );
		if ( verb == "respawn" )
		{
			if ( player is not null && (!Movable( player, target ) || Confined( player )) )
				return SuperuserCommandResult.Refused( "conflict", "The player must be dead or free and on foot." );
			var manager = adapter.Scene.GetSystem<GameManager>();
			if ( manager is null || manager.Respawn( target ) is null ) return SuperuserCommandResult.Refused( "failed", "Sandbox could not respawn that player." );
			return SuperuserCommandResult.Success( $"Respawned {target.DisplayName}." );
		}
		if ( player is null || player.Health < 1f ) return SuperuserCommandResult.Refused( "notfound", "That player is not alive." );
		if ( verb == "hp" || verb == "armor" ) return Vital( player, target, verb, value );
		if ( verb == "slay" )
		{
			if ( player.IsSpawnProtected ) return SuperuserCommandResult.Refused( "conflict", "Spawn protection is active." );
			player.OnDamage( new DamageInfo( 1000000f, null, null ) );
			if ( player.IsValid() && !player.GameObject.IsDestroyed && player.Health >= 1f ) return SuperuserCommandResult.Refused( "failed", "The player survived the damage." );
			return SuperuserCommandResult.Success( $"Killed {target.DisplayName}." );
		}
		if ( verb == "unfreeze" ) return End( adapter, module, player, "freeze" );
		if ( verb == "release" ) return End( adapter, module, player, "jail" );
		if ( verb == "resetmovement" )
		{
			var limit = self ? Find( player, "movement" ) : null;
			if ( limit is not null && limit.Caller != caller.Id ) return SuperuserCommandResult.Refused( "denied", "Someone else set your movement." );
			return End( adapter, module, player, "movement" );
		}
		if ( verb == "god" )
		{
			if ( value == "false" ) return End( adapter, module, player, "god" );
			if ( value != "true" ) return SuperuserCommandResult.Refused( "invalid", "Choose true or false." );
			return Begin( adapter, module, caller, target, player, verb, value );
		}
		if ( !Movable( player, target ) ) return SuperuserCommandResult.Refused( "conflict", "The player must be on foot." );
		if ( verb == "collision" )
		{
			if ( value != "on" && Confined( player ) ) return SuperuserCommandResult.Refused( "conflict", "The player is confined." );
			return adapter.ScriptCollision( module, player.GameObject, value );
		}
		if ( verb == "exitnoclip" )
		{
			if ( !player.IsNoclipping ) return SuperuserCommandResult.Refused( "nochange", $"{target.DisplayName} is not in noclip." );
			adapter.SendMotion( target, player.GameObject.Id, verb, Vector3.Zero, 0f );
			return SuperuserCommandResult.Success( $"Sent {target.DisplayName} a request to exit noclip." );
		}
		if ( verb == "freeze" || verb == "jail" || verb == "movement" ) return Begin( adapter, module, caller, target, player, verb, value );
		if ( verb != "goto" && verb != "bring" && verb != "teleport" && verb != "return" && verb != "unstuck" )
			return SuperuserCommandResult.Refused( "unsupported", "Unknown game action." );
		if ( RealTime.Now < _nextMove ) return SuperuserCommandResult.Refused( "conflict", "Wait a moment before teleporting again." );
		var admin = verb == "goto" || verb == "bring" ? Player.FindForConnection( caller ) : null;
		if ( (verb == "goto" || verb == "bring") && !Movable( admin, caller ) ) return SuperuserCommandResult.Refused( "conflict", "You must be alive and on foot." );
		var body = verb == "goto" ? admin : player;
		if ( Confined( body ) ) return SuperuserCommandResult.Refused( "conflict", "The player is confined." );
		var previous = Find( body, "return" );
		if ( verb == "return" && (previous is null || previous.Module != module) ) return SuperuserCommandResult.Refused( "nochange", "No previous position for this script and spawn." );
		var remember = verb == "bring" || verb == "teleport";
		if ( remember && previous is null && _holds.Count >= MaximumEffects )
			return SuperuserCommandResult.Refused( "conflict", "Cannot save another return position." );
		var origin = body.WorldPosition;
		_nextMove = RealTime.Now + 0.1f;
		var result = SBGameTravel.Move( adapter, body.Network.Owner, body, verb == "goto" ? player : admin, verb, value, previous, module );
		if ( result.Outcome != "success" ) return result;
		if ( previous is not null ) _holds.Remove( previous );
		if ( remember )
			_holds.Add( new SBGameHold( module, "return", caller, target, body ) { Anchor = origin } );
		return result;
	}

	static SuperuserCommandResult Vital( Player player, Connection target, string verb, string value )
	{
		var armor = verb == "armor";
		var label = armor ? "armor" : "health";
		var min = armor ? 0 : 1;
		if ( !SuperuserArgumentParser.IsInteger( value ) ) return SuperuserCommandResult.Refused( "invalid", "Expected a whole number." );
		var amount = SuperuserArgumentParser.ReadInteger( value );
		if ( amount < min || amount > 1000 ) return SuperuserCommandResult.Refused( "invalid", $"Choose {label} between {min} and 1000." );
		if ( (armor ? player.Armour : player.Health) == amount ) return SuperuserCommandResult.Refused( "nochange", $"{target.DisplayName} already has {amount} {label}." );
		if ( armor ) player.Armour = (float)amount;
		else player.Health = (float)amount;
		return SuperuserCommandResult.Success( $"Set {target.DisplayName}'s {label} to {amount}." );
	}

	public static bool Protected( SuperuserSandboxAdapter adapter, SuperuserHostState state, Connection target )
	{
		var id = SuperuserHostState.PlayerId( target );
		return id is null || state.IsRuntimeOwner( adapter, target ) || state.Resolver.TargetImmunity( id ) == SuperuserOwners.OwnerImmunity;
	}

	public static bool Movable( Player player, Connection owner )
	{
		return player is not null && player.IsValid() && !player.GameObject.IsDestroyed && player.Health >= 1f
			&& player.GameObject.IsRoot && player.Network.Owner is not null && player.Network.Owner.Id == owner.Id
			&& (player.Driving is null || !player.Driving.IsValid()) && player.WorldPosition.IsFinite
			&& player.Controller is not null && player.Controller.IsValid() && player.Controller.Body is not null && player.Controller.Body.IsValid();
	}

	public SBGameHold Find( Player body, string kind )
	{
		foreach ( var hold in _holds ) if ( hold.Body == body && hold.Kind == kind ) return hold;
		return null;
	}

	bool Confined( Player body ) => Find( body, "freeze" ) is not null || Find( body, "jail" ) is not null;

	// Every kind of hold: a jail or freeze, a physgun grip or group session, and a frozen area.
	bool Held( SuperuserSandboxAdapter adapter, Player body, Connection owner )
	{
		if ( Confined( body ) || adapter.Interactions is not null && adapter.Interactions.Busy( owner ) ) return true;
		var pawn = adapter.Contacts is null ? null : adapter.Contacts.Find( owner );
		return pawn is not null && pawn.Body == body && pawn.FrozenUntil > RealTime.Now;
	}

	// A verified release can supersede another script's live jail, never its other holds or stored data.
	public bool FreeVisitor( SuperuserSandboxAdapter adapter, SuperuserHostState state, Player body, Connection owner, string issuer )
	{
		var jail = Find( body, "jail" );
		if ( jail is null || !jail.Current( adapter, state, owner ) ) return false;
		var jailer = SuperuserHostState.PlayerId( Connection.Find( jail.Caller ) );
		if ( jailer is null || issuer != jailer && state.Resolver.Immunity( issuer ) <= state.Resolver.Immunity( jailer ) ) return false;
		Release( adapter, _holds.IndexOf( jail ) );
		return true;
	}

	SuperuserCommandResult Begin( SuperuserSandboxAdapter adapter, string module, Connection caller, Connection target, Player body, string kind, string value )
	{
		var existing = Find( body, kind );
		if ( existing is not null && (kind != "movement" || existing.Module != module || existing.Caller != caller.Id) )
			return SuperuserCommandResult.Refused( "conflict", "That effect is already active." );
		if ( existing is null && _holds.Count >= MaximumEffects ) return SuperuserCommandResult.Refused( "conflict", "The server has reached its effect limit." );
		if ( kind == "freeze" || kind == "jail" )
		{
			if ( Confined( body ) ) return SuperuserCommandResult.Refused( "conflict", "The player is already confined." );
			var count = 0;
			foreach ( var other in _holds ) if ( other.Kind == "freeze" || other.Kind == "jail" ) count++;
			if ( count >= MaximumHolds ) return SuperuserCommandResult.Refused( "conflict", "The server has reached its hold limit." );
		}
		var hold = existing ?? new SBGameHold( module, kind, caller, target, body );
		if ( kind == "jail" )
		{
			var radius = SuperuserArgumentParser.IsNumber( value ) ? SuperuserArgumentParser.ReadNumber( value ) : 0;
			if ( radius < 48 || radius > 512 ) return SuperuserCommandResult.Refused( "invalid", "Choose a radius between 48 and 512." );
			hold.Radius = (float)radius;
		}
		if ( kind == "movement" )
		{
			hold.Movement ??= new SBGameMovement();
			if ( !hold.Movement.Set( value ) ) return SuperuserCommandResult.Refused( "invalid", "Unknown movement stat or value out of range." );
		}
		if ( existing is null ) _holds.Add( hold );
		hold.Renew( adapter, target, true );
		return SuperuserCommandResult.Success( $"Applied {kind} to {target.DisplayName}." );
	}

	SuperuserCommandResult End( SuperuserSandboxAdapter adapter, string module, Player body, string kind )
	{
		var hold = Find( body, kind );
		if ( hold is null ) return SuperuserCommandResult.Refused( "nochange", "That effect is not active." );
		if ( hold.Module != module ) return SuperuserCommandResult.Refused( "conflict", "Another script owns that effect." );
		_holds.Remove( hold );
		hold.Release( adapter );
		return SuperuserCommandResult.Success( $"Removed {kind} from {body.Network.Owner.DisplayName}." );
	}

	SuperuserCommandResult Map( SuperuserSandboxAdapter adapter, Connection caller, string module, string verb, string value )
	{
		if ( verb == "mapcancel" )
		{
			if ( _map is null || _map.Module != module ) return SuperuserCommandResult.Refused( "nochange", "This script has no pending map change." );
			if ( _map.Loading ) return SuperuserCommandResult.Refused( "conflict", "Loading has already begun." );
			CancelMap( adapter, "Cancelled by request." );
			return SuperuserCommandResult.Success( "Cancelled the pending map change." );
		}
		var separator = value.IndexOf( ':' );
		var seconds = separator > 0 ? SBGameMapTarget.Seconds( value.Substring( separator + 1 ) ) : 0;
		if ( seconds == 0 ) return SuperuserCommandResult.Refused( "invalid", "Choose a countdown of 5 to 300 whole seconds." );
		var ident = value.Substring( 0, separator );
		if ( !SBGameMapTarget.Valid( ident ) ) return SuperuserCommandResult.Refused( "invalid", "Choose a map package like facepunch.construct." );
		if ( _map is not null || RealTime.Now < _nextMap ) return SuperuserCommandResult.Refused( "conflict", "A map change is pending or was just requested." );
		_nextMap = RealTime.Now + 10f;
		_map = new SBGameMap( module, caller.Id, ident, seconds );
		return SuperuserCommandResult.Success( $"Checking {ident} before a {seconds} second countdown." );
	}

	string _mapProblem = "";

	/// <summary>A map change by staff instead of a script. Null when it started.</summary>
	public string ChangeMap( string actor, string ident, int seconds )
	{
		if ( !SBGameMapTarget.Valid( ident ) ) return "Choose a map package like facepunch.construct.";
		if ( _map is not null || RealTime.Now < _nextMap ) return "A map change is pending or was just requested.";
		_nextMap = RealTime.Now + 10f;
		_mapProblem = "";
		_map = SBGameMap.ForStaff( actor, ident, seconds );
		return null;
	}

	public bool CancelStaffMap( SuperuserSandboxAdapter adapter )
	{
		if ( _map is null || !_map.IsStaff || _map.Loading ) return false;
		_mapProblem = "Cancelled.";
		CancelMap( adapter, "Cancelled by staff." );
		return true;
	}

	public string StaffMap() => _map is not null && _map.IsStaff ? _map.Ident : _mapProblem == "" ? "" : "!" + _mapProblem;

	SuperuserCommandResult Gate( SuperuserHostState state, Connection caller, string module, string verb, string value )
	{
		if ( verb == "unlock" )
		{
			if ( !Locked( state ) || _lockModule != module ) return SuperuserCommandResult.Refused( "nochange", "This script has no active join lock." );
			_lockModule = null;
			return SuperuserCommandResult.Success( "Released the join lock." );
		}
		if ( Locked( state ) ) return SuperuserCommandResult.Refused( "conflict", "New joins are already paused." );
		var seconds = SuperuserArgumentParser.IsInteger( value ) ? SuperuserArgumentParser.ReadInteger( value ) : 0;
		if ( seconds < 1 || seconds > 300 ) return SuperuserCommandResult.Refused( "invalid", "Choose 1 to 300 whole seconds." );
		_lockCaller = caller.Id;
		_lockModule = module;
		_lockUntil = RealTime.Now + (float)seconds;
		return SuperuserCommandResult.Success( $"Paused new non-owner joins for {seconds} seconds." );
	}

	public bool Locked( SuperuserHostState state )
	{
		if ( _lockModule is null ) return false;
		var actor = SuperuserHostState.PlayerId( Connection.Find( _lockCaller ) );
		if ( RealTime.Now < _lockUntil && actor is not null && state.Has( actor, "admin.world.lock" ) ) return true;
		_lockModule = null;
		return false;
	}

	public void Stop( SuperuserSandboxAdapter adapter, string module )
	{
		if ( _lockModule == module ) _lockModule = null;
		if ( _map is not null && _map.Module == module ) CancelMap( adapter, "The requesting script stopped." );
		for ( var i = _holds.Count - 1; i >= 0; i-- )
			if ( _holds[i].Module == module ) Release( adapter, i );
	}

	void Release( SuperuserSandboxAdapter adapter, int index )
	{
		var hold = _holds[index];
		_holds.RemoveAt( index );
		hold.Release( adapter );
	}

	public void CancelMap( SuperuserSandboxAdapter adapter, string reason )
	{
		var pending = _map;
		_map = null;
		if ( pending is not null ) pending.Cancel( adapter, reason );
	}

	public void Update( SuperuserSandboxAdapter adapter, SuperuserHost host )
	{
		if ( _map is null && _holds.Count == 0 && _lockModule is null ) return;
		if ( !SuperuserHost.IsHostMachine() || host.State is null || !host.State.IsReady ) return;
		if ( _map is not null && _map.Step( host ) )
		{
			if ( _map.IsStaff ) _mapProblem = _map.Problem;
			_map = null;
		}
		if ( RealTime.Now < _checkHolds ) return;
		_checkHolds = RealTime.Now + 0.25f;
		if ( _lockModule is not null ) Locked( host.State );
		for ( var i = _holds.Count - 1; i >= 0; i-- )
		{
			var hold = _holds[i];
			var player = Connection.Find( hold.Owner );
			if ( !hold.Current( adapter, host.State, player ) ) Release( adapter, i );
			else hold.Renew( adapter, player, false );
		}
	}
}
