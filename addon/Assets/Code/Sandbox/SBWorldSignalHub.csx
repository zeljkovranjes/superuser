/// <summary>One host-only scene subscription shared by every interested runtime. No hooks survive its last reader.</summary>
public sealed class SBWorldSignalHub : Component, Global.IPlayerEvents, Global.IExplosionEvents, Global.ISpawnEvents, IToolActionEvents, Component.IDamageable.IEvents
{
	SBWorldSignalFeed _feed;

	public static SBWorldSignalFeed Join( SBWorldSignalSandbox view )
	{
		var home = view.Host.GameObject;
		var hub = home.Components.Get<SBWorldSignalHub>();
		if ( hub is null || hub._feed is null )
		{
			hub = home.Components.Create<SBWorldSignalHub>();
			hub.Flags = hub.Flags | ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
			hub._feed = new SBWorldSignalFeed( hub );
		}
		hub._feed.Join( view );
		return hub._feed;
	}

	public void Close()
	{
		_feed = null;
		Destroy();
	}

	protected override void OnDestroy() { _feed?.Close(); _feed = null; }
	protected override void OnUpdate() { if ( Networking.IsHost ) _feed?.Update(); }
	protected override void OnFixedUpdate() { if ( Networking.IsHost ) _feed?.Settle(); }
	public void OnPlayerSpawned( Player player ) { if ( Networking.IsHost ) _feed?.SpawnPlayer( player ); }
	public void OnPlayerDied( Player player, PlayerDiedParams args ) { if ( Networking.IsHost ) _feed?.Death( player, args ); }
	public void OnDamaging( Component.IDamageable.DamageEvent e ) { if ( Networking.IsHost && !e.Cancelled ) _feed?.Damage( e ); }
	public void OnDamaged( Component.IDamageable.DamageEvent e ) { if ( Networking.IsHost && !e.Cancelled ) _feed?.Hurt( e ); }
	public void OnExploded( ExplosionEvent e, GameObject explosion ) { if ( Networking.IsHost && !e.Cancelled ) _feed?.Blast( e ); }
	public void OnPostSpawn( Global.ISpawnEvents.PostSpawnData e ) { if ( Networking.IsHost ) _feed?.Placed( e.Player, e.Objects, e.Spawner, null ); }
	public void OnToolAction( IToolActionEvents.ActionData e ) { if ( Networking.IsHost && !e.Cancelled ) _feed?.Tool( e ); }
	// The adapter publishes only after placement rules have accepted the objects.
	public bool DenyWeld( Connection actor, string tool, GameObject first, GameObject second, Vector3 start, Vector3 end )
		=> _feed is not null && _feed.DenyWeld( actor, tool, first, second, start, end );
	public void Applied( IToolActionEvents.PostActionData e ) => _feed?.Placed( e.Player, e.CreatedObjects, null, e.Tool );
}
