/// <summary>Sample the local finished frame, including its visibility choices. Never write back to Sandbox.</summary>
public sealed class SBHudSandbox : SBHudReadout
{
	VitalsSection _section;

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
