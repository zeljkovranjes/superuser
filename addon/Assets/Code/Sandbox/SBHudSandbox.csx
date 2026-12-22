/// <summary>Sample the local finished frame, including its visibility choices. Never write back to Sandbox.</summary>
public sealed class SBHudSandbox : SBHudReadout
{
	VitalsSection _section;

	public override bool Local( Scene scene )
	{
		var player = Player.FindLocalPlayer();
		Health = 0;
		Armor = 0;
		Clip = 0;
		ClipSize = 0;
		Reserve = 0;
		Ammo = 0;
		Speed = 0f;
		Position = Vector3.Zero;
		Weapon = "";
		LookingAt = "";
		if ( !player.IsValid() || player.Scene != scene || !player.Active ) return false;
		Position = player.WorldPosition.IsFinite ? player.WorldPosition : Vector3.Zero;
		Health = float.IsFinite( player.Health ) ? (int)player.Health : 0;
		Armor = float.IsFinite( player.Armour ) ? (int)player.Armour : 0;
		var body = player.Controller?.Body;
		if ( body.IsValid() && float.IsFinite( body.Velocity.Length ) ) Speed = body.Velocity.Length;
		var gun = player.GetComponent<PlayerInventory>()?.ActiveWeapon;
		if ( gun.IsValid() )
		{
			Weapon = SBWorldSignalSandbox.Label( gun.GameObject.Name );
			if ( gun.UsesAmmo )
			{
				Clip = gun.UsesClips ? gun.Clip1 : 0;
				ClipSize = gun.UsesClips ? gun.ClipMaxSize : 0;
				Reserve = gun.Ammo1;
				Ammo = gun.UsesClips ? Clip : Reserve;
			}
		}
		var aim = SBLeaseSpace.Aim( player );
		if ( aim is not null && aim.Target.Active )
		{
			var who = aim.Target.Network.Owner;
			var host = SuperuserHost.Find( scene );
			if ( who is not null && host is not null && !host.Vanish.IsOnlineVanished( who ) ) LookingAt = SuperuserHostState.PlayerId( who ) ?? "";
		}
		return true;
	}

	public override bool Sample( Scene scene )
	{
		if ( _section is null || !_section.Canvas.IsValid )
		{
			var layer = scene.Get<HudLayer>();
			if ( !layer.IsValid() || layer.Canvas is null || !layer.Canvas.IsValid ) return false;
			_section = layer.Canvas.Section<VitalsSection>( false );
			if ( _section is null ) return false;
		}
		if ( _section.Hidden ) return false;
		var player = Player.FindLocalPlayer();
		if ( !player.IsValid() ) return false;
		var frame = _section.Data;
		Vitals = frame.ShowVitals;
		Ammunition = frame.ShowAmmo;
		if ( Vitals )
		{
			Health = frame.Health;
			MaxHealth = frame.MaxHealth;
			Armor = frame.Armour;
			MaxArmor = (int)player.MaxArmour;
		}
		if ( Ammunition )
		{
			Ammo = frame.UsesClips ? frame.Clip : frame.Reserve;
			ClipSize = frame.UsesClips ? frame.ClipMaxSize : 0;
			Reserve = frame.UsesClips ? frame.Reserve : -1;
			Secondary = frame.HasSecondary ? frame.Secondary : -1;
		}
		return true;
	}
}
