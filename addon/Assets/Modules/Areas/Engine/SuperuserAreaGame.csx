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

	/// <summary>On the host: the weapon in this body's hands as "name|prefab path", or "" when none.</summary>
	public virtual string Weapon( GameObject body ) => "";

	/// <summary>On every machine, at the start of each tick: keeps this machine's player from firing the weapon in hand while <paramref name="blocked"/>.</summary>
	public virtual void HoldFire( bool blocked )
	{
	}
}
