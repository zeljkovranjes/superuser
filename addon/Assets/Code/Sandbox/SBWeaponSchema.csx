/// <summary>Defaults come from the installed resource, or the first unmodified instance of a runtime-only class.</summary>
public sealed class SBWeaponSchema
{
	public SBStatItem Item = new SBStatItem();
	public BaseCombatWeapon Template;
	public string Type;
	public string Projectile = "";
	public Dictionary<string, SBWeaponField> Fields = new Dictionary<string, SBWeaponField>();
	public HashSet<string> Native = new HashSet<string>();
	public List<SBWeaponField> Ammo = new List<SBWeaponField>();

	public SBWeaponField Add( string id, string key, string label, string path, object value, double low, double high, int axis = -1 )
	{
		var field = new SBWeaponField { Original = value, Axis = axis };
		if ( path != "" )
		{
			field.Path = path.Split( '.' );
			Native.Add( field.Path[0] );
		}
		var kind = value is bool ? "bool" : value is int ? "integer" : value is float || value is double ? "number" : "choice";
		var info = new SBStatField { Id = id, Key = key, Label = label, Kind = kind, Default = SBWeaponField.Text( value ), Min = low, Max = high };
		if ( kind != "choice" && !info.Valid( info.Default ) ) return null;
		if ( Fields.ContainsKey( id ) ) return null;
		field.Info = info;
		Fields.Add( id, field );
		Item.Fields.Add( info );
		return field;
	}

	void Stat( BaseCombatWeapon gun, string id, string key, string title, string path, double low, double high )
	{
		object value = gun;
		foreach ( var part in path.Split( '.' ) ) value = TypeLibrary.GetPropertyValue( value, part );
		if ( value is int || value is float || value is double || value is bool ) Add( id, key, title, path, value, low, high );
	}

	void Axis( string id, string x, string y, string label, string path, Vector2 v, bool recoil )
	{
		Add( id + ".x", x, label + (recoil ? " minimum (°)" : " horizontal (°)"), path, v.x, recoil ? -45 : 0, 45, 0 );
		Add( id + ".y", y, label + (recoil ? " maximum (°)" : " vertical (°)"), path, v.y, recoil ? -45 : 0, 45, 1 );
	}

	void AmmoType( string id, string key, string title, string property, BaseAmmoResource ammo )
	{
		if ( ammo is null || string.IsNullOrEmpty( ammo.ResourcePath ) || ammo.ResourcePath.Length > 192 ) return;
		var field = Add( id, key, title, property, ammo, 0, 0 );
		field.Options = new Dictionary<string, object>();
		Ammo.Add( field );
	}

	void Magazine( BaseCombatWeapon gun )
	{
		if ( !gun.UsesAmmo ) return;
		Stat( gun, "ammo.usesammo", "usesammo", "Consumes ammo", "UsesAmmo", 0, 1 );
		if ( gun.PrimaryAmmoType is not null )
		{
			Stat( gun, "ammo.startingammo", "reserve", "Starting reserve (new pickups)", "StartingAmmo", 0, 10000 );
			AmmoType( "ammo.primaryammotype", "ammotype", "Primary ammo type", "PrimaryAmmoType", gun.PrimaryAmmoType );
		}
		AmmoType( "secondary.ammotype", "secondaryammo", "Secondary ammo type", "SecondaryAmmoType", gun.SecondaryAmmoType );
		if ( gun.SecondaryClipSize > 0 )
		{
			Stat( gun, "secondary.clipsize", "secondaryclip", "Secondary magazine", "SecondaryClipSize", 1, 1000 );
			Stat( gun, "secondary.defaultclip", "secondarystart", "Secondary starting clip", "SecondaryDefaultClip", -1, 1000 );
		}
		if ( !gun.UsesClips ) return;
		Stat( gun, "ammo.clipmaxsize", "magazine", "Magazine size", "ClipMaxSize", 1, 1000 );
		Stat( gun, "reload.time", "reload", "Reload / per shell (s)", "ReloadTime", 0.02, 60 );
		Stat( gun, "reload.incremental", "incremental", "Reload one shell at a time", "IncrementalReloading", 0, 1 );
		Stat( gun, "reload.start", "reloadstart", "First round delay (0 = reload time)", "ReloadStartTime", 0, 60 );
		Stat( gun, "reload.firstshell", "firstshell", "After first shell (s)", "FirstShellReloadTime", 0, 60 );
		Stat( gun, "reload.auto", "autoreload", "Auto reload", "AutoReload", 0, 1 );
		Stat( gun, "reload.cancel", "cancelreload", "Cancel on trigger", "CanCancelReload", 0, 1 );
		if ( gun is BaseSandboxWeapon ) Stat( gun, "reload.window", "cancelwindow", "Cancel window (s)", "ReloadCancelWindow", 0, 60 );
		Add( "reload.empty", "empty", "Empty reload (s)", "", gun.ReloadTime, 0.02, 60 );
		Add( "reload.tactical", "tactical", "Tactical reload (s)", "", gun.ReloadTime, 0.02, 60 );
	}

	void Hitscan( BaseCombatWeapon gun )
	{
		var config = gun.Ballistics;
		Stat( gun, "ballistics.damage", "damage", "Damage per pellet", "Ballistics.Damage", 0, 10000 );
		Stat( gun, "ballistics.pellets", "pellets", "Pellets per shot", "Ballistics.Pellets", 1, 64 );
		Stat( gun, "ballistics.range", "range", "Maximum range (units)", "Ballistics.Range", 1, 65536 );
		Stat( gun, "ballistics.radius", "radius", "Trace radius", "Ballistics.Radius", 0, 64 );
		Stat( gun, "ballistics.force", "force", "Hit impulse", "Ballistics.Force", 0, 100000 );
		Add( "ballistics.penetration", "penetration", "Through one target (damage %)", "", 0f, 0, 100 );
		Add( "falloff.start", "falloffstart", "Falloff starts (units)", "", 0f, 0, 65535 );
		Add( "falloff.end", "falloffend", "Falloff ends (units)", "", config.Range, 1, 65536 );
		Add( "falloff.minimum", "falloff", "Minimum damage per pellet", "", config.Damage, 0, 10000 );
		Axis( "ballistics.spreadbase", "spreadx", "spready", "Hip spread", "Ballistics.SpreadBase", config.SpreadBase, false );
		Axis( "ballistics.spreadgrowth", "bloomx", "bloomy", "Full bloom", "Ballistics.SpreadGrowth", config.SpreadGrowth, false );
		Stat( gun, "ballistics.spreadrecovery", "recovery", "Bloom recovery (s)", "Ballistics.SpreadRecovery", 0, 30 );
		Add( "spread.moving", "movespread", "Moving spread ×", "", 1f, 0, 10 );
		Add( "spread.air", "airspread", "Airborne spread ×", "", 1f, 0, 10 );
		if ( gun is BaseBulletWeapon ) Stat( gun, "recoil.shootforce", "shootforce", "Unheld gun recoil impulse", "ShootForce", 0, 500000 );
		if ( gun is IronSightsWeapon )
		{
			Stat( gun, "spread.aim", "ads", "ADS spread ×", "IronSightsFireScale", 0, 10 );
			Stat( gun, "aim.fov", "zoom", "ADS FOV ×", "AimFovScale", 0.1, 1 );
			Stat( gun, "aim.time", "aimtime", "ADS transition (s)", "AimFovTransitionTime", 0, 1 );
		}
		if ( gun is SniperWeapon )
		{
			Stat( gun, "aim.scope", "zoom", "Scoped FOV (°)", "ScopedFov", 1, 120 );
			Stat( gun, "aim.sensitivity", "sensitivity", "Scope sensitivity ×", "ScopeSensitivity", 0.01, 5 );
			Add( "spread.scope", "ads", "Scoped spread ×", "", 1f, 0, 10 );
		}
	}

	void Explosive( GameObject source, bool secondary )
	{
		if ( source is null || !source.IsValid() ) return;
		Projectile = SBGameExports.Path( source );
		if ( Projectile == "" ) return;
		var rocket = source.GetComponent<RpgProjectile>( true );
		var impact = source.GetComponent<ImpactGrenade>( true );
		if ( rocket is not null || impact is not null )
		{
			Add( "blast.damage", secondary ? "secondarydamage" : "damage", "Blast damage", "", rocket is null ? impact.ExplosionDamage : rocket.ExplosionDamage, 0, 10000 );
			Add( "blast.radius", secondary ? "secondaryradius" : "radius", "Blast radius", "", rocket is null ? impact.ExplosionRadius : rocket.ExplosionRadius, 1, 4096 );
			Add( "blast.force", secondary ? "secondaryforce" : "force", "Blast force ×", "", rocket is null ? impact.ExplosionForce : rocket.ExplosionForce, 0, 50 );
		}
		var body = source.GetComponent<Rigidbody>( true );
		if ( body is not null ) Add( "projectile.gravity", "gravity", "Projectile gravity ×", "", body.Gravity ? body.GravityScale : 0f, 0, 10 );
	}

	public static string Category( BaseCombatWeapon gun )
	{
		if ( gun is CameraWeapon || gun is Physgun || gun is Toolgun || gun is ScreenWeapon ) return "Utility";
		if ( gun is MeleeWeapon ) return "Melee";
		if ( gun is HandGrenadeWeapon || gun is RpgWeapon ) return "Explosives";
		return gun is BaseBulletWeapon ? "Ranged" : "Workshop";
	}

	public void Build( BaseCombatWeapon gun, string id, string type, bool live )
	{
		Type = type;
		Template = live ? null : gun;
		Item.Id = id;
		Item.Icon = id;
		Item.Name = gun.DisplayName;
		if ( string.IsNullOrWhiteSpace( Item.Name ) || Item.Name.StartsWith( "#" ) || Item.Name.Length > 512 || SuperuserPrefixTemplate.HasControl( Item.Name ) )
			Item.Name = gun.GameObject.Name;
		Item.Category = Category( gun );
		var utility = Item.Category == "Utility";
		var melee = Item.Category == "Melee";
		var grenade = gun is HandGrenadeWeapon;
		var rocket = gun is RpgWeapon;
		var bullet = !utility && !melee && !rocket && !grenade;
		Stat( gun, "inventory.preferredslot", "slot", "Preferred slot on pickup", "PreferredSlot", -1, 9 );
		Stat( gun, "inventory.order", "slotorder", "Order in shared slots", "SlotOrder", 0, 1000 );
		Stat( gun, "inventory.value", "weight", "Auto-switch priority", "Value", -1000, 1000 );
		Stat( gun, "inventory.droppable", "droppable", "Allow dropping", "CanBeDropped", 0, 1 );
		Stat( gun, "handling.deploy", "deploy", "Draw time (s)", "DeployTime", 0, 15 );
		Add( "handling.holster", "holster", "Holster delay before drawing (s)", "", 0f, 0, 10 );
		Add( "movement.walk", "walk", "Walk speed ×", "", 1f, 0.05, 3 );
		if ( gun is IronSightsWeapon || gun is SniperWeapon ) Add( "movement.aim", "adsspeed", "ADS speed ×", "", 1f, 0.05, 3 );
		if ( !utility )
		{
			Magazine( gun );
			Add( "handling.sprint", "sprint", "Sprint-to-fire delay (s)", "", 0f, 0, 5 );
		}
		if ( bullet || rocket )
		{
			Stat( gun, "primary.delay", "delay", "Fire delay (s)", "PrimaryDelay", 0.02, 30 );
			var forcedSemi = gun is UspWeapon || gun is RevolverWeapon || gun is Colt1911Weapon || gun is ShotgunWeapon || gun is SniperWeapon;
			var mode = Add( "primary.mode", "firemode", "Trigger mode", "", !forcedSemi && gun.PrimaryAutomatic ? "Auto" : "Semi", 0, 0 );
			mode.Info.Choices.Add( "Auto" );
			mode.Info.Choices.Add( "Semi" );
			mode.Info.Choices.Add( "Burst" );
			Add( "primary.burst", "burst", "Shots per burst", "", 3, 2, 12 );
		}
		if ( bullet || melee )
		{
			Add( "damage.head", "head", "Player headshot ×", "", 2f, 0, 20 );
			Add( "damage.limb", "limb", "Limb damage ×", "", 1f, 0, 20 );
		}
		if ( bullet ) Hitscan( gun );
		if ( gun is BaseSandboxWeapon sandbox && (melee || bullet || rocket) )
		{
			Axis( "recoil.pitch", "recoil", "recoilmax", "Aim pitch", "RecoilPitch", sandbox.RecoilPitch, true );
			Axis( "recoil.yaw", "yawmin", "yawmax", "Aim yaw", "RecoilYaw", sandbox.RecoilYaw, true );
		}
		if ( melee )
		{
			Stat( gun, "melee.damage", "damage", "Melee damage", "Damage", 0, 10000 );
			Stat( gun, "melee.delay", "delay", "Hit cooldown (s)", "SwingDelay", 0.02, 30 );
			Stat( gun, "melee.miss", "miss", "Miss cooldown (s)", "MissSwingDelay", 0.02, 30 );
			Stat( gun, "melee.range", "range", "Melee reach", "Range", 1, 2048 );
			Stat( gun, "melee.radius", "radius", "Swing radius", "SwingRadius", 0, 128 );
			Stat( gun, "melee.force", "force", "Swing impulse", "SwingForce", 0, 100000 );
			Stat( gun, "melee.automatic", "automatic", "Hold to swing", "PrimaryAutomatic", 0, 1 );
		}
		if ( gun is HandGrenadeWeapon hand )
		{
			Stat( gun, "grenade.damage", "damage", "Blast damage", "MaxDamage", 0, 10000 );
			Stat( gun, "grenade.force", "force", "Blast force ×", "Force", 0, 50 );
			Stat( gun, "grenade.radius", "radius", "Blast radius", "Radius", 1, 4096 );
			Stat( gun, "grenade.fuse", "fuse", "Fuse time (s)", "Lifetime", 0.1, 60 );
			Stat( gun, "grenade.speed", "speed", "Throw speed", "ThrowPower", 1, 10000 );
			Explosive( hand.Prefab, false );
		}
		if ( gun is RpgWeapon rpg )
		{
			Stat( gun, "projectile.speed", "speed", "Rocket speed", "ProjectileSpeed", 1, 20000 );
			Explosive( rpg.ProjectilePrefab, false );
		}
		if ( gun is Mp5Weapon launcher )
		{
			Stat( gun, "secondary.speed", "secondaryspeed", "Grenade launch speed", "GrenadeSpeed", 1, 3500 );
			Stat( gun, "secondary.grenades", "secondaryreserve", "Starting grenades", "StartingGrenades", 0, 1000 );
			Explosive( launcher.GrenadePrefab, true );
		}
		if ( gun is Mp5Weapon || gun.SecondaryAmmoType is not null || gun.SecondaryClipSize > 0 ) Stat( gun, "secondary.delay", "secondarydelay", "Secondary delay (s)", "SecondaryDelay", 0.02, 60 );
		if ( gun is Mp5Weapon || gun is FistsWeapon || gun.SecondaryAmmoType is not null || gun.SecondaryClipSize > 0 ) Stat( gun, "secondary.automatic", "secondaryauto", "Hold for secondary", "SecondaryAutomatic", 0, 1 );
		if ( bullet || melee )
		{
			Stat( gun, "npc.usable", "npcusable", "Usable by NPCs", "UsableByNpcs", 0, 1 );
			Stat( gun, "npc.minrange", "npcnear", "NPC minimum range", "Npc.MinRange", 0, 65536 );
			Stat( gun, "npc.maxrange", "npcfar", "NPC maximum range", "Npc.MaxRange", 0, 65536 );
			Stat( gun, "npc.burstmin", "npcburstmin", "NPC minimum burst", "Npc.BurstMin", 1, 64 );
			Stat( gun, "npc.burstmax", "npcburstmax", "NPC maximum burst", "Npc.BurstMax", 1, 64 );
			Stat( gun, "npc.restmin", "npcrestmin", "NPC minimum rest (s)", "Npc.RestMin", 0, 60 );
			Stat( gun, "npc.restmax", "npcrestmax", "NPC maximum rest (s)", "Npc.RestMax", 0, 60 );
			Stat( gun, "npc.spread", "npcspread", "NPC spread ×", "Npc.SpreadScale", 0, 20 );
			Stat( gun, "npc.pickup", "npcpickup", "NPC pickup", "Npc.CanBePickedUp", 0, 1 );
		}
	}
}
