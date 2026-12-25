/// <summary>Read-only game state. Weapon and entity keys are scoped to the existing per-module world view.</summary>
public static class SBObservationSandbox
{
	public static string Read( SBWorldSignalSandbox view, SBValue target, string field )
	{
		var player = view.Pawn( target );
		if ( player is null || SBMotion.Visible( view.Script, player.Network.Owner ) is null ) return "";
		if ( field == "maxHealth" ) return player.Health >= 1f ? SBWorldSignalSandbox.Number( player.MaxHealth ) : "";
		var inventory = player.Components.Get<PlayerInventory>();
		var gun = inventory?.ActiveWeapon;
		if ( field == "held" )
		{
			var hand = player.Components.Get<PlayerCarry>();
			if ( hand is not null && hand.IsCarrying ) return view.Objects.Observe( hand.Held );
		}
		if ( gun is null || !gun.IsValid() || !view.Objects.Visible( gun.GameObject ) || view.Hidden( gun.Network.Owner ) ) return "";
		if ( field == "weapon" ) return view.Objects.Observe( gun.GameObject );
		if ( field == "weaponVisual" ) return SBWorldSignalCombat.Held( view, player, gun );
		if ( field == "tool" ) return gun is Toolgun tool ? SBWorldSignalSandbox.Label( tool.GetCurrentMode()?.Name ) : "";
		if ( field.StartsWith( "weapon" ) )
		{
			var part = field == "weaponModel" ? "path" : field == "weaponHold" ? "hold" : field == "weaponRelative" ? "relative"
				: field == "weaponPosition" ? "position" : field == "weaponRotation" ? "rotation" : field == "weaponScale" ? "scale" : field == "weaponScaleRaw" ? "scaleRaw" : "";
			return part == "" ? "" : SBWorldSignalCombat.Model( view, gun.GameObject, gun, part );
		}
		if ( gun is not Physgun beam ) return "";
		var grip = beam._state;
		if ( !grip.Active && !grip.Pulling ) return field == "beam" || field == "pulling" ? "false" : "";
		if ( !grip.IsValid() || !view.Objects.Visible( grip.GameObject ) ) return "";
		if ( field == "held" ) return view.Objects.Observe( grip.GameObject );
		if ( field == "beam" ) return SBWorldSignalSandbox.Bool( grip.Active );
		if ( field == "pulling" ) return SBWorldSignalSandbox.Bool( grip.Pulling );
		if ( field == "contact" ) return SBWorldSignalSandbox.Point( grip.EndPoint );
		if ( field == "beamStart" ) return SBWorldSignalSandbox.Point( gun.GetMuzzleTransform().Position );
		return "";
	}

	public static string InputState( Connection owner, string action )
	{
		// Connection.Down returns false for an absent command too. No camera sample means no usable command context.
		if ( owner is null || !owner.AimAngles.HasValue ) return "";
		return SBWorldSignalSandbox.Bool( owner.Down( action ) );
	}

	public static string Weapon( SBWorldSignalSandbox view, BaseCombatWeapon gun, string field )
	{
		switch ( field )
		{
			case "package":
				var path = SBGameExports.Path( gun.GameObject );
				if ( path == "" || path.StartsWith( "mount://" ) || !view.Scan() ) return "";
				return SBWorldSignalSandbox.Label( Cloud.ResolvePrimaryAsset( path )?.FullIdent );
			case "category": return SBWeaponSchema.Category( gun );
			case "class": case "headMultiplier": case "penetration":
				return view.Adapter.Weapons?.Observation( gun, field ) ?? "";
			case "kind":
				if ( gun is Toolgun || gun is Physgun ) return "tool";
				if ( gun is MeleeWeapon ) return "melee";
				if ( gun is RpgWeapon || gun is HandGrenadeWeapon ) return "projectile";
				return gun is BaseBulletWeapon ? "hitscan" : "";
			case "primaryDown": case "secondaryDown":
				if ( !SBMotion.PrivateRead( view.Script ) || gun.Inventory is not PlayerInventory inventory || inventory.ActiveWeapon != gun
					|| inventory.Player is null || inventory.Player.Network.Owner != gun.Network.Owner || SBMotion.Visible( view.Script, gun.Network.Owner ) is null ) return "";
				return InputState( gun.Network.Owner, field == "primaryDown" ? "attack1" : "attack2" );
			case "automatic": return SBWorldSignalSandbox.Bool( gun.PrimaryAutomatic );
			case "secondaryAutomatic": return SBWorldSignalSandbox.Bool( gun.SecondaryAutomatic );
			case "spreadRecovery": return SBWorldSignalSandbox.Number( gun.Ballistics.SpreadRecovery );
			case "spreadCurrent":
				var spread = gun.CurrentSpread;
				return SBWorldSignalSandbox.Point( new Vector3( spread.x, spread.y, 0f ) );
			case "adsScale": return gun is IronSightsWeapon sights ? SBWorldSignalSandbox.Number( sights.IronSightsFireScale ) : "";
			case "recoil": case "recoilYaw":
				if ( gun is not BaseSandboxWeapon sandbox ) return "";
				var recoil = field == "recoil" ? sandbox.RecoilPitch : sandbox.RecoilYaw;
				return SBWorldSignalSandbox.Point( new Vector3( recoil.x, recoil.y, 0f ) );
			case "reloadTime": return SBWorldSignalSandbox.Number( gun.ReloadTime );
			case "speed":
				if ( gun is RpgWeapon rocket ) return SBWorldSignalSandbox.Number( rocket.ProjectileSpeed );
				return gun is HandGrenadeWeapon grenade ? SBWorldSignalSandbox.Number( grenade.ThrowPower ) : "";
		}
		return "";
	}

	// A volley's ragdoll impulse contains only the last pellet's bone. Never pair it with a different hit's point.
	public static string Bone( SBWorldSignalSandbox view, GameObject victim, DamageInfo info, string field )
	{
		var hit = info.Hitbox;
		if ( hit is null || hit.Bone is null || !view.Objects.Visible( hit.GameObject ) || !view.Objects.Visible( victim ) || hit.GameObject.Root != victim.Root ) return "";
		var name = hit.Bone.Name;
		if ( field == "bone" ) return SBWorldSignalSandbox.Label( name );
		if ( !info.Position.IsFinite || string.IsNullOrEmpty( name ) ) return "";
		var rig = victim.Components.Get<PlayerController>()?.Renderer ?? victim.Components.Get<ModelHitboxes>()?.Renderer;
		if ( rig is null || !rig.IsValid() || !view.Objects.Visible( rig.GameObject ) || rig.Model is null || rig.Model.Bones.GetBone( name ) != hit.Bone ) return "";
		if ( !rig.TryGetBoneTransform( name, out var pose ) || pose.Scale.x == 0f || pose.Scale.y == 0f || pose.Scale.z == 0f ) return "";
		return SBWorldSignalSandbox.Point( SuperuserReplayProps.LocalPoint( pose, info.Position ) );
	}
}
