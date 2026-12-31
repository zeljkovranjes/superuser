/// <summary>
/// Superuser in Sandbox: Sandbox's admins are owners, a banned player is turned away before loading in, a gag plays the
/// player's voice at no volume on every machine, Sandbox's spawn, tool, physgun and carry events reach the
/// modules, and vanished staff are hidden from Sandbox's scoreboard and kept from shooting, using, dropping, spraying
/// or dying on their own machine. Lives on Superuser's object, so it exists on every machine.
/// </summary>
public sealed class SuperuserSandboxAdapter : SuperuserGameAdapter, Global.IConnectionEvents, Global.ISpawnEvents, IToolActionEvents, Global.IAdminEvents, Global.IPlayerEvents, Global.IExplosionEvents, Component.IDamageable.IEvents, Component.INetworkListener, IHudEvents, IMenuBarEvent, ICleanupEvents
{
	const float WatchSeconds = 1f;
	const int MaximumGagged = 256;

	HashSet<string> _silenced = new HashSet<string>();
	SuperuserSandboxGrabs _grabs = new SuperuserSandboxGrabs();
	SuperuserSandboxSettingsCache _settings = new SuperuserSandboxSettingsCache();
	SuperuserPropSignals _signals;
	SuperuserHostState _policyHost;
	SuperuserDupeGuard _dupes = new SuperuserDupeGuard();
	SBGameNoclip _noclip = new SBGameNoclip();
	SBRankLimits _limits = new SBRankLimits();
	SBGameWeld _weld;
	SuperuserSandboxRestored _restored = new SuperuserSandboxRestored();
	string _registeredTools;
	float _nextTools;
	SuperuserSandboxScoreboard _scoreboard = new SuperuserSandboxScoreboard();
	List<string> _quietActions = new List<string> { "attack1", "attack2", "reload", "use", "drop", "die", "spray" };
	float _watchedAt = -100f;
	SBGameActions _actions;
	SBGameProps _props;
	SBGameContacts _contacts;
	public SBGameInteractions Interactions;
	public Global.ISpawnEvents.SpawnData SpawnContext { get; private set; }
	[Sync( SyncFlags.FromHost )] public bool PlayerGestures { get; set; }
	[Sync( SyncFlags.FromHost )] public string VoiceGroups { get; set; } = "";
	[Sync( SyncFlags.FromHost )] public string NoNoclip { get; set; } = "";

	/// <summary>The server's own numbers of the limits Sandbox has raised for a rank ("props:200,npcs:10"), for the next host.</summary>
	[Sync( SyncFlags.FromHost )] public string RaisedLimits { get; set; } = "";
	string _heard = "";
	List<SBContactCollision> _ghosts = new List<SBContactCollision>();
	SBContactMessage _messages;
	SBActivity _activity;
	List<SBContactCollision> _pairs = new List<SBContactCollision>();
	public override bool LocalNoclip()
	{
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.IsNoclipping;
	}

	public SBGameContacts Contacts => _contacts;
	public SBGameActions Actions => _actions;

	const int MostMaps = 60;
	Task _mapSearch;
	string _maps = "[]";

	public override string MapProblem() => "";

	public override string ChangeMap( string actor, string ident, int seconds )
	{
		_actions ??= new SBGameActions();
		return _actions.ChangeMap( actor, ident, seconds );
	}

	public override bool CancelMap() => _actions is not null && _actions.CancelStaffMap( this );
	public override string MapChange() => _actions is null ? "" : _actions.StaffMap();

	// The most played published maps, looked up once when someone first opens a map list
	public override string Maps()
	{
		_mapSearch ??= FindMaps();
		return _maps;
	}

	async Task FindMaps()
	{
		var found = await Package.FindAsync( "type:map sort:popular", MostMaps, 0 );
		if ( found is null || found.Packages is null ) return;
		var maps = new JsonArray();
		foreach ( var package in found.Packages )
		{
			if ( package is null || !SBGameMapTarget.Valid( package.FullIdent ) ) continue;
			var row = new JsonArray();
			row.Add( JsonValue.Create( package.FullIdent ) );
			row.Add( JsonValue.Create( SuperuserAuditEntry.Brief( package.Title ?? "", 100 ) ) );
			maps.Add( row );
		}
		_maps = maps.ToJsonString();
	}
	public SBGameProps Props => _props ??= new SBGameProps();
	public override bool ProfilePlayerObject( GameObject root ) => root.Components.Get<Player>( FindMode.EverythingInSelf ) is not null || root.Components.Get<PlayerData>( FindMode.EverythingInSelf ) is not null;
	public override bool ProfileTravel() => true;
	public override bool ProfileSpawnRecords() => true;
	public override bool ProfileNpc( GameObject root ) => root.Components.Get<Sandbox.Npcs.BaseNpc>() is not null;
	public override bool ProfileProp( GameObject root ) => root.Components.Get<Prop>() is not null || root.Components.Get<BuilderProp>() is not null;
	public override Connection ProfileOwner( GameObject root ) => Props.RecordedOwner( root );
	public override SuperuserCommandResult ProfileChange( SuperuserHostState state, SUPerfJob job )
	{
		var result = Props.ProfileChange( Scene, state, job );
		if ( result is null || (job.Verb != "ragdolls" && job.Verb != "clearEffects") || (result.Outcome != "success" && result.Outcome != "nochange") ) return result;
		ClearCorpses( job.Target.Kind == "player" ? job.Target.Player.Id : Guid.Empty );
		return SuperuserCommandResult.Success( "Dead players' ragdolls were cleared too. Protected objects were skipped." );
	}

	/// <summary>Every machine makes a dead player's ragdoll for itself, so each one has to take its own away. An empty id takes everyone's.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ClearCorpses( Guid player )
	{
		if ( !FromHost() ) return;
		foreach ( var corpse in Scene.GetAllComponents<DeathCameraTarget>().ToList() )
			if ( player == Guid.Empty || (corpse.Connection is not null && corpse.Connection.Id == player) ) corpse.GameObject.Destroy();
	}

	// Sandbox knows an owner only while they are connected. Prop protection also remembers those who left.
	public override void ClearPlayer( string steamId, bool occupied )
	{
		var player = SuperuserPropProtectionState.Online( steamId );
		if ( player is not null )
		{
			SBGameProps.ClearAll( Scene, player, occupied );
			ClearCorpses( player.Id );
			return;
		}
		var net = SuperuserPropProtectionNet.Find( Scene );
		if ( net is not null && net.IsRunning ) net.State.Props.RemoveSoon( steamId );
	}

	public void OnCleaningUp( CleanupEvent e )
	{
		if ( e.Client is null && SuperuserHost.IsHostMachine() ) _restored.Before( Scene );
	}

	public void OnCleanup( int removedObjects, int restoredObjects )
	{
		if ( SuperuserHost.IsHostMachine() ) _restored.After( Scene );
	}

	public override SBRosterGame ScriptRoster() => _scoreboard;
	public override SBHudReadout ScriptHud() => new SBHudSandbox();
	SBMenuSandbox _menus = new SBMenuSandbox();
	SBMenuProps _observed;
	public Dictionary<SBInstance, SBWorldSignalScene> Observations = new Dictionary<SBInstance, SBWorldSignalScene>();
	public override void ScriptMenus( SBMenuService menus ) => _menus.Frame( menus );
	public override void ScriptMenusClosed() => _menus.Clear();
	public void PopulateMenuBar( IMenuBarEvent.Event e ) => _menus.Populate( e );
	public void OnHudVisibility( ref HudElement hidden ) => hidden |= _menus.Hidden();
	public override void ScriptInventory( string area, SBMenuInventory inventory ) => SBMenuInventorySandbox.Collect( this, inventory, area );
	public override string ScriptHudArea( string element ) => SBHudVisibility.Area( element );
	public override bool ScriptContext( Connection actor, GameObject target, string kind ) => SBMenuSandbox.Context( actor, target, kind );
	public override GameObject ScriptTagProp( SBInstance script, string observedKey ) =>
		Observations.ContainsKey( script ) ? SBMenuSandbox.Prop( Observations[script].Resolve( observedKey ) ) : null;
	public override GameObject ScriptVehicle( Connection actor )
	{
		var player = Player.FindForConnection( actor );
		if ( !player.IsValid() || !player.Active ) return null;
		if ( player.Driving.IsValid() ) return player.Driving;
		if ( !HasSeat( player ) ) return null;
		return player.Components.GetInAncestorsOrSelf<FourWheelVehicle>()?.GameObject ?? player.GetComponentInParent<BaseChair>( false )?.GameObject ?? player.GameObject.Parent;
	}
	public override string ScriptGameState() => _actions is not null && _actions.PendingMap != "" ? "changing-map" : base.ScriptGameState();
	public override void ScriptPropEvents( SBMenuEvents events )
	{
		if ( events is null ) _observed = null;
		else (_observed ??= new SBMenuProps()).Step( this, events );
	}
	public override SBPropHost ScriptProtection() => new SBPropService();
	// A shared motion feed has a host, but no individual module or script instance.
	public override SBWorldSignalGame ScriptWorld() => new SBWorldSignalSandbox { Host = SuperuserHost.Find( Scene ) };
	[Sync( SyncFlags.FromHost )] public string WeaponStats { get; set; } = "";
	public SBGameWeapons Weapons;
	public override SBWeaponHost ScriptWeapons() => Weapons ??= new SBGameWeapons( this );
	public override SBInteractions ScriptInteractions()
	{
		Interactions = new SBGameInteractions( this );
		return Interactions;
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void RequestGesture( int code ) => Interactions?.Gesture( Rpc.Caller, code );

	public void LeaseInput( Connection player, Guid body, Vector3 point, float radius, bool disarm, Vector3 velocity, Angles facing, bool turn )
	{
		if ( Connection.Local == player ) Scene.GetSystem<SBGameInput>().Lease( this, body, point, radius, disarm, velocity, facing, turn );
		else using ( Rpc.FilterInclude( player ) ) ApplyLease( body, point, radius, disarm, velocity, new Vector3( facing.pitch, facing.yaw, facing.roll ), turn );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ApplyLease( Guid body, Vector3 point, float radius, bool disarm, Vector3 velocity, Vector3 facing, bool turn )
	{
		if ( !FromHost() || !point.IsFinite || !float.IsFinite( radius ) || !velocity.IsFinite || !facing.IsFinite ) return;
		Scene.GetSystem<SBGameInput>().Lease( this, body, point, radius, disarm, velocity, new Angles( facing.x, facing.y, facing.z ), turn );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void LeaseGhost( GameObject body, int mask )
	{
		if ( !FromHost() || body is null || !body.IsValid() || body.Components.Get<Player>() is null || mask < 0 || mask > 7 ) return;
		// Independent from map-contact filters; one component ending cannot clear another's pairs.
		foreach ( var pair in _ghosts )
		{
			if ( pair.Module is not null || pair.Body != body ) continue;
			pair.Set( mask );
			if ( mask == 0 ) pair.Clear();
			return;
		}
		if ( mask == 0 || _ghosts.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) return;
		var added = new SBContactCollision { Body = body };
		added.Set( mask );
		_ghosts.Add( added );
	}
	public override SBContactGame ScriptContacts( SBInstance instance )
	{
		if ( !SuperuserHost.IsHostMachine() || instance is null || instance.State != State() ) return null;
		_contacts ??= new SBGameContacts( this );
		return new SBSandboxContacts( _contacts, instance );
	}

	public override bool ScriptTravel( Connection who, string center )
	{
		var state = State();
		return state is not null && state.IsReady && !state.IsMigrated && SBContactTravel.Travel( this, who, center );
	}
	public override void ScriptExports( SBAddons addons ) => SBGameExports.Collect( addons );

	public override SBValue ScriptQuery( SBInstance instance, string name, List<SBValue> args ) => SBGameQuery.Call( instance, name, args );

	// A prop's simulator can change while its player's claim stays the same.
	public override Connection ScriptOwner( GameObject target )
	{
		if ( target is null || !target.IsValid() ) return null;
		var claim = target.Components.GetInAncestorsOrSelf<Ownable>();
		if ( claim is not null )
		{
			// Prop protection puts a claim of its own in front while an object is lent or its owner is away
			var net = SuperuserPropProtectionNet.Find( Scene );
			var record = net is not null && net.IsRunning ? net.State.Props.Get( target.Root ) : null;
			return record is not null && record.IsOwned && claim.GameObject.Id == target.Root.Id ? SuperuserPropProtectionState.Online( record.Owner ) : claim.Owner;
		}
		var player = target.Components.GetInAncestorsOrSelf<Player>();
		return player is null ? null : player.Network.Owner;
	}

	public override SuperuserCommandResult ScriptAction( Connection caller, string module, string verb, Connection target, string value )
	{
		var state = State();
		if ( !SuperuserHost.IsHostMachine() || state is null || !state.IsReady || Scene.IsLoading )
			return SuperuserCommandResult.Refused( "unsupported", "The game is not ready." );
		_actions ??= new SBGameActions();
		return _actions.Run( this, state, caller, module, verb, target, value );
	}

	public override void ScriptStop( string module )
	{
		if ( _actions is not null ) _actions.Stop( this, module );
		if ( !SuperuserHost.IsHostMachine() || GameObject.IsDestroyed ) return;
		for ( var i = _ghosts.Count - 1; i >= 0; i-- )
		{
			var pair = _ghosts[i];
			if ( pair.Module == module && pair.Body.IsValid() && !pair.Body.IsDestroyed )
				TemporaryCollision( module, pair.Body, 0f, false, Vector3.Zero );
		}
	}

	public SuperuserCommandResult ScriptCollision( string module, GameObject body, string value, Vector3? destination = null )
	{
		var restore = value == "on" && destination is null;
		var seconds = SuperuserArgumentParser.IsNumber( value ) ? (float)SuperuserArgumentParser.ReadNumber( value ) : 0f;
		if ( !restore && !(seconds >= 0.25f && seconds <= 10f) )
			return SuperuserCommandResult.Refused( "invalid", "Choose a collision window of 0.25 to 10 seconds." );
		var found = false;
		foreach ( var pair in _ghosts )
		{
			if ( pair.Module is null || pair.Body != body || pair.Until <= RealTime.Now ) continue;
			if ( pair.Module != module ) return SuperuserCommandResult.Refused( "conflict", "Another module controls this collision window." );
			found = true;
			break;
		}
		if ( !found && restore ) return SuperuserCommandResult.Refused( "nochange", "No active collision window for this module." );
		if ( !found && _ghosts.Count >= SuperuserArgumentParser.MaximumOnlinePlayers )
			return SuperuserCommandResult.Refused( "conflict", "Too many active collision windows." );
		TemporaryCollision( module, body, seconds, destination.HasValue, destination ?? Vector3.Zero );
		return SuperuserCommandResult.Success( restore ? "Restored collision." : $"Temporarily disabled collision for {seconds}s." );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void TemporaryCollision( string module, GameObject body, float seconds, bool stack, Vector3 destination )
	{
		if ( !FromHost() || body is null || !body.IsValid() ) return;
		for ( var i = _ghosts.Count - 1; i >= 0; i-- )
		{
			var old = _ghosts[i];
			if ( old.Body != body || old.Module != module ) continue;
			old.Clear();
			_ghosts.RemoveAt( i );
		}
		if ( seconds <= 0f ) return;
		var pair = new SBContactCollision { Body = body, Module = module, Mask = stack ? 1 : 7, Until = RealTime.Now + seconds };
		if ( pair.Refresh( stack ? destination : null ) ) _ghosts.Add( pair );
	}

	// The host chooses both the exact spawn and the destination. Only the machine simulating that spawn moves it.
	public void SendMotion( Connection to, Guid body, string action, Vector3 position, float radius )
	{
		if ( Connection.Local is not null && Connection.Local.Id == to.Id )
			Scene.GetSystem<SBGameInput>().Apply( this, body, action, position, radius );
		else using ( Rpc.FilterInclude( to ) ) ReceiveMotion( body, action, position, radius );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ReceiveMotion( Guid body, string action, Vector3 position, float radius )
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		Scene.GetSystem<SBGameInput>().Apply( this, body, action, position, radius );
	}

	public void SendMovement( Connection to, Guid body, Vector3 speed, Vector3 timing )
	{
		if ( Connection.Local is not null && Connection.Local.Id == to.Id )
			Scene.GetSystem<SBGameInput>().Movement( this, body, speed, timing );
		else using ( Rpc.FilterInclude( to ) ) ReceiveMovement( body, speed, timing );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ReceiveMovement( Guid body, Vector3 speed, Vector3 timing )
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		Scene.GetSystem<SBGameInput>().Movement( this, body, speed, timing );
	}

	bool FromHost()
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost || Networking.IsActive && GameObject.Network.Owner is not null ) return false;
		var host = SuperuserHost.Find( Scene );
		return host is not null && host.Adapter == this && !SuperuserHost.IsEditing( Scene );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ContactInput( Guid body, Vector3 speed, float gravity, Guid weapon, Vector3 anchor, float duration )
	{
		if ( !FromHost() || !speed.IsFinite || !anchor.IsFinite || !float.IsFinite( gravity ) || !float.IsFinite( duration ) ) return;
		Scene.GetSystem<SBGameInput>().Contact( this, body, speed, gravity, weapon, anchor, duration );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ContactBlast( Guid body, bool begin )
	{
		if ( !FromHost() ) return;
		Scene.GetSystem<SBGameInput>().Blast( body, begin );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ContactCollision( GameObject body, int mask )
	{
		if ( !FromHost() || body is null || !body.IsValid() || body.Components.Get<Player>() is null || mask < 0 || mask > 7 ) return;
		foreach ( var pair in _pairs )
		{
			if ( pair.Body != body ) continue;
			pair.Set( mask );
			if ( mask == 0 ) pair.Clear();
			return;
		}
		if ( mask == 0 || _pairs.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) return;
		var entry = new SBContactCollision { Body = body };
		entry.Set( mask );
		_pairs.Add( entry );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ContactOutline( string source, string shape, string color, float seconds )
	{
		if ( !FromHost() || Connection.Local is null || Connection.Local.IsDedicatedServer ) return;
		_messages ??= new SBContactMessage();
		_messages.Outline( source, shape, color, seconds );
	}

	SBGameSpectate _spectate;

	public override SuperuserCommandResult Spectate( Connection viewer, Connection target )
	{
		_spectate ??= new SBGameSpectate();
		return _spectate.Change( this, viewer, target );
	}

	public void ViewFor( Connection viewer, GameObject target )
	{
		if ( viewer == Connection.Local ) _spectate.View( Scene, target );
		else using ( Rpc.FilterInclude( viewer ) ) SetView( target );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void SetView( GameObject target )
	{
		if ( !FromHost() ) return;
		_spectate ??= new SBGameSpectate();
		_spectate.View( Scene, target );
	}

	public void SpectateInput() => _spectate?.BeforeInput( Scene );

	protected override void OnPreRender()
	{
		_menus.Draw( Scene );
		_spectate?.Draw( Scene );
		if ( _messages is not null ) _messages.Draw( Scene );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ContactMessage( string source, string title, string text, string color, float seconds, string path, string options )
	{
		if ( !FromHost() || Connection.Local is null || Connection.Local.IsDedicatedServer ) return;
		_messages ??= new SBContactMessage();
		_messages.Receive( Scene, source, title, text, color, seconds, path, options );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void ContactDrop( GameObject target )
	{
		if ( !FromHost() || target is null || !target.IsValid() || !target.IsRoot ) return;
		var player = Player.FindLocalPlayer();
		if ( player is null || !player.IsValid() ) return;
		var gun = player.Components.Get<Physgun>( FindMode.EnabledInSelfAndDescendants );
		if ( gun is not null && gun.IsGrabbing( target ) )
		{
			gun._state = new Physgun.GrabState();
			gun._stateHovered = new Physgun.GrabState();
			Input.Clear( "attack1" );
			Input.Clear( "attack2" );
		}
		var hands = player.Components.Get<PlayerCarry>();
		if ( hands is not null && hands.IsCarrying && hands.Held is not null && hands.Held.IsValid() && hands.Held.Root == target ) hands.Drop();
	}

	void ResetContacts()
	{
		_menus.Clear();
		_observed = null;
		Observations.Clear();
		if ( Weapons is not null ) Weapons.Release();
		Weapons = null;
		_contacts = null;
		if ( _messages is not null ) _messages.Reset();
		_messages = null;
		_activity = null;
		foreach ( var pair in _pairs ) pair.Clear();
		_pairs.Clear();
		foreach ( var pair in _ghosts ) pair.Clear();
		_ghosts.Clear();
		Interactions = null;
	}

	public void OnHostChanged( Connection previousHost, Connection newHost )
	{
		_spectate?.View( Scene, null );
		_spectate = null;
		_noclip.Clear( this );
		_limits.Clear( this, _settings );
		if ( _actions is not null ) _actions.CancelMap( this, "The host changed." );
		_actions = null;
		_props = null;
		ResetContacts();
		_registeredTools = null;
		if ( SuperuserHost.IsHostMachine() ) { PlayerGestures = false; VoiceGroups = ""; }
		Scene.GetSystem<SBGameInput>().Release();
	}

	// A rank-derived Sandbox admin is not a Superuser owner. Only the operator can issue this marker;
	// without it actual native administrators keep their existing authority.
	public override bool IsGameAdmin( Connection connection ) =>
		Permissions.Has( connection, Permissions.Admin ) && !connection.HasPermission( "superuser.delegated" );

	public override bool CanGag() => true;

	// Plays gagged players' voices at no volume on this machine (games can't use the voice mute list), and gives back
	// only the voices this machine silenced for a gag
	public override void Silence( string gagged )
	{
		var ids = gagged == "" ? new List<string>() : gagged.Split( ',' ).Take( MaximumGagged ).ToList();
		var local = Connection.Local is null ? "" : Connection.Local.SteamId.ToString();
		var groups = string.IsNullOrEmpty( VoiceGroups ) ? null : VoiceGroups.Split( ';' );
		var own = groups is null ? "" : VoiceChannel( groups, Connection.Local );
		foreach ( var voice in Scene.GetAllComponents<SandboxVoice>() )
		{
			var owner = voice.Network.Owner;
			if ( owner is null ) continue;
			var id = owner.SteamId.ToString();
			if ( id == local ) continue;
			if ( ids.Contains( id ) || groups is not null && VoiceChannel( groups, owner ) != own )
			{
				voice.Volume = 0f;
				if ( _silenced.Count < MaximumGagged ) _silenced.Add( id );
			}
			else if ( _silenced.Contains( id ) ) voice.Volume = 1f;
		}

		if ( groups is not null ) return;
		var freed = _silenced.Where( id => !ids.Contains( id ) ).ToList();
		foreach ( var id in freed ) _silenced.Remove( id );
	}

	static string VoiceChannel( string[] groups, Connection who )
	{
		if ( who is null ) return "";
		var key = who.Id.ToString();
		foreach ( var channel in groups ) if ( channel.Contains( key ) ) return channel;
		return "";
	}

	// Release voice mutes this component applied so a fresh adapter after a scene change tracks them again
	protected override void OnDestroy()
	{
		_spectate?.View( Scene, null );
		_noclip.Clear( this );
		_limits.Clear( this, _settings );
		ResetContacts();
		if ( _silenced.Count == 0 ) return;
		Silence( "" );
		_silenced.Clear();
	}

	public override void Watch( GameObject target ) => SuperuserSandboxGrabHook.Attach( target );

	public override bool CanVanish() => true;

	public override Func<bool> ScriptAlive( GameObject body )
	{
		var player = body.Components.Get<Player>();
		return () => player.IsValid() && player.Active && player.Health > 0f;
	}

	// The player's own object: a seated player's root is the seat or vehicle, which must never be hidden
	public override GameObject Body( Connection player )
	{
		if ( player is null ) return null;
		var body = Player.FindForConnection( player );
		return body is null || !body.IsValid() ? null : body.GameObject;
	}

	// The player whose body this is part of (also while seated), else whoever owns the object's root
	public override Connection PlayerOf( GameObject target )
	{
		if ( target is null || !target.IsValid() ) return null;
		var player = target.Components.GetInAncestorsOrSelf<Player>();
		return player is not null ? player.Network.Owner : target.Root.Network.Owner;
	}

	public override bool IsSeated( Connection player )
	{
		var body = player is null ? null : Player.FindForConnection( player );
		return body is not null && body.IsValid() && HasSeat( body );
	}

	// The host sees the replicated chair parent, not Player.IsSeated's local camera cache.
	// Non-chair seats can still drive the controller's sitting mode.
	public static bool HasSeat( Player body ) => body.GetComponentInParent<BaseChair>( false ) is not null
		|| body.Controller is not null && body.Controller.Mode is Sandbox.Movement.SitMoveMode;

	// The controller's OnEnabled turns the body to face along its root and resets the eyes; the network sends them only
	// when they change, so what this machine last received is put back
	public override void Reveal( GameObject body )
	{
		var controller = body.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants );
		if ( controller is null )
		{
			body.Enabled = true;
			return;
		}

		var eyes = controller.EyeAngles;
		var facing = body.WorldRotation;
		var renderer = controller.Renderer;
		var turned = renderer is null ? facing : renderer.WorldRotation;
		body.Enabled = true;
		controller.EyeAngles = eyes;
		body.WorldRotation = facing;
		if ( renderer is not null ) renderer.WorldRotation = turned;
	}

	public override void ShowVanished( HashSet<Guid> vanished, bool canSee )
	{
		_scoreboard.Show( Scene, vanished, canSee );
	}

	public override void Quiet()
	{
		foreach ( var action in _quietActions ) Input.Clear( action );
	}

	public override string GameSettings() => SuperuserSandboxSettings.List( _settings );

	public override void DeclareGamePolicy( SuperuserHostState state )
	{
		SuperuserCommands.RegisterSpectating( state );
		if ( state.Settings.Registry.Definition( SuperuserPipPolicy.Guard ) is null )
			SuperuserPipPolicy.Declare( state.Settings.Registry, state.Data.Settings );
		if ( state.Settings.Registry.Definition( SuperuserDupePolicy.Rule ) is null )
			SuperuserDupePolicy.Declare( state.Settings.Registry, state.Data.Settings );
		var problem = state.DeclarePermission( SuperuserCoreSettings.ModerationModule, SuperuserPipPolicy.CrossOwner, "Wire another player's devices",
			"Allow this player's PiP outputs to control another player's devices, subject to rank immunity, Sandbox access and any additional prop rules. Does not bypass resource limits." );
		if ( problem is not null ) Log.Warning( "Superuser: " + problem );
		_policyHost = state;
	}

	public override string RegisteredTools()
	{
		if ( _registeredTools is null || RealTime.Now >= _nextTools )
		{
			_registeredTools = SBGameExports.RegisteredTools( Scene );
			_nextTools = RealTime.Now + 15f;
		}
		return _registeredTools;
	}

	/// <summary>For prop protection: Sandbox's own ownership check, on while tools are protected.</summary>
	public void HoldOwnershipChecks( bool on )
	{
		SuperuserSandboxSettings.Hold( _settings, SuperuserSandboxSettings.OwnershipChecks, on ? "true" : "false" );
		State()?.Settings.Changed();
	}

	public override void RestoreGameSettings() => SuperuserSandboxSettings.Restore( _settings, State() );

	public override string ChangeGameSetting( Connection caller, string key, string value ) => SuperuserSandboxSettings.Change( _settings, State(), key, value );

	// A setting changed through ServerSettings.Set outside Superuser (Sandbox's settings page or menu bar, another
	// addon's code, an engine ConVar): logged in the audit. Sandbox names the host's own connection for anything run on
	// the host, its menus and any code alike, so only a remote admin is named; the rest is logged as the console.
	// Superuser's own change only marks that Sandbox took it (set audits it).
	public void OnAdminActionDone( AdminActionEvent e )
	{
		if ( e.Action == AdminAction.Kick || e.Action == AdminAction.Ban )
		{
			var host = SuperuserHost.Find( Scene );
			if ( host is not null && host.State is not null && host.State.IsReady ) host.State.ClearProps( host, e.SteamId.ToString() );
			return;
		}
		if ( e.Action != AdminAction.ChangeSetting ) return;
		// Sandbox only stops keeping the next ones: those already kept would stay until a cleanup
		if ( e.Setting == "sandbox.keepcorpses.players" && !ServerSettings.KeepPlayerCorpses ) ClearCorpses( Guid.Empty );
		_settings.Text = null;
		SuperuserSandboxSettings.Saw( _settings, e.Setting, e.Value );
		if ( _settings.Applying is not null && _settings.Applying == e.Setting )
		{
			_settings.Applied = true;
			return;
		}

		var state = State();
		if ( state is null || !state.IsReady ) return;
		state.Settings.Changed();
		SuperuserSandboxSettings.External( _settings, state, e.Setting, e.Value );
		var remote = e.Caller is not null && !e.Caller.IsHost;
		var actor = remote ? SuperuserHostState.PlayerId( e.Caller ) ?? SuperuserRankResolver.Console : SuperuserRankResolver.Console;
		var name = remote ? e.Caller.DisplayName : "Console";
		var by = remote ? $" by {e.Caller.DisplayName}" : " on the host";
		state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, actor, name, "set", $"{e.Setting} {e.Value}", null, "success",
			$"{e.Setting} changed to {e.Value} outside Superuser{by}." );
	}

	// Every machine hooks every player's body (Sandbox asks the grabber's machine and the grabbed player's); the host
	// also works out which player grabs the modules refuse
	protected override void OnUpdate()
	{
		// Another pre-action listener can veto a weld after us, with no post event.
		_weld?.Clear();
		var host = SuperuserHost.Find( Scene );
		if ( host is null ) return;
		if ( SuperuserHost.IsHostMachine() && host.Adapter == this && host.State is not null && host.State.IsReady
			&& Scene == Game.ActiveScene && !Scene.IsLoading && !SuperuserHost.IsEditing( Scene ) )
		{
			// The adapter can be installed or hotloaded after this host already finished loading.
			if ( _policyHost != host.State )
			{
				DeclareGamePolicy( host.State );
				host.State.Settings.Changed();
				host.State.Rebuild( host );
			}
			_noclip.Update( this, host.State, RealTime.Now - _watchedAt >= WatchSeconds );
			_limits.Update( this, _settings, host.State );
			_spectate?.Update( this, host.State );
			_signals ??= new SuperuserPropSignals();
			_signals.Step( Scene, host.State );
			_dupes.Update( host.State, host );
		}
		else
		{
			_signals = null;
			if ( _policyHost is not null )
			{
				_noclip.Clear( this );
				_limits.Clear( this, _settings );
			}
			_policyHost = null;
		}
		if ( Weapons is null && !string.IsNullOrEmpty( WeaponStats ) && host.Adapter == this && !SuperuserHost.IsHostMachine() )
			Weapons = new SBGameWeapons( this );
		if ( Weapons is not null && host.Adapter == this ) Weapons.Update();
		if ( _actions is not null ) _actions.Update( this, host );
		if ( Interactions is not null && SuperuserHost.IsHostMachine() ) Interactions.Update();
		if ( _heard != VoiceGroups )
		{
			_heard = VoiceGroups;
			Silence( host.Gagged ?? "" );
		}
		for ( int i = _ghosts.Count - 1; i >= 0; i-- )
		{
			if ( _ghosts[i].Refresh() ) continue;
			_ghosts[i].Clear();
			_ghosts.RemoveAt( i );
		}
		if ( _contacts is not null && SuperuserHost.IsHostMachine() ) _contacts.Update();
		if ( _messages is not null ) _messages.Tick();
		if ( _activity is not null && _activity.Pending ) _activity.Flush( host.State );
		for ( var i = _pairs.Count - 1; i >= 0; i-- )
		{
			if ( _pairs[i].Refresh() ) continue;
			_pairs[i].Clear();
			_pairs.RemoveAt( i );
		}
		_scoreboard.QuickActions( host );
		if ( RealTime.Now - _watchedAt >= WatchSeconds )
		{
			_watchedAt = RealTime.Now;
			if ( _settings.Baseline is not null && host.State is not null && host.State.IsReady )
				SuperuserSandboxSettings.CheckConsole( _settings, host.State );
			if ( Networking.IsDedicatedServer && Networking.IsHost ) RefreshDelegates();
			foreach ( var player in Scene.GetAllComponents<Player>() ) SuperuserSandboxGrabHook.Attach( player.GameObject );
			if ( host.State is not null && host.State.Vanish.Count > 0 ) SuperuserSandboxVanishGrab.AttachAll( Scene );
		}

		if ( host.State is not null && host.State.IsReady ) _grabs.Sweep( host.State, host );
	}

	HashSet<Guid> _delegated = new HashSet<Guid>();

	// Refresh the UI only from claims actually loaded by the engine. Refresh one last time on revocation,
	// even if the operator has disabled or removed the bridge module.
	void RefreshDelegates()
	{
		if ( _delegated.Count > 256 ) _delegated.Clear();
		foreach ( var connection in Connection.All )
		{
			if ( connection.IsDedicatedServer ) continue;
			if ( connection.HasPermission( "superuser.delegated" ) ) _delegated.Add( connection.Id );
			else if ( !_delegated.Remove( connection.Id ) ) continue;
			Permissions.Refresh( connection );
		}
	}

	// The host re-asks for a player's carry (PlayerCarry.CanCarry), which raises this: a vanished player carries nothing
	public void OnPlayerCarry( PlayerCarryEvent e )
	{
		var state = State();
		if ( state is null || e.Cancelled || e.Player is null ) return;
		if ( state.Vanish.Quiets( e.Player.Network.Owner ) || _spectate is not null && _spectate.Watching( e.Player.Network.Owner )
			|| Interactions is not null && Interactions.Busy( e.Player.Network.Owner ) ) e.Cancelled = true;
	}

	public void OnConnecting( ConnectingEvent e )
	{
		var state = State();
		if ( state is null || e.Cancelled ) return;
		var reason = state.Refusal( this, e.Client );
		if ( reason is null && state.IsReady && _actions is not null && _actions.Locked( state ) && !SBGameActions.Protected( this, state, e.Client ) )
		{
			var id = SuperuserHostState.PlayerId( e.Client );
			reason = $"New joins are paused. Try again in {_actions.LockSeconds} seconds.";
			state.AuditRefusal( "joinlock|" + id, id, e.Client.DisplayName, "join", "lock", new List<string> { id }, reason );
		}
		if ( reason is null ) return;
		e.Cancelled = true;
		e.Reason = reason;
	}

	public void OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		var state = State();
		if ( state is null || e.Cancelled || e.Player is null ) return;
		if ( state.Vanish.Quiets( e.Player ) || Interactions is not null && Interactions.Busy( e.Player ) ) { e.Cancelled = true; return; }
		if ( state.IsReady && _limits.Refuses( state, e.Player, e.Spawner ) ) { e.Cancelled = true; return; }
		if ( e.Spawner is DuplicatorSpawner dupe )
		{
			var refused = _dupes.Refusal( state, e.Player, dupe );
			if ( refused is not null )
			{
				e.Cancelled = true;
				_dupes.Tell( state, SuperuserHost.Find( Scene ), e.Player, refused );
				return;
			}
		}
		if ( !state.Modules.AnyRunning() ) return;
		var at = e.Transform.Position;
		var point = SBGeometry.Point( at.x, at.y, at.z );
		if ( _contacts is not null )
		{
			var mode = SpawnTool( e );
			if ( mode != "" )
			{
				foreach ( var script in state.Modules.Scripts.Active )
				{
					if ( script.Contacts is null || !script.Contacts.Attempt( e.Player, "tool", mode, point, null ) ) continue;
					e.Cancelled = true;
					return;
				}
			}
		}
		var prefab = e.Spawner is null ? null : e.Spawner.Prefab;
		var asset = SBGameExports.Path( prefab );
		if ( asset == "" && e.Spawner is not null ) asset = (e.Spawner.Data ?? "").ToLowerInvariant();
		var kind = "";
		if ( prefab is not null && prefab.IsValid() && (prefab.Components.Get<Sandbox.Npcs.BaseNpc>( FindMode.EverythingInSelfAndDescendants ) is not null || prefab.Tags.Has( "npc" )) ) kind = "npc.spawn";
		else if ( e.Spawner is EntitySpawner || e.Spawner is MountPrefabSpawner ) kind = "entity.spawn";
		var prior = SpawnContext;
		SpawnContext = e;
		// Refused until every module answered: s&box can cut an addon off, and this with it
		e.Cancelled = true;
		try { e.Cancelled = state.Modules.SandboxEvent( state, "prop_spawn", e.Player, null, kind, asset, point ); }
		finally { SpawnContext = prior; }
	}

	// These modes use the spawn pipeline instead of FireToolAction. Holding a toolgun
	// during an unrelated spawn-menu request does not make that request a tool action.
	static string SpawnTool( Global.ISpawnEvents.SpawnData e )
	{
		if ( e.Player is null || e.Spawner is null ) return "";
		var player = Player.FindForConnection( e.Player );
		var mode = player?.GetComponentInChildren<SpawnerTool>( true );
		if ( mode is not null && mode.Spawner == e.Spawner ) return "spawnertool";
		return e.Spawner is DuplicatorSpawner ? "duplicatortool" : "";
	}

	public void OnToolAction( IToolActionEvents.ActionData e )
	{
		var state = State();
		if ( state is null || e.Cancelled || e.Player is null ) return;
		if ( state.Vanish.Quiets( e.Player ) || Interactions is not null && Interactions.Busy( e.Player ) ) { e.Cancelled = true; return; }
		if ( e.Tool is null ) return;
		if ( state.IsReady && _limits.RefusesTool( state, e ) ) { e.Cancelled = true; return; }
		if ( state.Modules.AnyRunning() )
		{
			var tool = e.Tool.TypeDescription.ToString().ToLowerInvariant();
			var hit = SBGameExports.Aim( this, e.Player );
			var aimed = hit.Hit && !hit.StartedSolid;
			// A map surface can be thousands of units away from its object's origin.
			var at = hit.EndPosition;
			var point = aimed && _contacts is not null ? SBGeometry.Point( at.x, at.y, at.z ) : "";
			e.Cancelled = true;
			e.Cancelled = state.Modules.SandboxEvent( state, "tool", e.Player, aimed ? hit.GameObject : null, tool, "", point );
		}
		if ( !e.Cancelled && e.Tool is WeldTool && e.Input == ToolInput.Primary )
		{
			_weld ??= new SBGameWeld();
			_weld.Begin( e );
		}
	}

	bool BlockedWeapon( Connection player, string path )
	{
		if ( player is null || path == "" ) return false;
		var net = SuperuserPropProtectionNet.Find( Scene );
		if ( net is null || !net.IsRunning ) return false;
		var settings = net.State.Settings;
		if ( !settings.Listening( "props.asset" ) ) return false;
		var decision = settings.Decide( "props.asset", player.SteamId.ToString(), "",
			new List<SBValue> { SBDataValue.Text( "weapon" ), SBDataValue.Text( path ) } );
		if ( !decision.Denied ) return false;
		net.State.Notice( player, decision.Reason );
		return true;
	}

	public void OnPlayerJoined( PlayerData data )
	{
		_noclip.PlayersChanged();
		if ( !SBActivity.Watching( State() ) || data.Network.Owner is null ) return;
		_activity ??= new SBActivity();
		_activity.Join( data.Network.Owner );
	}

	public void OnPlayerLeft( PlayerData data )
	{
		_noclip.Left( data );
		_limits.Left( data.Network.Owner );
		if ( _activity is not null && data.Network.Owner is not null ) _activity.Leave( data.Network.Owner );
	}

	public void OnPlayerSpawned( Player player )
	{
		var state = State();
		if ( !SBActivity.Watching( state ) || player is null || !player.IsValid() || player.Network.Owner is null ) return;
		_activity ??= new SBActivity();
		_activity.Spawn( state, player.Network.Owner );
	}

	public void OnPlayerPickup( PlayerPickupEvent e )
	{
		if ( e.Cancelled || e.Player is null || e.Weapon is null ) return;
		if ( Weapons is not null ) Weapons.Pickup( e.Weapon );
		var state = State();
		if ( state is null || !state.Modules.AnyRunning() ) return;
		if ( Interactions is not null && Interactions.Disarmed( e.Player.Network.Owner ) ) { e.Cancelled = true; return; }
		var weapon = e.Weapon.GameObject;
		var path = SBGameExports.Path( weapon );
		e.Cancelled = true;
		e.Cancelled = BlockedWeapon( e.Player.Network.Owner, path ) || state.Modules.SandboxEvent( state, "weapon.pickup", e.Player.Network.Owner, weapon, "", path, "" );
		if ( e.Cancelled || !SBActivity.Watching( state, true ) ) return;
		_activity ??= new SBActivity();
		_activity.Queue( e );
	}

	public void OnPlayerSwitchWeapon( PlayerSwitchWeaponEvent e )
	{
		if ( e.Cancelled || e.Player is null || e.To is null ) return;
		if ( Weapons is not null ) Weapons.Switching( e.To );
		var state = State();
		if ( state is null || !state.Modules.AnyRunning() ) return;
		if ( Interactions is not null && Interactions.Disarmed( e.Player.Network.Owner ) ) { e.Cancelled = true; return; }
		var weapon = e.To.GameObject;
		var path = SBGameExports.Path( weapon );
		if ( e.To is ScreenWeapon )
		{
			// The physgun, the tool gun and the camera. sBreen modules hear of these through their contact hooks
			var owner = e.Player.Network.Owner;
			e.Cancelled = true;
			e.Cancelled = state.Modules.SandboxEvent( state, "weapon.equip", owner, weapon, "", path, "", true );
			if ( _contacts is null ) return;
			if ( _contacts.Disarmed( owner, path ) ) e.Cancelled = true;
			foreach ( var script in state.Modules.Scripts.Active )
				if ( script.Contacts is not null && script.Contacts.Attempt( owner, "weapon.equip", path, "", null ) ) e.Cancelled = true;
			return;
		}
		e.Cancelled = true;
		e.Cancelled = BlockedWeapon( e.Player.Network.Owner, path ) || state.Modules.SandboxEvent( state, "weapon.equip", e.Player.Network.Owner, weapon, "", path, "" )
			|| _contacts is not null && _contacts.Disarmed( e.Player.Network.Owner, path );
	}

	public void OnPostSpawn( Global.ISpawnEvents.PostSpawnData e )
	{
		var state = State();
		if ( state is null || !state.IsReady || e.Objects is null || e.Objects.Count == 0 ) return;
		if ( _contacts is not null && RejectedPlacement( state, e.Player, SpawnTool( e ), e.Objects, false ) ) return;
		_limits.Placed( state, e.Player, e.Objects );
		if ( Weapons is not null )
		{
			foreach ( var root in e.Objects )
			{
				if ( root is null || !root.IsValid() ) continue;
				foreach ( var gun in root.GetComponentsInChildren<BaseCombatWeapon>( true ) ) Weapons.Switching( gun );
			}
		}
		if ( _observed is not null ) _observed.Spawn( e.Objects );
		Props.Record( e.Player, e.Objects );
		var first = e.Objects[0];
		var what = e.Objects.Count == 1 ? "spawned" : $"spawned {e.Objects.Count} objects";
		state.Activity.Write( state, "spawns", e.Player, what, null, first is not null && first.IsValid() ? first.Name : "" );
	}

	// Roll back only this action's new objects. Never destroy an anchor's parent or network root.
	static bool RejectedPlacement( SuperuserHostState state, Connection actor, string tool, List<GameObject> created, bool constraint )
	{
		if ( tool == "" ) return false;
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( script.Contacts is null || !script.Contacts.DeniesPlacement( actor, tool, created, constraint ) ) continue;
			foreach ( var item in created )
				if ( item is not null && item.IsValid() && !item.IsDestroyed ) item.Destroy();
			return true;
		}
		return false;
	}

	public void OnPostToolAction( IToolActionEvents.PostActionData e )
	{
		var state = State();
		if ( state is null || !state.IsReady || e.Tool is null ) return;
		var hub = GameObject.Components.Get<SBWorldSignalHub>();
		if ( e.Tool is WeldTool && e.Input == ToolInput.Primary && _weld is not null )
		{
			try { if ( _weld.Reject( state, hub, e ) ) return; }
			finally { _weld.Clear(); }
		}
		else if ( _contacts is not null && e.CreatedObjects is not null && e.CreatedObjects.Count > 0
			&& RejectedPlacement( state, e.Player, e.Tool.TypeDescription.ToString(), e.CreatedObjects, e.Tool is BaseConstraintToolMode ) ) return;
		_limits.Placed( state, e.Player, e.CreatedObjects );
		hub?.Applied( e );
		state.Activity.Write( state, "tools", e.Player, "used", null, e.Tool.Name );
	}

	public void OnExplode( ExplosionEvent e )
	{
		if ( Weapons is not null && !e.Cancelled && SuperuserHost.IsHostMachine() ) Weapons.Exploding( e );
		if ( _contacts is not null && !e.Cancelled && SuperuserHost.IsHostMachine() ) _contacts.Blast( e, true );
	}

	public void OnExploded( ExplosionEvent e, GameObject explosion )
	{
		if ( _contacts is not null && SuperuserHost.IsHostMachine() ) _contacts.Blast( e, false );
	}

	// Only this exact spawn is protected. Do not write Sandbox's own god flag or shield props the player owns.
	public void OnDamaging( Component.IDamageable.DamageEvent e )
	{
		if ( e.Cancelled || !SuperuserHost.IsHostMachine() || e.Victim is null || !e.Victim.IsValid() ) return;
		var state = State();
		if ( state is null || !state.IsReady ) return;
		var victim = e.Victim.Components.Get<Player>();
		if ( Interactions is not null && Interactions.PreventDamage( e, victim ) ) { e.Cancelled = true; return; }
		if ( _actions is not null && victim is not null )
		{
			var shield = _actions.Find( victim, "god" );
			if ( shield is not null && shield.Current( this, state, victim.Network.Owner ) ) { e.Cancelled = true; return; }
		}
		if ( Weapons is not null && e.DamageInfo is not null ) Weapons.Damaging( e, victim );
		if ( _contacts is not null && e.DamageInfo is not null ) _contacts.Damage( state, e, victim );
	}

	// After every damage veto, before a lethal hit removes the body. Never infer an attack from a cancelled hit.
	public void OnDamaged( Component.IDamageable.DamageEvent e )
	{
		if ( !SuperuserHost.IsHostMachine() || e.Cancelled || !(e.AcceptedDamage > 0f) || e.Victim is null || !e.Victim.IsValid() ) return;
		if ( Weapons is not null && e.DamageInfo is not null ) Weapons.Penetrate( e );
		var victim = e.Victim.Components.Get<Player>();
		if ( victim is null ) return;
		var state = State();
		if ( state is null || !state.IsReady ) return;
		SBActivity.Damage( state, e, victim.Network.Owner );
		var attacker = PlayerOf( e.Instigator );
		var actor = SuperuserHostState.PlayerId( attacker );
		var target = SuperuserHostState.PlayerId( victim.Network.Owner );
		if ( actor is null || target is null || actor == target || state.Vanish.IsVanished( actor ) || state.Vanish.IsVanished( target ) ) return;
		var body = Body( attacker );
		var from = body is null ? e.Instigator.WorldPosition : body.WorldPosition;
		if ( e.DamageInfo is not null )
		{
			_contacts ??= new SBGameContacts( this );
			_contacts.Hit( e, victim.Network.Owner );
		}
		state.Activity.Combat.Hit( actor, target, RealTime.Now, e.AcceptedDamage, from, victim.WorldPosition );
	}

	public void OnPlayerDied( Player player, PlayerDiedParams args )
	{
		var state = State();
		if ( state is null || !state.IsReady || player is null ) return;
		var victim = player.Network.Owner;
		var killer = PlayerOf( args.Instigator );
		var id = SuperuserHostState.PlayerId( victim );
		if ( killer is null || killer == victim )
		{
			state.Activity.Combat.Forget( id );
			state.Activity.Write( state, "kills", victim, "died", null, "" );
			return;
		}
		var body = Body( killer );
		var from = body is null ? args.Instigator.WorldPosition : body.WorldPosition;
		var log = state.Activity.Combat.Finish( SuperuserHostState.PlayerId( killer ), id, RealTime.Now, from, player.WorldPosition );
		state.Activity.Write( state, "kills", killer, log, victim, "" );
	}

	SuperuserHostState State()
	{
		var host = SuperuserHost.Find( Scene );
		return host is null ? null : host.State;
	}
}
