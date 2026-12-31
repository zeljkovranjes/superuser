/// <summary>
/// Host attribution, access checks and physical effects for registered prop rules. Lives in
/// <see cref="SuperuserPropProtectionNet"/>, which survives scripts republishing.
/// </summary>
public sealed class SuperuserPropProtectionState
{
	public const string Bypass = SBPropContract.Bypass;
	const float PassSeconds = 0.25f;
	const float PhysicsSeconds = 0.1f;
	// Require mutual center penetration so small neighboring parts are safe.
	const int StackLimit = 15;
	const float StackRadius = 15f;
	const int ConnectedRoots = 64;
	const int ConnectedBodies = 128;
	const int ConnectedJoints = 256;
	const float DepartureSeconds = 1f;
	const float AbsentSeconds = 10f;
	const float AimSeconds = 0.1f;
	const float AimDistance = 8192f;
	const float NoticeSeconds = 3f;
	const double ReliefSeconds = 10;
	// Recent enough to be this lag, long enough for a few one-second samples
	const double PressureSeconds = 3;
	const double PhysicsPressure = 0.5;
	const int MaximumNoticed = 256;
	const int MaximumSpawned = 1024;
	const int MaximumPlayers = 128;
	// Tag used on bodies flung by a player's blast.
	const string FlungTag = "superuser_flung";

	/// <summary>The last records before the cap go only to players below their share, so one player's spam can't block everyone.</summary>
	const int ReserveProps = 1024;

	float _passedAt = -100f;
	float _physicsAt = -100f;
	// A paste can repeat the same model on hundreds of props and renderers. Cache only within one placement.
	Dictionary<string, bool> _models = new Dictionary<string, bool>();
	Dictionary<string, bool> _entities = new Dictionary<string, bool>();
	HashSet<Guid> _incoming = new HashSet<Guid>();
	List<GameObject> _connected = new List<GameObject>();
	HashSet<Guid> _visited = new HashSet<Guid>();
	float _departedAt = -100f;
	float _absentAt;
	float _aimedAt = -100f;
	double _relieveAt;
	bool _unexplained;
	bool _shielding;
	bool _saving;
	bool _fullNoted;
	float _adoptedFrame = -1f;
	bool _adoptAgain;
	Guid _breaking;
	string _breakingFor = "";
	SuperuserPropProtectionRules _rules;
	List<SuperuserPropProtectionProp> _passing = new List<SuperuserPropProtectionProp>();
	List<BBox> _bodies = new List<BBox>();
	Dictionary<string, float> _noticedAt = new Dictionary<string, float>();
	HashSet<string> _owners = new HashSet<string>();

	public bool Running { get; private set; }
	public SuperuserPropProtectionSettings Settings { get; private set; }
	public SuperuserPropProtectionProps Props { get; private set; } = new SuperuserPropProtectionProps();
	public SuperuserPropProtectionBuddies Buddies { get; private set; } = new SuperuserPropProtectionBuddies();
	public SuperuserPropProtectionDepartures Departures { get; private set; } = new SuperuserPropProtectionDepartures();
	public SuperuserPropProtectionLoans Loans { get; private set; } = new SuperuserPropProtectionLoans();

	public void Configure( SuperuserPropProtectionSettings policy )
	{
		Settings = policy;
		if ( !policy.GuardToolgun ) Loans.EndAll();
		_rules = new SuperuserPropProtectionRules();
	}

	public static long Now() => SuperuserUtc.Seconds( DateTime.UtcNow );

	/// <summary>Why the saved buddy list couldn't be read (buddies can't change then, so it isn't overwritten); null when fine.</summary>
	public string BuddiesProblem { get; private set; }

	public void Begin( SuperuserPropProtectionBuddies buddies, string buddiesProblem, SuperuserPropProtectionSettings policy )
	{
		Buddies = buddies;
		BuddiesProblem = buddiesProblem;
		Configure( policy );
		Running = true;
		_shielding = Settings.GuardDamage;
		if ( _shielding ) Props.ShieldAll();
		NoteAbsentOwners();
	}

	/// <summary>The module stopped: every prop gets its health back and loses our tags; ownership is kept for a restart.</summary>
	public void End()
	{
		Running = false;
		_shielding = false;
		_saving = false;
		Loans.EndAll();
		Props.FinishCleanup( true );
		Props.ReleaseAll();
		_rules = null;
		_models.Clear();
		_entities.Clear();
		_incoming.Clear();
		_connected.Clear();
		_visited.Clear();
	}

	public void Update( SuperuserPropProtectionNet net )
	{
		if ( !Running ) return;
		var scene = net.Scene;
		var slow = Settings.Lagging;
		Settings.SampleLoad( RealTime.NowDouble );
		if ( slow != Settings.Lagging )
		{
			Log.Info( Settings.Lagging ? "Superuser: server lag detected." : "Superuser: server performance recovered." );
			_unexplained = false;
		}
		if ( Settings.Lagging && Settings.ReliefLimit > 0 ) Relieve( scene );
		if ( _saving ) AfterSave( scene );
		if ( _adoptAgain )
		{
			// more tool actions came in the frame of the last pass: one more pass covers them all
			_adoptAgain = false;
			_adoptedFrame = Time.Now;
			if ( Settings.GuardDamage ) Props.AdoptHealth();
		}

		StepShields();
		if ( RealTime.Now - _physicsAt >= PhysicsSeconds )
		{
			_physicsAt = RealTime.Now;
			Props.StepPhysics( scene, Settings, _physicsAt );
		}
		if ( RealTime.Now - _passedAt >= PassSeconds )
		{
			_passedAt = RealTime.Now;
			StepPassing( scene );
			Loans.Step( this );
			// A drive that was allowed when it started: the buddy grant or rank may be gone
			foreach ( var driven in scene.GetAllComponents<DrivenProp>().ToList() ) net.StopDrive( driven );
		}

		if ( RealTime.Now - _aimedAt >= AimSeconds )
		{
			_aimedAt = RealTime.Now;
			StepAims( scene );
		}

		if ( RealTime.Now - _departedAt >= DepartureSeconds )
		{
			_departedAt = RealTime.Now;
			CleanDeparted();
		}

		Props.StepCleanup( this );
		_rules.Sweep( this, net );
	}

	// Moving props are only to blame when the physics step measurably takes most of the time. Anything else (a script, the
	// network, the machine itself) must not cost a player their build.
	void Relieve( Scene scene )
	{
		var now = RealTime.NowDouble;
		if ( now < _relieveAt ) return;
		var host = SuperuserHost.Find( scene );
		var physics = host is null || host.State is null ? -1 : host.State.Performance.PhysicsShare( now - PressureSeconds );
		if ( physics > PhysicsPressure && Props.QueueBusiest( Settings.Relief, Settings.ReliefLimit ) > 0 )
		{
			_relieveAt = now + ReliefSeconds;
			return;
		}
		_relieveAt = now + 1;
		if ( _unexplained ) return;
		_unexplained = true;
		var share = physics < 0 ? "wasn't measured" : $"took {Math.Round( physics * 100 )}% of the time";
		Log.Info( $"Superuser: one player's moving props don't explain this lag (physics {share}), so none were changed." );
	}

	// ---- Who may touch what

	public string Prediction() => _rules.Prediction( Settings );

	/// <summary>Whether the player may physgun, carry, tool or damage this object.</summary>
	public bool MayTouch( Connection actor, SuperuserPropProtectionProp record, string part )
	{
		if ( record is null || !record.IsOwned ) return true;
		if ( actor is null ) return false;
		var id = actor.SteamId.ToString();
		if ( id == record.Owner ) return true;
		var shared = Shared( id, record.Owner, part );
		var bypass = MayBypass( actor, record.Owner );
		// A veto can narrow an existing grant, never bypass rank immunity or supply a missing grant.
		return _rules.Permits( Settings, actor, id, part, shared, bypass ) && (shared || bypass);
	}

	bool Shared( string actor, string owner, string part ) => Settings.BuddiesOn && Buddies.Allows( owner, actor, Settings.BuddyShare, part );

	/// <summary>Facts for wire.input, not a tool selection. A disconnected source can still have a buddy grant.</summary>
	public bool ToolAuthorized( string actor, string owner )
	{
		if ( !Settings.GuardToolgun || actor == owner || Shared( actor, owner, "tool" ) ) return true;
		var player = Online( actor );
		return player is not null && MayBypass( player, owner );
	}

	/// <summary>Whether the player outranks the owner (per the immunity rules) and holds propprotection.bypass.</summary>
	public bool MayBypass( Connection actor, string owner ) => Superuser.MayAct( actor, Bypass, owner );

	/// <summary>
	/// Whether the player behind this attacker may damage the prop: the attacker itself, or whoever Sandbox blames for it
	/// (who held or threw a prop in the last seconds, a vehicle's driver), never a prop's owner as such (a griefer could
	/// knock one of Lisa's props into another). Gone (a player who died, a prop that broke): nobody.
	/// </summary>
	public bool MayDamage( GameObject attacker, SuperuserPropProtectionProp record )
	{
		var player = Blamed( attacker );
		return player is not null && MayTouch( player.Network.Owner, record, "damage" );
	}

	/// <summary>The Steam ID of the player behind this attacker (see <see cref="MayDamage"/>); "" for nobody.</summary>
	public string PlayerId( GameObject attacker )
	{
		var player = Blamed( attacker );
		var connection = player is null ? null : player.Network.Owner;
		return connection is null ? "" : connection.SteamId.ToString();
	}

	static Player Blamed( GameObject attacker )
	{
		if ( !attacker.IsValid() ) return null;
		var root = attacker.Root;
		if ( root is null ) return null;
		var player = root.Components.Get<Player>();
		if ( player is null )
		{
			// No fall or crush tag, so Sandbox never reads the victim: the attacker stands in for it
			var blame = new DamageInfo( 0f, attacker, null );
			player = DamageBlame.Find( blame, attacker );
		}
		return player.IsValid() ? player : null;
	}

	/// <summary>The player object of an online player, by Steam ID; null when they aren't in the game.</summary>
	public GameObject PlayerObject( string steamId )
	{
		var connection = Online( steamId );
		var player = connection is null ? null : Player.FindForConnection( connection );
		return player.IsValid() ? player.GameObject : null;
	}

	// ---- Ownership

	/// <summary>
	/// Records an object as this player's: its networked hook names them on every machine from now on, and it is
	/// shielded when damage protection is on. Null when the records are full (noted once in the log).
	/// </summary>
	public SuperuserPropProtectionProp Own( GameObject root, Connection owner )
	{
		if ( !SuperuserPropProtectionProps.Trackable( root ) || owner is null ) return null;
		var record = Props.Ensure( root );
		if ( record is null )
		{
			NoteFull();
			return null;
		}

		// The first host creator wins. Physics authority, a subsequent grab and an Ownable on a child
		// are not transfers. A pasted copy has a new identity, regardless of the original's hook.
		var id = owner.SteamId.ToString();
		if ( !record.IsOwned )
		{
			record.Owner = id;
			record.OwnerName = owner.DisplayName;
		}
		SuperuserPropProtectionHook.Claim( root, record.Owner );
		// Sandbox lets anyone change an object without an owner of its own
		var claim = root.Components.Get<Ownable>( FindMode.EverythingInSelf );
		if ( id == record.Owner && (claim is null || claim.Owner is null) ) Ownable.Set( root, owner );
		if ( Settings.GuardDamage ) Props.Shield( record );
		return record;
	}

	/// <summary>Takes a driven object away from its driver and puts it back the way it was last seen standing.</summary>
	public void StopDrive( DrivenProp driven, SuperuserPropProtectionProp record )
	{
		var go = driven.GameObject;
		driven.Destroy();
		go.Tags.Set( "noclip", record.WasNoclip );
		var body = go.Components.Get<Rigidbody>();
		if ( body is not null ) body.MotionEnabled = !record.WasFrozen;
		if ( go.Network.Active ) go.Network.Refresh();
	}

	void NoteFull()
	{
		if ( _fullNoted ) return;
		_fullNoted = true;
		Log.Warning( $"Superuser: prop protection holds {SuperuserPropProtectionProps.MaximumProps} objects, its most: new spawns are refused until some are removed (/cleanprops)." );
	}

	/// <summary>A player finished joining: back within the grace period, their props are theirs again (Sandbox's ownership too, which forgot them when they left).</summary>
	public void Joined( Connection player )
	{
		var id = player.SteamId.ToString();
		if ( !Departures.IsAway( id ) ) return;
		Departures.Returned( id );
		foreach ( var record in Props.OwnedBy( id ) )
		{
			record.OwnerName = player.DisplayName;
			if ( !SuperuserPropProtectionProps.Trackable( record.Root ) ) continue;
			Loans.Release( record );
			Ownable.Set( record.Root, player );
			SuperuserPropProtectionHook.Claim( record.Root, id );
			if ( Settings.GuardDamage ) Props.Shield( record );
		}
	}

	/// <summary>A player left: their props stay protected, and their grace period starts.</summary>
	public void Left( Connection player )
	{
		var id = player.SteamId.ToString();
		if ( Props.CountOwnedBy( id ) > 0 && !Departures.IsAway( id ) ) Departures.Left( id, Now() );
		if ( !Settings.GuardToolgun ) return;
		foreach ( var record in Props.OwnedBy( id ) ) Loans.Left( record );
	}

	// Owners who aren't here and whose leaving we never heard of (the module was off, or a prop of theirs turned up
	// after they left) start their grace period now
	void NoteAbsentOwners()
	{
		_absentAt = RealTime.Now;
		Props.Owners( _owners );
		foreach ( var id in _owners )
		{
			var player = Online( id );
			if ( player is not null ) Joined( player );
			else if ( !Departures.IsAway( id ) ) Departures.Left( id, Now() );
		}
	}

	// Grace periods that ran out: the props go, or lose their owner (anyone may touch them), per the setting
	void CleanDeparted()
	{
		if ( Props.Cleaning ) return;
		if ( RealTime.Now - _absentAt >= AbsentSeconds ) NoteAbsentOwners();
		if ( Settings.AfterLeave == SBPropPolicy.AfterLeaveUnlock )
		{
			foreach ( var id in Departures.TakeDue( Now(), Settings.CleanupSeconds ) )
			{
				foreach ( var record in Props.OwnedBy( id ) ) Loans.Release( record );
				var unlocked = Props.Disown( id );
				if ( unlocked > 0 ) Log.Info( $"Superuser: unlocked {unlocked} props of {id}, who left {Settings.CleanupSeconds / 60} min ago." );
			}
			return;
		}

		if ( Settings.AfterLeave != SBPropPolicy.AfterLeaveRemove ) return;
		var owner = Departures.FirstDue( Now(), Settings.CleanupSeconds );
		if ( owner is null ) return;
		if ( Props.QueueCleanup( null, "departed", owner, $"player {owner} left" ) == 0 ) Departures.Returned( owner );
	}

	// ---- Damage shield

	// Damage protection turned on shields everything at once; turned off, everything gets its health back
	void StepShields()
	{
		if ( Settings.GuardDamage )
		{
			if ( !_shielding ) Props.ShieldAll();
			_shielding = true;
			Props.StepShields( this );
		}
		else if ( _shielding )
		{
			_shielding = false;
			Props.UnshieldAll();
		}
	}

	// A shielded prop takes no damage at all, so a player allowed to damage it gets it opened (real health) while
	// they aim a weapon at it: their first shot or swing counts like on any prop. Others' hits while it is open are
	// undone (see SuperuserPropProtectionProps).
	void StepAims( Scene scene )
	{
		if ( !Settings.GuardDamage ) return;
		var count = 0;
		foreach ( var player in scene.GetAllComponents<Player>() )
		{
			if ( ++count > MaximumPlayers ) break;
			if ( !Armed( player ) ) continue;
			var eye = player.EyeTransform;
			var trace = scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * AimDistance ).IgnoreGameObjectHierarchy( player.GameObject ).Run();
			if ( !trace.Hit || trace.GameObject is null ) continue;
			var record = Props.Get( trace.GameObject.Root );
			if ( record is not null && record.Shielded && MayTouch( player.Network.Owner, record, "damage" ) ) Props.Open( record );
		}
	}

	// Holding something that hurts (not the physgun, toolgun or camera)
	static bool Armed( Player player )
	{
		var inventory = player.Components.Get<PlayerInventory>();
		var weapon = inventory is null ? null : inventory.ActiveWeapon;
		return weapon is not null && !(weapon is ScreenWeapon) && !(weapon is CameraWeapon);
	}

	// ---- Spawning

	/// <summary>Refuses spawns near the record cap (nothing new may stand unprotected; see Crowded), pastes when the duplicator is blocked for the rank, and blocked models and entities.</summary>
	public void Spawning( Global.ISpawnEvents.SpawnData e )
	{
		var spawner = e.Spawner;
		var player = e.Player;
		if ( spawner is null || player is null ) return;
		var count = Requested( spawner );
		if ( !e.Transform.Position.IsFinite || !e.Transform.Rotation.IsFinite || !e.Transform.Scale.IsFinite )
		{
			e.Cancelled = true;
			Notice( player, "Can't spawn at an invalid position, angle or scale." );
			return;
		}
		if ( !Admit( player, count, "request" ) )
		{
			e.Cancelled = true;
			return;
		}
		var crowded = Crowded( player );
		if ( crowded is not null )
		{
			e.Cancelled = true;
			Notice( player, crowded );
			return;
		}

		_fullNoted = false;
		if ( !Settings.Listening( "props.asset" ) ) return;
		string kind;
		if ( spawner is DuplicatorSpawner ) kind = "tool";
		else if ( spawner is PropSpawner || spawner is MountSpawner || spawner is BuilderSpawner ) kind = "model";
		else if ( spawner is EntitySpawner || spawner is MountPrefabSpawner ) kind = "entity";
		else return;
		var decision = Asset( player.SteamId.ToString(), kind, kind == "tool" ? "DuplicatorTool" : spawner.Data );
		if ( !decision.Denied ) return;
		e.Cancelled = true;
		Notice( player, kind == "tool" ? decision.Reason : $"You can't spawn {spawner.DisplayName}: {decision.Reason}" );
	}

	static int Requested( ISpawner spawner )
	{
		var dupe = spawner is DuplicatorSpawner ? ((DuplicatorSpawner)spawner).Dupe : null;
		return dupe is null || dupe.Objects is null ? 1 : Math.Max( 1, dupe.Objects.Count );
	}

	SBPropDecision Asset( string actor, string kind, string key ) =>
		Settings.Decide( "props.asset", actor, "", new List<SBValue> { SBDataValue.Text( kind ), SBDataValue.Text( key ) } );

	// Reserve in-flight requests separately from actual, deduplicated arrivals (including tools and late spawns).
	bool Admit( Connection player, int count, string phase )
	{
		if ( count == 0 ) return true;
		if ( count > MaximumSpawned )
		{
			Notice( player, "That batch is too large. Spawn fewer objects at once." );
			return false;
		}
		if ( !Settings.Listening( "props.batch" ) ) return true;
		// Lag can refuse a request, never what already stands: placing it is often what made the server slow
		var decision = Settings.Decide( "props.batch", player.SteamId.ToString(), phase,
			new List<SBValue> { SBDataValue.Int( count ), SBDataValue.Bool( phase == "request" && Settings.Lagging ) } );
		if ( !decision.Denied ) return true;
		Notice( player, decision.Reason );
		return false;
	}

	// Deduplicate before charging. An anchor attached to someone else's build doesn't make that build a
	// spawn result: neither claim nor remove the parent. The host can report the same root in both events.
	void Collect( List<GameObject> objects, Connection player, bool tool )
	{
		_incoming.Clear();
		var id = player.SteamId.ToString();
		foreach ( var go in objects )
		{
			if ( !go.IsValid() || go.IsDestroyed ) continue;
			var root = go.Root;
			if ( !SuperuserPropProtectionProps.Trackable( root ) || _incoming.Contains( root.Id ) ) continue;
			var record = Props.Get( root );
			if ( record is not null && (record.SpawnCounted || (record.IsOwned && record.Owner != id)) ) continue;
			var ownable = root.Components.Get<Ownable>( true );
			if ( ownable is not null && ownable.Owner is not null && ownable.Owner.Id != player.Id ) continue;
			if ( root.Id != go.Id && (tool || go.Tags.Has( "constraint" ) || ownable is null || ownable.Owner is null) ) continue;
			_incoming.Add( root.Id );
		}
	}

	// Query the native broad phase once per creation or unfreeze, never a quadratic scan of the scene.
	bool Packed( GameObject root, string owner, bool thawing )
	{
		if ( !Settings.CheckOverlap || !SuperuserPropProtectionProps.PhysicalProp( root ) ) return false;
		var rigid = root.Components.Get<Rigidbody>( FindMode.EnabledInSelfAndDescendants );
		if ( rigid is null || rigid.MotionEnabled == thawing ) return false;
		var box = root.GetBounds();
		var matches = 1;
		_visited.Clear();
		_visited.Add( root.Id );
		foreach ( var near in root.Scene.FindInPhysics( new Sphere( box.Center, StackRadius ) ) )
		{
			if ( !near.IsValid() ) continue;
			var other = near.Root;
			if ( !_visited.Add( other.Id ) || other.IsDestroyed ) continue;
			var prior = Props.Get( other );
			if ( prior is null || !prior.Created || prior.Owner != owner ) continue;
			var bounds = other.GetBounds();
			if ( (box.Center - bounds.Center).LengthSquared > StackRadius * StackRadius || !SuperuserPropSafety.Embedded( box, bounds ) ) continue;
			if ( SuperuserPropProtectionProps.PhysicalProp( other ) && ++matches >= StackLimit ) return true;
		}
		return false;
	}

	/// <summary>Do not reactivate a stack that was safe only while frozen.</summary>
	public bool Stacked( GameObject root, Connection actor )
	{
		if ( !Settings.CheckOverlap || actor is null ) return false;
		var record = Props.Get( root );
		if ( record is null || !record.Created || !record.IsOwned || record.DirectHold( RealTime.Now ) ) return false;
		if ( !Packed( root, record.Owner, true ) ) return false;
		Notice( actor, "Can't unfreeze this stack. Remove overlapping props first." );
		return true;
	}

	// Late, directly owned creations (WireBuilder devices and WirePropSpawner clones) share the same
	// completed-root budget and placement checks as normal spawns, not a separate allowance per device.
	public void Discovered( GameObject root, Connection player )
	{
		if ( !Admit( player, 1, "placed" ) || Crowded( player ) is not null )
		{
			root.Destroy();
			return;
		}
		var actor = player.SteamId.ToString();
		BeginAssets();
		if ( RejectCreated( root, player, actor ) ) return;
		if ( Settings.GhostSpawns ) Bodies( root.Scene );
		if ( RecordSpawn( root, player ) ) Props.Activity.Spawned( Now(), actor, 1 );
	}

	// Called only on fresh roots, after model, batch and ownership checks. A refusal may never delete a parent.
	bool RecordSpawn( GameObject root, Connection player )
	{
		if ( !root.WorldPosition.IsFinite || !root.WorldRotation.IsFinite || !root.WorldScale.IsFinite || Packed( root, player.SteamId.ToString(), false ) )
		{
			root.Destroy();
			Notice( player, "Spawn refused: invalid placement or too many overlapping props." );
			return false;
		}
		var record = Own( root, player );
		if ( record is null )
		{
			root.Destroy();
			Notice( player, "Prop protection is full. Remove some objects first." );
			return false;
		}
		record.SpawnCounted = true;
		if ( Settings.GhostSpawns && root.Components.Get<FourWheelVehicle>( FindMode.EverythingInSelfAndDescendants ) is null
			&& root.Components.Get<DrivenProp>( FindMode.EverythingInSelfAndDescendants ) is null && Overlaps( root.GetBounds() ) )
		{
			record.Ghost = true;
			SuperuserPropProtectionProps.SetPass( record, true );
		}
		return true;
	}

	// Near the cap a player at or above their share (the records left for everyone online) is refused; the rest still
	// spawn into the reserve. Only a full table refuses everyone. Null when the spawn may go ahead
	string Crowded( Connection player )
	{
		var count = Props.Count;
		var limit = SuperuserPropProtectionProps.MaximumProps;
		if ( count < limit - ReserveProps ) return null;
		if ( Props.IsFull )
		{
			NoteFull();
			return $"You can't spawn anything right now: prop protection is full ({limit} objects). Remove some first.";
		}

		var owned = Props.CountOwnedBy( player.SteamId.ToString() );
		var share = (limit - ReserveProps) / Math.Max( 1, Connection.All.Count );
		if ( owned < share ) return null;
		return $"You can't spawn more: you have {owned} objects, your share while the server is this full. Remove some first.";
	}

	/// <summary>
	/// Owns what was spawned (anything that can't be owned, the records being full, is removed), removes blocked models
	/// and entities (duplicator pastes included), takes the pass-through tag off pasted copies, and ghosts what landed in
	/// a player.
	/// </summary>
	public void Spawned( Global.ISpawnEvents.PostSpawnData e )
	{
		var player = e.Player;
		var objects = e.Objects;
		if ( player is null || objects is null ) return;
		var actor = player.SteamId.ToString();
		var paste = e.Spawner is DuplicatorSpawner;
		var blocked = 0;
		var accepted = 0;
		Collect( objects, player, false );
		// The request was already admitted for this many. Slow updates bunch arrivals up, and charging them again would
		// remove a build that was allowed.
		var allowed = _incoming.Count <= Requested( e.Spawner ) || Admit( player, _incoming.Count, "placed" );
		BeginAssets();
		if ( allowed && Settings.GhostSpawns && _incoming.Count > 0 ) Bodies( Game.ActiveScene );
		foreach ( var spawned in objects )
		{
			if ( !spawned.IsValid() || spawned.IsDestroyed ) continue;
			var root = spawned.Root;
			if ( root.IsDestroyed || !_incoming.Remove( root.Id ) ) continue;
			if ( !allowed )
			{
				root.Destroy();
				continue;
			}
			if ( BlockedObject( root, actor ) )
			{
				root.Destroy();
				blocked++;
				continue;
			}

			if ( paste ) Unpass( root );
			if ( RecordSpawn( root, player ) ) accepted++;
		}

		if ( accepted > 0 ) Props.Activity.Spawned( Now(), actor, accepted );
		if ( blocked > 0 ) Notice( player, $"{blocked} blocked {(blocked == 1 ? "object was" : "objects were")} removed from what you spawned." );
	}

	// A copy saved or duplicated while it passed through players keeps the tag: only camera entities carry it for real
	static void Unpass( GameObject root )
	{
		var tag = SuperuserPropProtectionProps.PassTag;
		if ( !root.Tags.Has( tag ) || root.Components.Get<CameraEntity>() is not null ) return;
		root.Tags.Remove( tag );
		if ( root.Network.Active ) root.Network.Refresh();
	}

	void BeginAssets()
	{
		_models.Clear();
		_entities.Clear();
	}

	bool RejectCreated( GameObject root, Connection player, string actor )
	{
		if ( !BlockedObject( root, actor ) ) return false;
		root.Destroy();
		Notice( player, "The tool created a blocked model or entity." );
		return true;
	}

	bool BlockedObject( GameObject root, string actor )
	{
		if ( !Settings.Listening( "props.asset" ) ) return false;
		foreach ( var item in root.GetAllObjects( false ) )
			if ( BlockedAsset( actor, "entity", item.PrefabInstanceSource, _entities ) ) return true;
		foreach ( var body in root.Components.GetAll<Prop>( FindMode.EverythingInSelfAndDescendants ) )
			if ( body.Model is not null && BlockedAsset( actor, "model", body.Model.ResourcePath, _models ) ) return true;
		foreach ( var renderer in root.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelfAndDescendants ) )
			if ( renderer.Model is not null && BlockedAsset( actor, "model", renderer.Model.ResourcePath, _models ) ) return true;
		return false;
	}

	bool BlockedAsset( string actor, string kind, string key, Dictionary<string, bool> cache )
	{
		if ( string.IsNullOrEmpty( key ) ) return false;
		if ( cache.ContainsKey( key ) ) return cache[key];
		var denied = Asset( actor, kind, key ).Denied;
		if ( cache.Count < MaximumSpawned ) cache[key] = denied;
		return denied;
	}

	// ---- Tools

	/// <summary>
	/// Tools blocked for the player's rank are refused here, on the host. Which object a tool acts on isn't part of
	/// Sandbox's tool event: others' props are refused when the tool selects them (the prop's hook, on the player's
	/// machine, from the eyes or the inspector cursor alike), and on the host by Sandbox's ownership check (see
	/// <see cref="SuperuserPropProtectionLoans"/>).
	/// </summary>
	public void Tooling( IToolActionEvents.ActionData e )
	{
		var player = e.Player;
		var tool = e.Tool;
		if ( player is null || tool is null || e.Cancelled || !Settings.Listening( "props.tool" ) ) return;
		// WireWiringTool fires before Link, without endpoints or ports. Supply its exact type, not just the label.
		var type = tool.TypeDescription is null ? "" : tool.TypeDescription.ToString();
		var decision = Settings.Decide( "props.tool", player.SteamId.ToString(), "",
			new List<SBValue> { SBDataValue.Text( type ), SBDataValue.Text( tool.Name ), SBDataValue.Bool( Settings.Lagging ) } );
		if ( !decision.Denied ) return;
		e.Cancelled = true;
		Notice( player, decision.Reason );
	}

	/// <summary>A tool (an addon's unbreakable/health tool) may just have given a closed shield health: adopt it now, before anyone's shot lands.</summary>
	public void Tooled( IToolActionEvents.PostActionData e )
	{
		var objects = e.CreatedObjects;
		if ( e.Player is not null && objects is not null && objects.Count > 0 )
		{
			Collect( objects, e.Player, true );
			var actor = e.Player.SteamId.ToString();
			var allowed = Admit( e.Player, _incoming.Count, "placed" );
			BeginAssets();
			if ( allowed && Settings.GhostSpawns && _incoming.Count > 0 ) Bodies( Game.ActiveScene );
			var accepted = 0;
			foreach ( var root in objects )
			{
				if ( !root.IsValid() || root.IsDestroyed || !_incoming.Remove( root.Id ) ) continue;
				if ( !allowed )
				{
					root.Destroy();
					continue;
				}
				if ( RejectCreated( root, e.Player, actor ) ) continue;
				if ( RecordSpawn( root, e.Player ) ) accepted++;
			}
			if ( accepted > 0 ) Props.Activity.Spawned( Now(), actor, accepted );
		}
		if ( !Settings.GuardDamage ) return;
		if ( _adoptedFrame == Time.Now ) _adoptAgain = true;
		else
		{
			_adoptedFrame = Time.Now;
			Props.AdoptHealth();
		}
	}

	// ---- Prop kills and passing through players

	/// <summary>A shielded prop breaking from a fire whose igniter died or left (Steam ID), for the length of its explosion; empty after.</summary>
	public void Breaking( Guid prop, string igniter )
	{
		_breaking = prop;
		_breakingFor = igniter;
	}

	// That explosion hurting another player while PvP is off: Sandbox would refuse it had the igniter an object to blame
	bool AbsentIgniterPvp( GameObject victim, DamageInfo info )
	{
		if ( _breakingFor == "" || ServerSettings.AllowPvp ) return false;
		// any weapon: the bracket spans only Kill's synchronous call tree, which is that explosion and the chain it sets off
		var player = victim.Components.Get<Player>();
		var connection = player is null ? null : player.Network.Owner;
		return connection is not null && connection.SteamId.ToString() != _breakingFor;
	}

	// PhysicsHold.GetConnectedBodies walks both ends of each joint recursively. Bound the walk and reuse
	// scratch space, as in the earlier Superuser weld check. A frozen part isn't moved by the hold.
	void Connections( GameObject root )
	{
		_connected.Clear();
		_visited.Clear();
		_connected.Add( root );
		_visited.Add( root.Id );
		var bodies = 0;
		var joints = 0;
		for ( var i = 0; i < _connected.Count && _connected.Count < ConnectedRoots; i++ )
		{
			foreach ( var body in _connected[i].Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
			{
				if ( ++bodies > ConnectedBodies ) return;
				if ( i != 0 && !body.MotionEnabled ) continue;
				foreach ( var joint in body.Joints )
				{
					if ( ++joints > ConnectedJoints ) return;
					Connect( joint.Object1 );
					Connect( joint.Object2 );
				}
			}
		}
	}

	void Connect( GameObject go )
	{
		if ( !go.IsValid() || _connected.Count >= ConnectedRoots ) return;
		var root = go.Root;
		if ( _visited.Contains( root.Id ) || !SuperuserPropProtectionProps.PhysicalProp( root ) ) return;
		var body = root.Components.Get<Rigidbody>( FindMode.EnabledInSelfAndDescendants );
		if ( body is null || !body.MotionEnabled ) return;
		_visited.Add( root.Id );
		_connected.Add( root );
	}

	/// <summary>Direct floor or the moving part of a linked build under this player.</summary>
	public bool Supports( GameObject root, GameObject floor )
	{
		if ( floor.Id == root.Id ) return true;
		if ( floor.Tags.Has( "world" ) || floor.Components.Get<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) is null ) return false;
		Connections( root );
		return _visited.Contains( floor.Id );
	}

	void HoldLinks( SuperuserPropProtectionProp record, float now )
	{
		if ( !Settings.GhostHeld && Settings.PropKillMode != SBPropPolicy.PropKillPassThrough ) return;
		if ( now - record.CheckedLinksAt < PassSeconds ) return;
		record.CheckedLinksAt = now;
		Connections( record.Root );
		for ( var i = 1; i < _connected.Count; i++ )
		{
			var linked = Props.Get( _connected[i] );
			if ( linked is null || !linked.Created ) continue;
			linked.LinkedAt = now;
			SuperuserPropProtectionProps.SetPass( linked, true );
		}
	}

	/// <summary>A physgun or hand let go of (or took) an object; prop kills count while held and for a while after.</summary>
	public void Handled( GameObject root, bool held )
	{
		if ( held && !SuperuserPropProtectionProps.PhysicalProp( root ) ) return;
		var record = held ? Props.Ensure( root ) : Props.Get( root );
		if ( record is null ) return;
		if ( held ) SuperuserPropProtectionProps.PickedUp( record );
		record.Held = held;
		if ( !held ) record.DroppedAt = RealTime.Now;
		if ( held && (Settings.GhostHeld || Settings.PropKillMode == SBPropPolicy.PropKillPassThrough) )
		{
			SuperuserPropProtectionProps.SetPass( record, true );
			HoldLinks( record, RealTime.Now );
		}
	}

	/// <summary>
	/// A joined player's physgun holds the object: Sandbox only asks the host's grab check every tick (their pick-up runs
	/// on their own machine), so the hold counts while those keep coming; the drop arrives as usual.
	/// </summary>
	public void Grabbing( GameObject root )
	{
		var record = Props.Get( root );
		if ( (record is null || !record.DirectHold( RealTime.Now )) && !SuperuserPropProtectionProps.PhysicalProp( root ) ) return;
		record ??= Props.Ensure( root );
		if ( record is null ) return;
		record.GrabSeenAt = RealTime.Now;
		if ( Settings.GhostHeld || Settings.PropKillMode == SBPropPolicy.PropKillPassThrough )
		{
			SuperuserPropProtectionProps.SetPass( record, true );
			HoldLinks( record, RealTime.Now );
		}
	}

	/// <summary>Filter only physical hits on players. A projectile may be the weapon rather than the attacker.</summary>
	public void Damaging( Component.IDamageable.DamageEvent e )
	{
		var victim = e.Victim;
		var info = e.DamageInfo;
		if ( !victim.IsValid() || info is null ) return;
		if ( AbsentIgniterPvp( victim, info ) )
		{
			e.Cancelled = true;
			return;
		}

		if ( !Settings.Listening( "props.impact" ) ) return;
		if ( victim.Components.Get<Player>() is null || (!info.Tags.Has( "impact" ) && !info.Tags.Has( "crush" )) ) return;
		var instigator = e.Instigator;
		var player = instigator.IsValid() && instigator.Id != victim.Id ? instigator.Components.Get<Player>() : null;
		if ( PropImpact( info.Attacker, player ) || (info.Weapon.IsValid() && info.Weapon != info.Attacker && PropImpact( info.Weapon, player )) )
			e.Cancelled = true;
	}

	bool PropImpact( GameObject source, Player player )
	{
		if ( !source.IsValid() ) return false;
		var root = source.Root;
		if ( !SuperuserPropProtectionProps.PhysicalProp( root ) ) return false;
		var record = Props.Get( root );
		var now = RealTime.Now;
		var held = record is not null && record.IsHeld( now );
		var recent = record is not null && record.IsRecent( now, Settings.PropKillWindow );
		var created = record is not null && record.Created;
		// Also cover the interval before a tool's first ownership scan. Network.Owner is only simulation authority.
		if ( !created && root.Tags.Has( "removable" ) )
		{
			var ownable = root.Components.Get<Ownable>();
			created = ownable is not null && ownable.Owner is not null;
		}
		var flung = root.Tags.Has( FlungTag );
		// DamageBlame can fall back to the creator. That alone isn't a throw. Its throw memory still
		// covers a missed pickup event. Never infer a throw from the network simulator.
		var blamed = player is not null && !flung;
		if ( blamed && created && !recent ) blamed = DamageBlame.GetThrownVelocity( root ).HasValue;
		var actor = player is null ? "" : SuperuserHostState.PlayerId( player.Network.Owner ) ?? "";
		return Settings.Decide( "props.impact", actor, "", new List<SBValue>
		{
			SBDataValue.Bool( held ), SBDataValue.Bool( recent ), SBDataValue.Bool( blamed ),
			SBDataValue.Bool( created ), SBDataValue.Bool( flung )
		} ).Denied;
	}

	void StepPassing( Scene scene )
	{
		Props.Passing( _passing, Settings.PropKillWindow );
		if ( _passing.Count == 0 ) return;
		var passThrough = Settings.PropKillMode == SBPropPolicy.PropKillPassThrough;
		var now = RealTime.Now;
		var checkedPlayers = false;
		foreach ( var record in _passing )
		{
			if ( !record.Root.IsValid() ) continue;
			if ( record.DirectHold( now ) ) HoldLinks( record, now );
			var recent = record.IsRecent( now, Settings.PropKillWindow );
			var fast = Settings.ProtectImpacts && now < record.FastUntil;
			var pass = (Settings.GhostHeld && record.IsHeld( now )) || (passThrough && (recent || fast));
			// A drop into a player must not turn the prop solid until the player is clear.
			if ( !pass && ((record.Ghost && Settings.GhostSpawns) || (record.TagAdded && Settings.GhostHeld)) )
			{
				if ( !checkedPlayers ) Bodies( scene );
				checkedPlayers = true;
				pass = Overlaps( record.Root.GetBounds() );
			}
			if ( !pass || !Settings.GhostSpawns ) record.Ghost = false;
			SuperuserPropProtectionProps.SetPass( record, pass );
		}
	}

	// ---- Saves

	/// <summary>Sandbox is about to capture the world for a save: real health and no tags of ours go into it.</summary>
	public void BeforeSave()
	{
		_saving = true;
		Props.ReleaseForSave();
	}

	/// <summary>The save was written (or, called from the next update, failed): every shield and pass-through back at once.</summary>
	public void AfterSave( Scene scene )
	{
		_saving = false;
		if ( Settings.GuardDamage ) Props.ShieldAll();
		_physicsAt = RealTime.Now;
		Props.StepPhysics( scene, Settings, _physicsAt );
		StepPassing( scene );
	}

	void Bodies( Scene scene )
	{
		_bodies.Clear();
		foreach ( var player in scene.GetAllComponents<Player>() )
		{
			if ( _bodies.Count >= MaximumPlayers ) break;
			_bodies.Add( player.GameObject.GetBounds() );
		}
	}

	bool Overlaps( BBox box )
	{
		foreach ( var body in _bodies )
		{
			if ( box.Mins.x <= body.Maxs.x && box.Maxs.x >= body.Mins.x && box.Mins.y <= body.Maxs.y && box.Maxs.y >= body.Mins.y
				&& box.Mins.z <= body.Maxs.z && box.Maxs.z >= body.Mins.z ) return true;
		}

		return false;
	}

	// ---- Helpers

	/// <summary>A chat line for the player, at most one every few seconds (refusals can repeat every frame).</summary>
	public void Notice( Connection player, string text )
	{
		var id = player.SteamId.ToString();
		if ( _noticedAt.ContainsKey( id ) && RealTime.Now - _noticedAt[id] < NoticeSeconds ) return;
		if ( _noticedAt.Count >= MaximumNoticed ) _noticedAt.Clear();
		_noticedAt[id] = RealTime.Now;
		Superuser.Notify( player, text );
	}

	public static Connection Online( string steamId )
	{
		foreach ( var connection in Connection.All )
			if ( connection.SteamId.ToString() == steamId ) return connection;
		return null;
	}
}
