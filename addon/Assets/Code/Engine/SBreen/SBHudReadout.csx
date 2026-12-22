/// <summary>Client-only sample of the game's current HUD. Neither the VM nor the network receives these values.</summary>
public class SBHudReadout
{
	public bool Vitals;
	public bool Ammunition;
	public int Health;
	public int MaxHealth;
	public int Armor;
	public int MaxArmor;
	public int Ammo;
	public int ClipSize;
	public int Reserve;
	public int Secondary;
	public int Clip;
	public float Speed;
	public Vector3 Position;
	public string Weapon = "";
	public string LookingAt = "";

	// Independent of Sample: a replacement still needs the values it has hidden.
	public virtual bool Available( string name ) => true;
	public virtual bool Local( Scene scene ) => Sample( scene );

	public virtual bool Sample( Scene scene ) => Vitals || Ammunition;
}
