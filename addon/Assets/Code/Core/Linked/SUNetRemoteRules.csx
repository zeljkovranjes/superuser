/// <summary>
/// What of Superuser works on another linked server: its menu sections, and how each command gets there. Everything not on a
/// list here is refused, so a new section, a new command and every module's command stay local until someone adds them.
/// </summary>
public static class SUNetRemoteRules
{
	public const string LocalOnly = "Local server only";
	public const string NotRemote = "Not available remotely";

	/// <summary>What one staff member can queue at once in a settings change.</summary>
	public const int MostSettings = 50;

	/// <summary>The menu sections that can show another server. The network's own is the same everywhere.</summary>
	public static bool Section( string id ) => id == "home" || id == "players" || id == "bans" || id == "logs" || id == "ranks" || id == "modules" || id == "server" || id == "settings" || id == "network";

	/// <summary>
	/// The queue's action a command travels as: "run_command" for player moderation (covered by one Steam sign-in), the ones that
	/// are confirmed one by one, or "" for a command that can't be used on another server. The network's log keeps every line
	/// and its result, so nothing that writes or shows staff notes (note, history) is here.
	/// </summary>
	public static string Action( string command )
	{
		switch ( command )
		{
			case "ban":
			case "unban":
			case "gag":
			case "ungag":
			case "warn":
			case "unwarn":
			case "punish": return "run_command";
			case "kick": return "kick_player";
			case "announce": return "broadcast_message";
			case "restartserver": return "restart_server";
			case "changemap": return "change_map";
			case "module": return "toggle_module";
			case "set":
			case "reset": return "change_settings";
			case "rank":
			case "group":
			case "user": return "change_rank";
		}
		return "";
	}

	/// <summary>Whether a line of run_command may run here: checked by the server that runs it, whatever the sender checked.</summary>
	public static bool Runs( string command ) => Action( command ) == "run_command";

	/// <summary>Whether a rank change names the owner rank. Rank commands read it in any case, so this does too.</summary>
	public static bool NamesOwner( List<string> tokens )
	{
		foreach ( var token in tokens )
			if ( token.Trim().ToLowerInvariant() == SuperuserGroup.OwnerId ) return true;
		return false;
	}

	/// <summary>Why a command or player action can't be used on another server, "" when it can.</summary>
	public static string Why( string command )
	{
		if ( Action( command ) != "" || command == "unban" || command == "logs" ) return "";
		switch ( command )
		{
			// These need the staff member or the player's body in the same world
			case "spectate":
			case "unspectate":
			case "goto":
			case "bring":
			case "return":
			case "tp":
			case "teleport":
			case "freeze":
			case "unfreeze":
			case "slay":
			case "respawn":
			case "jail":
			case "unjail":
			case "hp":
			case "noclip":
			case "vanish":
			case "unvanish": return LocalOnly;
		}
		return NotRemote;
	}

	/// <summary>The lists of the menu's host another server answers: nothing with an address, a report, a private note or a picture.</summary>
	public static bool List( string list )
	{
		switch ( list )
		{
			case "players":
			case "recent":
			case "seen":
			case "restrictions":
			case "profile":
			case "history":
			case "ranks":
			case "rank":
			case "members":
			case "user":
			case "permissions":
			case "granted":
			case "rankaccess":
			case "maps":
			case "modules":
			case "module": return true;
		}
		return false;
	}

	/// <summary>Whether an outcome of this command may be read from another server (its message holds nothing private).</summary>
	public static bool Activity( string command ) => Action( command ) != "" || command == "join";

	/// <summary>Whether a setting may be seen and changed from another server. Owners' own settings and anything that looks like a secret never leave.</summary>
	public static bool Setting( string key, bool ownersOnly )
	{
		if ( ownersOnly || key.StartsWith( "network." ) ) return false;
		foreach ( var word in new string[] { "secret", "token", "password", "webhook", "apikey", "api_key" } )
			if ( key.Contains( word ) ) return false;
		return true;
	}

	/// <summary>A queued command in a few words, for the status line and the log.</summary>
	public static string Describe( string action, JsonObject payload )
	{
		switch ( action )
		{
			case "change_map": return "Change map to " + SUNetJson.Text( payload, "map" );
			case "restart_server": return "Restart";
			case "toggle_module": return (SUNetJson.Flag( payload, "enabled" ) ? "Turn on " : "Turn off ") + SUNetJson.Text( payload, "module" );
			case "kick_player": return "Kick " + SUNetJson.Text( payload, "steam" );
			case "broadcast_message": return "Announce: " + SUNetJson.Text( payload, "text" );
			case "run_command": return "/" + SUNetJson.Text( payload, "line" );
			case "change_staff": return SUNetJson.Text( payload, "rank" ) == "" ? "Remove a network rank" : "Give the network rank " + SUNetJson.Text( payload, "rank" );
			case "change_config": return "Change the network's settings";
			case "revoke_server": return "Remove " + SUNetJson.Text( payload, "name" ) + " from the network";
			case "revoke_punishment": return SUNetJson.Text( payload, "name" ) == "" ? "Undo a punishment on every server" : $"Undo the punishment of {SUNetJson.Text( payload, "name" )} on every server";
			case "end_session": return "End the remote session of " + SUNetJson.Text( payload, "name" );
			case "change_settings":
				var changes = SUNetJson.List( payload, "changes" );
				if ( changes is null || changes.Count == 0 ) return "Change settings";
				return changes.Count == 1 ? "Change " + SUNetJson.TextOf( changes[0][0] ) : $"Change {changes.Count} settings";
			case "change_rank": return "/" + SUNetJson.Text( payload, "command" ) + " " + string.Join( " ", SUNetJson.Texts( SuperuserRemoteReply.Field( payload, "arguments" ), 8 ) );
		}
		return action;
	}
}
