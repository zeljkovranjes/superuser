/// <summary>Shape existing input, never invoke PrimaryAttack or fabricate a client damage claim. All normal
/// readiness, reload, permission and inventory gates still run in Sandbox. A burst stops on release/disarm.</summary>
public sealed class SBWeaponInput
{
	BaseCombatWeapon _gun;
	SBWeaponPlan _plan;
	PlayerController _moving;
	float _walk;
	float _run;
	float _scaledWalk;
	float _scaledRun;
	float _blockedUntil;
	bool _held;
	int _burst;
	bool _attempt;

	public void Start( Player player, BaseCombatWeapon gun, SBWeaponPlan plan )
	{
		if ( _gun != gun )
		{
			var wait = _plan is null ? 0f : _plan.Number( "handling.holster", 0f );
			Reset();
			_gun = gun;
			_plan = plan;
			if ( wait > 0f ) _blockedUntil = Time.Now + wait + gun.DeployTime;
		}
		var controller = player.Controller;
		if ( controller is null || !controller.IsValid() ) return;
		if ( plan is not null && plan.Handling && player.GameObject.IsRoot )
		{
			var factor = plan.Number( "movement.walk", 1f );
			if ( SBWeaponInstance.Aiming( gun ) ) factor *= plan.Number( "movement.aim", 1f );
			if ( factor != 1f )
			{
				_moving = controller;
				_walk = controller.WalkSpeed;
				_run = controller.RunSpeed;
				_scaledWalk = _walk * factor;
				_scaledRun = _run * factor;
				controller.WalkSpeed = _scaledWalk;
				controller.RunSpeed = _scaledRun;
			}
			if ( plan.Has( "handling.sprint" ) && Input.Down( "run" ) && controller.IsOnGround && controller.Velocity.WithZ( 0f ).Length > 5f )
				_blockedUntil = MathF.Max( _blockedUntil, Time.Now + plan.Number( "handling.sprint", 0f ) );
		}
		if ( Time.Now < _blockedUntil )
		{
			Input.Clear( "attack1" );
			Input.Clear( "attack2" );
			_held = false;
			return;
		}
		if ( plan is null || plan.Mode == "" ) return;
		if ( !Input.Down( "attack1" ) ) { _held = false; return; }
		if ( !_held ) _burst = (int)plan.Number( "primary.burst", 3f );
		var stop = plan.Mode == "Semi" && _held || plan.Mode == "Burst" && _burst <= 0;
		_held = true;
		if ( stop ) { Input.Clear( "attack1" ); return; }
		// Some stock pistols and shotguns override WantsPrimaryAttack with Input.Pressed regardless of PrimaryAutomatic.
		if ( gun.NextPrimaryFire <= 0f && !gun.IsReloading )
		{
			Input.SetLastAction( "attack1", false );
			_attempt = plan.Mode == "Burst" && gun.HasPrimaryAmmo();
		}
	}

	public void End()
	{
		if ( _attempt && _gun is not null && _gun.IsValid() && _gun.NextPrimaryFire > 0f ) _burst--;
		_attempt = false;
		// Put the movement/contact layer back before its own next update, including during a reset.
		if ( _moving is not null && _moving.IsValid() )
		{
			if ( _moving.WalkSpeed == _scaledWalk ) _moving.WalkSpeed = _walk;
			if ( _moving.RunSpeed == _scaledRun ) _moving.RunSpeed = _run;
		}
		_moving = null;
	}

	public void Reset()
	{
		End();
		_gun = null;
		_plan = null;
		_held = false;
		_blockedUntil = 0f;
		_burst = 0;
	}
}
