/// <summary>
/// Put on an object's root by each machine itself (never networked or saved): Sandbox asks the grabbed object whether a
/// physgun grab or a hand pickup may happen, on the grabber's machine and on the grabbed object's. On the host the
/// modules answer; elsewhere a player grab follows the refusals the host published.
/// </summary>
public sealed class SuperuserSandboxGrabHook : Component, IPhysgunEvent, ICarryEvent
{
	public void OnPhysgunGrab( IPhysgunEvent.GrabEvent e )
	{
		if ( e.Cancelled ) return;
		var host = SuperuserHost.Find( Scene );
		if ( host is null ) return;
		// A script handling player gestures replaces the native force path. Both peers and the
		// native host grip check must refuse it, even before the pairwise refusal sweep runs.
		var adapter = host.Adapter as SuperuserSandboxAdapter;
		if ( adapter is not null && (adapter.PlayerGestures && GameObject.Components.Get<Player>() is not null
			|| adapter.Interactions is not null && (adapter.Interactions.Busy( e.Grabber ) || adapter.Interactions.Busy( GameObject.Network.Owner ) && GameObject.Components.Get<Player>() is not null)) )
		{
			e.Cancelled = true;
			return;
		}
		// Refused until every module answered: s&box can cut an addon off, and this with it
		e.Cancelled = true;
		var refused = host.State is null
			? SuperuserSandboxGrabs.Refused( host.NoGrab, e.Grabber, GameObject )
			: host.State.Modules.Grabbing( host.State, host.Adapter, e.Grabber, GameObject, false );
		e.Cancelled = refused;
	}

	public void OnCarryGrab( PlayerCarryEvent e )
	{
		if ( e.Cancelled ) return;
		var host = SuperuserHost.Find( Scene );
		if ( host is null || host.State is null ) return;
		var player = e.Player is null ? null : e.Player.Network.Owner;
		e.Cancelled = true;
		e.Cancelled = host.State.Modules.Grabbing( host.State, host.Adapter, player, GameObject, true );
	}

	/// <summary>Hooks an object's root on this machine (once).</summary>
	public static void Attach( GameObject target )
	{
		if ( target is null || !target.IsValid() ) return;
		var root = target.Root;
		if ( root.Components.Get<SuperuserSandboxGrabHook>() is not null ) return;
		var hook = root.Components.Create<SuperuserSandboxGrabHook>();
		hook.Flags = hook.Flags | ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
	}
}
