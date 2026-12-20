/// <summary>Sandbox's bullet collision rules and the sight state visible to the host.</summary>
public sealed class CAnticheatSandboxWeaponView : CAnticheatWeaponView
{
	string[] _ignore = new string[] { "playercontroller", "trigger", "playerclip" };

	public override int Flags( PlayerController controller, BaseCombatWeapon weapon, bool grounded )
	{
		var flags = base.Flags( controller, weapon, grounded );
		// Iron sights sync to the host. The sniper's scope is local: don't infer it from a remote player's aim.
		if ( weapon is IronSightsWeapon sights && sights.IsAiming ) flags |= CAnticheatClipBuffer.Aiming;
		if ( weapon is SniperWeapon sniper && sniper.IsScoped ) flags |= CAnticheatClipBuffer.Aiming;
		return flags;
	}

	public override void SampleProp( BaseCombatWeapon weapon, CAnticheatPropCapture capture, CAnticheatPropBuffer buffer, double now )
	{
		if ( weapon is Physgun gun )
		{
			// The synced target is a specific rigidbody, not necessarily the root. Hovering alone isn't a grab.
			var grip = gun._state;
			if ( !grip.Active ) grip = gun._stateHovered;
			if ( (grip.Active || grip.Pulling) && grip.IsValid() && grip.Body.Active && !grip.GameObject.IsDestroyed )
			{
				if ( capture.Body != grip.Body )
				{
					capture.Bind( grip.Body );
					var mount = grip.Body.Components.Get<MountMetadata>();
					if ( mount is not null ) capture.Mount( mount.GameTitle, mount.BoundsCenter, mount.BoundsSize );
				}
				capture.Sample( buffer, now, grip.LocalOffset, grip.Pulling ? SuperuserReplayProps.Gravity : SuperuserReplayProps.Beam );
				return;
			}
		}
		base.SampleProp( weapon, capture, buffer, now );
	}

	public override SceneTrace Filter( BaseCombatWeapon weapon, SceneTrace trace )
	{
		if ( weapon is BaseBulletWeapon gun )
			return trace.IgnoreGameObjectHierarchy( gun.AimIgnoreRoot ).WithCollisionRules( "bullet" ).WithoutTags( _ignore );
		return base.Filter( weapon, trace );
	}
}
