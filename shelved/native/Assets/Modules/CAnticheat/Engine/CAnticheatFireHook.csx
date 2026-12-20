/// <summary>
/// Put on each player's body by the host itself (never networked or saved): hears the player's weapons attack (the
/// engine posts each volley to the weapon's object and its ancestors on every machine) and records the fire in the
/// player's history, aimed along the weapon's aim ray as the host sees it.
/// </summary>
public sealed class CAnticheatFireHook : Component, BaseCombatWeapon.IEvents
{
	public CAnticheatModule Module { get; set; }

	public void OnWeaponEvent( BaseCombatWeapon weapon, string name )
	{
		var module = Module;
		if ( module is null || name != "attack" || weapon is null || !weapon.IsValid() ) return;
		module.Attacked( GameObject, weapon );
	}

	/// <summary>Bind to the body, not an enclosing seat or vehicle shared by multiple players.</summary>
	public static CAnticheatFireHook Attach( GameObject player, CAnticheatModule module )
	{
		var hook = player.Components.Get<CAnticheatFireHook>();
		if ( hook is null )
		{
			hook = player.Components.Create<CAnticheatFireHook>();
			hook.Flags = hook.Flags | ComponentFlags.NotNetworked | ComponentFlags.NotSaved;
		}

		hook.Module = module;
		return hook;
	}
}
