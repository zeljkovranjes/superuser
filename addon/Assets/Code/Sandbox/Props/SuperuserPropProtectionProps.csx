/// <summary>
/// The host's record of every owned object (and of unowned props while they matter for prop kills): who owns it, the
/// damage shield, and the pass-through tag. Sandbox's props raise no damage event a hit could be cancelled in, so the
/// shield keeps a prop's health at 0, which Sandbox's props take as unbreakable (no damage, fire or explosion). Opened
/// (an allowed player aims at it or hits it) it holds its real health plus <see cref="Buffer"/>, so no single hit
/// breaks it: each frame an allowed player's damage is taken off the real health (breaking it at 0) and anyone else's
/// is put back. A shielded root carries <see cref="ShieldTag"/>, so a copy of one (a dupe) is known to hold fake health;
/// saves get the real health (<see cref="ReleaseForSave"/>).
/// </summary>
public sealed class SuperuserPropProtectionProps
{
	public const int MaximumProps = 8192;
	const int InspectionsPerFrame = 64;
	const int CleanupPerFrame = 12;
	/// <summary>Fewer moving bodies than this can't be what slows a server down.</summary>
	const int BusyBodies = 10;
	const int MaximumOpen = 256;
	const float OpenSeconds = 3f;

	/// <summary>An unowned record is forgotten once it hasn't mattered for prop kills this long.</summary>
	const float IdleSeconds = 60f;

	/// <summary>Health an open prop holds on top of its real health: above the inspector's Break (999999).</summary>
	const float Buffer = 1000000f;

	/// <summary>
	/// The only tag Sandbox's collision rules (ProjectSettings/Collision.config) set to ignore players and nothing else
	/// ("camera_entity" vs "player": Ignore), so a tagged prop passes through players and still hits the world and props.
	/// </summary>
	public const string PassTag = "camera_entity";

	/// <summary>On a shielded root (host only): its health is the shield's, so a copy's 0 means "shielded", not "unbreakable".</summary>
	public const string ShieldTag = "superuser_shield";

	Dictionary<Guid, SuperuserPropProtectionProp> _byId = new Dictionary<Guid, SuperuserPropProtectionProp>();
	List<SuperuserPropProtectionProp> _all = new List<SuperuserPropProtectionProp>();
	List<SuperuserPropProtectionProp> _open = new List<SuperuserPropProtectionProp>();
	int _cursor;

	// Keep the original record and owner, not just a GUID that a save could reuse.
	List<SuperuserPropProtectionProp> _pending = new List<SuperuserPropProtectionProp>();
	List<string> _pendingOwners = new List<string>();
	List<string> _removals = new List<string>();
	Dictionary<string, bool> _allowed = new Dictionary<string, bool>();
	Connection _caller;
	Connection _freezeTarget;
	string _category;
	string _source;
	string _description;
	int _changed;
	int[] _awakeBySlot;
	bool _relieving;

	Dictionary<string, int> _awake = new Dictionary<string, int>();
	List<SuperuserPropProtectionProp> _sample = new List<SuperuserPropProtectionProp>();
	List<SuperuserPropProtectionProp> _stopped = new List<SuperuserPropProtectionProp>();

	public bool Cleaning => _pending.Count > 0;
	public int RemovalVersion { get; private set; }

	public SuperuserPropProtectionActivity Activity { get; private set; } = new SuperuserPropProtectionActivity();
	public int Count => _all.Count;
	public bool IsFull => _all.Count >= MaximumProps;

	public SuperuserPropProtectionProp Get( GameObject root )
	{
		if ( root is null || !_byId.ContainsKey( root.Id ) ) return null;
		var record = _byId[root.Id];
		// Save loads can reuse a GUID before the periodic prune.
		return record.Root == root ? record : null;
	}

	/// <summary>The record of a root, made when there is room; null when full.</summary>
	public SuperuserPropProtectionProp Ensure( GameObject root )
	{
		var record = Get( root );
		if ( record is not null ) return record;
		if ( _byId.ContainsKey( root.Id ) ) Forget( _byId[root.Id].Slot );
		if ( IsFull ) return null;
		record = new SuperuserPropProtectionProp( root );
		record.Body = root.Components.Get<Prop>();
		record.Slot = _all.Count;
		_byId[root.Id] = record;
		_all.Add( record );
		return record;
	}

	/// <summary>A copy of the records of one owner's objects that still exist.</summary>
	public List<SuperuserPropProtectionProp> OwnedBy( string owner )
	{
		var owned = new List<SuperuserPropProtectionProp>();
		foreach ( var record in _all )
			if ( record.Owner == owner && Live( record ) ) owned.Add( record );
		return owned;
	}

	/// <summary>Every owner with an object still in the world.</summary>
	public void Owners( HashSet<string> into )
	{
		into.Clear();
		foreach ( var record in _all )
			if ( Live( record ) ) into.Add( record.Owner );
	}

	static bool Live( SuperuserPropProtectionProp record ) => record.IsOwned && record.Root.IsValid() && !record.Root.IsDestroyed;

	// Attribute each awake body to its tracked root's slot; the caller reads the slots and clears them. Returns all awake bodies.
	int CountAwake()
	{
		_awakeBySlot ??= new int[MaximumProps];
		var total = 0;
		foreach ( var body in Game.ActiveScene.PhysicsWorld.Bodies )
		{
			if ( !body.Enabled || !body.MotionEnabled || body.Sleeping ) continue;
			var go = body.GameObject;
			if ( !go.IsValid() || go.IsDestroyed ) continue;
			total++;
			var record = Get( go.Root );
			if ( record is not null ) _awakeBySlot[record.Slot]++;
		}
		return total;
	}

	/// <summary>
	/// Queue the props behind sustained physics lag, busiest first. Only when one player owns more than half of everything
	/// that is moving. Returns how many.
	/// </summary>
	public int QueueBusiest( string relief, int limit )
	{
		if ( Cleaning || _all.Count == 0 ) return 0;
		var total = CountAwake();
		var loads = new Dictionary<string, int>();
		var busy = new List<SuperuserPropProtectionProp>();
		var source = "";
		foreach ( var record in _all )
		{
			record.Load = _awakeBySlot[record.Slot];
			_awakeBySlot[record.Slot] = 0;
			if ( record.Load == 0 || !Live( record ) || !Standalone( record.Root ) ) continue;
			var id = record.Owner;
			loads[id] = (loads.ContainsKey( id ) ? loads[id] : 0) + record.Load;
			if ( source == "" || loads[id] > loads[source] ) source = id;
			busy.Add( record );
		}
		if ( source == "" || loads[source] < BusyBodies || loads[source] * 2 <= total ) return 0;

		var freeze = relief == SBPropPolicy.ReliefFreeze;
		busy.Sort( ( a, b ) => b.Load.CompareTo( a.Load ) );
		foreach ( var record in busy )
		{
			if ( _pending.Count == limit ) break;
			if ( record.Owner != source || !(freeze ? Freezable( record ) : Removable( record )) ) continue;
			_pending.Add( record );
			_pendingOwners.Add( source );
		}
		if ( !Cleaning ) return 0;
		_caller = null;
		_freezeTarget = null;
		_category = freeze ? "freeze" : "owner";
		_source = source;
		_description = "server lag, " + source;
		_relieving = true;
		_changed = 0;
		return _pending.Count;
	}

	// Checked again when its turn comes: by then the owner may have picked it up, or it may have come to rest.
	static bool Removable( SuperuserPropProtectionProp record )
	{
		if ( !record.SpawnCounted || record.IsHeld( RealTime.Now ) || !Matches( record, "props", "" ) ) return false;
		var all = FindMode.EnabledInSelfAndDescendants;
		foreach ( var body in record.Root.Components.GetAll<Rigidbody>( all ) ) if ( body.MotionEnabled && !body.Sleeping ) return true;
		var physics = record.Root.Components.Get<ModelPhysics>( all );
		return physics is not null && physics.MotionEnabled;
	}

	/// <summary>Attribute each awake body to its tracked root. Sample each root's path once, even on multi-body models.</summary>
	public void CountFootprints( Dictionary<string, SuperuserPropProtectionFootprint> owners )
	{
		owners.Clear();
		if ( _all.Count == 0 ) return;
		CountAwake();
		foreach ( var record in _all )
		{
			var awake = _awakeBySlot[record.Slot];
			_awakeBySlot[record.Slot] = 0;
			if ( !Live( record ) || !Standalone( record.Root ) ) continue;
			var path = ModelPath( record );
			var prop = path != "" && record.Root.Components.Get<BaseNpc>() is null;
			var id = record.Owner;
			if ( !owners.ContainsKey( id ) ) owners[id] = new SuperuserPropProtectionFootprint();
			owners[id].Add( prop ? path : EntityKey( record.Root ), prop, awake );
		}
	}

	// Inspector labels only: never pass an entity class or a prefab to model cleanup.
	static string EntityKey( GameObject root )
	{
		var prefab = root.PrefabInstanceSource;
		if ( !string.IsNullOrEmpty( prefab ) ) return prefab;
		foreach ( var part in root.Components.GetAll<Component>( FindMode.EverythingInSelf ) )
		{
			if ( part is Ownable || part is SuperuserPropProtectionHook || part is Rigidbody || part is ModelRenderer || part is Collider ) continue;
			return part.ToString();
		}
		return "GameObject";
	}

	// The model of the prop itself. Never use a child renderer, a display name, or block-list wildcard matching for cleanup.
	static string ModelPath( SuperuserPropProtectionProp record )
	{
		var model = record.Body.IsValid() ? record.Body.Model : null;
		if ( model is null || string.IsNullOrWhiteSpace( model.ResourcePath ) ) return "";
		return SuperuserPropProtectionBlocklist.Path( model.ResourcePath );
	}

	public int CountOwnedBy( string owner )
	{
		var count = 0;
		foreach ( var record in _all )
			if ( record.Owner == owner && Live( record ) ) count++;
		return count;
	}

	/// <summary>Snapshot a command's targets while its audit is open. Never add later spawns to a running cleanup.</summary>
	public int QueueCleanup( Connection caller, string category, string source, string description )
	{
		if ( Cleaning ) return 0;
		var freeze = category == "freeze";
		var single = category == "owner" || category == "departed" || freeze;
		if ( freeze && (caller is null || !SBOwnershipGate.Has( caller, SBPropContract.Owner )) ) return 0;
		if ( single && !MayClean( caller, source, false ) ) return 0;
		if ( !single && (caller is null || (category != "props" && category != "model" && category != "npc" && category != "npcs")) ) return 0;
		if ( (single || category == "model" || category == "npc") != !string.IsNullOrEmpty( source ) ) return 0;

		_allowed.Clear();
		foreach ( var record in _all )
		{
			if ( single && record.Owner != source ) continue;
			if ( !Live( record ) || !Standalone( record.Root ) ) continue;
			if ( freeze && !Freezable( record ) ) continue;
			if ( !single )
			{
				if ( !Matches( record, category, source ) ) continue;
				var id = record.Owner;
				if ( !_allowed.ContainsKey( id ) )
				{
					_allowed[id] = MayClean( caller, id, true );
					if ( _allowed[id] ) Superuser.Target( id );
				}
				if ( !_allowed[id] ) continue;
			}
			_pending.Add( record );
			_pendingOwners.Add( record.Owner );
		}

		if ( !Cleaning ) return 0;
		_caller = caller;
		// An explicit offline Steam ID is valid, but don't carry a freeze into another session.
		_freezeTarget = freeze ? SuperuserPropProtectionState.Online( source ) : null;
		_category = category;
		_source = source;
		_description = description;
		_changed = 0;
		return _pending.Count;
	}

	public static bool MayClean( Connection caller, string owner, bool voluntary )
	{
		if ( caller is null ) return true;
		if ( voluntary && owner == caller.SteamId.ToString() ) return true;
		return !Superuser.IsHidden( owner, caller ) && SBOwnershipGate.MayClean( caller, owner );
	}

	static bool Matches( SuperuserPropProtectionProp record, string category, string source )
	{
		var npc = record.Root.Components.Get<BaseNpc>();
		if ( category == "props" ) return npc is null && record.Body.IsValid() && !IsWeapon( record.Root );
		if ( category == "model" ) return npc is null && ModelPath( record ) == source;
		if ( npc is null || !npc.Active ) return false;
		var prefab = npc.GameObject.PrefabInstanceSource;
		return category == "npcs" || source == (string.IsNullOrEmpty( prefab ) ? npc.ToString() : prefab);
	}

	// A tool can create an owned child of a map fixture, vehicle, or player. Never adopt the world or a carrier.
	public static bool Trackable( GameObject root )
	{
		if ( !root.IsValid() || root.IsDestroyed || !Standalone( root ) || root.Tags.Has( "world" ) ) return false;
		if ( (root.Flags & (GameObjectFlags.Hidden | GameObjectFlags.DontDestroyOnLoad)) != (GameObjectFlags)0 ) return false;
		var self = FindMode.EverythingInSelf;
		return root.Components.Get<MapInstance>( self ) is null && root.Components.Get<MapObjectComponent>( self ) is null
			&& root.Components.Get<Player>( self ) is null && root.Components.Get<PlayerData>( self ) is null;
	}

	public static bool PhysicalProp( GameObject root )
	{
		if ( !Trackable( root ) || root.Tags.Has( "npc" ) || root.Tags.Has( "constraint" ) ) return false;
		var all = FindMode.EverythingInSelfAndDescendants;
		if ( root.Components.Get<DrivenProp>( all ) is not null || root.Components.Get<FourWheelVehicle>( all ) is not null
			|| root.Components.Get<BaseNpc>( all ) is not null || root.Components.Get<BaseCombatWeapon>( all ) is not null
			|| root.Components.Get<Player>( all ) is not null ) return false;
		if ( root.Components.Get<Prop>( all ) is not null || root.Components.Get<BuilderProp>( all ) is not null ) return true;
		// WireBuilder.CreateBody uses a renderer and box collider instead of a Sandbox Prop.
		return root.Tags.Has( "wire" ) && root.Tags.Has( "removable" ) && root.Components.Get<Rigidbody>( true ) is not null
			&& root.Components.Get<BoxCollider>( true ) is not null && root.Components.Get<ModelRenderer>( all ) is not null;
	}

	/// <summary>Sample the actual physics world, not root count: one ragdoll can occupy many solver bodies.</summary>
	public void StepPhysics( Scene scene, SBPropPolicy settings, float now )
	{
		for ( var i = _stopped.Count - 1; i >= 0; i-- )
		{
			var record = _stopped[i];
			if ( record.Slot < 0 || !Live( record ) || record.Stopped is null ) _stopped.RemoveAt( i );
			else if ( record.StoppedForSpeed ? settings.MaxSpeed == 0f : settings.AwakeLimit == 0 )
			{
				Resume( record );
				_stopped.RemoveAt( i );
			}
		}

		var pass = settings.ProtectImpacts && settings.PropKillMode == SBPropPolicy.PropKillPassThrough;
		if ( _all.Count == 0 || (!pass && settings.MaxSpeed == 0f && settings.AwakeLimit == 0) ) return;
		_awake.Clear();
		_sample.Clear();
		// Match Sandbox's physgun correction limits, converted from degrees/sec to physics radians/sec.
		var angularLimit = MathF.Max( Physgun.MaxAngularSpeed, Physgun.MaxAngularDamping ) * (MathF.PI / 180f);
		foreach ( var body in scene.PhysicsWorld.Bodies )
		{
			if ( !body.IsValid() || !body.Enabled || !body.MotionEnabled || body.Sleeping ) continue;
			var go = body.GameObject;
			if ( !go.IsValid() || go.IsDestroyed ) continue;
			var root = go.Root;
			var record = Get( root );
			if ( record is null || record.Awake < 0 || !record.IsOwned || !record.Created ) continue;
			if ( record.Awake == 0 )
			{
				_sample.Add( record );
				if ( root.Tags.Has( "physgun_unfreezable" ) || !PhysicalProp( root ) )
				{
					record.Awake = -1;
					continue;
				}
			}
			record.Awake++;
			if ( !pass && settings.MaxSpeed == 0f ) continue;
			var velocity = body.Velocity;
			if ( pass )
			{
				var rigid = body.Component as Rigidbody;
				if ( rigid is not null && rigid.EnableImpactDamage && velocity.LengthSquared > rigid.MinImpactDamageSpeed * rigid.MinImpactDamageSpeed )
					record.FastUntil = now + 0.4f;
			}
			if ( settings.MaxSpeed == 0f ) continue;
			var spin = body.AngularVelocity;
			if ( !body.Position.IsFinite || !body.Rotation.IsFinite || !float.IsFinite( body.Mass )
				|| !float.IsFinite( velocity.LengthSquared ) || !float.IsFinite( spin.LengthSquared ) )
			{
				body.Velocity = Vector3.Zero;
				body.AngularVelocity = Vector3.Zero;
				record.InvalidBody = true;
				continue;
			}

			if ( velocity.LengthSquared > settings.MaxSpeed * settings.MaxSpeed ) body.Velocity = SuperuserPropSafety.Limited( velocity, settings.MaxSpeed );
			if ( angularLimit > 0f && spin.LengthSquared > angularLimit * angularLimit ) body.AngularVelocity = SuperuserPropSafety.Limited( spin, angularLimit );
		}

		// Disabling a body can change the collection we just walked. Stop only excess roots, never their joint partners.
		foreach ( var record in _sample )
		{
			var count = record.Awake;
			record.Awake = 0;
			if ( count <= 0 ) continue;
			if ( record.InvalidBody )
			{
				record.InvalidBody = false;
				Stop( record, true );
				continue;
			}
			if ( settings.AwakeLimit == 0 || record.IsHeld( now ) ) continue;
			var id = record.Owner;
			var used = _awake.ContainsKey( id ) ? _awake[id] : 0;
			if ( count > settings.AwakeLimit - used ) Stop( record, false );
			else _awake[id] = used + count;
		}
	}

	void Stop( SuperuserPropProtectionProp record, bool invalid )
	{
		if ( !Safe( record, false ) ) return;
		foreach ( var body in record.Root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
		{
			if ( !body.MotionEnabled || body.GameObject.Tags.Has( "physgun_unfreezable" ) ) continue;
			if ( record.Stopped is null )
			{
				record.Stopped = new List<Rigidbody>();
				_stopped.Add( record );
			}
			if ( !record.Stopped.Contains( body ) ) record.Stopped.Add( body );
			record.StoppedForSpeed = invalid;
			body.MotionEnabled = false;
			if ( record.Root.Network.Active ) body.Network.Refresh( body );
		}
	}

	// Sandbox lets a physgun take over a frozen body. Forget that body before a subsequent manual freeze.
	public static void PickedUp( SuperuserPropProtectionProp record )
	{
		if ( record.Stopped is null ) return;
		for ( var i = record.Stopped.Count - 1; i >= 0; i-- )
		{
			var body = record.Stopped[i];
			if ( !body.IsValid() || body.MotionEnabled ) record.Stopped.RemoveAt( i );
		}
	}

	// Never thaw an authored freeze, a different root or a body that a player already unfroze.
	static void Resume( SuperuserPropProtectionProp record )
	{
		if ( record.Stopped is null ) return;
		foreach ( var body in record.Stopped )
		{
			if ( !body.IsValid() || body.MotionEnabled || body.GameObject.Root.Id != record.Id ) continue;
			body.MotionEnabled = true;
			if ( record.Root.Network.Active ) body.Network.Refresh( body );
		}
		record.Stopped = null;
	}

	// A discovered Ownable alone isn't proof of a player spawn. Never follow joints to other objects.
	static bool Freezable( SuperuserPropProtectionProp record )
	{
		if ( !record.SpawnCounted || !record.Body.IsValid() || !record.Body.Active || record.Body.IsStatic || record.IsHeld( RealTime.Now ) ) return false;
		var root = record.Root;
		if ( root.Tags.Has( "npc" ) || root.Tags.Has( "physgun_unfreezable" ) || !Matches( record, "props", "" ) ) return false;
		var body = root.Components.Get<Rigidbody>();
		var physics = root.Components.Get<ModelPhysics>();
		return (body is not null && body.MotionEnabled) || (physics is not null && physics.MotionEnabled);
	}

	// As in Sandbox's physgun: change motion on the host and replicate the component, not just its current velocity.
	static bool Freeze( SuperuserPropProtectionProp record )
	{
		if ( !Freezable( record ) ) return false;
		var root = record.Root;
		var all = FindMode.EverythingInSelfAndDescendants;
		if ( root.Components.Get<DrivenProp>( all ) is not null || root.Components.Get<FourWheelVehicle>( all ) is not null
			|| root.Components.Get<BaseNpc>( all ) is not null || root.Components.Get<BaseCombatWeapon>( all ) is not null ) return false;
		var body = root.Components.Get<Rigidbody>();
		if ( body is not null && body.MotionEnabled )
		{
			body.MotionEnabled = false;
			if ( root.Network.Active ) root.Network.Refresh( body );
		}
		var physics = root.Components.Get<ModelPhysics>();
		if ( physics is not null && physics.MotionEnabled )
		{
			physics.MotionEnabled = false;
			if ( root.Network.Active ) root.Network.Refresh( physics );
		}
		return true;
	}

	// A seated player or another tracked object may have become a child since the command. With occupied, players in it
	// (who get out first) and what they carry don't count.
	bool Safe( SuperuserPropProtectionProp record, bool occupied )
	{
		var root = record.Root;
		if ( (root.Flags & (GameObjectFlags.Hidden | GameObjectFlags.DontDestroyOnLoad)) != (GameObjectFlags)0 ) return false;
		var seated = root.Components.Get<Player>( FindMode.EverythingInSelfAndDescendants ) is not null;
		if ( (seated && !occupied) || root.Components.Get<PlayerData>( FindMode.EverythingInSelfAndDescendants ) is not null
			|| root.Components.Get<MapInstance>( FindMode.EverythingInSelfAndDescendants ) is not null ) return false;
		foreach ( var go in root.GetAllObjects( false ) )
		{
			if ( seated && go.Components.GetInAncestorsOrSelf<Player>( true ) is not null ) continue;
			if ( go.Id != record.Id && _byId.ContainsKey( go.Id ) ) return false;
			// While its owner is away, or it is lent, the first claim on it is the host's or the borrower's
			var ownable = SuperuserPropProtectionLoans.Own( go );
			var current = ownable is null ? null : ownable.Owner;
			if ( current is not null && current.SteamId.ToString() != record.Owner ) return false;
		}
		return true;
	}

	/// <summary>Removes everything this player owns, after the cleanup that is running now if there is one.</summary>
	public void RemoveSoon( string owner )
	{
		if ( CountOwnedBy( owner ) > 0 && !_removals.Contains( owner ) ) _removals.Add( owner );
	}

	public void StepCleanup( SuperuserPropProtectionState state )
	{
		if ( !SuperuserHost.IsHostMachine() ) return;
		if ( !Cleaning && _removals.Count > 0 )
		{
			var owner = _removals[0];
			_removals.RemoveAt( 0 );
			QueueCleanup( null, "owner", owner, $"player {owner} was kicked or banned" );
		}
		if ( !Cleaning ) return;
		// New settings start with a fresh reading, so this also stops when the guard is changed or switched off
		if ( _relieving && !state.Settings.Lagging )
		{
			FinishCleanup( true );
			return;
		}
		var departed = _category == "departed";
		var freeze = _category == "freeze";
		var single = departed || _category == "owner" || freeze;
		if ( departed && (state.Settings.AfterLeave != SBPropPolicy.AfterLeaveRemove
			|| !state.Departures.Due( _source, SuperuserPropProtectionState.Now(), state.Settings.CleanupSeconds )) )
		{
			FinishCleanup( true );
			return;
		}
		if ( _caller is not null && (Connection.Find( _caller.Id ) is null || !SBOwnershipGate.Has( _caller, SBPropContract.Clean )
			|| (_freezeTarget is not null && Connection.Find( _freezeTarget.Id ) is null)
			|| ((!single || freeze) && !SBOwnershipGate.Has( _caller, SBPropContract.Owner ))
			|| (single && !MayClean( _caller, _source, false ))) )
		{
			FinishCleanup( true );
			return;
		}

		_allowed.Clear();
		var removed = 0;
		// Only for owners who are gone: nobody is put out of a car because staff clean up by hand or the server lags
		var host = _caller is null && !_relieving ? SuperuserHost.Find( Game.ActiveScene ) : null;
		var eject = host is not null && host.State is not null && host.State.Settings.Registry.Value( SuperuserCoreSettings.RemoveOccupied ) == "true";
		for ( var i = 0; i < CleanupPerFrame && Cleaning; i++ )
		{
			var index = _pending.Count - 1;
			var record = _pending[index];
			var owner = _pendingOwners[index];
			_pending.RemoveAt( index );
			_pendingOwners.RemoveAt( index );
			if ( record.Slot < 0 || record.Owner != owner || !Live( record ) || !Standalone( record.Root ) ) continue;
			if ( !single )
			{
				if ( !_allowed.ContainsKey( owner ) ) _allowed[owner] = MayClean( _caller, owner, true );
				if ( !_allowed[owner] || !Matches( record, _category, _source ) ) continue;
			}
			if ( !Safe( record, eject ) || _relieving && !freeze && !Removable( record ) ) continue;
			if ( eject && !SBGameProps.Vacant( record.Root, null, true ) ) continue;
			if ( freeze )
			{
				if ( Freeze( record ) ) _changed++;
				continue;
			}
			record.Root.Destroy();
			if ( !record.Root.IsDestroyed ) continue;
			Forget( record.Slot );
			removed++;
		}

		if ( removed > 0 )
		{
			_changed += removed;
			Activity.Removed( SuperuserPropProtectionState.Now(), removed );
		}
		if ( Cleaning ) return;
		if ( departed )
		{
			// Something that couldn't go now (somebody sits in it) gets another grace period
			if ( CountOwnedBy( _source ) > 0 ) state.Departures.Left( _source, SuperuserPropProtectionState.Now() );
			else state.Departures.Returned( _source );
		}
		FinishCleanup( false );
	}

	public void FinishCleanup( bool cancelled )
	{
		if ( _description is null ) return;
		var freeze = _category == "freeze";
		var action = freeze ? "Freeze" : "Cleanup";
		var result = freeze ? $"froze {_changed} props" : $"removed {_changed} objects";
		var text = action + (cancelled ? " stopped" : " complete") + $" ({_description}): {result}.";
		Log.Info( "Superuser: " + text );
		if ( _caller is not null && Connection.Find( _caller.Id ) is not null ) Superuser.Notify( _caller, text );
		if ( _relieving && _changed > 0 ) TellRelieved( freeze );
		_relieving = false;
		_pending.Clear();
		_pendingOwners.Clear();
		_caller = null;
		_freezeTarget = null;
		_description = null;
		if ( _changed == 0 ) return;
		if ( freeze ) FootprintsChanged();
		else CleanupComplete();
	}

	// The owner always hears what happened to their props; so do staff who may see prop owners.
	void TellRelieved( bool freeze )
	{
		var owner = SuperuserPropProtectionState.Online( _source );
		var what = (freeze ? "froze " : "removed ") + _changed + (_changed == 1 ? " moving prop" : " moving props");
		if ( owner is not null ) Superuser.Notify( owner, "The server was lagging, so it " + what + " of yours." );
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is not null && host.State is not null )
			host.State.TellHoldersAbout( host, SBPropContract.Owner, _source, $"Server lag: {what} of {(owner is null ? _source : owner.DisplayName)}." );
	}

	// During a long cleanup keep the shared one-second sampling interval, then refresh all open pages once.
	public void CleanupComplete()
	{
		FootprintsChanged();
		Superuser.MenuChanged( "propprotection.events" );
	}

	void FootprintsChanged()
	{
		RemovalVersion++;
		Superuser.MenuChanged( "propprotection.owners" );
		Superuser.MenuChanged( "propprotection.models" );
	}

	/// <summary>Whether an object stands on its own in the world, not parented into anything (a picked-up weapon sits in its carrier's inventory).</summary>
	public static bool Standalone( GameObject root ) => root.Root.Id == root.Id;

	/// <summary>Dropped weapons are never owned through the Ownable scan: Sandbox names the dropper, but whoever picks one up carries it. Weapons spawned or pasted into the world are owned as usual.</summary>
	public static bool IsWeapon( GameObject root ) => root.Components.Get<BaseCombatWeapon>() is not null;

	/// <summary>Takes an owner's name off their objects (their shields too), so anyone may touch them; how many there were.</summary>
	public int Disown( string owner )
	{
		var count = 0;
		foreach ( var record in _all )
		{
			if ( record.Owner != owner ) continue;
			Unshield( record );
			Resume( record );
			record.Owner = "";
			record.OwnerName = "";
			if ( !record.Root.IsValid() ) continue;
			SuperuserPropProtectionHook.Claim( record.Root, "" );
			count++;
		}

		return count;
	}

	/// <summary>Forgets records whose object is gone, and unowned ones that stopped mattering for prop kills.</summary>
	public void Prune()
	{
		var now = RealTime.Now;
		for ( var i = _all.Count - 1; i >= 0; i-- )
		{
			var record = _all[i];
			var idle = !record.IsOwned && !record.TagAdded && !record.Ghost && !record.IsRecent( now, IdleSeconds ) && now - record.TrackedAt > IdleSeconds;
			if ( idle || !record.Root.IsValid() || record.Root.IsDestroyed ) Forget( i );
		}
	}

	public void ForgetDestroyed( GameObject root )
	{
		var record = Get( root );
		if ( record is not null && record.Root.IsDestroyed ) Forget( record.Slot );
	}

	void Forget( int index )
	{
		var record = _all[index];
		_byId.Remove( record.Id );
		Close( record );
		// No ordering contract: move the tail rather than shifting thousands of records for each removal.
		var last = _all.Count - 1;
		_all[index] = _all[last];
		_all[index].Slot = index;
		_all.RemoveAt( last );
		record.Slot = -1;
		if ( _cursor >= _all.Count ) _cursor = 0;
	}

	/// <summary>Gives every shield back its health and takes off our tags (the module stopping).</summary>
	public void ReleaseAll()
	{
		_removals.Clear();
		foreach ( var record in _all )
		{
			Unshield( record );
			Resume( record );
			record.FastUntil = -1f;
			record.Ghost = false;
			record.Held = false;
			record.GrabSeenAt = -1000f;
			record.LinkedAt = -1000f;
			record.CheckedLinksAt = -1000f;
			record.DroppedAt = -1000f;
			SetPass( record, false );
		}

		_open.Clear();
		_stopped.Clear();
		_sample.Clear();
		_awake.Clear();
	}

	/// <summary>Real health and no tags of ours on anything, for a save to capture; <see cref="ShieldAll"/> and the pass-through step put them back.</summary>
	public void ReleaseForSave()
	{
		foreach ( var record in _all )
		{
			Unshield( record );
			Resume( record );
			SetPass( record, false );
		}
		_stopped.Clear();

		_open.Clear();
	}

	/// <summary>Shields every owned prop at once (the module starting, or a save captured): no gap a griefer could use.</summary>
	public void ShieldAll()
	{
		foreach ( var record in _all ) Shield( record );
	}

	// ---- Shield

	/// <summary>
	/// Shields an owned prop (once), keeping its real health. A copy of a shielded prop (a dupe, marked by
	/// <see cref="ShieldTag"/>) gets its real health back: above the buffer it was open, at 0 closed (its model's health).
	/// A prop at 0 without the mark is unbreakable (the Unbreakable tool, its model) and isn't shielded.
	/// </summary>
	public void Shield( SuperuserPropProtectionProp record )
	{
		var root = record.Root;
		if ( record.Shielded || !record.IsOwned || !root.IsValid() ) return;
		if ( !record.Body.IsValid() ) record.Body = root.Components.Get<Prop>();
		var body = record.Body;
		if ( !body.IsValid() ) return;
		var marked = root.Tags.Has( ShieldTag );
		var health = body.Health;
		if ( health > Buffer ) health -= Buffer;
		else if ( health <= 0f && marked ) health = ModelHealth( body );
		if ( health <= 0f )
		{
			if ( marked ) root.Tags.Remove( ShieldTag );
			return;
		}

		record.RealHealth = health;
		record.Shielded = true;
		record.IsOpen = false;
		if ( !body.IsOnFire )
		{
			record.Burning = false;
			record.FireAllowed = false;
		}

		body.Health = 0f;
		if ( !marked ) root.Tags.Add( ShieldTag );
	}

	public void Unshield( SuperuserPropProtectionProp record )
	{
		if ( !record.Shielded ) return;
		record.Shielded = false;
		Close( record );
		var body = record.Body;
		if ( body.IsValid() ) body.Health = record.RealHealth;
		if ( record.Root.IsValid() ) record.Root.Tags.Remove( ShieldTag );
	}

	public void UnshieldAll()
	{
		foreach ( var record in _all ) Unshield( record );
		_open.Clear();
	}

	/// <summary>One frame of the shield: every open prop, and the next few closed ones in turn.</summary>
	public void StepShields( SuperuserPropProtectionState state )
	{
		for ( var i = _open.Count - 1; i >= 0; i-- ) FollowOpen( state, _open[i] );
		var count = Math.Min( InspectionsPerFrame, _all.Count );
		for ( var i = 0; i < count; i++ )
		{
			if ( _cursor >= _all.Count ) _cursor = 0;
			var record = _all[_cursor];
			_cursor++;
			if ( record.Shielded && !record.Body.IsValid() ) Unshield( record );
			if ( !record.Shielded ) Shield( record );
			else if ( !record.IsOpen ) InspectClosed( state, record );
		}
	}

	// A closed shield can't break or explode, so nothing reads its attacker until it opens. It notices: health written
	// from outside (the Unbreakable tool's "make breakable"), which becomes its real health; a fire (only the inspector's
	// Ignite lights a closed prop), which burns it
	// down; and the attacker of a hit (Sandbox sets it even when the prop takes no damage): an allowed one opens it
	// (that hit itself is lost: StepAims opens it before an aimed shot, not before splash or a throw)
	void InspectClosed( SuperuserPropProtectionState state, SuperuserPropProtectionProp record )
	{
		var body = record.Body;
		if ( !body.IsValid() ) return;
		Adopt( record );
		if ( body.IsOnFire && record.Burning && record.FireAllowed )
		{
			// an allowed fire closed by a re-shield (a save, a module toggle) keeps burning it down
			Open( record );
			return;
		}

		if ( body.IsOnFire && !record.Burning )
		{
			Open( record );
			if ( record.IsOpen ) Ignited( state, record, true, null );
			return;
		}

		var attacker = body.LastAttacker;
		if ( attacker is null ) return;
		body.LastAttacker = null;
		if ( state.MayDamage( attacker, record ) ) Open( record );
	}

	/// <summary>Every closed shield takes health written from outside as its real health now: called right after every tool action, so a prop a tool makes breakable is never open to anyone's shots.</summary>
	public void AdoptHealth()
	{
		foreach ( var record in _all )
		{
			if ( record.Shielded && !record.IsOpen ) Adopt( record );
			else if ( !record.Shielded && record.IsOwned ) Shield( record );
		}
	}

	static void Adopt( SuperuserPropProtectionProp record )
	{
		var body = record.Body;
		if ( !body.IsValid() || body.Health <= 0f ) return;
		record.RealHealth = body.Health > Buffer ? body.Health - Buffer : body.Health;
		body.Health = 0f;
	}

	/// <summary>Opens a shielded prop for a few seconds (longer while it is opened again): see the class summary.</summary>
	public void Open( SuperuserPropProtectionProp record )
	{
		var body = record.Body;
		if ( !record.Shielded || !body.IsValid() ) return;
		record.OpenUntil = RealTime.Now + OpenSeconds;
		if ( record.IsOpen || _open.Count >= MaximumOpen ) return;
		body.LastAttacker = null;
		body.Health = record.RealHealth + Buffer;
		record.LastHealth = body.Health;
		if ( !record.FireAllowed ) record.Burning = body.IsOnFire;
		record.IsOpen = true;
		_open.Add( record );
	}

	// While open, read once a frame (the attacker is cleared, so it names this frame's last hit; a kill gets it back in
	// Break): a fire, the Unbreakable tool, or a hit. An allowed hit (or a fire one lit) comes off the real health,
	// anyone else's is put back
	void FollowOpen( SuperuserPropProtectionState state, SuperuserPropProtectionProp record )
	{
		var body = record.Body;
		if ( !body.IsValid() || !record.Shielded )
		{
			Close( record );
			return;
		}

		var attacker = body.LastAttacker;
		body.LastAttacker = null;
		var health = body.Health;
		if ( body.IsOnFire && !record.Burning ) Ignited( state, record, attacker is null || state.MayDamage( attacker, record ), attacker );
		else if ( health <= 0f )
		{
			MadeUnbreakable( record );
			return;
		}
		else if ( health != record.LastHealth && health == ModelHealth( body ) )
		{
			record.RealHealth = health;
			body.Health = health + Buffer;
		}
		else if ( health < record.LastHealth && Hurt( state, record, attacker ) ) return;

		record.LastHealth = body.Health;
		if ( RealTime.Now < record.OpenUntil ) return;
		body.Health = 0f;
		Close( record );
	}

	// The frame's drop in health: an allowed attacker's (or an allowed fire's) comes off the real health and keeps it
	// open, breaking it at 0 (true: it's gone); anyone else's is put back
	bool Hurt( SuperuserPropProtectionState state, SuperuserPropProtectionProp record, GameObject attacker )
	{
		var body = record.Body;
		var allowed = attacker is null ? record.FireAllowed : state.MayDamage( attacker, record );
		if ( !allowed )
		{
			body.Health = record.LastHealth;
			return false;
		}

		record.RealHealth -= record.LastHealth - body.Health;
		record.OpenUntil = RealTime.Now + OpenSeconds;
		if ( record.RealHealth > 0f ) return false;
		var killer = attacker;
		if ( killer is null && record.IgniterId != "" ) killer = state.PlayerObject( record.IgniterId );
		Break( state, record, killer );
		return true;
	}

	// Sandbox set it on fire (its health becomes its model's, about): lit by someone allowed it burns down as usual,
	// credited to them (or the owner, for the inspector's Ignite; by Steam ID, as they may die or leave before it
	// breaks); lit by anyone else it burns harmlessly
	static void Ignited( SuperuserPropProtectionState state, SuperuserPropProtectionProp record, bool allowed, GameObject attacker )
	{
		var body = record.Body;
		record.Burning = true;
		record.FireAllowed = allowed;
		if ( allowed ) record.IgniterId = attacker is not null ? state.PlayerId( attacker ) : record.Owner;
		if ( allowed && body.Health > 0f && body.Health < Buffer ) record.RealHealth = body.Health;
		body.Health = record.RealHealth + Buffer;
	}

	// Its health went to 0 while open: the Unbreakable tool (damage can't get through the buffer). It stays that way,
	// unshielded, until something gives it health again
	void MadeUnbreakable( SuperuserPropProtectionProp record )
	{
		Close( record );
		record.Shielded = false;
		record.Burning = false;
		if ( record.Root.IsValid() ) record.Root.Tags.Remove( ShieldTag );
	}

	// An allowed player's damage used up the real health: it breaks as it would have (gibs, and an explosion credited
	// to them: Sandbox's explosion takes its attacker from LastAttacker). A fire's igniter who died or left has no
	// object to credit: the state refuses the explosion's damage to other players while PvP is off, as Sandbox would
	void Break( SuperuserPropProtectionState state, SuperuserPropProtectionProp record, GameObject attacker )
	{
		var body = record.Body;
		Close( record );
		record.Shielded = false;
		body.Health = 0f;
		body.LastAttacker = attacker;
		var damage = new DamageInfo();
		damage.Attacker = attacker;
		var absent = attacker is null && record.IgniterId != "";
		if ( !absent )
		{
			body.Kill( damage );
			return;
		}

		state.Breaking( record.Id, record.IgniterId );
		try
		{
			body.Kill( damage );
		}
		finally
		{
			state.Breaking( Guid.Empty, "" );
		}
	}

	// Off the open list (found by id: script objects can't be compared)
	void Close( SuperuserPropProtectionProp record )
	{
		if ( !record.IsOpen ) return;
		record.IsOpen = false;
		for ( var i = _open.Count - 1; i >= 0; i-- )
		{
			if ( _open[i].Id != record.Id ) continue;
			_open.RemoveAt( i );
			return;
		}
	}

	static float ModelHealth( Prop body )
	{
		var model = body.Model;
		return model is null ? 0f : model.Data.Health;
	}

	// ---- Passing through players

	/// <summary>Adds or takes away the pass-through tag; only a tag we added is ever taken away.</summary>
	public static void SetPass( SuperuserPropProtectionProp record, bool pass )
	{
		var root = record.Root;
		if ( !root.IsValid() ) return;
		if ( pass && !record.TagAdded && !root.Tags.Has( PassTag ) )
		{
			root.Tags.Add( PassTag );
			record.TagAdded = true;
		}
		else if ( !pass && record.TagAdded )
		{
			root.Tags.Remove( PassTag );
			record.TagAdded = false;
		}
		else return;

		if ( root.Network.Active ) root.Network.Refresh();
	}

	/// <summary>Records that need their pass-through looked at (ghosts, held and recently dropped props).</summary>
	public void Passing( List<SuperuserPropProtectionProp> into, float window )
	{
		into.Clear();
		var now = RealTime.Now;
		foreach ( var record in _all )
			if ( record.TagAdded || record.Ghost || now < record.FastUntil || record.IsRecent( now, window ) ) into.Add( record );
	}
}
