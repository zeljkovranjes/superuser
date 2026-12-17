/// <summary>
/// Banned weapons (CAnticheat's Weapons window or /acweapon, a weapon or a whole pack set to Banned): kept off the
/// server for everyone CAnticheat watches. Sandbox's spawn event refuses giving or spawning one (the spawn menu's
/// weapons, a mount's weapons); one a player carries anyway is taken from their inventory (every 2 s, and right after
/// they fire it); its hits are cancelled on the host. The player is told in one line now and then (not when CAnticheat
/// is silent), and staff find each refusal in the audit log. It never raises a flag or adds strikes; a dry run
/// enforces nothing.
/// </summary>
public sealed class CAnticheatWeaponBanCheck : CAnticheatSandboxSpawnCheck
{
	const double ScanSeconds = 2.0;
	const double TellSeconds = 30.0;
	const int MostScanned = 256;
	const int MostTaken = 16;
	const int MostTold = 512;

	double _scannedAt = -100.0;
	Dictionary<string, double> _toldAt = new Dictionary<string, double>();

	public override string Id() => "weaponbans";
	public override string Title() => "Banned weapons";
	public override string Description() => "Keeps the weapons and packs banned in CAnticheat's Weapons window off the server: they can't be spawned or given, are taken from players' hands, and their hits do nothing.";
	public override string Actions() => "block";
	public override string DefaultAction() => "block";

	// The ban is on and enforced now (a dry run enforces nothing)
	CAnticheatModule Enforcing()
	{
		var module = Runtime as CAnticheatModule;
		return module is null || module.Config.DryRun || !module.Config.Weapons.AnyBanned() ? null : module;
	}

	bool Banned( CAnticheatModule module, GameObject weapon )
	{
		if ( weapon is null || !weapon.IsValid() ) return false;
		return module.Config.Weapons.Banned( WeaponKey( weapon ), weapon.PrefabInstanceSource ?? "" );
	}

	/// <summary>Sandbox's spawn event: a banned weapon isn't given or spawned.</summary>
	public override void Spawning( Global.ISpawnEvents.SpawnData e )
	{
		var module = Enforcing();
		if ( module is null || e is null || e.Cancelled || !Watching( e.Player ) ) return;
		var path = "";
		GameObject prefab = null;
		if ( e.Spawner is EntitySpawner entity )
		{
			path = entity.Entity is not null && entity.Entity.Prefab is not null ? entity.Entity.Prefab.ResourcePath ?? "" : entity.Path ?? "";
			prefab = entity.Prefab;
		}
		else if ( e.Spawner is MountPrefabSpawner mounted )
		{
			path = mounted.Path ?? "";
			prefab = mounted.Prefab;
		}

		if ( prefab is null || prefab.GetComponent<BaseCombatWeapon>( true ) is null ) return;
		var key = path.EndsWith( ".prefab" ) ? CAnticheatWeapons.KeyOf( path, "" ) : CAnticheatWeapons.KeyOf( "", prefab.Name );
		if ( !module.Config.Weapons.Banned( key, path ) ) return;
		e.Cancelled = true;
		Refused( module, e.Player, key, "spawning or giving it" );
	}

	/// <summary>Every 2 s: takes banned weapons out of the hands of the players CAnticheat watches.</summary>
	public override void Scan( int budget )
	{
		var now = RealTime.NowDouble;
		if ( now - _scannedAt < ScanSeconds ) return;
		_scannedAt = now;
		var module = Enforcing();
		var home = Home();
		if ( module is null || home is null ) return;
		var taken = new List<BaseCombatWeapon>();
		var looked = 0;
		foreach ( var weapon in home.Scene.GetAllComponents<BaseCombatWeapon>() )
		{
			if ( ++looked > MostScanned || taken.Count >= MostTaken ) break;
			if ( weapon is null || !weapon.IsValid() ) continue;
			var owner = weapon.GameObject.Root.Network.Owner;
			if ( owner is not null && Banned( module, weapon.GameObject ) && Watching( owner ) ) taken.Add( weapon );
		}

		for ( int i = 0; i < taken.Count; i++ ) Take( module, taken[i] );
	}

	// Out of the player's inventory the way Sandbox removes one (holstered, destroyed, the best other weapon drawn);
	// destroyed outright when it isn't in an inventory that lets it go
	void Take( CAnticheatModule module, BaseCombatWeapon weapon )
	{
		if ( weapon is null || !weapon.IsValid() ) return;
		var holder = weapon.GameObject.Root;
		var owner = holder.Network.Owner;
		var key = WeaponKey( weapon.GameObject );
		var inventory = holder.Components.Get<PlayerInventory>();
		if ( inventory is not null ) inventory.Remove( weapon );
		if ( weapon.IsValid() && !weapon.GameObject.IsDestroyed ) weapon.GameObject.Destroy();
		if ( owner is not null ) Refused( module, owner, key, "carrying it" );
	}

	/// <summary>A banned weapon fired: it is taken on the next tick (not inside the weapon's own event).</summary>
	public override void OnAttack( Connection player, BaseCombatWeapon weapon )
	{
		var module = Enforcing();
		if ( module is not null && weapon is not null && Banned( module, weapon.GameObject ) && Watching( player ) ) _scannedAt = -100.0;
	}

	/// <summary>A banned weapon's hit does nothing.</summary>
	public override void OnDamaging( Component.IDamageable.DamageEvent e )
	{
		var module = Enforcing();
		var info = e is null ? null : e.DamageInfo;
		if ( module is null || info is null || e.Cancelled || info.Weapon is null || !info.Weapon.IsValid() ) return;
		var weapon = info.Weapon.GetComponent<BaseCombatWeapon>( true );
		var shooter = weapon is null ? null : weapon.Network.Owner;
		if ( shooter is null || !Banned( module, info.Weapon ) || !Watching( shooter ) ) return;
		e.Cancelled = true;
		Refused( module, shooter, WeaponKey( info.Weapon ), "a hit with it" );
	}

	// One line to the player now and then (never while CAnticheat is silent), and the refusal in the audit log (the
	// host keeps one a minute per player and weapon, counting the rest)
	void Refused( CAnticheatModule module, Connection player, string key, string what )
	{
		if ( player is null ) return;
		var id = player.SteamId.ToString();
		var now = RealTime.NowDouble;
		if ( !module.Config.Silent && (!_toldAt.ContainsKey( id ) || now - _toldAt[id] >= TellSeconds) )
		{
			if ( _toldAt.Count >= MostTold ) _toldAt.Clear();
			_toldAt[id] = now;
			Superuser.Notify( player, $"The {key} isn't allowed on this server." );
		}

		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State is null ) return;
		host.State.AuditRefusal( "weaponban|" + id + "|" + key, id, player.DisplayName ?? "", CAnticheatWeaponBook.CommandName, key,
			new List<string> { id }, $"CAnticheat refused the banned weapon {key} ({what})." );
	}

	public override void OnLeave( Connection player )
	{
		if ( player is not null ) _toldAt.Remove( player.SteamId.ToString() );
	}
}
