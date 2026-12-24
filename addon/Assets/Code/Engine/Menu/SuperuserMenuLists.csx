/// <summary>
/// The paged lists of the admin menu, answered on the host for one staff member's request, one page at a time and only
/// with what their permissions let them see: players online and recently left, restrictions in force, a player's
/// profile, history, notes and addresses; ranks (<see cref="SuperuserMenuRankLists"/>), modules and modules' own lists
/// (<see cref="SuperuserMenuModuleLists"/>). Each answer is {"ok","count","pages","items"} or {"ok":false,"problem"}.
/// </summary>
public static class SuperuserMenuLists
{
	public static JsonObject Failed( string problem ) => SuperuserMenuJson.Failed( problem );

	public static JsonObject Answer( SuperuserHostState state, SuperuserHost host, SuperuserMenuHost menu, Connection caller, string actor, SuperuserMenuRequest request )
	{
		string list = request.List;
		switch ( list )
		{
			case "players":
			case "recent":
			case "seen":
				if ( !state.SeesPlayers( actor ) ) return Failed( "You can't see the players." );
				if ( request.Key == "warned" && !state.Has( actor, SuperuserPermissions.History ) ) return Failed( "You can't see players' history." );
				if ( list == "players" ) return SuperuserMenuPlayerLists.Online( state, actor, request );
				if ( list == "recent" ) return SuperuserMenuPlayerLists.Recent( state, menu, actor, request );
				return SuperuserMenuPlayerLists.Seen( state, menu, actor, request );
			case "restrictions": return Restrictions( state, actor, request );
			case "profile": return !state.SeesPlayers( actor ) ? Failed( "You can't see players' profiles." ) : SuperuserMenuPlayerLists.Profile( state, actor, request.Key );
			case "history": return Records( state, actor, request, false );
			case "notes": return Records( state, actor, request, true );
			case "addresses": return Addresses( state, actor, request );
			case "linked": return Linked( state, actor, request );
			case "evidence": return Evidence( state, actor, request );
			case "reports": return Reports( state, actor, request );
			case "rankaccess":
			case "ranks":
			case "rank":
			case "members":
			case "user":
			case "permissions":
			case "granted": return SuperuserMenuRankLists.Answer( state, actor, request );
			case "maps": return Maps( state, host, actor );
			case "network.bans":
			case "network.staff":
			case "network.log":
			case "network.history": return SUNetMenu.Answer( state, actor, request );
			case "modules":
			case "module": return SuperuserMenuModuleLists.Answer( state, actor, request );
		}

		return SuperuserMenuModuleLists.Owned( state, caller, actor, request );
	}

	// Maps to offer, as one item: {"maps":[["org.map","Title"],…]}. Empty while the game still looks them up
	static JsonObject Maps( SuperuserHostState state, SuperuserHost host, string actor )
	{
		if ( !state.Has( actor, SuperuserPermissions.ScriptMap ) ) return Failed( "You can't change the map." );
		var item = new JsonObject();
		item["maps"] = host.Adapter is null ? new JsonArray() : JsonNode.Parse( host.Adapter.Maps() );
		return SuperuserMenuJson.One( item );
	}

	/// <summary>Whether the actor may see bans in force, with their reason, actor and end: ban, unban, unban.own or history.</summary>
	public static bool SeesBans( SuperuserHostState state, string actor ) => SuperuserModerationMenu.SeesBans( state.Resolver, actor );

	/// <summary>Whether the actor may see gags' reason, actor and end (that a player is gagged, every machine knows): gag, ungag or history.</summary>
	public static bool SeesGags( SuperuserHostState state, string actor ) => SuperuserModerationMenu.SeesGags( state.Resolver, actor );

	// Apply visibility before counts and filters. Only history readers see a restriction once it is over.
	static JsonObject Restrictions( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		var bans = SeesBans( state, actor );
		var gags = SeesGags( state, actor );
		if ( !bans && !gags ) return Failed( "You can't see bans or gags." );
		var history = state.Has( actor, SuperuserPermissions.History );
		var audit = state.Has( actor, SuperuserPermissions.AuditRead );
		var checks = audit && state.Has( actor, "canticheat.view" ) && state.Menu.ListOwner( "canticheat.flags" ) == "canticheat";
		var evasion = audit && state.Has( actor, SuperuserPermissions.EvasionReview );
		var detail = request.Key == "detail";
		var parts = request.Key.Split( ':' );
		var view = parts.Length == 4 ? parts[0] : "active";
		var kind = parts.Length == 4 ? parts[1] : detail ? "" : request.Key;
		var duration = parts.Length == 4 ? parts[2] : "";
		var source = parts.Length == 4 ? parts[3] : "";
		if ( view != "active" && (!history || (view != "expired" && view != "revoked")) ) return Failed( "You can't see that history." );
		if ( (kind != "" && kind != "ban" && kind != "gag") || (duration != "" && duration != "permanent" && duration != "temporary")
			|| (source != "" && !(source == "anticheat" && checks) && !(source == "evasion" && evasion)) ) return Failed( "Unavailable restriction filter." );
		var flags = bans && checks ? state.Menu.Audit.BanFlags( state ) : null;
		var blocks = bans && evasion ? state.Menu.Audit.BlockedJoins( state, actor ) : null;
		var now = SuperuserHostState.Now();
		var active = 0;
		long next = 0;
		var matches = new List<SuperuserModerationRecord>();
		var ledger = state.Data.Ledger;
		var records = detail ? null : ledger.All();
		for ( var i = detail ? 0 : records.Count - 1; i >= 0; i-- )
		{
			var record = detail ? ledger.ById( request.Search ) : records[i];
			if ( record is null || !record.IsRestriction ) continue;
			var ban = record.Kind == SuperuserModerationKind.Ban;
			if ( ban ? !bans : !gags ) continue;
			if ( record.IsActive( now ) )
			{
				active++;
				if ( record.Expires > 0 && (next == 0 || record.Expires < next) ) next = record.Expires;
			}
			else if ( !history ) continue;
			if ( !detail )
			{
				if ( record.Status( now ) != view || (kind != "" && ban != (kind == "ban")) ) continue;
				if ( duration != "" && record.IsPermanent != (duration == "permanent") ) continue;
				if ( source == "anticheat" && (flags is null || !HasFlag( state, actor, record, flags )) ) continue;
				if ( source == "evasion" && (blocks is null || !blocks.ContainsKey( record.Id )) ) continue;
				if ( request.Search != "" && !SuperuserModerationMenu.MatchesRestriction( request.Search, record, SuperuserMenuJson.Name( state, record.Target ),
					HasFlag( state, actor, record, flags ) ? "CAnticheat" : SuperuserMenuJson.Name( state, record.Actor ) ) ) continue;
			}
			matches.Add( record );
		}
		var elsewhere = Elsewhere( state, request, detail, bans, gags, view == "active" && source == "" ? kind : null, duration, matches );
		foreach ( var row in elsewhere.Values )
		{
			active++;
			if ( row.Expires > 0 && (next == 0 || row.Expires < next) ) next = row.Expires;
		}
		if ( elsewhere.Count > 0 ) matches.Sort( ( a, b ) => a.Created != b.Created ? (b.Created > a.Created ? 1 : -1) : string.CompareOrdinal( a.Id, b.Id ) );

		var items = new JsonArray();
		var first = SuperuserMenuJson.First( matches.Count, request.Page );
		for ( var i = first; i < matches.Count && i < first + SuperuserMenuHost.PageSize; i++ )
		{
			var record = matches[i];
			var json = Restriction( state, actor, record, now, detail );
			if ( elsewhere.ContainsKey( record.Id ) )
			{
				// Made on another server: this one can let the player in here, not change it
				var row = elsewhere[record.Id];
				json["name"] = JsonValue.Create( row.Name );
				json["actorName"] = JsonValue.Create( row.ActorName );
				json["origin"] = JsonValue.Create( SUNetMenu.Name( state.Network, row.Origin ) );
				json["edit"] = JsonValue.Create( false );
			}
			if ( HasFlag( state, actor, record, flags ) )
			{
				json["anticheat"] = JsonValue.Create( true );
				json["actorName"] = JsonValue.Create( "CAnticheat" );
				if ( detail ) json["clip"] = JsonValue.Create( flags[record.Id].ClipId );
			}
			if ( blocks is not null && blocks.ContainsKey( record.Id ) )
			{
				var blocked = blocks[record.Id];
				json["blockedAt"] = JsonValue.Create( blocked.AtTicks );
				if ( detail ) json["blockedId"] = JsonValue.Create( blocked.TargetSteamId );
			}
			items.Add( json );
		}
		var page = SuperuserMenuJson.Page( items, matches.Count );
		page["active"] = JsonValue.Create( active );
		page["now"] = JsonValue.Create( SuperuserMenuJson.Ticks( now ) );
		page["next"] = JsonValue.Create( SuperuserMenuJson.Ticks( next ) );
		return page;
	}

	// The network's bans and gags that count here and match the same filters (kind null: none asked for), added to the matches
	static Dictionary<string, SUNetPunishment> Elsewhere( SuperuserHostState state, SuperuserMenuRequest request, bool detail, bool bans, bool gags, string kind, string duration,
		List<SuperuserModerationRecord> matches )
	{
		var found = new Dictionary<string, SUNetPunishment>();
		if ( !state.Network.IsLinked || !detail && kind is null || detail && matches.Count > 0 ) return found;
		foreach ( var row in state.Network.Restrictions( state ) )
		{
			var ban = row.Type == "ban";
			if ( ban ? !bans : !gags ) continue;
			var record = SUNetHost.AsRecord( row, ban ? SuperuserModerationKind.Ban : SuperuserModerationKind.VoiceGag );
			if ( detail ? row.Id != request.Search : kind != "" && kind != row.Type || duration != "" && record.IsPermanent != (duration == "permanent")
				|| request.Search != "" && !SuperuserModerationMenu.MatchesRestriction( request.Search, record, row.Name, row.ActorName ) ) continue;
			found[row.Id] = row;
			matches.Add( record );
		}
		return found;
	}

	static bool HasFlag( SuperuserHostState state, string actor, SuperuserModerationRecord record, Dictionary<string, SuperuserMenuLogEntry> flags )
		=> flags is not null && record.Actor == SuperuserRankResolver.Console && flags.ContainsKey( record.Id )
			&& flags[record.Id].TargetSteamId == record.Target && !SuperuserMenuPlayerLists.Hidden( state, actor, record.Target );

	static JsonObject Restriction( SuperuserHostState state, string actor, SuperuserModerationRecord record, long now, bool detail )
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( record.Id );
		json["kind"] = JsonValue.Create( SuperuserMenuJson.Kind( record.Kind ) );
		json["steamId"] = JsonValue.Create( record.Target );
		json["name"] = JsonValue.Create( SuperuserMenuJson.Name( state, record.Target ) );
		json["reason"] = JsonValue.Create( record.Reason );
		json["actorSteamId"] = JsonValue.Create( record.Actor == SuperuserRankResolver.Console ? "" : record.Actor );
		json["actorName"] = JsonValue.Create( SuperuserMenuJson.Name( state, record.Actor ) );
		json["created"] = JsonValue.Create( SuperuserMenuJson.Ticks( record.Created ) );
		json["expires"] = JsonValue.Create( SuperuserMenuJson.Ticks( record.Expires ) );
		json["state"] = JsonValue.Create( record.Status( now ) );
		SuperuserModerationMenu.WritePunishmentMeta( json, record, detail ? SuperuserMenuJson.Edits( state, record ) : null );
		if ( record.IsActive( now ) )
		{
			var ban = record.Kind == SuperuserModerationKind.Ban;
			var lift = ban ? SuperuserModerationMenu.CanUnban( state.Resolver, actor, record ) : SuperuserPermissions.Ungag;
			var any = state.Has( actor, SuperuserPermissions.Amend );
			var amend = SuperuserModerationMenu.AmendRefusal( ban, any, state.Has( actor, SuperuserPermissions.AmendOwn ),
				state.Has( actor, ban ? SuperuserPermissions.Ban : SuperuserPermissions.Gag ), record.Policy, record.Actor, actor, record.EditCount );
			json["lift"] = JsonValue.Create( lift != "" && state.Resolver.MayAct( actor, lift, record.Target ).IsAllowed );
			json["edit"] = JsonValue.Create( amend == "" && state.Resolver.MayAct( actor, any ? SuperuserPermissions.Amend : SuperuserPermissions.AmendOwn, record.Target ).IsAllowed );
		}
		else if ( detail && record.IsRevoked )
		{
			json["revoked"] = JsonValue.Create( SuperuserMenuJson.Ticks( record.Revoked ) );
			var name = SuperuserMenuJson.Name( state, record.RevokedBy );
			json["revokedBy"] = JsonValue.Create( name == "" ? record.RevokedBy : name );
			json["revokeReason"] = JsonValue.Create( record.RevokeReason );
		}
		return json;
	}

	// A player's history (everything but notes) or notes, newest first; both need the history permission
	static JsonObject Records( SuperuserHostState state, string actor, SuperuserMenuRequest request, bool notes )
	{
		if ( !SuperuserSteamId.IsValid( request.Key ) ) return Failed( "Name a player by Steam ID." );
		if ( !state.Has( actor, SuperuserPermissions.History ) ) return Failed( "You can't see players' history." );
		var matches = new List<SuperuserModerationRecord>();
		var records = state.Data.Ledger.All();
		for ( var i = records.Count - 1; i >= 0; i-- )
		{
			var record = records[i];
			if ( record.Target != request.Key || (record.Kind == SuperuserModerationKind.Note) != notes ) continue;
			if ( notes && record.IsRevoked ) continue;
			matches.Add( record );
		}

		var now = SuperuserHostState.Now();
		var items = new JsonArray();
		var first = SuperuserMenuJson.First( matches.Count, request.Page );
		for ( var i = first; i < matches.Count && i < first + SuperuserMenuHost.PageSize; i++ ) items.Add( SuperuserMenuJson.Record( state, matches[i], now ) );
		return SuperuserMenuJson.Page( items, matches.Count );
	}

	// The addresses a player was seen from, newest first: only for staff with admin.players.ip
	static JsonObject Addresses( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		if ( !SuperuserSteamId.IsValid( request.Key ) ) return Failed( "Name a player by Steam ID." );
		if ( !state.Has( actor, SuperuserPermissions.Ip ) ) return Failed( "You can't see players' addresses." );
		var player = state.Menu.Seen.Player( request.Key );
		var addresses = player is null ? new List<string>() : player.Addresses();
		var items = new JsonArray();
		var first = SuperuserMenuJson.First( addresses.Count, request.Page );
		for ( var i = first; i < addresses.Count && i < first + SuperuserMenuHost.PageSize; i++ ) items.Add( JsonValue.Create( addresses[i] ) );
		return SuperuserMenuJson.Page( items, addresses.Count );
	}

	// Linked accounts for a player (staff links, family sharing, shared tokens/IPs/networks, flagged matches): only for admin.evasion.review; never raw IPs or hashes
	static JsonObject Linked( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		if ( !SuperuserSteamId.IsValid( request.Key ) ) return Failed( "Name a player by Steam ID." );
		if ( !state.Has( actor, SuperuserPermissions.EvasionReview ) ) return Failed( "You can't review ban evasion." );
		var now = SuperuserHostState.Now();
		var linked = SuperuserEvasionMenu.Linked( state.Data.Identities, state.Evasion.Result( request.Key ), request.Key );
		var banned = new HashSet<string>();
		for ( var i = 0; i < linked.Count && i < SuperuserEvasionMenu.MaximumLinked; i++ )
			if ( state.Data.Ledger.Active( linked[i].SteamId, SuperuserModerationKind.Ban, now ) is not null ) banned.Add( linked[i].SteamId );
		linked.Sort( ( a, b ) => a.Priority != b.Priority ? a.Priority.CompareTo( b.Priority )
			: banned.Contains( b.SteamId ).CompareTo( banned.Contains( a.SteamId ) ) != 0 ? banned.Contains( b.SteamId ).CompareTo( banned.Contains( a.SteamId ) )
			: string.CompareOrdinal( a.SteamId, b.SteamId ) );
		var items = new JsonArray();
		var first = SuperuserMenuJson.First( linked.Count, request.Page );
		for ( var i = first; i < linked.Count && i < first + SuperuserMenuHost.PageSize; i++ )
		{
			var entry = linked[i];
			var row = new JsonObject();
			row["steamId"] = JsonValue.Create( entry.SteamId );
			row["name"] = JsonValue.Create( SuperuserMenuJson.Name( state, entry.SteamId ) );
			row["why"] = JsonValue.Create( entry.Why );
			row["banned"] = JsonValue.Create( banned.Contains( entry.SteamId ) );
			items.Add( row );
		}

		return SuperuserMenuJson.Page( items, linked.Count );
	}

	// Evidence rows behind a player's latest ban-evasion score: only for admin.evasion.review; never raw IPs or hashes
	static JsonObject Evidence( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		if ( !SuperuserSteamId.IsValid( request.Key ) ) return Failed( "Name a player by Steam ID." );
		if ( !state.Has( actor, SuperuserPermissions.EvasionReview ) ) return Failed( "You can't review ban evasion." );
		var rows = SuperuserEvasionMenu.Evidence( state.Evasion.Result( request.Key ) );
		var items = new JsonArray();
		var first = SuperuserMenuJson.First( rows.Count, request.Page );
		for ( var i = first; i < rows.Count && i < first + SuperuserMenuHost.PageSize; i++ )
		{
			var entry = rows[i];
			var row = new JsonObject();
			row["signal"] = JsonValue.Create( SuperuserEvasionMenu.SignalTitle( entry.Signal ) );
			row["points"] = JsonValue.Create( entry.Points );
			row["detail"] = JsonValue.Create( entry.Text );
			items.Add( row );
		}

		return SuperuserMenuJson.Page( items, rows.Count );
	}

	// The default query is still Home's outstanding queue. Inspectors follow one exact id even after a tab change.
	static JsonObject Reports( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		var access = state.ReportAccess( actor );
		if ( !access.CanRead ) return Failed( "You can't read player reports." );
		var book = state.Data.Reports;
		var items = new JsonArray();
		if ( request.Key == "detail" )
		{
			var one = book.ById( request.Search );
			if ( access.Visible( one ) ) items.Add( ReportRow( state, actor, one, access ) );
			return SuperuserMenuJson.Page( items, items.Count );
		}
		var scope = request.Key.Split( ':' );
		var category = scope.Length > 1 ? scope[1] : "";
		Func<SuperuserReport, bool> search = null;
		if ( request.Search != "" ) search = report => MatchesReport( state, actor, report, request.Search );
		var page = book.Page( access, request.Page, scope[0], category, search );
		foreach ( var report in page.Items ) items.Add( ReportRow( state, actor, report, access ) );
		var answer = SuperuserMenuJson.Page( items, page.Total );
		answer["openReports"] = JsonValue.Create( page.Open );
		return answer;
	}

	static bool MatchesReport( SuperuserHostState state, string actor, SuperuserReport report, string search )
	{
		if ( SuperuserMenuJson.Matches( search, VisibleName( state, actor, report.Target ), report.Target ) ) return true;
		if ( SuperuserMenuJson.Matches( search, VisibleName( state, actor, report.Reporter ), report.Reporter ) ) return true;
		var lower = search.ToLowerInvariant();
		return report.Text.ToLowerInvariant().Contains( lower ) || report.Id.StartsWith( lower );
	}

	static JsonObject ReportRow( SuperuserHostState state, string actor, SuperuserReport report, SuperuserReportAccess access )
	{
		var row = new JsonObject();
		row["id"] = JsonValue.Create( report.Id );
		row["shortId"] = JsonValue.Create( report.ShortId );
		row["reporterSteamId"] = JsonValue.Create( report.Reporter );
		row["reporterName"] = JsonValue.Create( VisibleName( state, actor, report.Reporter ) );
		row["targetSteamId"] = JsonValue.Create( report.Target );
		row["targetName"] = JsonValue.Create( VisibleName( state, actor, report.Target ) );
		row["staffTarget"] = JsonValue.Create( access.Staff( report.Target ) );
		row["canHandle"] = JsonValue.Create( report.IsOpen && access.CanHandle( report ) );
		row["text"] = JsonValue.Create( report.Text );
		row["created"] = JsonValue.Create( SuperuserMenuJson.Ticks( report.Created ) );
		row["category"] = JsonValue.Create( report.Category );
		if ( report.ClaimedBy != "" )
		{
			row["claimedBy"] = JsonValue.Create( StaffName( state, actor, report.ClaimedBy ) );
			row["claimed"] = JsonValue.Create( SuperuserMenuJson.Ticks( report.Claimed ) );
		}
		if ( !report.IsOpen )
		{
			row["dismissed"] = JsonValue.Create( report.State == SuperuserReportState.Dismissed );
			row["closedBy"] = JsonValue.Create( StaffName( state, actor, report.ClosedBy ) );
			row["closed"] = JsonValue.Create( SuperuserMenuJson.Ticks( report.Closed ) );
			row["note"] = JsonValue.Create( report.Resolution );
		}
		return row;
	}

	static string StaffName( SuperuserHostState state, string actor, string id )
	{
		if ( id == SuperuserRankResolver.Console ) return "Console";
		var name = VisibleName( state, actor, id );
		return string.IsNullOrEmpty( name ) ? id : name;
	}

	static string VisibleName( SuperuserHostState state, string actor, string steamId )
	{
		if ( state.Vanish.IsVanished( steamId ) && !state.Vanish.MayFind( state, actor ) ) return state.Menu.Seen.Name( steamId );
		return SuperuserMenuJson.Name( state, steamId );
	}
}
