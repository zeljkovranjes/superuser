/// <summary>Apply hit modifiers in the game's cancellable damage pipeline. No shared ammo, prefab or damage resources are modified.</summary>
public sealed class SBWeaponEffects
{
	Dictionary<string, SBWeaponPlan> _explosives = new Dictionary<string, SBWeaponPlan>();
	Dictionary<Rigidbody, Vector2> _gravity = new Dictionary<Rigidbody, Vector2>();
	List<Rigidbody> _dead = new List<Rigidbody>();
	bool _adjustGravity;
	bool _penetrating;

	public void Configure( Dictionary<string, SBWeaponPlan> plans )
	{
		foreach ( var plan in plans.Values )
		{
			if ( plan.Schema.Projectile == "" ) continue;
			if ( plan.Has( "projectile.gravity" ) ) _adjustGravity = true;
			if ( plan.Has( "projectile.gravity" ) || plan.Has( "blast.damage" ) || plan.Has( "blast.radius" ) || plan.Has( "blast.force" ) ) _explosives[plan.Schema.Projectile] = plan;
		}
	}

	public void Clear()
	{
		foreach ( var body in _gravity.Keys )
		{
			if ( !body.IsValid() ) continue;
			body.Gravity = _gravity[body].x != 0f;
			body.GravityScale = _gravity[body].y;
		}
		_gravity.Clear();
		_explosives.Clear();
		_adjustGravity = false;
	}

	public void Exploding( ExplosionEvent e )
	{
		if ( _explosives.Count == 0 ) return;
		var id = SBGameExports.Path( e.Source );
		if ( !_explosives.ContainsKey( id ) ) return;
		var plan = _explosives[id];
		e.Damage = plan.Number( "blast.damage", e.Damage );
		e.Radius = plan.Number( "blast.radius", e.Radius );
		e.ForceScale = plan.Number( "blast.force", e.ForceScale );
	}

	public void Projectiles( Scene scene )
	{
		if ( !_adjustGravity ) return;
		foreach ( var body in _gravity.Keys ) if ( !body.IsValid() ) _dead.Add( body );
		foreach ( var body in _dead ) _gravity.Remove( body );
		_dead.Clear();
		foreach ( var rocket in scene.GetAllComponents<RpgProjectile>() ) Gravity( rocket.GameObject );
		foreach ( var grenade in scene.GetAllComponents<TimedExplosive>() ) Gravity( grenade.GameObject );
	}

	void Gravity( GameObject projectile )
	{
		var path = SBGameExports.Path( projectile );
		if ( !_explosives.ContainsKey( path ) ) return;
		var plan = _explosives[path];
		if ( !plan.Has( "projectile.gravity" ) ) return;
		var body = projectile.GetComponent<Rigidbody>();
		if ( body is null || !body.IsValid() || _gravity.ContainsKey( body ) ) return;
		_gravity.Add( body, new Vector2( body.Gravity ? 1f : 0f, body.GravityScale ) );
		var gravity = plan.Number( "projectile.gravity", 0f );
		body.Gravity = gravity > 0f;
		body.GravityScale = gravity;
	}

	static BaseCombatWeapon Source( DamageInfo hit )
	{
		if ( hit.Weapon is null || !hit.Weapon.IsValid() || hit.Tags.Has( "explosion" ) ) return null;
		return hit.Weapon.Components.GetInAncestorsOrSelf<BaseCombatWeapon>();
	}

	public void Damage( Component.IDamageable.DamageEvent e, Player victim, Dictionary<string, SBWeaponPlan> plans, SBWeaponCatalog catalog )
	{
		if ( plans.Count == 0 || !(e.AcceptedDamage > 0f) ) return;
		var hit = e.DamageInfo;
		var gun = Source( hit );
		if ( gun is null ) return;
		var id = catalog.Identify( gun );
		if ( !plans.ContainsKey( id ) ) return;
		var plan = plans[id];
		// The engine accepts client-reported shot damage by default. For an overridden base amount use
		// the host's stat, preserving any ratio already applied by previous damage listeners.
		if ( !_penetrating && hit.Damage > 0f && float.IsFinite( hit.Damage ) )
		{
			if ( plan.Has( "ballistics.damage" ) && hit.Tags.Has( "bullet" ) ) e.AcceptedDamage = e.AcceptedDamage / hit.Damage * plan.Number( "ballistics.damage", 0f );
			if ( plan.Has( "melee.damage" ) && hit.Tags.Has( "melee" ) ) e.AcceptedDamage = e.AcceptedDamage / hit.Damage * plan.Number( "melee.damage", 0f );
		}
		var scale = 1f;
		// Sandbox multiplies player headshots by two AFTER OnDamaging. Do not multiply that twice.
		if ( hit.Tags.Has( "head" ) )
		{
			if ( victim is not null ) scale = plan.Number( "damage.head", 2f ) * 0.5f;
		}
		else if ( plan.Has( "damage.limb" ) && (hit.Tags.Has( "arm" ) || hit.Tags.Has( "leg" ) || hit.Tags.Has( "hand" ) || hit.Tags.Has( "foot" ) || hit.Tags.Has( "limb" ) || hit.Tags.Has( "leftarm" ) || hit.Tags.Has( "rightarm" ) || hit.Tags.Has( "leftleg" ) || hit.Tags.Has( "rightleg" )) ) scale = plan.Number( "damage.limb", 1f );
		if ( plan.Has( "falloff.minimum" ) && gun.Ballistics.Damage > 0f )
		{
			var start = plan.Number( "falloff.start", 0f );
			var end = plan.Number( "falloff.end", (float)SuperuserArgumentParser.ReadNumber( plan.Schema.Fields["falloff.end"].Info.Default ) );
			var distance = gun.AimRay.Position.Distance( e.Victim.WorldPosition );
			var ratio = Math.Clamp( (distance - start) / (end - start), 0f, 1f );
			scale *= 1f - (1f - plan.Number( "falloff.minimum", 0f ) / gun.Ballistics.Damage) * ratio;
		}
		if ( !(scale > 0f) ) e.Cancelled = true;
		else if ( scale != 1f ) e.AcceptedDamage = MathF.Min( 1000000f, e.AcceptedDamage * scale );
	}

	// One follow-through, only after Sandbox accepted a real bullet hit. Trace remaining distance using the same
	// collision rules, ignoring that target only (never world geometry). The second hit still goes through all vetoes.
	public void Penetrate( Component.IDamageable.DamageEvent e, Dictionary<string, SBWeaponPlan> plans, SBWeaponCatalog catalog )
	{
		if ( _penetrating || plans.Count == 0 ) return;
		var hit = e.DamageInfo;
		if ( !hit.Tags.Has( "bullet" ) || hit.Attacker is null || !hit.Attacker.IsValid() || !hit.Position.IsFinite || !hit.Origin.IsFinite ) return;
		var gun = Source( hit );
		if ( gun is null || e.Victim.GetComponent<Player>() is null && e.Victim.GetComponent<Sandbox.Npcs.BaseNpc>() is null ) return;
		var id = catalog.Identify( gun );
		if ( !plans.ContainsKey( id ) ) return;
		var fraction = plans[id].Number( "ballistics.penetration", 0f ) * 0.01f;
		if ( fraction <= 0f ) return;
		// A ShotClaim contains a client origin, position and tags. Do not launch a follow-through from it.
		// Reconstruct the first hit against the server scene from the actual weapon aim and holder.
		if ( gun.Inventory is not PlayerInventory inventory || inventory.ActiveWeapon != gun || inventory.Player is null || inventory.Player.GameObject != hit.Attacker ) return;
		var aim = gun.AimRay;
		var config = gun.Ballistics;
		var direction = hit.Position - aim.Position;
		if ( direction.Length < 0.01f || direction.Length >= config.Range || Vector3.Dot( direction.Normal, aim.Forward ) < 0.8f ) return;
		var end = aim.Position + direction.Normal * config.Range;
		var first = gun.Scene.Trace.Ray( aim.Position, end ).IgnoreGameObjectHierarchy( hit.Attacker )
			.WithCollisionRules( "bullet" ).WithoutTags( "playercontroller", "trigger", "playerclip" ).Radius( config.Radius ).UseHitboxes().Run();
		if ( !first.Hit || first.StartedSolid || first.GameObject is null || !first.GameObject.IsValid() || first.GameObject.Root != e.Victim.Root ) return;
		var trace = gun.Scene.Trace.Ray( first.HitPosition, end )
			.IgnoreGameObjectHierarchy( hit.Attacker ).IgnoreGameObjectHierarchy( e.Victim )
			.WithCollisionRules( "bullet" ).WithoutTags( "playercontroller", "trigger", "playerclip" ).Radius( config.Radius ).UseHitboxes().Run();
		if ( !trace.Hit || trace.StartedSolid ) return;
		_penetrating = true;
		try { BaseCombatWeapon.ShootBullet( trace, config.Damage * fraction, config.Force * fraction, hit.Attacker, gun.GameObject, gun.AttackDamageTags, true ); }
		finally { _penetrating = false; }
	}
}
