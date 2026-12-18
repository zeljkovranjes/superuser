/// <summary>
/// What area rules need from the game beyond the engine: spawning, tools, weapons, noclip, vehicles and hurting a
/// player. A game's support derives from this (a public parameterless constructor) and is found among the loaded
/// scripts; Sandbox's is <c>SuperuserAreasSandboxGame</c>. Without one, the rules that need it are skipped: entry,
/// safe zones, the physgun, messages and titles still work. Members name only engine types.
/// </summary>
public class SuperuserAreaGame
{
	/// <summary>On the host, once: adds the game's event listeners to <paramref name="holder"/> (never networked).</summary>
	public virtual void Attach( GameObject holder )
	{
	}

	/// <summary>The game's installed tool or weapon ids for the host's rule picker.</summary>
	public virtual List<string> Choices( bool tools ) => null;

	/// <summary>On the host: hurts a player's body (damage over time); false when the game can't.</summary>
	public virtual bool Hurt( GameObject body, int amount ) => false;

	/// <summary>On the host: whether someone holds this player's body with a physgun (entry's "may be brought in").</summary>
	public virtual bool Held( GameObject body ) => false;

	/// <summary>On this machine: where the area builder's help goes to share the game's HUD scale; null for the areas' own screen.</summary>
	public virtual Sandbox.UI.Panel HudParent( Scene scene ) => null;

	/// <summary>On every machine, at the start of each tick: keeps this machine's player out of noclip while <paramref name="blocked"/>.</summary>
	public virtual void HoldNoclip( bool blocked )
	{
	}

	/// <summary>On the host: the weapon in this body's hands, or null when none.</summary>
	public virtual GameObject Weapon( GameObject body ) => null;

	public virtual string WeaponName( GameObject weapon ) => weapon.Name;

	/// <summary>On the holder's machine: release this object if still held.</summary>
	public virtual void Release( GameObject target )
	{
	}

	/// <summary>On every machine, at the start of each tick: keeps this machine's player from firing the weapon in hand while <paramref name="blocked"/>.</summary>
	public virtual void HoldFire( bool blocked )
	{
	}
}
