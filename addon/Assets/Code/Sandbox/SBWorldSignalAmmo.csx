/// <summary>Compare the full ammo state, not inferred spends. Switching weapon or changing hands is not a reload.</summary>
public sealed class SBWorldSignalAmmo
{
	public int Frame;
	Connection _owner;
	int _clip1;
	int _clip2;
	int _ammo1;
	int _ammo2;
	bool _reload;

	public bool Sample( int frame, Connection owner, BaseCombatWeapon gun )
	{
		var a = gun.Ammo1;
		var b = gun.Ammo2;
		var changed = Frame == frame - 1 && _owner == owner && (_clip1 != gun.Clip1 || _clip2 != gun.Clip2 || _ammo1 != a || _ammo2 != b || _reload != gun.IsReloading);
		Frame = frame;
		_owner = owner;
		_clip1 = gun.Clip1;
		_clip2 = gun.Clip2;
		_ammo1 = a;
		_ammo2 = b;
		_reload = gun.IsReloading;
		return changed;
	}
}
