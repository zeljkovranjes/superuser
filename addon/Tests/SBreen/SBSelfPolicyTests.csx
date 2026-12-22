public static class SBSelfPolicyTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		foreach ( var verb in new[] { "hp", "armor", "god", "slay", "respawn", "teleport", "return", "unstuck", "exitnoclip", "movement", "resetmovement", "collision", "cleanprops", "freezeprops" } )
			if ( !SBSelfPolicy.Allows( verb ) ) failures.Add( "Refused on yourself: " + verb );
		// A jailed or punished staff member must never be able to undo it, and an unknown action is never allowed.
		foreach ( var verb in new[] { "freeze", "unfreeze", "jail", "release", "kick", "ban", "warn", "gag", "ungag", "goto", "bring", "", "HP" } )
			if ( SBSelfPolicy.Allows( verb ) ) failures.Add( "Allowed on yourself: " + verb );
		foreach ( var verb in new[] { "slay", "respawn", "teleport", "return", "unstuck", "movement", "collision" } )
			if ( !SBSelfPolicy.Escapes( verb ) ) failures.Add( "Can escape a hold: " + verb );
		return failures;
	}
}
