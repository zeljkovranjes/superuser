/// <summary>
/// Sandbox's events for area rules, on the host (beside the areas' object, never networked): props, weapons and
/// vehicles spawned into an area, objects placed overlapping a prop-free area (refused whole, as prop-free zones did),
/// tools used in an area, weapons picked up in one, and weapon hits from or into one. A refused player is told why.
/// </summary>
public sealed class SuperuserAreasSandboxHooks : Component, Component.IDamageable.IEvents, Global.IPlayerEvents, Global.ISpawnEvents, IToolActionEvents
{
	const int MostObjects = 4096;
	List<GameObject> _stack = new List<GameObject>();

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
			refusal = SuperuserAreasEvents.SpawnRefusal( e.Player, SuperuserAreaRules.Weapons, at, SuperuserGameplayHooks.WeaponName( e.Spawner.Prefab ), path );
		else if ( kind == "vehicle" )
			refusal = SuperuserAreasEvents.SpawnRefusal( e.Player, SuperuserAreaRules.Vehicles, at, "", path );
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
		var name = SuperuserGameplayHooks.WeaponName( weapon );
		var path = weapon.PrefabInstanceSource ?? "";
		if ( SuperuserAreasEvents.SpawnRefusal( owner, SuperuserAreaRules.Weapons, e.Player.WorldPosition, name, path ) is not null ) e.Cancelled = true;
	}

	// A weapon's shot or hit doesn't count from inside, or into, an area that forbids that weapon
	public void OnDamaging( Component.IDamageable.DamageEvent e )
	{
		if ( e.Cancelled || !SuperuserHost.IsHostMachine() ) return;
		var weapon = e.DamageInfo.Weapon;
		if ( weapon is null || !weapon.IsValid() ) return;
		var name = SuperuserGameplayHooks.WeaponName( weapon );
		var path = weapon.PrefabInstanceSource ?? "";
		if ( SuperuserAreasEvents.RefusesHit( e.Instigator ?? e.DamageInfo.Attacker, e.Victim, name, path ) ) e.Cancelled = true;
	}
}
