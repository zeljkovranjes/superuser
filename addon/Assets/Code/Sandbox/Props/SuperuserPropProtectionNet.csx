/// <summary>
/// Prop protection's networked object, spawned by the module on the host. On the host it holds the state and hears
/// Sandbox's spawn, tool, drive, damage, cleanup and save events; on every machine it hooks props (see
/// <see cref="SuperuserPropProtectionHook"/>). While tools are protected the host keeps Sandbox's own ownership check on, which
/// covers what asks no addon: the C menu, the inspector and pips (see <see cref="SuperuserPropProtectionLoans"/>).
/// A component, so it survives scripts republishing.
/// </summary>
public sealed class SuperuserPropProtectionNet : Component, Global.ISpawnEvents, IToolActionEvents, Component.IDamageable.IEvents, Global.ISaveEvents, Global.IControlEvents, ICleanupEvents
{
	public const int GuardPhysgun = 1;
	public const int GuardToolgun = 2;
	public const int GuardCarry = 4;

	/// <summary>"actor&gt;owner" pairs who may bypass protection independently of buddy access.</summary>
	[Sync( SyncFlags.FromHost )] public string Allowed { get; set; } = "";

	/// <summary>Effective grants only: ",owner&gt;buddy:mask". A policy change replaces this single snapshot.</summary>
	[Sync( SyncFlags.FromHost )] public string Buddies { get; set; } = "";

	/// <summary>Action masks that can only narrow the host's buddy and rank grants.</summary>
	[Sync( SyncFlags.FromHost )] public string Access { get; set; } = "";

	/// <summary>Which grabs every machine refuses itself (<see cref="GuardPhysgun"/>, …); 0 while the module is off.</summary>
	[Sync( SyncFlags.FromHost )] public int Guards { get; set; }

	/// <summary>We turned Sandbox's ownership check on, so we turn it off again. Synced for the next host.</summary>
	[Sync( SyncFlags.FromHost )] public bool HoldsChecks { get; set; }

	SuperuserPropProtectionReach _reach = new SuperuserPropProtectionReach();
	float _checksAt = -100f;

	SuperuserPropProtectionState _state;
	SuperuserPropProtectionHooks _hooks = new SuperuserPropProtectionHooks();
	HashSet<string> _online = new HashSet<string>();
	List<string> _away = new List<string>();
	string _lastBuddies = "";
	string _lastAllowed = "";
	string _lastAccess = "";
	int _lastGuards;

	/// <summary>The host's state (null elsewhere).</summary>
	public SuperuserPropProtectionState State => _state;

	public bool IsRunning => _state is not null && _state.Running;

	/// <summary>The module's object in a scene (one queued for destroy doesn't count).</summary>
	public static SuperuserPropProtectionNet Find( Scene scene )
	{
		if ( scene is null ) return null;
		foreach ( var net in scene.GetAllComponents<SuperuserPropProtectionNet>() )
			if ( !net.GameObject.IsDestroyed ) return net;
		return null;
	}

	// A restart (any module toggled, scripts republished) runs End and Begin in the same frame: the guards are
	// published again at once and every prop shielded at once, so no change reaches the network or a griefer
	public void Begin( SuperuserPropProtectionBuddies buddies, string buddiesProblem, SuperuserPropProtectionSettings policy )
	{
		_state ??= new SuperuserPropProtectionState();
		_state.Begin( buddies, buddiesProblem, policy );
		_hooks.Begin( Scene );
		PublishPolicy();
	}

	/// <summary>The module stopped: nothing is refused any more.</summary>
	public void End()
	{
		if ( _state is not null ) _state.End();
		PublishPolicy();
	}

	public void PublishPolicy()
	{
		var guards = IsRunning ? SuperuserPropProtectionRules.Guards( _state.Settings ) : 0;
		if ( Guards != guards ) Guards = guards;
		Access = IsRunning ? _state.Prediction() : "";
		if ( !IsRunning ) Allowed = "";
		PublishBuddies();
	}

	// Changes publish now, including mid-sweep; never wait for the rank checks or cache the old access.
	public void PublishBuddies()
	{
		var pairs = "";
		if ( IsRunning && _state.Settings.BuddiesOn )
		{
			_online.Clear();
			foreach ( var player in Connection.All ) _online.Add( player.SteamId.ToString() );
			_state.Departures.Away( _away, SuperuserPropProtectionDepartures.MaximumDepartures );
			pairs = _state.Buddies.Pairs( _online, _away, _state.Settings.BuddyShare );
		}
		if ( Buddies != pairs ) Buddies = pairs;
	}

	protected override void OnUpdate()
	{
		_hooks.Step( Scene, _state, IsRunning || Guards != 0 );
		if ( IsRunning ) _state.Update( this );
		if ( Networking.IsHost ) KeepChecks();
		// Sandbox rechecks a physgun grip, but asks CanCarry only on pickup. Drop lost hand access locally.
		if ( _lastBuddies == Buddies && _lastAllowed == Allowed && _lastGuards == Guards && _lastAccess == Access ) return;
		_lastAccess = Access;
		_lastBuddies = Buddies;
		_lastAllowed = Allowed;
		_lastGuards = Guards;
		var local = Connection.Local;
		if ( (Guards & GuardCarry) == 0 || local is null ) return;
		var player = Player.FindForConnection( local );
		if ( !player.IsValid() ) return;
		var carry = player.Components.Get<PlayerCarry>();
		if ( !carry.IsValid() || !carry.Held.IsValid() ) return;
		var hook = carry.Held.Root.Components.Get<SuperuserPropProtectionHook>();
		if ( !MayTouch( local, carry.Held, GuardCarry, hook is null ? null : hook.Owner ) ) carry.Drop();
	}

	// ---- Sandbox's own ownership check

	// Not in Begin or End: a restart runs both in one frame, and Sandbox tells the chat about every change
	void KeepChecks()
	{
		var wanted = IsRunning && _state.Settings.GuardToolgun;
		if ( wanted ? Ownable.OwnershipChecks : !HoldsChecks ) return;
		if ( RealTime.Now - _checksAt < 1f ) return;
		_checksAt = RealTime.Now;
		SetChecks( wanted );
	}

	void SetChecks( bool on )
	{
		var host = SuperuserHost.Find( Scene );
		if ( host is not null && host.Adapter is SuperuserSandboxAdapter adapter ) adapter.HoldOwnershipChecks( on );
		else ServerSettings.Set( SuperuserSandboxSettings.OwnershipChecks, on );
		HoldsChecks = on;
	}

	protected override void OnDestroy()
	{
		_reach.Clear();
		if ( HoldsChecks && Networking.IsHost ) SetChecks( false );
	}

	/// <summary>
	/// Before any component of this frame (see <see cref="SBGameInput"/>): a weld or a rope names an object picked some
	/// clicks ago, so the request for that one must be out before the tool acts on this click.
	/// </summary>
	public void BeforeTools()
	{
		if ( (Guards & GuardToolgun) != 0 && Ownable.OwnershipChecks ) _reach.Step( this );
		else _reach.Clear();
	}

	/// <summary>Sandbox just let this player pick the object. On their own machine a click then asks the host for access.</summary>
	public void Reaching( Connection user, GameObject root )
	{
		if ( Networking.IsHost || user is null || Connection.Local is null || user.Id != Connection.Local.Id ) return;
		if ( (Guards & GuardToolgun) != 0 && Ownable.OwnershipChecks ) _reach.Asked( this, root );
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void RequestLoan( GameObject root )
	{
		if ( IsRunning && _state.Settings.GuardToolgun ) _state.Loans.Lend( _state, Rpc.Caller, root );
	}

	// ---- Decisions (any machine)

	/// <summary>
	/// Whether this player may touch the object in this way: the host's state there; elsewhere the published pairs, with
	/// the owner from the object's networked hook (<paramref name="owner"/>), else from Sandbox's Ownable.
	/// </summary>
	public bool MayTouch( Connection actor, GameObject target, int guard, string owner )
	{
		if ( target is null ) return true;
		var root = target.Root;
		var part = guard == GuardPhysgun ? "physgun" : guard == GuardToolgun ? "tool" : "use";
		if ( IsRunning )
		{
			var settings = _state.Settings;
			var on = guard == GuardPhysgun ? settings.GuardPhysgun : guard == GuardToolgun ? settings.GuardToolgun : settings.GuardCarry;
			return !on || _state.MayTouch( actor, _state.Props.Get( root ), part );
		}

		if ( (Guards & guard) == 0 ) return true;
		var ownerId = string.IsNullOrEmpty( owner ) ? OwnableOwner( root ) : owner;
		if ( ownerId is null ) return true;
		if ( actor is null ) return false;
		var actorId = actor.SteamId.ToString();
		if ( actorId == ownerId ) return true;
		var shared = SuperuserPropProtectionBuddies.AllowsPair( Buddies, ownerId, actorId, part );
		var bypass = SuperuserPropProtectionRules.Holds( Allowed, actorId, ownerId );
		return SuperuserPropProtectionRules.Predicted( Access, actorId, guard, shared, bypass );
	}

	static string OwnableOwner( GameObject root )
	{
		var ownable = root.Components.Get<Ownable>();
		var owner = ownable is null ? null : ownable.Owner;
		return owner is null ? null : owner.SteamId.ToString();
	}

	public void Handled( GameObject root, bool held )
	{
		if ( IsRunning ) _state.Handled( root, held );
	}

	// Sandbox uses the same authorization check for unfreezing. Only a synced grab or pull counts as held.
	public void Grabbing( GameObject root, Connection grabber )
	{
		var local = Connection.Local;
		if ( !IsRunning || grabber is null || (local is not null && grabber.Id == local.Id) ) return;
		var player = Player.FindForConnection( grabber );
		if ( !player.IsValid() ) return;
		var inventory = player.Components.Get<PlayerInventory>();
		if ( inventory is null ) return;
		var gun = inventory.GetWeapon<Physgun>();
		if ( gun.IsValid() && gun.IsGrabbing( root ) ) _state.Grabbing( root );
	}

	// ---- Sandbox's events (scene-wide; the spawn, tool and damage ones run on the host)

	public void OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		if ( IsRunning && !e.Cancelled ) _state.Spawning( e );
	}

	public void OnPostSpawn( Global.ISpawnEvents.PostSpawnData e )
	{
		if ( IsRunning ) _state.Spawned( e );
	}

	public void OnToolAction( IToolActionEvents.ActionData e )
	{
		if ( IsRunning && !e.Cancelled ) _state.Tooling( e );
	}

	public void OnPostToolAction( IToolActionEvents.PostActionData e )
	{
		if ( IsRunning ) _state.Tooled( e );
	}

	// Sandbox asks nobody before a drive, only tells: end it before it has moved anything
	public void OnControlStarted( ControlEvent e )
	{
		if ( IsRunning && e.Target.IsValid() ) StopDrive( e.Target.Components.Get<DrivenProp>() );
	}

	public void StopDrive( DrivenProp driven )
	{
		if ( driven is null || !driven.IsValid() || !driven.Driver.IsValid() ) return;
		var root = driven.GameObject.Root;
		if ( !MayTouch( driven.Driver.Network.Owner, root, GuardPhysgun, null ) ) _state.StopDrive( driven, _state.Props.Get( root ) );
	}

	public void OnCleaningUp( CleanupEvent e )
	{
		if ( IsRunning && !e.Cancelled ) _state.Loans.Cleaning( e );
	}

	public void OnDamaging( Component.IDamageable.DamageEvent e )
	{
		if ( IsRunning && !e.Cancelled ) _state.Damaging( e );
	}

	// A save captures the real health and no tags of ours; protection is back as soon as it's written (or failed)
	public void BeforeSave( string filename )
	{
		if ( IsRunning ) _state.BeforeSave();
	}

	public void AfterSave( string filename )
	{
		if ( IsRunning ) _state.AfterSave( Scene );
	}

	public void BeforeLoad( string filename )
	{
	}

	public void AfterLoad( string filename )
	{
	}
}
