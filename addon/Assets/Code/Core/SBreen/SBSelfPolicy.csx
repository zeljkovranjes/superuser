/// <summary>
/// The world actions a player may use on themself with the action's own permission: nobody outranks themself, so
/// immunity can't decide it. Confinement and its release stay out, or jailed staff could free themselves.
/// </summary>
public static class SBSelfPolicy
{
	public static bool Allows( string verb )
	{
		switch ( verb )
		{
			case "hp": case "armor": case "god": case "slay": case "respawn":
			case "teleport": case "return": case "unstuck": case "exitnoclip":
			case "movement": case "resetmovement": case "collision":
			case "cleanprops": case "freezeprops": return true;
		}
		return false;
	}

	/// <summary>The allowed actions that would end or escape another player's hold.</summary>
	public static bool Escapes( string verb )
	{
		switch ( verb )
		{
			case "slay": case "respawn": case "teleport": case "return": case "unstuck": case "movement": case "collision": return true;
		}
		return false;
	}
}
