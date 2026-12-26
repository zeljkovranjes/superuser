/// <summary>
/// On an object's root, never saved. Sandbox asks the object before a physgun grab, a hand pickup or a tool selection,
/// on the player's machine and on the host: the host decides with its state, other machines with the rules it
/// published and the hook's <see cref="Owner"/>. The host puts a networked one on every owned root the moment it owns
/// it (<see cref="Claim"/>), so it arrives with the object and names its owner even after they leave; other machines
/// put a local one (<see cref="Attach"/>) on owned roots that have none yet. On the host it also notes when the object
/// is held and let go.
/// </summary>
public sealed class SuperuserPropProtectionHook : Component, IPhysgunEvent, ICarryEvent, IToolgunEvent
{
	/// <summary>The owner's Steam ID, set by the host; "" on a local hook or an object nobody owns (Sandbox's Ownable decides then).</summary>
	[Sync( SyncFlags.FromHost )] public string Owner { get; set; } = "";

	/// <summary>Somebody else has access in the owner's place right now, set by the host.</summary>
	[Sync( SyncFlags.FromHost )] public bool Lent { get; set; }

	/// <summary>Put on by this machine alone (not networked).</summary>
	public bool Local { get; set; }

	public void OnPhysgunGrab( IPhysgunEvent.GrabEvent e )
	{
		if ( e.Cancelled || Carried ) return;
		var net = SuperuserPropProtectionNet.Find( Scene );
		if ( net is null ) return;
		if ( !net.MayTouch( e.Grabber, GameObject, SuperuserPropProtectionNet.GuardPhysgun, Owner ) || StandingOn( net, e.Grabber )
			|| (net.IsRunning && net.State.Stacked( GameObject, e.Grabber )) ) e.Cancelled = true;
		else net.Grabbing( GameObject, e.Grabber );
	}

	public void OnPhysgunPickup()
	{
		Handled( true );
	}

	public void OnPhysgunDrop()
	{
		Handled( false );
	}

	public void OnCarryGrab( PlayerCarryEvent e )
	{
		if ( e.Cancelled || Carried ) return;
		var net = SuperuserPropProtectionNet.Find( Scene );
		var player = e.Player is null ? null : e.Player.Network.Owner;
		if ( net is not null && (!net.MayTouch( player, GameObject, SuperuserPropProtectionNet.GuardCarry, Owner ) || StandingOn( net, player )) ) e.Cancelled = true;
	}

	// Reject lifting the floor before the player collision rule has had a physics step to take effect.
	bool StandingOn( SuperuserPropProtectionNet net, Connection actor )
	{
		if ( !net.IsRunning || !net.State.Settings.GhostHeld || actor is null ) return false;
		var player = Player.FindForConnection( actor );
		if ( !player.IsValid() || !player.Controller.IsValid() ) return false;
		var ground = player.Controller.GroundObject;
		return ground.IsValid() && net.State.Supports( GameObject, ground.Root );
	}

	public void OnCarryPickup( Player player )
	{
		Handled( true );
	}

	public void OnCarryDrop( Player player, bool thrown )
	{
		Handled( false );
	}

	public void OnToolgunSelect( IToolgunEvent.SelectEvent e )
	{
		if ( e.Cancelled || Carried ) return;
		var net = SuperuserPropProtectionNet.Find( Scene );
		if ( net is null ) return;
		if ( !net.MayTouch( e.User, GameObject, SuperuserPropProtectionNet.GuardToolgun, Owner ) ) e.Cancelled = true;
		else net.Reaching( e.User, GameObject );
	}

	// Sandbox asks a player's whole hierarchy: a hook that ended up inside another object (an old one on a weapon
	// someone picked up) must not answer for its carrier
	bool Carried => GameObject.Root.Id != GameObject.Id;

	void Handled( bool held )
	{
		if ( Carried ) return;
		var net = SuperuserPropProtectionNet.Find( Scene );
		if ( net is not null ) net.Handled( GameObject, held );
	}

	/// <summary>Hooks an object's root on this machine alone (once).</summary>
	public static void Attach( GameObject target )
	{
		if ( target is null || !target.IsValid() ) return;
		var root = target.Root;
		if ( !SuperuserPropProtectionProps.Trackable( root ) || root.Components.Get<SuperuserPropProtectionHook>() is not null ) return;
		var hook = root.Components.Create<SuperuserPropProtectionHook>();
		hook.Flags = hook.Flags | ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
		hook.Local = true;
	}

	/// <summary>The host's hook on a root, which can arrive after this machine put on a local one; null when it hasn't.</summary>
	public static SuperuserPropProtectionHook Networked( GameObject root )
	{
		foreach ( var hook in root.Components.GetAll<SuperuserPropProtectionHook>( FindMode.EverythingInSelf ) )
			if ( !hook.Local ) return hook;
		return null;
	}

	/// <summary>On the host: the root's networked hook names this owner ("" for nobody) on every machine; made (replacing a local one) and sent now if missing.</summary>
	public static void Claim( GameObject root, string owner )
	{
		var hook = root.Components.Get<SuperuserPropProtectionHook>();
		if ( hook is not null && hook.Local )
		{
			hook.Destroy();
			hook = null;
		}

		if ( hook is not null )
		{
			if ( hook.Owner != owner ) hook.Owner = owner;
			return;
		}

		hook = root.Components.Create<SuperuserPropProtectionHook>();
		hook.Flags = hook.Flags | ComponentFlags.NotSaved;
		hook.Owner = owner;
		if ( root.Network.Active ) root.Network.Refresh( hook );
	}
}
