/// <summary>
/// /network: linking this server, syncing, network ranks, and what the network owner does with the pairing secret. The secret
/// is used for the one request and never kept, audited or journaled.
/// </summary>
public static class SUNetCommand
{
	const string Everywhere = "all";

	public static SuperuserCommandDescriptor Describe()
	{
		var command = new SuperuserCommandDescriptor( "network", SuperuserPermissions.NetworkManage, "Link this server to your network of servers, and manage its ranks and servers.", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Choice( "action", "status, sync, link, unlink, staff, rank, revoke, undo or config.",
				new List<string> { "status", "sync", "link", "unlink", "staff", "rank", "revoke", "undo", "config" } ).Optional() )
			.Argument( SuperuserArgumentDescriptor.Text( "first", "link: the address. staff: a Steam ID. rank: a rank. revoke: a server's id. undo: a punishment's id. config: name=value, several with commas." ).Optional() )
			.Argument( SuperuserArgumentDescriptor.Text( "second", "link, undo and config: the pairing secret. staff: the rank, or none. rank: use or ignore. revoke: none, 1h, 24h, 7d or all." ).Optional() )
			.Argument( SuperuserArgumentDescriptor.Text( "third", "staff: all, or server ids separated by commas. revoke: the pairing secret. undo: why." ).Optional() );
		return command;
	}

	/// <summary>What the audit keeps of the arguments: never the secret, wherever it was typed.</summary>
	public static string AuditArguments( string arguments )
	{
		var words = (arguments ?? "").Trim().Split( ' ' );
		var action = words[0].ToLowerInvariant();
		if ( action == "staff" || action == "rank" ) return arguments.Trim();
		if ( (action == "revoke" || action == "undo") && words.Length > 1 ) return action + " " + SuperuserAuditEntry.Brief( words[1], 64 );
		return SuperuserKey.IsValid( action ) ? action : "";
	}

	public static bool ReadOnly( SuperuserArguments arguments ) => Action( arguments ) == "status" || Action( arguments ) == "sync";

	static string Action( SuperuserArguments arguments ) => arguments.Has( "action" ) ? arguments.Text( "action" ) : "status";
	static string Text( SuperuserArguments arguments, string name ) => arguments.Has( name ) ? arguments.Text( name ).Trim() : "";
	static SuperuserCommandResult Refused( string text ) => SuperuserCommandResult.Refused( "invalid", text );

	public static SuperuserCommandResult Run( SuperuserHostState state, SuperuserHost host, string actor, SuperuserArguments arguments )
	{
		var action = Action( arguments );
		var net = state.Network;
		var first = Text( arguments, "first" );
		var second = Text( arguments, "second" );
		var third = Text( arguments, "third" );
		if ( action == "link" ) return Link( state, actor, first, second );
		if ( action == "status" ) return SuperuserCommandResult.Success( Status( state ) );
		if ( net.Sync.State == SUNetSync.Unlinked ) return SuperuserCommandResult.Refused( "nochange", "This server isn't linked to a network." );
		var owner = actor == SuperuserRankResolver.Console || state.Resolver.RankGroup( actor ) == SuperuserGroup.OwnerId;
		if ( action == "sync" )
		{
			net.Sync.SyncNow();
			return SuperuserCommandResult.Success( "Syncing." );
		}
		if ( action == "staff" ) return Staff( state, host, actor, first, second.ToLowerInvariant(), third );
		if ( !owner ) return SuperuserCommandResult.Refused( "denied", "Only this server's owners can do that." );
		if ( action == "unlink" )
		{
			net.Begin( actor, "unlink", "Leaving the network.", null );
			net.Leave( state, host );
			return SuperuserCommandResult.Success( "This server is leaving the network. Its own bans and warnings stay." );
		}
		if ( action == "rank" ) return UseRank( state, host, first, second );
		if ( action == "revoke" ) return Revoke( state, actor, first, second, third );
		if ( action == "undo" ) return Undo( state, actor, first, second, third );
		return Config( state, actor, first, second );
	}

	static SuperuserCommandResult Link( SuperuserHostState state, string actor, string url, string secret )
	{
		// The Steam sign-in happens on the owner's own screen, so the console can't do it
		if ( actor == SuperuserRankResolver.Console ) return SuperuserCommandResult.Refused( "unsupported", "Join as the owner and link from the menu: the sign-in opens in your Steam overlay." );
		if ( state.IsMigrated ) return SuperuserCommandResult.Refused( "unsupported", "This machine took over the game from another host. Link the server itself." );
		if ( state.Resolver.RankGroup( actor ) != SuperuserGroup.OwnerId ) return SuperuserCommandResult.Refused( "denied", "Only this server's owners can link it." );
		if ( url == "" || secret == "" ) return Refused( "Type the network's address and its pairing secret." );
		var local = SUNetSettings.On( state, SUNetSettings.AllowLocal );
		var name = string.IsNullOrWhiteSpace( Networking.ServerName ) ? "Unnamed server" : Networking.ServerName;
		var problem = state.Network.Sync.Link( url, local, secret, actor, name, RealTime.NowDouble );
		if ( problem is not null ) return Refused( problem );
		state.Network.Begin( actor, "link", "Waiting for the network.", null );
		return SuperuserCommandResult.Success( "Asking the network. A Steam sign-in opens next." );
	}

	static string Status( SuperuserHostState state )
	{
		var sync = state.Network.Sync;
		if ( sync.State == SUNetSync.Unlinked ) return "This server isn't linked to a network." + (sync.Error == "" ? "" : " " + sync.Error);
		if ( sync.State == SUNetSync.Pairing ) return "Linking: waiting for the Steam sign-in.";
		if ( sync.State == SUNetSync.Revoked ) return "The network owner removed this server. Unlink it here to clear its copy.";
		var link = sync.Online ? $"Connected, syncing every {sync.PollMs / 1000.0:0.#} s." : "Offline, using the local copy. " + sync.Error;
		return $"{link} {sync.Book.Servers().Count( server => server.Active )} servers, {sync.Book.Count} punishments in force, {state.Network.Waiting} waiting to be sent.";
	}

	// ---- Network ranks: given and removed on the main server, or anywhere by the network owner after a confirmation

	static SuperuserCommandResult Staff( SuperuserHostState state, SuperuserHost host, string actor, string steamId, string rank, string where )
	{
		if ( !SuperuserSteamId.IsValid( steamId ) ) return Refused( "Type the player's Steam ID." );
		var net = state.Network;
		if ( !net.IsLinked ) return SuperuserCommandResult.Refused( "nochange", "This server isn't linked to a network." );
		var given = rank == "none" || rank == SuperuserRanks.PlayerGroup ? "" : rank;
		var old = net.Book.Staff( steamId );
		if ( given == "" && old is null ) return SuperuserCommandResult.Refused( "nochange", $"{state.Who( steamId )} has no network rank." );
		var staff = new SUNetStaff { SteamId = steamId, Rank = given, Origin = net.Here, UpdatedBy = actor, Updated = SuperuserHostState.Now() };
		staff.Name = SuperuserMenuJson.Name( state, steamId );
		if ( staff.Name == "" && old is not null ) staff.Name = old.Name;
		var places = where == "" ? Everywhere : where;
		staff.Scoped = given != "" && places != Everywhere;
		if ( staff.Scoped )
			foreach ( var id in places.Split( ',' ) )
			{
				if ( net.Book.Server( id ) is null ) return Refused( $"There is no linked server '{id}'." );
				if ( !staff.Servers.Contains( id ) ) staff.Servers.Add( id );
			}

		if ( net.Book.Rules.Main != net.Here )
		{
			if ( actor != net.Book.Rules.Owner )
				return SuperuserCommandResult.Refused( "denied", $"Network ranks are given and removed on the main server ({net.Book.ServerName( net.Book.Rules.Main )}). Only the network owner can do it here." );
			return state.Remote.ChangeStaff( state, host, actor, staff );
		}
		if ( given != "" )
		{
			if ( given == SuperuserGroup.OwnerId ) return Refused( "Being an owner is never shared. Give owners on each server." );
			if ( state.Data.Ranks.Group( given ) is null ) return Refused( $"There is no rank '{given}' on this server. Create it here first." );
			var problem = state.Resolver.GrantProblem( actor, given );
			if ( problem != "" ) return SuperuserCommandResult.Refused( "denied", problem );
		}
		if ( old is not null )
		{
			var problem = state.Resolver.GrantProblem( actor, old.Rank );
			if ( problem != "" ) return SuperuserCommandResult.Refused( "denied", problem );
		}
		var outranks = state.Resolver.MayAct( actor, SuperuserPermissions.NetworkManage, steamId );
		if ( !outranks.IsAllowed ) return SuperuserCommandResult.Refused( "denied", outranks.Reason );

		var change = new SUNetStaffChange { Id = Guid.NewGuid().ToString(), Staff = staff, Actor = actor };
		change.ActorName = actor == SuperuserRankResolver.Console ? "Console" : SuperuserMenuJson.Name( state, actor );
		// A newer change of the same player replaces one still waiting
		for ( var i = net.Sync.Outbox.Staff.Count - 1; i >= 0; i-- )
			if ( net.Sync.Outbox.Staff[i].Staff.SteamId == steamId ) net.Sync.Outbox.Staff.RemoveAt( i );
		net.Sync.Outbox.Staff.Add( change );
		net.Sync.OutboxChanged = true;
		net.Book.Expect( staff );
		state.Rebuild( host );
		state.Menu.NetworkRowsChanged();
		var scope = staff.Scoped ? $"on {staff.Servers.Count} of the linked servers" : "on every linked server";
		return SuperuserCommandResult.Success( given == "" ? $"{state.Who( steamId )} has no network rank any more, on any server." : $"{state.Who( steamId )} is now {given} {scope}." );
	}

	static SuperuserCommandResult UseRank( SuperuserHostState state, SuperuserHost host, string rank, string choice )
	{
		if ( state.Data.Ranks.Group( rank ) is null ) return Refused( $"There is no rank '{rank}' on this server." );
		if ( choice != "use" && choice != "ignore" ) return Refused( "Type use or ignore after the rank." );
		var net = state.Network;
		net.Sync.Outbox.ChooseRank( rank, choice == "use" );
		net.Sync.OutboxChanged = true;
		state.Rebuild( host );
		state.Menu.NetworkRowsChanged();
		return SuperuserCommandResult.Success( choice == "use" ? $"Network staff with the rank '{rank}' now have this server's rank '{rank}'." : $"The network rank '{rank}' does nothing on this server." );
	}

	// ---- With the pairing secret

	static SuperuserCommandResult Owner( SuperuserHostState state, string actor, JsonObject what, string secret, string text, Action<SUNetReply> done )
	{
		if ( secret.Length < 16 ) return Refused( "Type the pairing secret again: it isn't kept." );
		var job = state.Network.Begin( actor, "owner", text, done );
		state.Network.Sync.AskOwner( what, secret, job.Number.ToString() );
		return SuperuserCommandResult.Success( text );
	}

	static SuperuserCommandResult Revoke( SuperuserHostState state, string actor, string id, string window, string secret )
	{
		var server = state.Network.Book.Server( id );
		if ( server is null || !server.Active ) return Refused( "There is no such linked server." );
		if ( window != "none" && window != "1h" && window != "24h" && window != "7d" && window != "all" ) return Refused( "Undo its punishments of: none, 1h, 24h, 7d or all." );
		var what = new JsonObject();
		what["do"] = JsonValue.Create( "revoke_server" );
		what["server"] = JsonValue.Create( id );
		what["window"] = JsonValue.Create( window );
		var job = state.Network;
		Action<SUNetReply> done = reply =>
		{
			if ( !reply.Ok ) return;
			var undone = SUNetJson.Long( reply.Json, "undone" );
			var text = $"{server.Name} was removed from the network." + (undone > 0 ? $" {undone} of its punishments were undone." : "");
			if ( job.Job( actor ) is SUNetJob mine ) mine.Text = text;
			job.Sync.SyncNow();
		};
		return Owner( state, actor, what, secret, $"Removing {server.Name}.", done );
	}

	static SuperuserCommandResult Undo( SuperuserHostState state, string actor, string id, string secret, string reason )
	{
		if ( !SuperuserModerationRecord.IsId( id ) ) return Refused( "Type the punishment's full id." );
		var what = new JsonObject();
		what["do"] = JsonValue.Create( "revoke_punishment" );
		what["punishment"] = JsonValue.Create( id );
		what["reason"] = JsonValue.Create( reason == "" ? "Undone by the network owner." : reason );
		var net = state.Network;
		Action<SUNetReply> done = reply =>
		{
			if ( !reply.Ok ) return;
			if ( net.Job( actor ) is SUNetJob mine ) mine.Text = "Undone on every server.";
			net.Sync.SyncNow();
		};
		return Owner( state, actor, what, secret, "Undoing it for the whole network.", done );
	}

	// changes: "host_mode=cf_paid,daily_budget=300000"
	static SuperuserCommandResult Config( SuperuserHostState state, string actor, string changes, string secret )
	{
		var what = new JsonObject();
		what["do"] = JsonValue.Create( "config" );
		foreach ( var change in changes.Split( ',' ) )
		{
			var equals = change.IndexOf( '=' );
			var key = equals < 0 ? "" : change.Substring( 0, equals );
			var value = equals < 0 ? "" : change.Substring( equals + 1 );
			if ( key == "host_mode" || key == "main_server_id" ) what[key] = JsonValue.Create( value );
			else if ( (key == "daily_budget" || key == "base_poll_ms") && SuperuserArgumentParser.IsInteger( value ) ) what[key] = JsonValue.Create( SuperuserArgumentParser.ReadInteger( value ) );
			else if ( key == "confirm_all" && (value == "true" || value == "false") ) what[key] = JsonValue.Create( value == "true" );
			else return Refused( "Change host_mode, daily_budget, base_poll_ms, main_server_id or confirm_all, like host_mode=self_hosted." );
		}
		var net = state.Network;
		Action<SUNetReply> done = reply =>
		{
			if ( !reply.Ok ) return;
			if ( net.Job( actor ) is SUNetJob mine ) mine.Text = "Saved for the whole network.";
			net.Sync.SyncNow();
		};
		return Owner( state, actor, what, secret, "Saving.", done );
	}
}
