/// <summary>Read the public engine player contracts only. No guess based on a game's component or field names.</summary>
public sealed class SBHudGeneric : SBHudReadout
{
	PlayerController _body;
	bool _health;
	bool _armour;
	bool _weapons;
	bool _controller;
	double _retry;

	public static GameObject Body( Scene scene, Connection player )
	{
		if ( scene is null || player is null ) return null;
		var seen = 0;
		foreach ( var body in scene.GetAllComponents<PlayerController>() )
		{
			if ( ++seen > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			if ( body.Active && !body.GameObject.IsDestroyed && body.Network.Owner == player ) return body.GameObject;
		}
		return null;
	}

	public override bool Available( string name )
	{
		if ( name == "local.health" ) return _health;
		if ( name == "local.armor" ) return _armour;
		if ( name == "local.weapon" || name == "local.ammo" || name == "local.clip" || name == "local.reserve" ) return _weapons;
		return name != "local.position" && name != "local.speed" && name != "local.lookingAt" || _controller;
	}

	public override bool Local( Scene scene )
	{
		if ( !_body.IsValid() || !_body.Active || _body.GameObject.IsDestroyed || _body.Scene != scene || _body.Network.Owner != Connection.Local )
		{
			if ( RealTime.NowDouble < _retry ) return false;
			_retry = RealTime.NowDouble + 0.25;
			_body = Body( scene, Connection.Local )?.GetComponent<PlayerController>();
			if ( _body is null ) return false;
		}
		_controller = true;
		Position = _body.WorldPosition;
		Speed = _body.Velocity.Length;
		Vitals = false;
		Health = 0;
		Armor = 0;
		foreach ( var stats in _body.Components.GetAll<Component.IDamageable>() )
		{
			if ( stats.MaxHealth > 0f ) { Health = (int)stats.Health; MaxHealth = (int)stats.MaxHealth; Vitals = true; _health = true; }
			if ( stats.MaxArmour > 0f ) { Armor = (int)stats.Armour; MaxArmor = (int)stats.MaxArmour; _armour = true; }
		}
		var pack = _body.GetComponent<BaseInventoryComponent>();
		var gun = pack is null ? _body.GetComponentInChildren<BaseCombatWeapon>() : pack.ActiveItem as BaseCombatWeapon;
		_weapons |= pack is not null || gun.IsValid();
		Ammunition = gun.IsValid() && gun.UsesAmmo;
		Weapon = gun.IsValid() ? gun.GameObject.Name : "";
		Clip = Ammunition ? Math.Max( 0, gun.Clip1 ) : 0;
		Reserve = Ammunition ? Math.Max( 0, gun.Ammo1 ) : 0;
		Ammo = Ammunition && gun.UsesClips ? Clip : Reserve;
		ClipSize = Ammunition ? gun.ClipMaxSize : 0;
		var eye = _body.EyeTransform;
		var hit = scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * 8192f ).IgnoreGameObjectHierarchy( _body.GameObject ).WithoutTags( "trigger" ).UseHitboxes().Run();
		var aimed = hit.GameObject.IsValid() ? hit.GameObject.Components.GetInAncestorsOrSelf<PlayerController>() : null;
		LookingAt = aimed is null ? "" : SuperuserHostState.PlayerId( aimed.Network.Owner ) ?? "";
		return true;
	}
}
