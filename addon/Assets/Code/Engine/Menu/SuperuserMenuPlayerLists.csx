/// <summary>
/// Players for the admin menu: online (join order), recently left (newest first), and one player's profile head. What
/// the asking staff member may do to each comes from the host's own permission and immunity checks; warnings and the
/// history counts only with admin.players.history, addresses only with admin.players.ip.
/// </summary>
public static class SuperuserMenuPlayerLists
{
	public static JsonObject Online( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		var now = SuperuserHostState.Now();
		var matches = new List<Connection>();
		foreach ( var connection in state.Players() )
		{
			var id = SuperuserHostState.PlayerId( connection );
			if ( !Hidden( state, actor, id ) && SuperuserMenuJson.Matches( request.Search, connection.DisplayName, id )
				&& MatchesFilter( state, actor, id, request, now ) ) matches.Add( connection );
		}
		matches.Sort( ( a, b ) => state.Menu.JoinedAt( SuperuserHostState.PlayerId( a ) ).CompareTo( state.Menu.JoinedAt( SuperuserHostState.PlayerId( b ) ) ) );

		var items = new JsonArray();
		var first = SuperuserMenuJson.First( matches.Count, request.Page );
		for ( var i = first; i < matches.Count && i < first + SuperuserMenuHost.PageSize; i++ )
		{
			var connection = matches[i];
			var id = SuperuserHostState.PlayerId( connection );
			var row = Row( state, actor, id, connection.DisplayName, true, now, request.Key == "staff" || state.IsStaff( id ) );
			var flag = VisibleFlag( state, actor, id );
			if ( flag != "" ) row["flag"] = JsonValue.Create( flag );
			row["ping"] = JsonValue.Create( (int)connection.Ping );
			row["joined"] = JsonValue.Create( SuperuserMenuJson.Ticks( state.Menu.JoinedAt( id ) ) );
			items.Add( row );
		}

		return SuperuserMenuJson.Page( items, matches.Count );
	}

	// The list dispatcher requires History before accepting "warned". Check the same indexed values as Row.
	static bool MatchesFilter( SuperuserHostState state, string actor, string id, SuperuserMenuRequest request, long now )
	{
		switch ( request.Key )
		{
			case "staff": return state.IsStaff( id );
			case "warned": return state.Data.Ledger.WarningPoints( id, 0 ) > 0;
			case "gagged": return state.Restriction( id, SuperuserModerationKind.VoiceGag ) is not null;
			case "flagged": return request.List == "players" && VisibleFlag( state, actor, id ) != "";
		}
		return true;
	}

	// Only for visible online players on a requested page: the first join-alert line the caller may see on Home.
	static string VisibleFlag( SuperuserHostState state, string actor, string id )
	{
		if ( state.Remote.ForOthers ) return "";
		var alert = state.JoinWatch.Find( id );
		if ( alert is null ) return "";
		for ( var i = 0; i < alert.Count; i++ )
			if ( state.Has( actor, alert.Permission( i ) ) ) return alert.Line( i );
		return "";
	}

	/// <summary>
	/// Every player online, pushed to staff (the command bar's and forms' player names, Home's staff online, the
	/// players count): the same row as a page's, in join order, without the ping (which moves every few seconds).
	/// Staff who may not see the players get only the staff online, by ID and name. Who is staff is worked out once a
	/// push round (<paramref name="menu"/>), not once per subscriber.
	/// </summary>
	public static JsonArray Pushed( SuperuserHostState state, SuperuserMenuHost menu, string actor )
	{
		var now = SuperuserHostState.Now();
		var rows = new JsonArray();
		var sees = state.SeesPlayers( actor );
		var players = state.Players();
		for ( int i = 0; i < players.Count && i < SuperuserArgumentParser.MaximumOnlinePlayers; i++ )
		{
			var connection = players[i];
			var id = SuperuserHostState.PlayerId( connection );
			if ( id is null || Hidden( state, actor, id ) ) continue;
			var staff = menu.IsStaffThisRound( state, id );
			if ( !sees )
			{
				if ( !staff ) continue;
				var bare = new JsonObject();
				bare["steamId"] = JsonValue.Create( id );
				bare["name"] = JsonValue.Create( connection.DisplayName ?? "" );
				bare["staff"] = JsonValue.Create( true );
				bare["online"] = JsonValue.Create( true );
				rows.Add( bare );
				continue;
			}
			var row = Row( state, actor, id, connection.DisplayName, true, now, staff );
			row["joined"] = JsonValue.Create( SuperuserMenuJson.Ticks( state.Menu.JoinedAt( id ) ) );
			rows.Add( row );
		}
		return rows;
	}

	public static JsonObject Recent( SuperuserHostState state, SuperuserMenuHost menu, string actor, SuperuserMenuRequest request )
	{
		var now = SuperuserHostState.Now();
		var matches = new List<SuperuserMenuDeparted>();
		foreach ( var departed in menu.Departed() )
			if ( (!departed.Vanished || state.Vanish.MayFind( state, actor ))
				&& SuperuserMenuJson.Matches( request.Search, departed.Name, departed.SteamId )
				&& MatchesFilter( state, actor, departed.SteamId, request, now ) ) matches.Add( departed );

		var items = new JsonArray();
		var first = SuperuserMenuJson.First( matches.Count, request.Page );
		for ( var i = first; i < matches.Count && i < first + SuperuserMenuHost.PageSize; i++ )
		{
			var departed = matches[i];
			var row = Row( state, actor, departed.SteamId, departed.Name, false, now, request.Key == "staff" || state.IsStaff( departed.SteamId ) );
			row["joined"] = JsonValue.Create( SuperuserMenuJson.Ticks( departed.Joined ) );
			row["left"] = JsonValue.Create( SuperuserMenuJson.Ticks( departed.Left ) );
			items.Add( row );
		}

		return SuperuserMenuJson.Page( items, matches.Count );
	}

	/// <summary>
	/// Every player the server has seen who isn't online now (the Offline tab), last seen first: name or Steam ID
	/// matched, also against their earlier names. "left" is when they were last seen.
	/// </summary>
	public static JsonObject Seen( SuperuserHostState state, SuperuserMenuHost menu, string actor, SuperuserMenuRequest request )
	{
		var now = SuperuserHostState.Now();
		var matches = new List<SuperuserSeenPlayer>();
		var all = menu.Seen.All();
		var defaultChecked = false;
		var defaultStaff = false;
		for ( int i = 0; i < all.Count && i < SuperuserSeenBook.MaximumPlayers; i++ )
		{
			var player = all[i];
			if ( Hidden( state, actor, player.SteamId ) || state.FindPlayer( player.SteamId ) is not null ) continue;
			if ( !SuperuserMenuJson.Matches( request.Search, player.Name, player.SteamId ) && !EarlierName( player, request.Search ) ) continue;
			// The default group can grant staff keys. Resolve those once rather than filling the permission
			// cache with identical decisions for every unassigned player in the seen book.
			if ( request.Key == "staff" && state.Resolver.UsesDefaultPermissions( player.SteamId ) )
			{
				if ( !defaultChecked )
				{
					defaultStaff = state.IsStaff( player.SteamId );
					defaultChecked = true;
				}
				if ( !defaultStaff ) continue;
			}
			else if ( !MatchesFilter( state, actor, player.SteamId, request, now ) ) continue;
			matches.Add( player );
		}
		matches.Sort( ( a, b ) => b.Last != a.Last ? b.Last.CompareTo( a.Last ) : string.CompareOrdinal( a.SteamId, b.SteamId ) );

		var items = new JsonArray();
		var first = SuperuserMenuJson.First( matches.Count, request.Page );
		for ( var i = first; i < matches.Count && i < first + SuperuserMenuHost.PageSize; i++ )
		{
			var player = matches[i];
			var row = Row( state, actor, player.SteamId, player.Name, false, now, request.Key == "staff" || state.IsStaff( player.SteamId ) );
			row["left"] = JsonValue.Create( SuperuserMenuJson.Ticks( player.Last ) );
			items.Add( row );
		}

		return SuperuserMenuJson.Page( items, matches.Count );
	}

	static bool EarlierName( SuperuserSeenPlayer player, string search )
	{
		if ( search == "" ) return false;
		var lower = search.ToLowerInvariant();
		var names = player.Names();
		for ( int i = 0; i < names.Count && i < SuperuserSeenPlayer.KeptNames; i++ )
			if ( (names[i] ?? "").ToLowerInvariant().Contains( lower ) ) return true;
		return false;
	}

	// What every player row holds: rank, restrictions in force, warnings (history readers only; points from the
	// ledger's index, no scan per row) and the caller's actions
	static JsonObject Row( SuperuserHostState state, string actor, string id, string name, bool online, long now, bool staff )
	{
		var resolver = state.Resolver;
		var rank = resolver.RankGroup( id );
		var json = new JsonObject();
		json["steamId"] = JsonValue.Create( id );
		json["name"] = JsonValue.Create( name ?? "" );
		json["rank"] = JsonValue.Create( rank );
		json["rankTitle"] = JsonValue.Create( SuperuserMenuJson.Title( state, rank ) );
		json["rankEnds"] = JsonValue.Create( RankEnds( state, id ) );
		json["staff"] = JsonValue.Create( staff );
		json["online"] = JsonValue.Create( online );
		json["warnings"] = JsonValue.Create( state.Has( actor, SuperuserPermissions.History ) ? state.Data.Ledger.WarningPoints( id, 0 ) : -1 );
		// A ban's facts only to who may see bans; a gag's reason and actor only to who may see gags (that a player is gagged, every machine knows)
		var ban = state.Restriction( id, SuperuserModerationKind.Ban );
		var gag = state.Restriction( id, SuperuserModerationKind.VoiceGag );
		var bans = SuperuserMenuLists.SeesBans( state, actor );
		var gags = SuperuserMenuLists.SeesGags( state, actor );
		json["banned"] = JsonValue.Create( bans && ban is not null );
		json["banEnds"] = JsonValue.Create( !bans || ban is null ? 0 : SuperuserMenuJson.Ticks( ban.Expires ) );
		json["banBy"] = JsonValue.Create( !bans || ban is null ? "" : SuperuserMenuJson.Name( state, ban.Actor ) );
		json["banReason"] = JsonValue.Create( !bans || ban is null ? "" : ban.Reason );
		json["gagged"] = JsonValue.Create( gag is not null );
		json["gagEnds"] = JsonValue.Create( !gags || gag is null ? 0 : SuperuserMenuJson.Ticks( gag.Expires ) );
		json["gagBy"] = JsonValue.Create( !gags || gag is null ? "" : SuperuserMenuJson.Name( state, gag.Actor ) );
		json["gagReason"] = JsonValue.Create( !gags || gag is null ? "" : gag.Reason );
		Actions( state, actor, id, online, ban, gag is not null, json );
		return json;
	}

	/// <summary>Whether <paramref name="steamId"/> vanished and <paramref name="actor"/> may not find them: offline to them everywhere.</summary>
	public static bool Hidden( SuperuserHostState state, string actor, string steamId ) => state.Vanish.IsVanished( steamId ) && !state.Vanish.MayFind( state, actor );

	/// <summary>When the player's temporary rank ends (UTC ticks); 0 for a rank held for good.</summary>
	public static long RankEnds( SuperuserHostState state, string steamId )
	{
		var user = state.Data.Ranks.User( steamId );
		return user is not null && user.IsTemporary ? SuperuserMenuJson.Ticks( user.Until ) : 0;
	}

	const int MostActions = 16;

	/// <summary>
	/// Writes "actions" (what the caller may do to the player now, by the host's permission and immunity checks) and
	/// "refused" (why an action their rank has is refused on this player; "" when none is).
	/// </summary>
	public static void Actions( SuperuserHostState state, string actor, string target, bool online, SuperuserModerationRecord ban, bool gagged, JsonObject json )
	{
		var banned = ban is not null;
		var actions = new List<string>();
		var refused = "";
		var names = new List<string> { "kick", "gag", "ungag", "warn", "ban", "banip", "unban", "screenshot", "screenshots", "note" };
		var keys = new List<string> { SuperuserPermissions.Kick, SuperuserPermissions.Gag, SuperuserPermissions.Ungag, SuperuserPermissions.Warn,
			SuperuserPermissions.Ban, SuperuserPermissions.BanIp, SuperuserPermissions.Unban, SuperuserPermissions.Screenshot, SuperuserPermissions.Screenshot,
			SuperuserPermissions.Note };
		for ( var i = 0; i < names.Count && i < MostActions; i++ )
		{
			string name = names[i];
			if ( (name == "gag" || name == "ungag") && state.Dispatcher.Find( name ).Disabled ) continue;
			if ( (name == "kick" && !online) || (name == "screenshot" && !online) || (name == "ungag" && !gagged) || (name == "gag" && gagged)
				|| (name == "unban" && !banned) || ((name == "ban" || name == "banip") && banned) ) continue;
			var key = ActionKey( state, actor, name, keys[i], ban );
			if ( key == "" ) continue;
			var decision = state.Resolver.MayAct( actor, key, target );
			if ( decision.IsAllowed ) actions.Add( name );
			else if ( refused == "" ) refused = decision.Reason;
		}

		if ( online && actor != target ) OnlineCommands( state, actor, target, actions );
		json["actions"] = SuperuserMenuJson.Texts( actions );
		json["refused"] = JsonValue.Create( refused );
		json["releaseOwner"] = JsonValue.Create( state.MayReleaseOwner( actor, target ) );
	}

	// Player commands while registered. Only Go to moves just the caller and bypasses target immunity.
	static void OnlineCommands( SuperuserHostState state, string actor, string target, List<string> actions )
	{
		var names = new List<string> { "bring", "goto", "return", "spectate" };
		if ( state.Has( actor, SuperuserPermissions.AuditRead ) && state.Has( actor, "canticheat.view" ) ) names.Add( "acclip" );
		for ( var i = 0; i < names.Count; i++ )
		{
			// A script shortcut is not a built-in control. Contributed actions go through SBWiring.
			var command = state.Dispatcher.Find( names[i] );
			if ( command is null || command.Name != names[i] || !state.Has( actor, command.Permission ) ) continue;
			if ( names[i] == "goto" || state.Resolver.MayAct( actor, command.Permission, target ).IsAllowed ) actions.Add( names[i] );
		}
	}

	static string ActionKey( SuperuserHostState state, string actor, string name, string key, SuperuserModerationRecord ban )
	{
		if ( name == "banip" ) return state.Has( actor, SuperuserPermissions.BanIp ) && state.Has( actor, SuperuserPermissions.Ban ) ? SuperuserPermissions.BanIp : "";
		if ( name == "unban" ) return SuperuserModerationMenu.CanUnban( state.Resolver, actor, ban );
		return state.Has( actor, key ) ? key : "";
	}

	/// <summary>The head of a player's profile (online or not); its lists come as their own pages when opened.</summary>
	public static JsonObject Profile( SuperuserHostState state, string actor, string steamId )
	{
		if ( !SuperuserSteamId.IsValid( steamId ) ) return SuperuserMenuJson.Failed( "Name a player by Steam ID." );
		var now = SuperuserHostState.Now();
		// A vanished player reads as offline to who may not find them
		var connection = Hidden( state, actor, steamId ) ? null : state.FindPlayer( steamId );
		var seen = state.Menu.Seen.Player( steamId );
		var rank = state.Resolver.RankGroup( steamId );
		var history = state.Has( actor, SuperuserPermissions.History );
		var json = new JsonObject();
		json["steamId"] = JsonValue.Create( steamId );
		json["name"] = JsonValue.Create( SuperuserMenuJson.Name( state, steamId ) );
		json["names"] = SuperuserMenuJson.Texts( seen is null ? new List<string>() : seen.Names() );
		json["rank"] = JsonValue.Create( rank );
		json["rankTitle"] = JsonValue.Create( SuperuserMenuJson.Title( state, rank ) );
		json["rankEnds"] = JsonValue.Create( RankEnds( state, steamId ) );
		json["online"] = JsonValue.Create( connection is not null );
		json["ping"] = JsonValue.Create( connection is null ? 0 : (int)connection.Ping );
		json["firstSeen"] = JsonValue.Create( seen is null ? 0 : SuperuserMenuJson.Ticks( seen.First ) );
		json["lastSeen"] = JsonValue.Create( seen is null ? 0 : SuperuserMenuJson.Ticks( connection is null ? seen.Last : now ) );
		json["sessions"] = JsonValue.Create( seen is null ? 0 : seen.Sessions );
		json["playtimeMinutes"] = JsonValue.Create( seen is null ? 0 : (seen.Playtime + (seen.Since > 0 ? now - seen.Since : 0)) / 60 );
		Counts( state, actor, steamId, history, json );
		json["known"] = JsonValue.Create( connection is not null || seen is not null || json["historyCount"].GetValue<int>() > 0
			|| state.Data.Ranks.User( steamId ) is not null || json["linkedCount"].GetValue<int>() > 0 || json["evasionScore"].GetValue<int>() >= 0 );
		var ban = state.Restriction( steamId, SuperuserModerationKind.Ban );
		var gag = state.Restriction( steamId, SuperuserModerationKind.VoiceGag );
		var restrictions = new JsonArray();
		if ( ban is not null && SuperuserMenuLists.SeesBans( state, actor ) ) restrictions.Add( SuperuserMenuJson.Record( state, ban, now ) );
		if ( gag is not null && SuperuserMenuLists.SeesGags( state, actor ) ) restrictions.Add( SuperuserMenuJson.Record( state, gag, now ) );
		json["restrictions"] = restrictions;
		if ( state.Remote.ForOthers )
		{
			// Notes, addresses and linked accounts stay on this server
			foreach ( var field in new string[] { "notesCount", "addressCount", "linkedCount", "evasionScore" } ) json[field] = JsonValue.Create( -1 );
			json["familyOwner"] = JsonValue.Create( "" );
			json["familyOwnerName"] = JsonValue.Create( "" );
		}
		Actions( state, actor, steamId, connection is not null, ban, gag is not null, json );
		ProfileControls( state, actor, steamId, connection is not null, json );
		return SuperuserMenuJson.One( json );
	}

	static void ProfileControls( SuperuserHostState state, string actor, string target, bool online, JsonObject json )
	{
		var resolver = state.Resolver;
		var level = resolver.Immunity( target );
		var own = resolver.Immunity( actor );
		json["rankProtected"] = JsonValue.Create( actor != target && actor != SuperuserRankResolver.Console &&
			(level == SuperuserOwners.OwnerImmunity || level > own || (level == own && !resolver.EqualRankMayAct)) );
		json["allowRank"] = JsonValue.Create( CanChangeRank( state, actor, target ) );

		var contributions = state.Modules.PlayerProfile( state.FindPlayer( actor ), target, online, resolver.SettingRanks( target ) );
		var prefix = contributions.ContainsKey( "prefixes" ) ? contributions["prefixes"] : null;
		json["prefix"] = JsonValue.Create( prefix is null ? "" : prefix.Text );
		json["allowPrefix"] = JsonValue.Create( prefix is not null && prefix.Editable && actor != target
			&& state.Dispatcher.OwnerOf( "prefix" ) == "prefixes" && resolver.MayAct( actor, "prefixes.assign", target ).IsAllowed );

		var badges = new JsonArray();
		foreach ( var id in contributions.Keys )
		{
			if ( badges.Count >= SuperuserMenuProfile.MaximumBadges ) break;
			if ( id == "prefixes" || contributions[id].Text == "" ) continue;
			var badge = new JsonObject();
			badge["id"] = JsonValue.Create( id );
			badge["text"] = JsonValue.Create( contributions[id].Text );
			badges.Add( badge );
		}
		json["badges"] = badges;

		var commands = online && contributions.ContainsKey( "playercommands" );
		var frozen = commands && contributions["playercommands"].Active;
		json["frozen"] = JsonValue.Create( frozen );
		if ( !commands || actor == target ) return;
		var actions = json["actions"] as JsonArray;
		ProfileCommand( state, actor, target, frozen ? "unfreeze" : "freeze", actions );
		ProfileCommand( state, actor, target, "slay", actions );
		ProfileCommand( state, actor, target, "respawn", actions );
	}

	// Changing a temporary rank also replaces the groups it would restore. Check those just as /rank does.
	public static bool CanChangeRank( SuperuserHostState state, string actor, string target )
	{
		if ( state.Dispatcher.OwnerOf( "rank" ) != SuperuserDispatcher.SuperuserOwner ) return false;
		if ( state.MayReleaseOwner( actor, target ) ) return true;
		if ( !state.Resolver.MayChangeRank( actor, target, SuperuserRanks.PlayerGroup ).IsAllowed ) return false;
		var stored = state.Data.Ranks.User( target );
		if ( stored is not null && stored.IsTemporary )
			foreach ( var group in stored.Restore() )
				if ( !state.Resolver.MayChangeRank( actor, target, group ).IsAllowed ) return false;
		return true;
	}

	static void ProfileCommand( SuperuserHostState state, string actor, string target, string name, JsonArray actions )
	{
		if ( state.Dispatcher.OwnerOf( name ) != "playercommands" ) return;
		var command = state.Dispatcher.Find( name );
		if ( command.Name == name && state.Resolver.MayAct( actor, command.PermissionFor( state.Resolver, actor ), target ).IsAllowed )
			actions.Add( JsonValue.Create( name ) );
	}

	// History, notes and warning points with the history permission (else -1); addresses with admin.players.ip (else -1); evasion with admin.evasion.review (else -1)
	static void Counts( SuperuserHostState state, string actor, string steamId, bool history, JsonObject json )
	{
		var records = 0;
		var notes = 0;
		if ( history )
		{
			foreach ( var record in state.Data.Ledger.All() )
			{
				if ( record.Target != steamId ) continue;
				if ( record.Kind == SuperuserModerationKind.Note ) { if ( !record.IsRevoked ) notes++; }
				else records++;
			}
		}

		var seen = state.Menu.Seen.Player( steamId );
		var review = state.Has( actor, SuperuserPermissions.EvasionReview );
		var result = review ? state.Evasion.Result( steamId ) : null;
		if ( review && result is null && state.Data.Identities.Find( steamId ) is not null && !state.Evasion.IsScoring( steamId ) )
			state.Evasion.Rescore( state, steamId );
		var linkedCount = review ? SuperuserEvasionMenu.Linked( state.Data.Identities, result, steamId ).Count : -1;
		var familyOwner = review ? SuperuserEvasionMenu.FamilyOwner( state.Data.Identities, steamId ) : "";
		json["familyOwner"] = JsonValue.Create( familyOwner );
		json["familyOwnerName"] = JsonValue.Create( familyOwner == "" ? "" : SuperuserMenuJson.Name( state, familyOwner ) );
		json["historyCount"] = JsonValue.Create( history ? records : -1 );
		json["notesCount"] = JsonValue.Create( history ? notes : -1 );
		json["warningPoints"] = JsonValue.Create( history ? state.Data.Ledger.WarningPoints( steamId, 0 ) : -1 );
		json["addressCount"] = JsonValue.Create( !state.Has( actor, SuperuserPermissions.Ip ) ? -1 : seen is null ? 0 : seen.Addresses().Count );
		var threshold = review ? (int)Math.Clamp( state.Settings.Registry.Number( SuperuserCoreSettings.EvasionThreshold ), 1, SuperuserEvasionSettings.MaximumThreshold - 1 ) : 0;
		json["linkedCount"] = JsonValue.Create( SuperuserEvasionMenu.VisibleCount( review, linkedCount ) );
		json["evasionScore"] = JsonValue.Create( SuperuserEvasionMenu.VisibleScore( review, result ) );
		json["evasionThreshold"] = JsonValue.Create( threshold );
	}
}
