/// <summary>
/// Commands other servers sent here. Each is checked again by this server, whatever the backend decided: is remote management
/// on, does the sender's network rank allow it, and does their rank here allow the command itself. Its id is on disk before it
/// runs (<see cref="SUNetLog"/>), so it runs at most once.
/// </summary>
public sealed class SUNetActions
{
	const double CloseGrace = 8.0;

	SUNetLog _log;
	// A map change in progress: the command, and the map it goes to
	string _mapCommand = "";
	// A restart in progress, and until when to wait for the backend to hear of it
	string _restartCommand = "";
	double _closeBy;
	bool _told;

	/// <summary>What this server can do for others, each with the reason when it can't. Reported with every change, never guessed from the game.</summary>
	public static JsonArray Abilities( SuperuserHostState state, SuperuserHost host )
	{
		var abilities = new JsonArray();
		foreach ( var action in new string[] { "kick_player", "broadcast_message", "run_command", "toggle_module", "change_settings", "change_rank" } ) Add( abilities, action, "" );
		Add( abilities, "change_map", SuperuserServerControl.MapProblem( host ) );
		Add( abilities, "restart_server", SuperuserServerControl.RestartProblem( state ) );
		return abilities;
	}

	static void Add( JsonArray abilities, string action, string why )
	{
		var row = new JsonArray();
		row.Add( JsonValue.Create( action ) );
		row.Add( JsonValue.Create( SuperuserAuditEntry.Brief( why, 200 ) ) );
		abilities.Add( row );
	}

	/// <summary>The quick look: players without anyone who vanished, modules and maps.</summary>
	public static string Details( SuperuserHostState state, SuperuserHost host )
	{
		var players = new JsonArray();
		foreach ( var player in SUNetHost.Visible( state ) )
		{
			var id = SuperuserHostState.PlayerId( player );
			if ( id is null ) continue;
			var row = new JsonArray();
			row.Add( JsonValue.Create( id ) );
			row.Add( JsonValue.Create( SuperuserAuditEntry.Brief( player.DisplayName ?? "", 100 ) ) );
			// Rounded, so that a ping moving a little isn't a change
			row.Add( JsonValue.Create( (int)Math.Clamp( (player.Ping + 5f) / 10f, 0f, 1000f ) * 10 ) );
			row.Add( JsonValue.Create( SuperuserMenuJson.Title( state, state.Resolver.RankGroup( id ) ) ) );
			players.Add( row );
		}
		var modules = new JsonArray();
		foreach ( var entry in state.Modules.Entries() )
		{
			if ( entry.Id == "" || modules.Count >= 256 ) continue;
			var row = new JsonArray();
			row.Add( JsonValue.Create( entry.Id ) );
			row.Add( JsonValue.Create( SuperuserAuditEntry.Brief( entry.Title, 100 ) ) );
			row.Add( JsonValue.Create( SuperuserAuditEntry.Brief( entry.Version ?? "", 100 ) ) );
			row.Add( JsonValue.Create( entry.State == "running" ? 1 : 0 ) );
			modules.Add( row );
		}
		var json = new JsonObject();
		json["players"] = players;
		json["modules"] = modules;
		if ( host.Adapter is not null ) json["maps"] = JsonNode.Parse( host.Adapter.Maps() );
		return json.ToJsonString();
	}

	// ---- Running

	void Load( SuperuserHostState state )
	{
		if ( _log is not null ) return;
		try
		{
			_log = SUNetLog.Read( state.ReadModuleData( SuperuserWarningDelivery.FileModule, SUNetLog.FileName ) );
		}
		catch ( Exception e )
		{
			_log = new SUNetLog();
			Log.Warning( "Superuser: the list of remote commands couldn't be read: " + e.Message );
		}
	}

	// Null when it is on disk
	string Keep( SuperuserHostState state, string id, string status, string message, string about )
	{
		_log.Set( id, status, message, about );
		return state.WriteModuleData( SuperuserWarningDelivery.FileModule, SUNetLog.FileName, _log.Text() );
	}

	void Finish( SuperuserHostState state, string id, bool ok, string message )
	{
		var status = ok ? "succeeded" : "failed";
		Keep( state, id, status, message, "" );
		state.Network.Sync.Carry.Ack( id, status, message );
	}

	/// <summary>A command the backend offers. <paramref name="age"/>: seconds since the request that brought it was sent.</summary>
	public void Take( SuperuserHostState state, SuperuserHost host, JsonObject command, double age )
	{
		Load( state );
		var id = SUNetJson.Text( command, "id" );
		if ( !SuperuserModerationRecord.IsId( id ) ) return;
		if ( _log.Has( id ) )
		{
			// It ran, and the answer got lost: tell it again
			var status = _log.Status( id );
			if ( status != "running" ) state.Network.Sync.Carry.Ack( id, status, _log.Message( id ) );
			return;
		}
		// The backend decides about the time, by its clock. Counted from when the request was sent, so a slow answer can't stretch it
		if ( SUNetJson.Long( command, "expires_in" ) / 1000.0 - age <= 0.0 ) return;
		var action = SUNetJson.Text( command, "action" );
		var payload = SuperuserRemoteReply.Field( command, "payload" ) as JsonObject ?? new JsonObject();
		var about = action == "change_map" ? SUNetJson.Text( payload, "map" ) : action;
		var unsaved = Keep( state, id, "running", "", about );
		if ( unsaved is not null )
		{
			state.Network.Sync.Carry.Ack( id, "failed", "This server can't save, so it didn't run it: " + unsaved );
			return;
		}
		SuperuserCommandResult result;
		state.Remote.Confirmed = true;
		try
		{
			result = Run( state, host, command, action, payload );
		}
		catch ( Exception e )
		{
			Log.Warning( "Superuser: a remote command failed: " + e.Message );
			result = SuperuserCommandResult.Refused( "failed", "It failed on the server: " + e.Message );
		}
		finally
		{
			state.Remote.Confirmed = false;
		}
		var ok = result.Outcome == "success";
		if ( ok && action == "change_map" )
		{
			_mapCommand = id;
			state.Network.Sync.Carry.Ack( id, "running", result.Message );
			return;
		}
		if ( ok && action == "restart_server" )
		{
			_restartCommand = id;
			_told = false;
			_closeBy = 0.0;
			state.Network.Sync.Carry.Ack( id, "running", result.Message );
			return;
		}
		Finish( state, id, ok, result.Message );
	}

	SuperuserCommandResult Run( SuperuserHostState state, SuperuserHost host, JsonObject command, string action, JsonObject payload )
	{
		var actor = SUNetJson.Text( command, "actor" );
		var name = SUNetJson.Text( command, "actor_name" );
		var from = SUNetJson.Text( command, "origin" );
		var own = from == state.Network.Here;
		if ( !SuperuserSteamId.IsValid( actor ) ) return SuperuserCommandResult.Refused( "denied", "Nobody signed this command." );
		if ( !own )
		{
			if ( !SUNetSettings.On( state, SUNetSettings.Remote ) ) return SuperuserCommandResult.Refused( "denied", "Remote management is off on this server." );
			var permission = action == "restart_server" ? SuperuserPermissions.RemoteRestart : SuperuserPermissions.RemoteManage;
			if ( !SUNetRemote.HoldsHere( state, actor, permission ) ) return SuperuserCommandResult.Refused( "denied", $"Their network rank can't do this here ({permission})." );
		}
		if ( name == "" ) name = SuperuserMenuJson.Name( state, actor );
		var origin = own ? "" : SUNetMenu.Name( state.Network, from );
		var tokens = new List<string>();
		switch ( action )
		{
			case "kick_player":
				tokens.AddRange( new string[] { "kick", SUNetJson.Text( payload, "steam" ), SUNetJson.Text( payload, "reason" ) } );
				break;
			case "broadcast_message":
				tokens.AddRange( new string[] { "announce", SUNetJson.Text( payload, "text" ) } );
				break;
			case "change_map":
				tokens.AddRange( new string[] { "changemap", SUNetJson.Text( payload, "map" ) } );
				break;
			case "restart_server":
				tokens.AddRange( new string[] { "restartserver", SUNetJson.Long( payload, "delay" ).ToString() } );
				break;
			case "toggle_module":
				if ( SUNetJson.Flag( payload, "enabled" ) && !Approved( state, SUNetJson.Text( payload, "module" ) ) )
					return SuperuserCommandResult.Refused( "denied", "This module isn't approved on this server. An owner has to turn it on there first." );
				tokens.AddRange( new string[] { "module", SUNetJson.Text( payload, "module" ), SUNetJson.Flag( payload, "enabled" ) ? "on" : "off" } );
				break;
			case "change_rank":
				var kind = SUNetJson.Text( payload, "command" );
				if ( kind != "rank" && kind != "group" && kind != "user" ) return SuperuserCommandResult.Refused( "denied", "That isn't a rank change." );
				tokens.Add( kind );
				tokens.AddRange( SUNetJson.Texts( SuperuserRemoteReply.Field( payload, "arguments" ), 8 ) );
				// Being an owner is never given or taken from another server, however the rank or the player is written
				var change = state.Dispatcher.PrepareTokens( actor, tokens, state.Resolver, state.Candidates( actor ) );
				if ( SUNetRemoteRules.NamesOwner( tokens ) || kind == "rank" && change.IsReady && state.Resolver.RankGroup( change.Arguments.Player( "target" ) ) == SuperuserGroup.OwnerId )
					return SuperuserCommandResult.Refused( "denied", "Owners are only made and changed on their own server." );
				break;
			case "change_settings": return Settings( state, host, actor, name, origin, SUNetJson.List( payload, "changes" ) );
			case "run_command":
				var line = SuperuserTokenizer.Tokenize( SUNetJson.Text( payload, "line" ) );
				if ( !line.IsSuccess || line.Tokens.Count == 0 ) return SuperuserCommandResult.Refused( "invalid", "That command can't be read." );
				var called = state.Dispatcher.Find( line.Tokens[0].ToLowerInvariant() );
				// The command it really is, not the word typed: an alias or a module's command of the same name isn't on the list
				if ( called is null || !SUNetRemoteRules.Runs( called.Name ) || state.Dispatcher.OwnerOf( line.Tokens[0].ToLowerInvariant() ) != SuperuserDispatcher.SuperuserOwner )
					return SuperuserCommandResult.Refused( "denied", $"/{line.Tokens[0]} can't be used from another server." );
				tokens = line.Tokens;
				break;
			default: return SuperuserCommandResult.Refused( "unsupported", "This server doesn't know that action." );
		}
		return SuperuserCommandRunner.RunRemote( state, host, actor, name, origin, tokens );
	}

	// Turned on before, or Superuser's own: an owner has seen what it may do
	static bool Approved( SuperuserHostState state, string module )
	{
		var entry = state.Modules.Entry( module );
		return entry is null || !entry.External || state.Data.Modules.IsEnabled( module );
	}

	// All or nothing: each must be changeable from elsewhere and still hold the value the staff member saw
	static SuperuserCommandResult Settings( SuperuserHostState state, SuperuserHost host, string actor, string name, string origin, JsonArray changes )
	{
		if ( changes is null || changes.Count == 0 || changes.Count > SUNetRemoteRules.MostSettings ) return SuperuserCommandResult.Refused( "invalid", "There is nothing to change." );
		var visible = new Dictionary<string, JsonObject>();
		foreach ( var node in SuperuserSettings.Visible( state, actor, SuperuserMenuParts.MostSettings ) )
			if ( node is JsonObject item ) visible[SuperuserSettings.Text( item, "key" )] = item;
		for ( var i = 0; i < changes.Count; i++ )
		{
			var key = SUNetJson.TextOf( changes[i][0] );
			var definition = state.Settings.Registry.Definition( key );
			if ( !SUNetRemoteRules.Setting( key, definition is not null && definition.OwnersOnly ) ) return SuperuserCommandResult.Refused( "denied", $"{key} can only be changed on this server." );
			if ( !visible.ContainsKey( key ) ) return SuperuserCommandResult.Refused( "denied", $"There is no setting {key} you may change here." );
			var how = changes[i] is JsonArray row && row.Count > 3 ? SUNetJson.TextOf( row[3] ) : "";
			var held = Held( visible[key], how.Contains( ":" ) ? how.Substring( how.IndexOf( ':' ) + 1 ) : "" );
			if ( held != SUNetJson.TextOf( changes[i][1] ) ) return SuperuserCommandResult.Refused( "conflict", $"{key} was changed meanwhile: it is \"{SuperuserAuditEntry.Brief( held, 80 )}\" now. Nothing was changed." );
		}
		var said = new List<string>();
		for ( var i = 0; i < changes.Count; i++ )
		{
			var result = SuperuserCommandRunner.RunRemote( state, host, actor, name, origin, SUNetRoute.SettingTokens( changes[i] as JsonArray ) );
			if ( result.Outcome == "nochange" ) continue;
			if ( result.Outcome != "success" ) return SuperuserCommandResult.Refused( "failed", (said.Count > 0 ? $"{said.Count} changed, then: " : "") + result.Message );
			said.Add( result.Message );
		}
		return SuperuserCommandResult.Success( said.Count == 1 ? said[0] : $"Changed {said.Count} settings." );
	}

	/// <summary>A setting's value as the menu shows it, or one rank's own value ("" for none).</summary>
	public static string Held( JsonObject item, string rank )
	{
		if ( rank == "" ) return SuperuserMenuHostRows.Text( item, item["value"] is not null ? "value" : item["last"] is not null ? "last" : "default" );
		if ( item["overrides"] is JsonArray overrides )
			for ( var i = 0; i < overrides.Count; i++ )
				if ( overrides[i] is JsonObject entry && SUNetJson.Text( entry, "rank" ) == rank ) return SuperuserMenuHostRows.Value( entry["value"] as JsonValue );
		return "";
	}

	// ---- What takes longer than a frame

	public void Update( SuperuserHostState state, SuperuserHost host )
	{
		if ( _log is null )
		{
			Load( state );
			AfterStart( state );
		}
		if ( _mapCommand == "" || host.Adapter is null ) return;
		var change = host.Adapter.MapChange();
		if ( change != "" && change[0] != '!' ) return;
		// Still here: a change that worked replaced this whole scene (AfterStart then answers)
		Finish( state, _mapCommand, false, change == "" ? "The map didn't change." : change.Substring( 1 ) );
		_mapCommand = "";
	}

	// What was running when this server or its scene went away
	void AfterStart( SuperuserHostState state )
	{
		foreach ( var id in _log.Running() )
		{
			var about = _log.About( id );
			if ( about == "restart_server" ) Finish( state, id, true, "It restarted and is back." );
			else if ( about.Contains( "." ) && about == (Networking.MapName ?? "") ) Finish( state, id, true, $"The map is {about} now." );
			else Finish( state, id, false, about.Contains( "." ) ? "The map didn't change." : "The server stopped before it was done." );
		}
	}

	/// <summary>Whether the server may close for a restart now: the backend heard that it was accepted, or didn't within a few seconds.</summary>
	public bool MayClose( SuperuserHostState state )
	{
		if ( _restartCommand == "" || !state.Network.IsLinked ) return true;
		if ( _closeBy == 0.0 ) _closeBy = RealTime.NowDouble + CloseGrace;
		_told = _told || !state.Network.Sync.Carry.Busy;
		return _told || RealTime.NowDouble > _closeBy;
	}
}
