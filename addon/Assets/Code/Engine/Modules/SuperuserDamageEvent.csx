/// <summary>Addon API. Damage that is about to be dealt. Superuser.Cancel() stops it; changing how much isn't possible here.</summary>
public sealed class SuperuserDamageEvent
{
	/// <summary>The object that is hurt.</summary>
	public GameObject Victim { get; private set; }

	/// <summary>Who or what is responsible, or null.</summary>
	public GameObject Attacker { get; private set; }

	/// <summary>The weapon, or null when the game named none.</summary>
	public GameObject Weapon { get; private set; }

	/// <summary>How much, before armour.</summary>
	public float Amount { get; private set; }

	/// <summary>Where it hit, in the world.</summary>
	public Vector3 Position { get; private set; }

	internal SuperuserDamageEvent( Component.IDamageable.DamageEvent damage )
	{
		Victim = damage.Victim;
		Attacker = damage.Instigator;
		Amount = damage.AcceptedDamage;
		var info = damage.DamageInfo;
		if ( info is null ) return;
		Weapon = info.Weapon;
		Position = info.Position;
	}
}
