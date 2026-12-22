/// <summary>
/// Ranks for the admin menu: every rank (owner and player included, highest immunity first), one rank in full, the
/// players holding rank data, one player's direct entries, and permission keys (all, or as one rank sees them). Seen
/// only by staff who assign ranks (admin.ranks.manage), explain permissions (admin.permissions.explain), or owners.
/// </summary>
public static class SuperuserMenuRankLists
{
	public static JsonObject Answer( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		var owner = state.Resolver.RankGroup( actor ) == SuperuserGroup.OwnerId;
		if ( !owner && !state.Has( actor, SuperuserPermissions.RanksManage ) && !state.Has( actor, SuperuserPermissions.PermissionsExplain ) )
			return SuperuserMenuJson.Failed( "You can't see the ranks." );
		string list = request.List;
		switch ( list )
		{
			case "rankaccess": return Access( state, actor, request );
			case "ranks": return Ranks( state, actor, request );
			case "rank": return Rank( state, actor, request.Key );
			case "members": return Members( state, actor, request );
			case "user": return User( state, actor, request.Key );
			case "permissions": return Permissions( state, request, false );
		}

		return Permissions( state, request, true );
	}

	// A read-only preview, not a command. Use the exact same permission, deny and immunity rules as the host.
	static JsonObject Access( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		if ( !state.Has( actor, SuperuserPermissions.PermissionsExplain ) ) return SuperuserMenuJson.Failed( "You can't check permissions." );
		var ids = request.Key.Split( ':' );
		if ( ids.Length > 2 || !SuperuserSteamId.IsValid( ids[0] ) || (ids.Length == 2 && !SuperuserSteamId.IsValid( ids[1] )) )
			return SuperuserMenuJson.Failed( "Pick a player by Steam ID." );
		if ( SuperuserMenuPlayerLists.Hidden( state, actor, ids[0] ) || (ids.Length == 2 && SuperuserMenuPlayerLists.Hidden( state, actor, ids[1] )) )
			return SuperuserMenuJson.Failed( "That player is unavailable." );
		var decision = ids.Length == 1 ? state.Resolver.Explain( ids[0], request.Search )
			: request.Search == "" ? state.Resolver.ExplainImmunity( ids[0], ids[1] )
			: state.Resolver.MayAct( ids[0], request.Search, ids[1] );
		var item = new JsonObject();
		item["allowed"] = JsonValue.Create( decision.IsAllowed );
		item["reason"] = JsonValue.Create( decision.Reason );
		return SuperuserMenuJson.One( item );
	}

	static JsonObject Ranks( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		var ids = Ids( state );
		var matches = new List<string>();
		foreach ( var id in ids )
			if ( request.Search == "" || SuperuserMenuJson.Matches( request.Search, SuperuserMenuJson.Title( state, id ), id ) ) matches.Add( id );
		var counts = Counts( state, actor );
		var items = new JsonArray();
		var first = SuperuserMenuJson.First( matches.Count, request.Page );
		for ( var i = first; i < matches.Count && i < first + SuperuserMenuHost.PageSize; i++ ) items.Add( Summary( state, actor, matches[i], counts, false ) );
		return SuperuserMenuJson.Page( items, matches.Count );
	}

	static JsonObject Rank( SuperuserHostState state, string actor, string id )
	{
		if ( id != SuperuserGroup.OwnerId && state.Data.Ranks.Group( id ) is null ) return SuperuserMenuJson.Failed( $"There is no rank '{id}'." );
		return SuperuserMenuJson.One( Summary( state, actor, id, Counts( state, actor ), true ) );
	}

	// Owner first, then the groups by immunity (highest first), by id on a tie
	public static List<string> Ids( SuperuserHostState state )
	{
		var groups = state.Data.Ranks.Groups();
		groups.Sort( ( a, b ) => a.Immunity != b.Immunity ? b.Immunity.CompareTo( a.Immunity ) : string.CompareOrdinal( a.Id, b.Id ) );
		var ids = new List<string> { SuperuserGroup.OwnerId };
		foreach ( var group in groups ) ids.Add( group.Id );
		return ids;
	}

	// How many players hold each group (owners counted under owner)
	static Dictionary<string, int> Counts( SuperuserHostState state, string actor )
	{
		var counts = new Dictionary<string, int>();
		var owners = state.Resolver.OwnerIds();
		counts[SuperuserGroup.OwnerId] = 0;
		foreach ( var owner in owners )
			if ( !SuperuserMenuPlayerLists.Hidden( state, actor, owner ) ) counts[SuperuserGroup.OwnerId]++;
		foreach ( var user in state.Data.Ranks.Users() )
		{
			if ( owners.Contains( user.SteamId ) || SuperuserMenuPlayerLists.Hidden( state, actor, user.SteamId ) ) continue;
			foreach ( var group in user.Groups() ) counts[group] = (counts.ContainsKey( group ) ? counts[group] : 0) + 1;
		}
		if ( state.SeesPlayers( actor ) )
		{
			var implicitPlayers = 0;
			foreach ( var player in state.Menu.Seen.All() )
				if ( ImplicitPlayer( state, actor, owners, player.SteamId ) ) implicitPlayers++;
			if ( !counts.ContainsKey( SuperuserRanks.PlayerGroup ) ) counts[SuperuserRanks.PlayerGroup] = 0;
			counts[SuperuserRanks.PlayerGroup] += implicitPlayers;
		}
		return counts;
	}

	static bool ImplicitPlayer( SuperuserHostState state, string actor, HashSet<string> owners, string id )
	{
		var user = state.Data.Ranks.User( id );
		return (user is null || user.Groups().Count == 0) && !owners.Contains( id ) && !SuperuserMenuPlayerLists.Hidden( state, actor, id );
	}

	static JsonObject Summary( SuperuserHostState state, string actor, string id, Dictionary<string, int> counts, bool full )
	{
		var group = state.Data.Ranks.Group( id );
		var json = new JsonObject();
		json["id"] = JsonValue.Create( id );
		json["title"] = JsonValue.Create( SuperuserMenuJson.Title( state, id ) );
		if ( id == SuperuserGroup.OwnerId )
		{
			var style = state.OwnerStyle;
			if ( style.DisplayName != "" ) json["displayName"] = JsonValue.Create( style.DisplayName );
			if ( style.ColorHex != "" ) json["color"] = JsonValue.Create( style.ColorHex );
		}
		if ( group is not null && group.DisplayName != "" ) json["displayName"] = JsonValue.Create( group.DisplayName );
		if ( group is not null && group.ColorHex != "" ) json["color"] = JsonValue.Create( group.ColorHex );
		if ( state.Has( actor, SuperuserPermissions.RanksManage ) )
			json["assignProblem"] = JsonValue.Create( state.Resolver.GrantProblem( actor, id ) );
		json["immunity"] = JsonValue.Create( group is null ? SuperuserOwners.OwnerImmunity : group.Immunity );
		json["effectiveImmunity"] = JsonValue.Create( group is null ? SuperuserOwners.OwnerImmunity : state.Resolver.GroupLevel( id ) );
		json["parents"] = SuperuserMenuJson.Texts( group is null ? new List<string>() : group.Parents() );
		// The client may have only one page of ranks. Supply the host's complete breadth-first override order.
		if ( group is not null ) json["settingRanks"] = SuperuserMenuJson.Texts( state.Data.Ranks.Ancestors( id ) );
		json["members"] = JsonValue.Create( id == SuperuserRanks.PlayerGroup ? 0 : counts.ContainsKey( id ) ? counts[id] : 0 );
		if ( !full ) return json;
		json["allowed"] = SuperuserMenuJson.Texts( Entries( group is null ? null : group.Permissions, SuperuserPermissionEffect.Allow ) );
		json["denied"] = SuperuserMenuJson.Texts( Entries( group is null ? null : group.Permissions, SuperuserPermissionEffect.Deny ) );
		var limits = state.Data.Punishment.Limits;
		var ban = limits.Limit( id, SuperuserModerationKind.Ban );
		var gag = limits.Limit( id, SuperuserModerationKind.VoiceGag );
		json["banLimit"] = JsonValue.Create( ban is null ? "" : ban.Text() );
		json["gagLimit"] = JsonValue.Create( gag is null ? "" : gag.Text() );
		return json;
	}

	static List<string> Entries( SuperuserPermissionEntries entries, SuperuserPermissionEffect effect )
	{
		var keys = new List<string>();
		if ( entries is null ) return keys;
		foreach ( var key in entries.Keys() )
			if ( entries.Effect( key ) == effect ) keys.Add( key );
		keys.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		return keys;
	}

	// Players with rank data in a rank ("" every one, "owner" the owners), by name
	static JsonObject Members( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		var key = request.Key;
		var ids = new List<string>();
		var owners = state.Resolver.OwnerIds();
		if ( key == "" || key == SuperuserGroup.OwnerId ) ids.AddRange( owners );
		if ( key != SuperuserGroup.OwnerId )
		{
			if ( key != "" && state.Data.Ranks.Group( key ) is null ) return SuperuserMenuJson.Failed( $"There is no rank '{key}'." );
			foreach ( var user in state.Data.Ranks.Users() )
				if ( !owners.Contains( user.SteamId ) && (key == "" || user.Groups().Contains( key )) ) ids.Add( user.SteamId );
			if ( key == SuperuserRanks.PlayerGroup && state.SeesPlayers( actor ) )
				foreach ( var player in state.Menu.Seen.All() )
					if ( ImplicitPlayer( state, actor, owners, player.SteamId ) ) ids.Add( player.SteamId );
		}

		var matches = new List<string>();
		foreach ( var id in ids )
			if ( !SuperuserMenuPlayerLists.Hidden( state, actor, id ) && (request.Search == "" || SuperuserMenuJson.Matches( request.Search, SuperuserMenuJson.Name( state, id ), id )) ) matches.Add( id );
		var items = new JsonArray();
		var first = SuperuserMenuJson.First( matches.Count, request.Page );
		for ( var i = first; i < matches.Count && i < first + SuperuserMenuHost.PageSize; i++ )
		{
			items.Add( Member( state, actor, matches[i], false ) );
		}
		return SuperuserMenuJson.Page( items, matches.Count );
	}

	static JsonObject User( SuperuserHostState state, string actor, string steamId )
	{
		if ( !SuperuserSteamId.IsValid( steamId ) ) return SuperuserMenuJson.Failed( "Name a player by Steam ID." );
		return SuperuserMenuJson.One( Member( state, actor, steamId, true ) );
	}

	static JsonObject Member( SuperuserHostState state, string actor, string steamId, bool full )
	{
		var user = state.Data.Ranks.User( steamId );
		var json = new JsonObject();
		json["steamId"] = JsonValue.Create( steamId );
		var hidden = SuperuserMenuPlayerLists.Hidden( state, actor, steamId );
		json["name"] = JsonValue.Create( hidden ? "" : SuperuserMenuJson.Name( state, steamId ) );
		json["rank"] = JsonValue.Create( state.Resolver.RankGroup( steamId ) );
		json["immunity"] = JsonValue.Create( state.Resolver.Immunity( steamId ) );
		json["online"] = JsonValue.Create( !hidden && state.FindPlayer( steamId ) is not null );
		json["releaseOwner"] = JsonValue.Create( state.MayReleaseOwner( actor, steamId ) );
		json["allowRank"] = JsonValue.Create( !hidden && SuperuserMenuPlayerLists.CanChangeRank( state, actor, steamId ) );
		json["expires"] = JsonValue.Create( SuperuserMenuPlayerLists.RankEnds( state, steamId ) );
		json["direct"] = JsonValue.Create( user is null ? 0 : user.Permissions.Count );
		if ( !full ) return json;
		json["allowed"] = SuperuserMenuJson.Texts( Entries( user is null ? null : user.Permissions, SuperuserPermissionEffect.Allow ) );
		json["denied"] = SuperuserMenuJson.Texts( Entries( user is null ? null : user.Permissions, SuperuserPermissionEffect.Deny ) );
		return json;
	}

	// Every permission key (Superuser's and running modules'); with a rank, how that rank sees each; granted: only those it sets or inherits
	static JsonObject Permissions( SuperuserHostState state, SuperuserMenuRequest request, bool granted )
	{
		var rank = request.Key;
		if ( rank != "" && rank != SuperuserGroup.OwnerId && state.Data.Ranks.Group( rank ) is null ) return SuperuserMenuJson.Failed( $"There is no rank '{rank}'." );
		var keys = state.KnownPermissions();
		var search = request.Search.ToLowerInvariant();
		var matches = new List<string>();
		// Keep stored grants editable even while their module is disabled.
		if ( rank != "" && rank != SuperuserGroup.OwnerId )
		{
			var registered = new HashSet<string>( keys );
			foreach ( var key in state.Data.Ranks.Group( rank ).Permissions.Keys() )
				if ( registered.Add( key ) ) keys.Add( key );
		}
		var order = new Dictionary<string, string>();
		foreach ( var key in keys )
		{
			var category = state.PermissionCategory( key );
			var module = state.PermissionOwner( key );
			if ( search != "" && !key.Contains( search ) && !category.ToLowerInvariant().Contains( search )
				&& !module.Contains( search ) && !state.PermissionTitle( key ).ToLowerInvariant().Contains( search ) ) continue;
			if ( granted && (rank == "" || Effect( state, rank, key ) == "") ) continue;
			matches.Add( key );
			if ( rank != "" ) order[key] = module + "\n" + category + "\n" + key;
		}
		if ( rank != "" ) matches.Sort( ( a, b ) => string.CompareOrdinal( order[a], order[b] ) );

		var items = new JsonArray();
		var first = SuperuserMenuJson.First( matches.Count, request.Page );
		for ( var i = first; i < matches.Count && i < first + SuperuserMenuHost.PageSize; i++ )
		{
			var json = new JsonObject();
			json["key"] = JsonValue.Create( matches[i] );
			json["title"] = JsonValue.Create( state.PermissionTitle( matches[i] ) );
			json["category"] = JsonValue.Create( state.PermissionCategory( matches[i] ) );
			var description = state.PermissionDescription( matches[i] );
			json["description"] = JsonValue.Create( description == "" ? SuperuserMenuPermissionText.Describe( matches[i] ) : description );
			json["module"] = JsonValue.Create( state.PermissionOwner( matches[i] ) );
			json["effect"] = JsonValue.Create( rank == "" ? "" : Effect( state, rank, matches[i] ) );
			items.Add( json );
		}

		return SuperuserMenuJson.Page( items, matches.Count );
	}

	// "allow"/"deny" set on the rank itself, "allow:<rank>"/"deny:<rank>" inherited (a deny anywhere wins), "" none
	static string Effect( SuperuserHostState state, string rank, string key )
	{
		if ( rank == SuperuserGroup.OwnerId ) return "allow";
		var own = state.Data.Ranks.Group( rank ).Permissions.Effect( key );
		if ( own == SuperuserPermissionEffect.Deny ) return "deny";
		var inherited = "";
		foreach ( var ancestor in state.Data.Ranks.Ancestors( rank ) )
		{
			if ( ancestor == rank ) continue;
			var effect = state.Data.Ranks.Group( ancestor ).Permissions.Effect( key );
			if ( effect == SuperuserPermissionEffect.Deny ) return "deny:" + ancestor;
			if ( effect == SuperuserPermissionEffect.Allow && inherited == "" ) inherited = "allow:" + ancestor;
		}

		return own == SuperuserPermissionEffect.Allow ? "allow" : inherited;
	}
}
