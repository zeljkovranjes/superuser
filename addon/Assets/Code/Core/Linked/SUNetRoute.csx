/// <summary>
/// Turns the command lines a menu sends for another server into one queued command. Only what
/// <see cref="SUNetRemoteRules"/> lists gets through.
/// </summary>
public static class SUNetRoute
{
	const string RankFlag = "--rank";
	const string AddFlag = "--add";
	const string RemoveFlag = "--remove";

	/// <summary>
	/// Fills <paramref name="order"/> from <paramref name="lines"/>: one command, or several changed settings.
	/// <paramref name="seen"/> holds the value the staff member saw of each. "" when it can be sent, else why not.
	/// </summary>
	public static string Read( SUNetOrder order, List<string> lines, List<string> seen )
	{
		if ( lines.Count == 0 ) return "Type a command.";
		var changes = new JsonArray();
		for ( var i = 0; i < lines.Count; i++ )
		{
			var line = SuperuserTokenizer.Tokenize( lines[i].StartsWith( "/" ) ? lines[i].Substring( 1 ) : lines[i] );
			if ( !line.IsSuccess ) return line.Error;
			if ( line.Tokens.Count == 0 ) return "Type a command.";
			var one = new SUNetOrder();
			var problem = Command( one, line.Tokens, i < seen.Count ? seen[i] : "" );
			if ( problem != "" ) return problem;
			if ( lines.Count > 1 && one.Action != "change_settings" ) return "Send one command at a time.";
			order.Action = one.Action;
			order.Payload = one.Payload;
			if ( one.Action != "change_settings" ) return "";
			var list = SUNetJson.List( one.Payload, "changes" );
			for ( var c = 0; c < list.Count; c++ ) changes.Add( list[c].DeepClone() );
		}
		order.Payload = new JsonObject();
		order.Payload["changes"] = changes;
		return "";
	}

	/// <summary>One command. <paramref name="seen"/>: for a setting, the value the staff member saw.</summary>
	public static string Command( SUNetOrder order, List<string> tokens, string seen )
	{
		var name = tokens[0].ToLowerInvariant();
		var action = SUNetRemoteRules.Action( name );
		if ( action == "" )
		{
			var why = SUNetRemoteRules.Why( name );
			return why == SUNetRemoteRules.LocalOnly ? $"/{name} works only on the server you are on." : $"/{name} can't be used on another server.";
		}
		order.Action = action;
		var payload = new JsonObject();
		order.Payload = payload;
		// A kick by name is left to the other server, which knows who is there
		if ( action == "run_command" || action == "kick_player" && !(tokens.Count > 1 && SuperuserSteamId.IsValid( tokens[1] )) )
		{
			order.Action = "run_command";
			payload["line"] = JsonValue.Create( SuperuserTokenizer.Join( tokens, 0 ) );
			return SUNetJson.Text( payload, "line" ).Length <= 512 ? "" : "That command is too long.";
		}
		if ( action == "kick_player" )
		{
			payload["steam"] = JsonValue.Create( tokens[1] );
			if ( tokens.Count > 2 ) payload["reason"] = JsonValue.Create( string.Join( " ", tokens.Skip( 2 ) ) );
			return "";
		}
		if ( action == "broadcast_message" )
		{
			if ( tokens.Count < 2 ) return "Type a message.";
			payload["text"] = JsonValue.Create( string.Join( " ", tokens.Skip( 1 ) ) );
			return "";
		}
		if ( action == "change_map" )
		{
			if ( tokens.Count < 2 ) return "Choose a map.";
			payload["map"] = JsonValue.Create( tokens[1].ToLowerInvariant() );
			return "";
		}
		if ( action == "restart_server" )
		{
			payload["delay"] = JsonValue.Create( tokens.Count > 1 && SuperuserArgumentParser.IsInteger( tokens[1] ) ? SuperuserArgumentParser.ReadInteger( tokens[1] ) : 0 );
			return "";
		}
		if ( action == "toggle_module" )
		{
			if ( tokens.Count != 3 || tokens[2] != "on" && tokens[2] != "off" ) return "Name the module, then on or off.";
			payload["module"] = JsonValue.Create( tokens[1] );
			payload["enabled"] = JsonValue.Create( tokens[2] == "on" );
			return "";
		}
		if ( action == "change_rank" )
		{
			if ( tokens.Count < 2 || tokens.Count > 9 ) return "That rank change can't be sent.";
			payload["command"] = JsonValue.Create( name );
			payload["arguments"] = SuperuserJson.TextArray( tokens.GetRange( 1, tokens.Count - 1 ) );
			return "";
		}
		return Setting( name, tokens, seen, payload );
	}

	// [key, from, to, how]: how is "", "reset", "add", "remove" or "rank:<rank>" (with "reset:<rank>" for taking its own value away)
	static string Setting( string name, List<string> tokens, string seen, JsonObject payload )
	{
		if ( tokens.Count < 2 ) return "Name a setting.";
		var key = tokens[1].ToLowerInvariant();
		var reset = name == "reset";
		var at = reset ? 2 : 3;
		if ( !reset && tokens.Count < 3 ) return "Type the setting's new value.";
		var how = reset ? "reset" : "";
		if ( tokens.Count > at )
		{
			var flag = tokens[at];
			if ( flag == RankFlag && tokens.Count == at + 2 && SuperuserKey.IsValid( tokens[at + 1] ) ) how = (reset ? "reset:" : "rank:") + tokens[at + 1];
			else if ( flag == AddFlag && !reset ) how = "add";
			else if ( flag == RemoveFlag && !reset ) how = "remove";
			else return "This change can only be made on that server.";
		}
		var value = reset ? "" : tokens[2];
		if ( value.StartsWith( "@document:" ) ) return "This setting can only be edited on that server.";
		var row = new JsonArray();
		row.Add( JsonValue.Create( key ) );
		row.Add( JsonValue.Create( seen ) );
		row.Add( JsonValue.Create( value ) );
		row.Add( JsonValue.Create( how ) );
		var changes = new JsonArray();
		changes.Add( row );
		payload["changes"] = changes;
		return "";
	}

	/// <summary>The line that makes one of those changes on the server it is for.</summary>
	public static List<string> SettingTokens( JsonArray row )
	{
		var key = SUNetJson.TextOf( row[0] );
		var how = row.Count > 3 ? SUNetJson.TextOf( row[3] ) : "";
		if ( how == "reset" ) return new List<string> { "reset", key };
		if ( how.StartsWith( "reset:" ) ) return new List<string> { "reset", key, RankFlag, how.Substring( 6 ) };
		var tokens = new List<string> { "set", key, SUNetJson.TextOf( row[2] ) };
		if ( how == "add" ) tokens.Add( AddFlag );
		else if ( how == "remove" ) tokens.Add( RemoveFlag );
		else if ( how.StartsWith( "rank:" ) )
		{
			tokens.Add( RankFlag );
			tokens.Add( how.Substring( 5 ) );
		}
		return tokens;
	}
}
