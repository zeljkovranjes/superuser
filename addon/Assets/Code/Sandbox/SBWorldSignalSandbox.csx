/// <summary>Never use a VM string to look up a scene object, player, component type, file or package.</summary>
public sealed class SBWorldSignalSandbox : SBWorldSignalGame
{
	public SBInstance Script;
	public SuperuserHost Host;
	public SuperuserSandboxAdapter Adapter;
	public SBWorldSignalScene Objects;
	public SBWorldSignalFeed Hub;
	public SBWorldSignalDrive Release;
	public bool WatchFire;
	public bool WatchBatch;
	public bool WatchAmmo;
	public bool WatchGrips;
	public bool WatchProjectiles;
	float _until;
	int _events;
	int _scans;

	public override void Start( SBInstance script, SuperuserHost host )
	{
		Script = script;
		Host = host;
		Adapter = host.Adapter as SuperuserSandboxAdapter;
		Objects = new SBWorldSignalScene( this );
		if ( script.Program.Capabilities.Contains( "tag:prop" ) ) Adapter.Observations[script] = Objects;
		WatchBatch = script.ListensAfterRun( "combat.batch" ) || script.ListensAfterRun( "combat.summary" );
		WatchFire = WatchBatch || script.ListensAfterRun( "combat.fired" ) || script.ListensAfterRun( "weapon.fired" ) || script.ListensAfterRun( "weapon.reload" );
		WatchAmmo = script.ListensAfterRun( "combat.ammo" );
		WatchGrips = script.ListensAfterRun( "gripState.request" ) || script.ListensAfterRun( "gripState.settled" ) || script.ListensAfterRun( "gripState.dropped" ) || script.ListensAfterRun( "observe.grab" );
		WatchProjectiles = script.ListensAfterRun( "observe.projectile" );
		foreach ( var handler in script.Program.Events )
		{
			if ( !SBWorldSignalCatalog.Uses( handler.Name ) && !SBMenuCatalog.Combat( handler.Name ) || !script.ListensAfterRun( handler.Name ) ) continue;
			Hub = SBWorldSignalHub.Join( this );
			break;
		}
	}

	public override void FlushCombat() => Hub?.FlushCombat();

	public override void Stop()
	{
		if ( Adapter is not null && Script is not null ) Adapter.Observations.Remove( Script );
		if ( Release is not null && Release.IsValid() ) Release.End();
		Release = null;
		Hub?.Leave( this );
		Hub = null;
	}

	void Window()
	{
		if ( RealTime.Now < _until ) return;
		_until = RealTime.Now + 1f;
		_events = 0;
		_scans = 0;
	}

	public bool Scan()
	{
		Window();
		return ++_scans <= 128;
	}

	public bool Listening( string name )
	{
		if ( !Script.Listens( name ) || !Script.State.IsReady || Host.State != Script.State || Host.Scene != Game.ActiveScene || Host.Scene.IsLoading || !SuperuserHost.IsHostMachine() ) return false;
		Window();
		return _events < 512;
	}

	public bool Emit( string name, List<SBValue> args, GameObject subject, string tool = "" )
	{
		_events++;
		var previous = Script.Subject;
		var oldTool = Script.EventTool;
		Script.Subject = subject;
		Script.EventTool = tool;
		try { return Script.Observer( name, args ); }
		finally { Script.Subject = previous; Script.EventTool = oldTool; }
	}

	public bool Hidden( Connection connection )
	{
		if ( connection is null || Script.State.Vanish.Count == 0 ) return false;
		var id = SuperuserHostState.PlayerId( connection );
		if ( id is null || !Script.State.Vanish.IsVanished( id ) ) return false;
		var by = SuperuserHostState.PlayerId( Script.Caller );
		return by is null || !Script.State.Vanish.MayFind( Script.State, by );
	}

	public string Id( Connection connection )
	{
		var id = SuperuserHostState.PlayerId( connection );
		return id is null || Hidden( connection ) || Script.State.FindPlayer( id ) != connection ? "" : id;
	}

	public Connection Who( SBValue value )
	{
		var connection = Script.State.FindPlayer( SBDataValue.Handle( value ) );
		return Hidden( connection ) ? null : connection;
	}

	public Player Pawn( SBValue value )
	{
		var owner = Who( value );
		var player = owner is null ? null : Player.FindForConnection( owner );
		return player is null || !player.IsValid() || !Objects.Visible( player.GameObject ) ? null : player;
	}

	public static string Point( Vector3 value ) => value.IsFinite ? SBGeometry.Point( value.x, value.y, value.z ) : "";
	public static string Bool( bool value ) => value ? "true" : "false";
	public static string Number( double value ) => double.IsFinite( value ) ? SuperuserArgumentParser.Format( value ) : "";
	public static string Label( string value ) => SBDataValue.Label( value ?? "" ).Text;
	public static string Asset( string path )
	{
		if ( string.IsNullOrEmpty( path ) || !path.StartsWith( "mount://" ) ) return SBSpaceValues.Asset( path );
		var relative = SBSpaceValues.Asset( path.Substring( 8 ) );
		return relative == "" || !relative.Contains( '/' ) ? "" : "mount://" + relative;
	}
	public static int Index( SBValue value )
	{
		var n = SuperuserArgumentParser.ReadInteger( value.Text );
		return n < 0 || n > 8192 ? -1 : (int)n;
	}

	public override SBValue Call( string name, List<SBValue> args )
	{
		if ( name.StartsWith( "combat." ) ) return SBWorldSignalCombat.Call( this, name, args );
		if ( name == "observe.read" ) return SBDataValue.Text( SBObservationSandbox.Read( this, args[0], args[1].Text ) );
		if ( name.StartsWith( "observe." ) ) return Objects.Call( name, args );
		if ( name.StartsWith( "scene." ) ) return Objects.Call( name, args );
		if ( name == "vehicle.read" ) return SBDataValue.Text( Transport( Pawn( args[0] ), args[1].Text ) );
		if ( name == "gripState.read" ) return SBDataValue.Text( Holding( Pawn( args[0] ), args[1].Text ) );
		if ( name == "gripState.event" ) return SBDataValue.Text( Hub?.Request?.Read( this, args[0].Text ) ?? "" );
		if ( name == "spawnInfo.read" )
		{
			var source = Script.EventName == "prop_spawn" ? Adapter.SpawnContext?.Spawner : Script.EventName == "spawnInfo.placed" ? Hub?.Spawner : null;
			return SBDataValue.Text( Spawning( source, args[0].Text ) );
		}
		if ( name == "toolInfo.removed" ) return SBDataValue.Text( Hub?.Removed( this, Index( args[0] ), args[1].Text ) ?? "" );
		throw new Exception( "Unknown world query." );
	}

	static string Spawning( ISpawner source, string field )
	{
		if ( source is null ) return "";
		var dupe = source as DuplicatorSpawner;
		switch ( field )
		{
			case "source": return dupe is not null ? "dupe" : string.IsNullOrEmpty( source.FullIdent ) ? "local" : "cloud";
			case "package": return Label( source.FullIdent );
			case "title": return Label( source.DisplayName );
			case "characters": return dupe is null ? "" : Number( (dupe.Json ?? "").Length );
			case "size": return dupe is null ? "" : Point( dupe.Bounds.Size );
			case "name": return source.Prefab is null ? "" : Label( source.Prefab.Name );
			case "weapon": return Bool( source.Prefab is not null && source.Prefab.GetComponent<BaseCombatWeapon>( true ) is not null );
			case "path":
				if ( source is EntitySpawner entity )
				{
					var entry = entity.Entity;
					var prefab = entry is null ? null : entry.Prefab;
					return Asset( prefab is null ? entity.Path : prefab.ResourcePath );
				}
				if ( source is MountPrefabSpawner mount ) return Asset( mount.Path );
				return Asset( SBGameExports.Path( source.Prefab ) );
		}
		return "";
	}

	string Transport( Player player, string field )
	{
		if ( player is null ) return "";
		switch ( field )
		{
			case "speed": return Number( Player.DriveSpeed );
			case "sprint": return Number( Player.DriveSprintMultiplier );
			case "allowed": return Bool( Player.CanDriveProps( player.Network.Owner ) );
			case "seat": return Bool( SuperuserSandboxAdapter.HasSeat( player ) );
			case "sitting": return Bool( player.Controller is not null && player.Controller.Mode is Sandbox.Movement.SitMoveMode );
			case "vehicle": return Objects.Observe( player.Components.GetInAncestorsOrSelf<FourWheelVehicle>()?.GameObject );
		}
		var driven = player.Driving;
		if ( !Objects.Visible( driven ) ) return "";
		if ( field == "drive" ) return Objects.Observe( driven );
		var prop = driven.Components.Get<DrivenProp>();
		if ( field == "physics" ) return prop is null ? "" : Bool( prop.HasPhysics );
		if ( field != "center" ) return "";
		var mesh = driven.Components.Get<ModelRenderer>( FindMode.EverythingInSelfAndDescendants );
		return Point( mesh is null || mesh.Model is null ? driven.WorldPosition : mesh.WorldTransform.PointToWorld( mesh.Model.Bounds.Center ) );
	}

	string Holding( Player player, string field )
	{
		if ( player is null ) return "";
		if ( field == "allowCarry" ) return Bool( PlayerCarry.AllowCarry );
		var hand = player.Components.Get<PlayerCarry>();
		if ( field == "hand" ) return Objects.Observe( hand?.Held );
		if ( field == "handBody" )
		{
			var heldBody = hand is null ? null : hand.HeldBody;
			return Objects.Observe( heldBody is null ? null : heldBody.GameObject );
		}
		if ( field == "carrying" ) return Bool( hand is not null && hand.IsCarrying && Objects.Visible( hand.Held ) );
		if ( field == "throwSpeed" ) return hand is null ? "" : Number( hand.ThrowSpeed );
		var gun = player.Components.Get<Physgun>( FindMode.EverythingInSelfAndDescendants );
		if ( gun is null && Scan() )
		{
			var seen = 0;
			foreach ( var other in Host.Scene.GetAllComponents<Physgun>() )
			{
				if ( ++seen > 256 ) break;
				if ( other.Network.Owner == player.Network.Owner ) { gun = other; break; }
			}
		}
		if ( gun is null ) return "";
		if ( field == "range" ) return Number( gun.Range );
		if ( field == "hover" ) return Objects.Observe( gun._stateHovered.GameObject );
		if ( field == "object" ) return Objects.Observe( gun._state.GameObject );
		var grip = gun._state.Active ? gun._state : gun._stateHovered;
		if ( !grip.IsValid() || !Objects.Visible( grip.GameObject ) ) return "";
		switch ( field )
		{
			case "body": return Objects.Observe( grip.Body.GameObject );
			case "point": return Point( grip.EndPoint );
			case "offset": return Point( grip.LocalOffset );
			case "active": return Bool( grip.Active );
			case "pulling": return Bool( grip.Pulling );
		}
		return "";
	}

	public override string ObservationKey( GameObject item ) => Objects.Observe( item );

	public override string MotionField( GameObject body, string field )
	{
		var pawn = body.Components.Get<Player>();
		if ( pawn is null || !pawn.IsValid() || pawn.Network.Owner is null ) return "";
		if ( field == "noclip" ) return Bool( pawn.IsNoclipping );
		if ( field == "allowed" ) return Bool( SBGameNoclip.Allowed( Host.State, pawn.Network.Owner ) );
		if ( field == "physics" ) return Bool( Player.IsHeld( body ) );
		if ( field == "jumpDown" ) return SBObservationSandbox.InputState( pawn.Network.Owner, "jump" );
		if ( field == "leftDown" ) return SBObservationSandbox.InputState( pawn.Network.Owner, "left" );
		if ( field == "rightDown" ) return SBObservationSandbox.InputState( pawn.Network.Owner, "right" );
		if ( field == "vehicle" ) return Bool( pawn.Driving is not null && pawn.Driving.IsValid()
			|| SuperuserSandboxAdapter.HasSeat( pawn )
			|| pawn.Components.GetInAncestorsOrSelf<FourWheelVehicle>() is not null );
		return "";
	}

	public override bool MapSolid( GameObject go ) => SBWorldSignalScene.MapSolid( go );
	public override Rigidbody Grip( BaseCombatWeapon weapon )
	{
		if ( weapon is not Physgun gun || !gun.IsValid() ) return null;
		var grip = gun._state.Active ? gun._state : gun._stateHovered;
		return (grip.Active || grip.Pulling) && grip.IsValid() && grip.Body.Active && !grip.GameObject.IsDestroyed ? grip.Body : null;
	}
	public override Vector3 GripOffset( BaseCombatWeapon weapon ) => weapon is Physgun gun ? (gun._state.Active ? gun._state.LocalOffset : gun._stateHovered.LocalOffset) : Vector3.Zero;
	public override bool Pulling( BaseCombatWeapon weapon ) => weapon is Physgun gun && (gun._state.Active ? gun._state.Pulling : gun._stateHovered.Pulling);
	public override bool Aiming( BaseCombatWeapon weapon ) => weapon is IronSightsWeapon sights && sights.IsAiming || weapon is SniperWeapon sniper && sniper.IsScoped;
	public override BBox MountBounds( Rigidbody body )
	{
		var mount = body.Components.Get<MountMetadata>();
		if ( mount is null ) return default;
		return new BBox( mount.BoundsCenter - mount.BoundsSize * 0.5f, mount.BoundsCenter + mount.BoundsSize * 0.5f );
	}
	public override string MountTitle( Rigidbody body ) => Label( body.Components.Get<MountMetadata>()?.GameTitle );

	public override SuperuserCommandResult Execute( string name, List<SBValue> args, Connection caller, string permission ) => SBWorldSignalActions.Execute( this, name, args, caller, permission );
}
