/// <summary>Approval cannot be inferred from the script's label or a server-supplied argument.</summary>
public static class SBGuiPolicy
{
	public static bool Review( SBHandler handler )
	{
		if ( handler is null ) return true;
		if ( handler.Perm == "" ) return false;
		if ( handler.Immunity || handler.ReviewAction || handler.OpensLogs || handler.SendsPrivate || handler.WritesStyle || handler.WritesStats
			|| handler.Bulk || handler.BulkAction != "" || handler.PropAction != "" || handler.ObservationAction != "" || handler.SessionAction != "" ) return true;
		foreach ( var arg in handler.Args ) if ( arg.Type == "player" || arg.Type == "players" ) return true;
		return false;
	}

	public static bool SameTargets( List<string> before, List<string> after )
	{
		if ( before.Count != after.Count ) return false;
		for ( int i = 0; i < before.Count; i++ ) if ( before[i] != after[i] ) return false;
		return true;
	}

	public static string Warning( SBHandler handler, string target )
	{
		var ops = handler.ReviewOperations;
		if ( ops.Count == 0 ) return target == "" ? "This command uses staff authority." : "This command targets " + target + ".";
		if ( ops.Count == 1 )
		{
			var who = target == "" ? "a player" : target;
			if ( ops[0] == "bans.ban" ) return "This will ban " + who + ".";
			if ( ops[0] == "players.kick" || ops[0] == "people.kick" ) return "This will kick " + who + ".";
			if ( ops[0] == "server.lock" ) return "This will lock the server.";
		}
		return "This command can: " + string.Join( ", ", ops ) + ".";
	}

	public static bool Visible( SBGuiDefinition definition, bool hud, bool replace, bool chat, bool board, bool input, bool tags, string surface = "" )
	{
		if ( !hud ) return false;
		foreach ( var area in definition.Replaces )
		{
			if ( surface != "" && definition.Targets.ContainsKey( area ) && definition.Targets[area] != surface ) continue;
			if ( area == "chat" ) { if ( !chat || !input ) return false; }
			else if ( area == "scoreboard" ) { if ( !board || !input ) return false; }
			else if ( area == "nameplates" ) { if ( !tags ) return false; }
			else if ( !replace ) return false;
		}
		return true;
	}
}
