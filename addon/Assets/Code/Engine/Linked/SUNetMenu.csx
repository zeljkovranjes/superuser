/// <summary>
/// What the host tells a staff member's menu about the network: a small part every staff member gets (is there one, may I
/// punish on all of it), more for network.manage, and the paged lists of punishments, staff and a player's history.
/// </summary>
public static class SUNetMenu
{
	const int MostServers = 200;

	/// <summary>The pushed part "network".</summary>
	public static JsonObject Part( SuperuserHostState state, string id )
	{
		var net = state.Network;
		var sync = net.Sync;
		var json = new JsonObject();
		json["state"] = JsonValue.Create( sync.State );
		var manage = state.Has( id, SuperuserPermissions.NetworkManage );
		var owner = state.Resolver.RankGroup( id ) == SuperuserGroup.OwnerId;
		if ( net.Job( id ) is SUNetJob job ) json["job"] = Job( job );
		if ( !sync.IsLinked )
		{
			if ( owner ) json["error"] = JsonValue.Create( sync.Error );
			return json;
		}
		var rules = net.Book.Rules;
		json["here"] = JsonValue.Create( net.Here );
		json["why"] = JsonValue.Create( net.WhyNotEverywhere( state, id ) );
		json["main"] = JsonValue.Create( rules.Main );
		json["networkOwner"] = JsonValue.Create( rules.Owner != "" && rules.Owner == id );
		json["online"] = JsonValue.Create( sync.Online );
		state.Remote.Describe( state, id, json );
		if ( !manage && !state.Remote.MayView( state, id ) ) return json;
		var servers = new JsonArray();
		foreach ( var server in net.Book.Servers() )
			if ( server.Active && servers.Count < MostServers ) servers.Add( Server( net, server ) );
		json["servers"] = servers;
		json["poll"] = JsonValue.Create( sync.PollMs );
		json["waiting"] = JsonValue.Create( net.Waiting );
		json["synced"] = JsonValue.Create( sync.SyncedAt < 0.0 ? 0 : SuperuserMenuJson.Ticks( SuperuserHostState.Now() - (long)(RealTime.NowDouble - sync.SyncedAt) ) );
		if ( !manage ) return json;
		json["error"] = JsonValue.Create( sync.Error );
		json["address"] = JsonValue.Create( sync.Config.Url );
		json["mode"] = JsonValue.Create( rules.Mode );
		json["service"] = JsonValue.Create( rules.Service );
		json["budget"] = JsonValue.Create( rules.Budget );
		json["base"] = JsonValue.Create( rules.BasePollMs );
		json["used"] = JsonValue.Create( sync.Used );
		json["confirmAll"] = JsonValue.Create( rules.ConfirmAll );
		json["ask"] = SuperuserMenuJson.Texts( net.RanksToAsk( state ) );
		return json;
	}

	static JsonObject Job( SUNetJob job )
	{
		var json = new JsonObject();
		json["number"] = JsonValue.Create( job.Number );
		json["kind"] = JsonValue.Create( job.Kind );
		json["state"] = JsonValue.Create( job.State );
		json["text"] = JsonValue.Create( job.Text );
		json["url"] = JsonValue.Create( job.Url );
		json["code"] = JsonValue.Create( job.Code );
		return json;
	}

	static JsonObject Server( SUNetHost net, SUNetServer server )
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( server.Id );
		json["name"] = JsonValue.Create( server.Name );
		json["gamemode"] = JsonValue.Create( server.Gamemode );
		json["version"] = JsonValue.Create( server.Version );
		json["format"] = JsonValue.Create( server.Format );
		json["remote"] = JsonValue.Create( server.Remote );
		var live = server.LiveAt >= 0.0;
		json["live"] = JsonValue.Create( live );
		var abilities = new JsonObject();
		foreach ( var action in server.Abilities.Keys ) abilities[action] = JsonValue.Create( server.Abilities[action] );
		json["abilities"] = abilities;
		if ( !live ) return json;
		json["online"] = JsonValue.Create( server.Online );
		json["seen"] = JsonValue.Create( SuperuserMenuJson.Ticks( server.LastSeenMs / 1000 ) );
		json["players"] = JsonValue.Create( server.Players );
		json["maxPlayers"] = JsonValue.Create( server.MostPlayers );
		json["poll"] = JsonValue.Create( server.PollMs );
		json["punishments"] = JsonValue.Create( server.Punishments );
		if ( !server.Remote && server.Id != net.Here ) return json;
		json["map"] = JsonValue.Create( server.Map );
		json["tickrate"] = JsonValue.Create( server.Tickrate );
		json["frame"] = JsonValue.Create( server.FrameMs );
		json["uptime"] = JsonValue.Create( server.UptimeSeconds );
		return json;
	}

	/// <summary>The lists "network.bans", "network.staff", "network.log" and "network.history".</summary>
	public static JsonObject Answer( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		if ( !state.Network.Sync.IsLinked ) return SuperuserMenuJson.Failed( "This server isn't linked to a network." );
		if ( request.List == "network.history" ) return History( state, actor, request );
		if ( !state.Has( actor, SuperuserPermissions.NetworkManage ) ) return SuperuserMenuJson.Failed( "You can't manage the network." );
		if ( request.List == "network.bans" ) return Bans( state, request );
		if ( request.List == "network.log" ) return Entries( state, request );
		return Staff( state, request );
	}

	// key: all, bans, gags, warnings, global or local
	static JsonObject Bans( SuperuserHostState state, SuperuserMenuRequest request )
	{
		var book = state.Network.Book;
		var now = SuperuserHostState.Now();
		var search = request.Search.Trim().ToLowerInvariant();
		var found = new List<SUNetPunishment>();
		foreach ( var row in book.All() )
		{
			if ( !row.InForce( now ) ) continue;
			if ( request.Key == "bans" && row.Type != "ban" || request.Key == "gags" && row.Type != "gag" || request.Key == "warnings" && row.Type != "warn"
				|| request.Key == "global" && !row.Everywhere || request.Key == "local" && row.Everywhere ) continue;
			if ( search != "" && !Has( row.Name, search ) && !row.SteamId.Contains( search ) && !Has( row.Reason, search ) && !Has( row.ActorName, search ) && !row.Id.StartsWith( search )
				&& !Has( book.ServerName( row.Origin ), search ) ) continue;
			found.Add( row );
		}
		found.Sort( ( a, b ) => b.Created != a.Created ? (b.Created > a.Created ? 1 : -1) : string.CompareOrdinal( a.Id, b.Id ) );
		var items = new JsonArray();
		for ( var i = SuperuserMenuJson.First( found.Count, request.Page ); i < found.Count && items.Count < SuperuserMenuHost.PageSize; i++ ) items.Add( Row( state, found[i] ) );
		return SuperuserMenuJson.Page( items, found.Count );
	}

	static bool Has( string text, string search ) => text.ToLowerInvariant().Contains( search );

	/// <summary>A network punishment as every list shows it.</summary>
	public static JsonObject Row( SuperuserHostState state, SUNetPunishment row )
	{
		var net = state.Network;
		var json = new JsonObject();
		json["id"] = JsonValue.Create( row.Id );
		json["kind"] = JsonValue.Create( row.Type );
		json["steamId"] = JsonValue.Create( row.SteamId );
		json["name"] = JsonValue.Create( row.Name );
		json["reason"] = JsonValue.Create( row.Reason );
		json["actorName"] = JsonValue.Create( row.ActorName );
		json["actorSteamId"] = JsonValue.Create( row.Actor == SuperuserRankResolver.Console ? "" : row.Actor );
		json["created"] = JsonValue.Create( SuperuserMenuJson.Ticks( row.Created ) );
		json["expires"] = JsonValue.Create( SuperuserMenuJson.Ticks( row.Expires ) );
		json["state"] = JsonValue.Create( row.Revoked ? "revoked" : row.InForce( SuperuserHostState.Now() ) ? "active" : "expired" );
		json["points"] = JsonValue.Create( row.Points );
		json["origin"] = JsonValue.Create( row.Origin );
		json["originName"] = JsonValue.Create( Name( net, row.Origin ) );
		json["scope"] = JsonValue.Create( row.Target );
		json["scopeName"] = JsonValue.Create( row.Target == "" ? "" : Name( net, row.Target ) );
		json["own"] = JsonValue.Create( row.Origin == net.Here );
		json["lifted"] = JsonValue.Create( net.LiftedHere( row.Id ) );
		return json;
	}

	/// <summary>A linked server's name, or that it was removed.</summary>
	public static string Name( SUNetHost net, string server )
	{
		var known = net.Book.Server( server );
		return known is null ? "Removed server" : known.Name;
	}

	static JsonObject Staff( SuperuserHostState state, SuperuserMenuRequest request )
	{
		var net = state.Network;
		var search = request.Search.Trim().ToLowerInvariant();
		var found = new List<SUNetStaff>();
		foreach ( var row in net.Book.AllStaff() )
			if ( search == "" || Has( row.Name, search ) || row.SteamId.Contains( search ) || row.Rank.Contains( search ) ) found.Add( row );
		found.Sort( ( a, b ) => a.Rank != b.Rank ? string.CompareOrdinal( a.Rank, b.Rank ) : string.CompareOrdinal( a.Name + a.SteamId, b.Name + b.SteamId ) );
		var items = new JsonArray();
		for ( var i = SuperuserMenuJson.First( found.Count, request.Page ); i < found.Count && items.Count < SuperuserMenuHost.PageSize; i++ )
		{
			var row = found[i];
			var json = new JsonObject();
			json["steamId"] = JsonValue.Create( row.SteamId );
			json["name"] = JsonValue.Create( row.Name );
			json["rank"] = JsonValue.Create( row.Rank );
			json["rankTitle"] = JsonValue.Create( state.Data.Ranks.Group( row.Rank ) is null ? row.Rank : SuperuserMenuJson.Title( state, row.Rank ) );
			json["scoped"] = JsonValue.Create( row.Scoped );
			json["servers"] = SuperuserMenuJson.Texts( row.Servers );
			json["everywhere"] = JsonValue.Create( net.Book.Rules.Holds( row.Rank, SuperuserPermissions.NetworkBan ) );
			json["here"] = JsonValue.Create( row.Counts( net.Here ) ? net.RankState( state, row.Rank ) : "elsewhere" );
			json["waiting"] = JsonValue.Create( row.Waiting );
			items.Add( json );
		}
		return SuperuserMenuJson.Page( items, found.Count );
	}

	// The newest log lines of the network. key: one server's id, "" for all
	static JsonObject Entries( SuperuserHostState state, SuperuserMenuRequest request )
	{
		var net = state.Network;
		var search = request.Search.Trim().ToLowerInvariant();
		var found = new List<SUNetEntry>();
		var entries = net.Book.Entries();
		for ( var i = entries.Count - 1; i >= 0; i-- )
			if ( (request.Key == "" || entries[i].Origin == request.Key) && (search == "" || Has( entries[i].Summary, search ) || Has( entries[i].ActorName, search )) ) found.Add( entries[i] );
		var items = new JsonArray();
		for ( var i = SuperuserMenuJson.First( found.Count, request.Page ); i < found.Count && items.Count < SuperuserMenuHost.PageSize; i++ ) items.Add( Entry( net, found[i] ) );
		return SuperuserMenuJson.Page( items, found.Count );
	}

	public static JsonObject Entry( SUNetHost net, SUNetEntry entry )
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( entry.Id );
		json["at"] = JsonValue.Create( SuperuserMenuJson.Ticks( entry.Created ) );
		json["action"] = JsonValue.Create( entry.Action );
		json["actorName"] = JsonValue.Create( entry.ActorName );
		json["actorSteamId"] = JsonValue.Create( SuperuserSteamId.IsValid( entry.Actor ) ? entry.Actor : "" );
		json["steamId"] = JsonValue.Create( entry.SteamId );
		json["text"] = JsonValue.Create( entry.Summary );
		json["origin"] = JsonValue.Create( entry.Origin );
		json["originName"] = JsonValue.Create( entry.Origin == "" ? "Network" : Name( net, entry.Origin ) );
		return json;
	}

	// key: the player's Steam ID. The backend's answer arrives later: until then the page says it is loading
	static JsonObject History( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		if ( !state.Has( actor, SuperuserPermissions.History ) ) return SuperuserMenuJson.Failed( "You can't see players' history." );
		if ( !SuperuserSteamId.IsValid( request.Key ) ) return SuperuserMenuJson.Failed( "Which player?" );
		if ( SuperuserMenuPlayerLists.Hidden( state, actor, request.Key ) ) return SuperuserMenuJson.Failed( "You can't see that player's history." );
		var rows = state.Network.History( request.Key );
		var items = new JsonArray();
		if ( rows is null )
		{
			var waiting = SuperuserMenuJson.Page( items, 0 );
			waiting["loading"] = JsonValue.Create( true );
			return waiting;
		}
		var found = new List<SUNetPunishment>();
		for ( var i = 0; i < rows.Count; i++ )
			if ( SUNetPunishment.Read( rows[i] as JsonArray ) is SUNetPunishment row ) found.Add( row );
		for ( var i = SuperuserMenuJson.First( found.Count, request.Page ); i < found.Count && items.Count < SuperuserMenuHost.PageSize; i++ ) items.Add( Row( state, found[i] ) );
		var page = SuperuserMenuJson.Page( items, found.Count );
		page["complete"] = JsonValue.Create( state.Network.Sync.Online );
		return page;
	}
}
