public sealed class SuCalInherited : BaseCombatWeapon
{
	public object Read( BaseCombatWeapon weapon ) => weapon.NextPrimaryFire; // expect SCR_MEMBER
	public object Missing() => this.NoSuchMember; // expect SCR_MEMBER // expect SCR_BIND
	public object Ok() => NextPrimaryFire;
}
