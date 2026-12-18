/// <summary>
/// Sandbox's events for area rules, on the host (beside the areas' object, never networked): props, weapons and
/// vehicles spawned into an area, objects placed overlapping a prop-free area (refused whole, as prop-free zones did),
/// tools used in an area, weapons picked up in one, and weapon hits from or into one. A refused player is told why.
/// </summary>
public sealed class SuperuserAreasSandboxHooks : Component, Component.IDamageable.IEvents, Global.IPlayerEvents, Global.ISpawnEvents, Global.IExplosionEvents, IToolActionEvents
{
	const int MostObjects = 4096;
	List<GameObject> _stack = new List<GameObject>();
	SuperuserAreasNet _net;
	int _step;

	protected override void OnFixedUpdate()
	{
		if ( _net is null ) _net = Components.Get<SuperuserAreasNet>();
		_step++;
		if ( _net is null || !_net.IsValid() || !_net.Areas.Set.GuardsProps || !SuperuserHost.IsHostMachine() ) return;
		var seen = 0;
		foreach ( var gun in Scene.GetAllComponents<Physgun>() )
		{
			if ( ++seen > MostObjects ) break;
			if ( !gun.Enabled ) continue;
			var grip = gun._state;
			if ( !grip.Active && !grip.Pulling ) grip = gun._stateHovered;
			if ( grip.Active || grip.Pulling ) Carry( gun.Network.Owner, grip.GameObject );
		}
		seen = 0;
		foreach ( var hands in Scene.GetAllComponents<PlayerCarry>() )
		{
			if ( ++seen > MostObjects ) break;
			if ( hands.IsCarrying ) Carry( hands.Network.Owner, hands.Held );
		}
	}

	// Follow the holder, not the prop owner. Only rewind a crossing observed by the host on consecutive
	// physics steps. A reported grip on something already inside never authorises moving that object.
	void Carry( Connection holder, GameObject target )
	{
		if ( holder is null || target is null || !target.IsValid() || target.IsDestroyed ) return;
		var kind = SuperuserGameplayPlacement.KindOf( target, false );
		if ( kind != SuperuserGameplayBudget.Props && kind != SuperuserGameplayBudget.Blocks && kind != SuperuserGameplayBudget.Buttons ) return;
		var body = target.Components.Get<Rigidbody>();
		if ( body is null || !body.MotionEnabled ) return;
		var areas = _net.Areas;
		var state = areas.Presence.For( holder );
		var box = target.GetBounds();
		var refusal = areas.PropRefusal( holder, Model( target ), box.Mins, box.Maxs, false );
		var continuous = state.HeldId == target.Id && state.HeldStep == _step - 1;
		state.HeldId = target.Id;
		state.HeldStep = _step;
		if ( refusal is null )
		{
			state.Outside = target.WorldPosition;
			state.Facing = target.WorldRotation;
			state.CanReturn = true;
			return;
		}
		if ( !continuous ) state.CanReturn = false;
		if ( state.CanReturn && !body.IsProxy )
		{
			target.WorldPosition = state.Outside;
			target.WorldRotation = state.Facing;
			target.Transform.ClearInterpolation();
			body.Velocity = Vector3.Zero;
			body.AngularVelocity = Vector3.Zero;
		}
		var root = target.Root.Id;
		if ( state.BlockedGrip == root && state.ReleaseAt > RealTime.Now ) return;
		state.BlockedGrip = root;
		state.ReleaseAt = RealTime.Now + 0.5f;
		// Sandbox rechecks permission for a watched object on every host grip/pull update.
		Superuser.Watch( target );
		using ( Rpc.FilterInclude( holder ) ) _net.LetGo( target );
		SuperuserAreasPresence.Tell( holder, state, "props", refusal );
	}

	public void OnPlayerCarry( PlayerCarryEvent e )
	{
		if ( e.Cancelled || !SuperuserHost.IsHostMachine() || e.Player is null || e.Target is null ) return;
		var holder = e.Player.Network.Owner;
		if ( SuperuserAreasEvents.RefusesHold( holder, e.Target ) ) e.Cancelled = true;
	}

	public void OnSpawn( Global.ISpawnEvents.SpawnData e )
	{
		if ( e.Cancelled || !SuperuserHost.IsHostMachine() || e.Player is null || e.Spawner is null ) return;
		var kind = SuperuserGameplaySpawns.Kind( e.Spawner );
		var at = e.Transform.Position;
		var path = e.Spawner.Data ?? "";
		string refusal = null;
		if ( e.Spawner is PropSpawner || e.Spawner is MountSpawner )
			refusal = SuperuserAreasEvents.Refusal( e.Player, SuperuserAreaRules.Props, at, path, path );
		else if ( kind == "weapon" )
		{
			// The menu can give the item directly instead of leaving it at the aimed position.
			var name = SuperuserGameplayHooks.WeaponName( e.Spawner.Prefab );
			refusal = SuperuserAreasEvents.SpawnRefusal( e.Player, SuperuserAreaRules.Weapons, at, name, path, false );
			var body = SuperuserAreasEvents.Body( e.Player );
			if ( refusal is null && body is not null ) refusal = SuperuserAreasEvents.SpawnRefusal( e.Player, SuperuserAreaRules.Weapons, body.WorldPosition, name, path, false );
		}
		else if ( kind == "vehicle" )
			refusal = SuperuserAreasEvents.SpawnRefusal( e.Player, SuperuserAreaRules.Vehicles, at, "", path, false );
		if ( refusal is not null ) e.Cancelled = true;
	}

	public void OnPostSpawn( Global.ISpawnEvents.PostSpawnData e )
	{
		if ( !SuperuserHost.IsHostMachine() || e.Player is null || e.Objects is null ) return;
		Placed( e.Player, e.Objects );
	}

	public void OnPostToolAction( IToolActionEvents.PostActionData e )
	{
		if ( !SuperuserHost.IsHostMachine() || e.Player is null || e.CreatedObjects is null || e.CreatedObjects.Count == 0 ) return;
		Placed( e.Player, e.CreatedObjects );
	}

	// Every prop in a placement (dupes nest them) is checked against the areas it touches; one refused, all go
	void Placed( Connection player, List<GameObject> objects )
	{
		var net = SuperuserAreasNet.Find( Scene );
		if ( net is null || net.Areas.Set.Watched == 0 ) return;
		_stack.Clear();
		foreach ( var root in objects )
			if ( root is not null && root.IsValid() && _stack.Count < MostObjects ) _stack.Add( root );
		string refusal = null;
		for ( var seen = 0; _stack.Count > 0 && seen < MostObjects && refusal is null; seen++ )
		{
			var go = _stack[_stack.Count - 1];
			_stack.RemoveAt( _stack.Count - 1 );
			if ( go is null || !go.IsValid() || go.IsDestroyed ) continue;
			var kind = SuperuserGameplayPlacement.KindOf( go, objects.Contains( go ) );
			if ( kind == SuperuserGameplayBudget.Props || kind == SuperuserGameplayBudget.Blocks || kind == SuperuserGameplayBudget.Buttons )
			{
				var box = go.GetBounds();
				refusal = net.Areas.PropRefusal( player, Model( go ), box.Mins, box.Maxs, false );
			}
			foreach ( var child in go.Children )
				if ( _stack.Count < MostObjects ) _stack.Add( child );
		}
		_stack.Clear();
		if ( refusal is null ) return;
		foreach ( var go in objects )
			if ( go is not null && go.IsValid() && !go.IsDestroyed ) go.Destroy();
		SuperuserAreasPresence.Tell( player, net.Areas.Presence.For( player ), "props", refusal );
	}

	/// <summary>The model a prop shows, as a path ("" when it has none).</summary>
	public static string Model( GameObject go )
	{
		var renderer = go.Components.Get<ModelRenderer>( FindMode.EnabledInSelf );
		return renderer is null || renderer.Model is null ? "" : renderer.Model.ResourcePath ?? "";
	}

	public void OnToolAction( IToolActionEvents.ActionData e )
	{
		if ( e.Cancelled || !SuperuserHost.IsHostMachine() || e.Player is null || e.Tool is null ) return;
		var body = SuperuserAreasEvents.Body( e.Player );
		if ( body is null ) return;
		var name = SuperuserGameplayNames.Normal( SuperuserGameplayHooks.ToolName( e.Tool ) );
		if ( SuperuserAreasEvents.Refusal( e.Player, SuperuserAreaRules.Tools, body.WorldPosition, name, "" ) is not null ) e.Cancelled = true;
	}

	public void OnPlayerPickup( PlayerPickupEvent e )
	{
		if ( e.Cancelled || !SuperuserHost.IsHostMachine() || e.Player is null || e.Weapon is null ) return;
		var owner = e.Player.Network.Owner;
		var weapon = e.Weapon.GameObject;
		// Inventory.Pickup creates the loadout/remembered hotbar under the player before asking.
		// Take(world item) asks before reparenting. Menu grants were checked in OnSpawn.
		var granted = weapon.Parent is not null && weapon.Parent.Id == e.Player.GameObject.Id;
		var name = SuperuserGameplayHooks.WeaponName( weapon );
		var path = weapon.PrefabInstanceSource ?? "";
		if ( SuperuserAreasEvents.SpawnRefusal( owner, SuperuserAreaRules.Weapons, e.Player.WorldPosition, name, path, granted ) is not null ) e.Cancelled = true;
	}

	public void OnPlayerSwitchWeapon( PlayerSwitchWeaponEvent e )
	{
		if ( e.Cancelled || !SuperuserHost.IsHostMachine() || e.Player is null || e.To is null || e.To is ScreenWeapon ) return;
		var weapon = e.To.GameObject;
		if ( SuperuserAreasEvents.RefusesHit( e.Player.GameObject, null, SuperuserGameplayHooks.WeaponName( weapon ), weapon.PrefabInstanceSource ?? "" ) ) e.Cancelled = true;
	}

	// RadiusDamage pushes the host's own rigidbody before OnDamaging. God mode also skips that
	// callback and sends knockback straight to the owner. Bracket those cases without cancelling
	// the entire blast: players outside and loose props must still be affected.
	public void OnExplode( ExplosionEvent e )
	{
		if ( !e.Cancelled ) Shield( e, true );
	}

	public void OnExploded( ExplosionEvent e, GameObject explosion )
	{
		Shield( e, false );
	}

	void Shield( ExplosionEvent e, bool begin )
	{
		if ( !SuperuserHost.IsHostMachine() ) return;
		var net = SuperuserAreasNet.Find( Scene );
		if ( net is null || !net.Areas.Full || !net.Areas.Set.GuardsPlayers ) return;
		var seen = 0;
		foreach ( var player in Scene.GetAllComponents<Player>() )
		{
			if ( ++seen > MostObjects ) break;
			if ( player.IsProxy && (player.PlayerData is null || !player.PlayerData.IsGodMode) ) continue;
			var owner = player.Network.Owner;
			if ( owner is null || player.WorldPosition.Distance( e.Position ) > e.Radius + 96f ) continue;
			if ( !SuperuserAreasEvents.Safe( player.GameObject, e.Attacker, true, false ) ) continue;
			using ( Rpc.FilterInclude( owner ) ) net.BlastGuard( begin );
		}
	}

	// A weapon's shot or hit doesn't count from inside, or into, an area that forbids that weapon
	public void OnDamaging( Component.IDamageable.DamageEvent e )
	{
		if ( e.Cancelled || !SuperuserHost.IsHostMachine() ) return;
		var attacker = e.Instigator ?? e.DamageInfo.Attacker;
		if ( e.DamageInfo.Tags.Has( "explosion" ) && SuperuserAreasEvents.Safe( e.Victim, attacker, true, true ) )
		{
			e.Cancelled = true;
			return;
		}
		var weapon = e.DamageInfo.Weapon;
		if ( weapon is null || !weapon.IsValid() ) return;
		var name = SuperuserGameplayHooks.WeaponName( weapon );
		var path = weapon.PrefabInstanceSource ?? "";
		if ( SuperuserAreasEvents.RefusesHit( attacker, e.Victim, name, path ) ) e.Cancelled = true;
	}
}
