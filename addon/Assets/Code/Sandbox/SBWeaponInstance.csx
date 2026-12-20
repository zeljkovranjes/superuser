/// <summary>Only fields in the patch are owned. Preserve the exact previous values, including local add-on changes.</summary>
public sealed class SBWeaponInstance
{
	public BaseCombatWeapon Gun;
	public SBWeaponPlan Plan;
	Dictionary<string, object> _before = new Dictionary<string, object>();
	float _spread;
	float _reload;
	bool _adjustSpread;
	bool _adjustReload;
	bool _automatic;
	bool _adjustTrigger;

	public void Apply( BaseCombatWeapon gun, SBWeaponPlan plan )
	{
		Gun = gun;
		Plan = plan;
		foreach ( var id in plan.Values.Keys )
		{
			var binding = plan.Schema.Fields[id];
			if ( binding.Path is null ) continue;
			var current = binding.Read( gun );
			var desired = plan.Values[id];
			// A late join snapshot can already contain the host's overridden [Property] value.
			var applied = current.Equals( desired );
			_before.Add( id, applied && !SuperuserHost.IsHostMachine() ? binding.Original : current );
			if ( !applied ) binding.Write( gun, plan.Schema.Template, desired );
		}
		if ( plan.Mode != "" )
		{
			_adjustTrigger = true;
			_automatic = gun.PrimaryAutomatic;
			if ( !SuperuserHost.IsHostMachine() && plan.Schema.Template is not null ) _automatic = plan.Schema.Template.PrimaryAutomatic;
			gun.PrimaryAutomatic = plan.Mode != "Semi";
		}
		_adjustSpread = plan.Has( "spread.moving" ) || plan.Has( "spread.air" ) || plan.Has( "spread.scope" );
		_adjustReload = plan.Has( "reload.tactical" ) || plan.Has( "reload.empty" );
		_spread = gun.SpreadScale;
		_reload = gun.ReloadTime;
		if ( plan.Contextual ) Context();
	}

	public static bool Aiming( BaseCombatWeapon gun ) => gun is IronSightsWeapon iron && iron.IsAiming || gun is SniperWeapon scope && scope.IsScoped;

	public void Context()
	{
		if ( _adjustReload && !Gun.IsReloading )
		{
			var time = Plan.Number( Gun.Clip1 == 0 ? "reload.empty" : "reload.tactical", _reload );
			if ( Gun.ReloadTime != time ) Gun.ReloadTime = time;
		}
		if ( !_adjustSpread ) return;
		var scale = _spread;
		var inventory = Gun.Inventory as PlayerInventory;
		if ( inventory is not null && inventory.IsValid() && inventory.ActiveWeapon == Gun && inventory.Player.IsValid() )
		{
			var controller = inventory.Player.Controller;
			if ( controller is not null && controller.IsValid() )
			{
				if ( !controller.IsOnGround ) scale *= Plan.Number( "spread.air", 1f );
				else if ( controller.Velocity.WithZ( 0f ).Length > 5f ) scale *= Plan.Number( "spread.moving", 1f );
				if ( Aiming( Gun ) ) scale *= Plan.Number( "spread.scope", 1f );
			}
		}
		if ( Gun.SpreadScale != scale ) Gun.SpreadScale = scale;
	}

	// Periodic reconciliation handles network refreshes and re-equips without reapplying one-shot state (ammo).
	public void Refresh()
	{
		if ( _adjustTrigger && Gun.PrimaryAutomatic != (Plan.Mode != "Semi") ) Gun.PrimaryAutomatic = Plan.Mode != "Semi";
		foreach ( var id in _before.Keys )
		{
			if ( id == "reload.time" && _adjustReload ) continue;
			var binding = Plan.Schema.Fields[id];
			var desired = Plan.Values[id];
			if ( !binding.Read( Gun ).Equals( desired ) ) binding.Write( Gun, Plan.Schema.Template, desired );
		}
	}

	public void ClampClip()
	{
		if ( !SuperuserHost.IsHostMachine() ) return;
		if ( Plan.Has( "ammo.clipmaxsize" ) && Gun.Clip1 > Gun.ClipMaxSize ) Gun.Clip1 = Gun.ClipMaxSize;
		if ( Plan.Has( "secondary.clipsize" ) && Gun.Clip2 > Gun.SecondaryClipSize ) Gun.Clip2 = Gun.SecondaryClipSize;
	}

	public string Restore()
	{
		if ( Gun is null || !Gun.IsValid() || Gun.GameObject.IsDestroyed ) return "";
		if ( _adjustTrigger ) Gun.PrimaryAutomatic = _automatic;
		if ( _adjustSpread ) Gun.SpreadScale = _spread;
		if ( _adjustReload ) Gun.ReloadTime = _reload;
		var problem = "";
		foreach ( var id in _before.Keys )
		{
			try
			{
				var binding = Plan.Schema.Fields[id];
				if ( !binding.Read( Gun ).Equals( _before[id] ) ) binding.Write( Gun, Plan.Schema.Template, _before[id] );
			}
			catch ( Exception e ) { problem = "Could not restore " + id + ": " + e.Message; Log.Warning( "Superuser: " + problem ); }
		}
		return problem;
	}
}
