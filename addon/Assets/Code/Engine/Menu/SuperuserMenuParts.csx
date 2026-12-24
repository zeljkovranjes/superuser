/// <summary>
/// What the host pushes to one staff member's menu, part by part, each sent only when it changed for them:
/// access (their permissions, owner, immunity), the server, problems for Home, recent activity, their commands, the
/// modules (summaries for the rail) and the version of every paged list. Message: {"op":"state", "&lt;part&gt;":…}.
/// </summary>
public static class SuperuserMenuParts
{
	public const string SuperuserVersion = "0.1.24";
	/// <summary>
	/// The layout of these parts and lists. Raise it when an older menu can't read them any more: another server's panel of
	/// a different format opens read-only.
	/// </summary>
	public const int PanelFormat = 1;
	const int MostProblems = 16;

	/// <summary>Sent once to someone who lost every staff permission: the client drops the menu and its data.</summary>
	public static string Revoked()
	{
		var access = new JsonObject();
		access["admin"] = JsonValue.Create( false );
		var message = new JsonObject();
		message["op"] = JsonValue.Create( "state" );
		message["access"] = access;
		return message.ToJsonString();
	}

	// Settings a staff member may change, sent whole (the Settings section searches and groups them itself)
	public const int MostSettings = SuperuserSettingRegistry.MaximumSettings + SuperuserSettings.MaximumGameSettings;
	public const int MostTools = 512;

	/// <summary>The parts that changed for <paramref name="subscriber"/> since they last got them; null when none did.</summary>
	public static string Changes( SuperuserHostState state, SuperuserHost host, SuperuserMenuHost menu, SuperuserMenuSubscriber subscriber )
	{
		var id = subscriber.SteamId;
		var message = new JsonObject();
		var any = false;
		if ( Add( message, subscriber, "access", Access( state, id ) ) ) any = true;
		if ( Add( message, subscriber, "server", Server( state, host, menu, id ) ) ) any = true;
		if ( Add( message, subscriber, "online", SuperuserMenuPlayerLists.Pushed( state, menu, id ) ) ) any = true;
		if ( Add( message, subscriber, "problems", Problems( state, id ) ) ) any = true;
		if ( Add( message, subscriber, "activity", Activity( state, menu, id ) ) ) any = true;
		if ( Add( message, subscriber, "commands", SuperuserMenuCommandsJson.Catalog( state, id ) ) ) any = true;
		if ( Add( message, subscriber, "modules", Modules( state, id ) ) ) any = true;
		if ( Add( message, subscriber, "views", menu.ScriptViews.Views( state, id ) ) ) any = true;
		var settings = SuperuserSettings.Visible( state, id, MostSettings );
		var settingsChanged = Add( message, subscriber, "settings", settings );
		if ( settingsChanged ) any = true;
		// Keep the catalog after settings, even when a large snapshot is split into separate messages.
		if ( subscriber.WantsRegisteredTools( settingsChanged ? settings : null ) )
		{
			var adapter = host.Adapter;
			var tools = adapter is null ? "[]" : adapter.RegisteredTools();
			if ( subscriber.Differs( "registeredTools", tools ) )
			{
				message["registeredTools"] = JsonNode.Parse( tools );
				any = true;
			}
		}
		if ( Add( message, subscriber, "network", SUNetMenu.Part( state, id ) ) ) any = true;
		if ( Add( message, subscriber, "logs", Logs( state, menu, id ) ) ) any = true;
		if ( Add( message, subscriber, "versions", Versions( menu, false ) ) ) any = true;
		if ( !any ) return null;
		message["op"] = JsonValue.Create( "state" );
		return message.ToJsonString();
	}

	/// <summary>
	/// The parts for a staff member of another server (<see cref="SUNetPanel"/>): what every section needs, and what the open
	/// ones do. Left out: join alerts, reports, chat and everything else that stays on its server.
	/// </summary>
	public static string ForPanel( SuperuserHostState state, SuperuserHost host, SuperuserMenuHost menu, SuperuserMenuSubscriber subscriber, bool home, bool settings )
	{
		var id = subscriber.SteamId;
		var message = new JsonObject();
		var any = false;
		if ( Add( message, subscriber, "access", Access( state, id ) ) ) any = true;
		if ( Add( message, subscriber, "server", Server( state, host, menu, id ) ) ) any = true;
		if ( Add( message, subscriber, "online", SuperuserMenuPlayerLists.Pushed( state, menu, id ) ) ) any = true;
		if ( Add( message, subscriber, "modules", Modules( state, id ) ) ) any = true;
		if ( Add( message, subscriber, "commands", SuperuserMenuCommandsJson.ForPanel( state, id ) ) ) any = true;
		if ( home && Add( message, subscriber, "problems", ModuleProblems( state, id ) ) ) any = true;
		if ( home && Add( message, subscriber, "activity", Activity( state, menu, id ) ) ) any = true;
		if ( settings && Add( message, subscriber, "settings", SuperuserSettings.Visible( state, id, MostSettings ) ) ) any = true;
		if ( Add( message, subscriber, "logs", NetworkLogs() ) ) any = true;
		if ( Add( message, subscriber, "versions", Versions( menu, true ) ) ) any = true;
		if ( !any ) return null;
		message["op"] = JsonValue.Create( "state" );
		return message.ToJsonString();
	}

	// Another server's log is what the network recorded of it
	static JsonObject NetworkLogs()
	{
		var kinds = new JsonArray();
		kinds.Add( JsonValue.Create( "network" ) );
		var json = new JsonObject();
		json["kinds"] = kinds;
		return json;
	}

	static JsonArray ModuleProblems( SuperuserHostState state, string id )
	{
		var problems = new JsonArray();
		if ( !state.Has( id, SuperuserPermissions.ModulesManage ) ) return problems;
		foreach ( var entry in state.Modules.Entries() )
			if ( problems.Count < MostProblems && (entry.State == "failed" || entry.State == "skipped") )
				problems.Add( Problem( "module." + (entry.Id == "" ? entry.TypeName : entry.Id), entry.State == "failed" ? "red" : "amber", $"{entry.Title} isn't running", entry.Reason, "modules", entry.Id ) );
		return problems;
	}

	static bool Add( JsonObject message, SuperuserMenuSubscriber subscriber, string part, JsonNode value )
	{
		if ( !subscriber.Differs( part, value.ToJsonString() ) ) return false;
		message[part] = value;
		return true;
	}

	static JsonObject Access( SuperuserHostState state, string id )
	{
		var rank = state.Resolver.RankGroup( id );
		var owner = rank == SuperuserGroup.OwnerId;
		var granted = new List<string>();
		if ( !owner )
			foreach ( var key in state.KnownPermissions() )
				if ( state.Has( id, key ) ) granted.Add( key );
		var json = new JsonObject();
		json["admin"] = JsonValue.Create( true );
		json["owner"] = JsonValue.Create( owner );
		json["immunity"] = JsonValue.Create( state.Resolver.Immunity( id ) );
		json["rank"] = JsonValue.Create( rank );
		json["steamId"] = JsonValue.Create( id ?? "" );
		json["permissions"] = SuperuserMenuJson.Texts( granted );
		return json;
	}

	static JsonObject Server( SuperuserHostState state, SuperuserHost host, SuperuserMenuHost menu, string id )
	{
		var json = new JsonObject();
		json["name"] = JsonValue.Create( Networking.ServerName ?? "" );
		json["map"] = JsonValue.Create( Networking.MapName ?? "" );
		json["players"] = JsonValue.Create( state.Remote.ForOthers ? SUNetHost.Visible( state ).Count : state.Players().Count );
		json["maxPlayers"] = JsonValue.Create( Networking.MaxPlayers );
		json["started"] = JsonValue.Create( SuperuserMenuJson.Ticks( menu.Started ) );
		json["version"] = JsonValue.Create( SuperuserVersion );
		json["dedicated"] = JsonValue.Create( Networking.IsDedicatedServer );
		json["gamemode"] = JsonValue.Create( Game.Ident ?? "" );
		json["tickrate"] = JsonValue.Create( Math.Round( host.Scene.FixedUpdateFrequency, 0 ) );
		json["frame"] = JsonValue.Create( Math.Round( state.Server.FrameMs, 0 ) );
		json["mapProblem"] = JsonValue.Create( SuperuserServerControl.MapProblem( host ) );
		json["restartProblem"] = JsonValue.Create( SuperuserServerControl.RestartProblem( state ) );
		// The same broad or per-setting grant checked again by set/reset. Other staff need audit access to read it.
		var edit = state.Resolver.MayChangeSetting( id, SuperuserCoreSettings.StaffHandoff ).IsAllowed;
		if ( !state.Remote.ForOthers && (edit || state.Has( id, SuperuserPermissions.AuditRead )) )
		{
			json["handoff"] = JsonValue.Create( state.Settings.Registry.Value( SuperuserCoreSettings.StaffHandoff ) );
			json["editHandoff"] = JsonValue.Create( edit );
		}
		return json;
	}

	// Storage trouble for audit readers, modules that didn't start for module managers; worst first
	static JsonArray Problems( SuperuserHostState state, string id )
	{
		var problems = new JsonArray();
		var ranks = state.Resolver.RankGroup( id ) == SuperuserGroup.OwnerId ? state.Network.RanksToAsk( state ) : new List<string>();
		if ( ranks.Count > 0 )
			problems.Add( Problem( "network.ranks", "amber", "Network ranks need a decision", "A network rank has the same id as a rank here: " + string.Join( ", ", ranks ) + ".", "network", "staff" ) );
		if ( state.Has( id, SuperuserPermissions.AuditRead ) )
		{
			if ( state.SaveError != "" ) problems.Add( Problem( "storage.save", "red", "Changes aren't being saved", state.SaveError, "", "" ) );
			var warnings = state.Menu.Warnings();
			for ( var i = 0; i < warnings.Count && problems.Count < MostProblems; i++ )
				problems.Add( Problem( "storage.warning." + i, "red", "Storage warning", warnings[i], "logs", "" ) );
			if ( state.BackupError != "" ) problems.Add( Problem( "storage.backup", "amber", "Today's backup failed", state.BackupError, "", "" ) );
		}

		var remote = state.Storage.RemoteProblem;
		if ( remote != "" && problems.Count < MostProblems && state.Has( id, SuperuserPermissions.StorageRemote ) )
			problems.Add( Problem( "storage.remote", "amber", "Remote storage needs a look", remote, "storage", "" ) );

		if ( state.Has( id, SuperuserPermissions.ReportsRead ) && problems.Count < MostProblems )
		{
			var waiting = state.Data.Reports.OpenCount( state.ReportAccess( id ) );
			if ( waiting > 0 )
			{
				var title = waiting == 1 ? "1 report waiting" : $"{waiting} reports waiting";
				problems.Add( Problem( "reports.open", "amber", title, "Review open player reports below.", "home", "reports" ) );
			}
		}

		foreach ( var problem in state.Menu.ModuleProblems() )
		{
			if ( problems.Count >= MostProblems ) break;
			if ( problem.Owner == "canticheat" && (!state.Has( id, SuperuserPermissions.AuditRead ) || !state.Has( id, "canticheat.view" )) ) continue;
			var owner = state.Modules.Entry( problem.Owner );
			var title = owner is not null && owner.External ? SuperuserAddonRules.Label( owner.Title, owner.Id, owner.Package ) + ": " + problem.Title : problem.Title;
			if ( problem.Permission == "" ? state.SeesPlayers( id ) : state.Has( id, problem.Permission ) )
				problems.Add( Problem( problem.Id, problem.Severity, title, problem.Detail, problem.Section, problem.Key ) );
		}

		foreach ( var alert in state.JoinWatch.Visible( state, id ) )
		{
			if ( problems.Count >= MostProblems ) break;
			var who = alert.Name == "" ? alert.SteamId : $"{alert.Name} ({alert.SteamId})";
			problems.Add( Problem( "join." + alert.SteamId, "amber", $"Join alert: {who}", string.Join( " ", alert.Lines() ), "players", alert.SteamId ) );
		}

		if ( !state.Has( id, SuperuserPermissions.ModulesManage ) ) return problems;
		foreach ( var entry in state.Modules.Entries() )
		{
			if ( problems.Count >= MostProblems ) break;
			if ( entry.State != "failed" && entry.State != "skipped" ) continue;
			var red = entry.State == "failed";
			problems.Add( Problem( "module." + (entry.Id == "" ? entry.TypeName : entry.Id), red ? "red" : "amber", $"{entry.Title} isn't running", entry.Reason, "modules", entry.Id ) );
		}

		return problems;
	}

	static JsonObject Problem( string id, string severity, string title, string detail, string section, string key )
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( id );
		json["severity"] = JsonValue.Create( severity );
		json["title"] = JsonValue.Create( title );
		json["detail"] = JsonValue.Create( detail );
		json["section"] = JsonValue.Create( section );
		json["key"] = JsonValue.Create( key );
		return json;
	}

	// The latest outcomes, newest first; without admin.audit.read only the viewer's own
	static JsonArray Activity( SuperuserHostState state, SuperuserMenuHost menu, string id )
	{
		var all = state.Has( id, SuperuserPermissions.AuditRead );
		var view = all && state.Has( id, "canticheat.view" );
		var activity = new JsonArray();
		var reports = state.ReportAccess( id );
		foreach ( var entry in menu.Activity() )
		{
			if ( !SuperuserLogFilter.CanReadAudit( id, entry.Actor, entry.Command, all, view ) ) continue;
			if ( state.Remote.ForOthers && (!SUNetRemoteRules.Activity( entry.Command ) || state.Vanish.IsVanished( entry.Actor )) ) continue;
			if ( !reports.AuditVisible( entry.Command, entry.Actor, entry.TargetCount == 0 ? "" : entry.TargetAt( 0 ) ) ) continue;
			var json = new JsonObject();
			json["at"] = JsonValue.Create( SuperuserMenuJson.Ticks( entry.Time ) );
			json["actor"] = JsonValue.Create( entry.ActorName );
			json["actorSteamId"] = JsonValue.Create( entry.Actor == SuperuserRankResolver.Console ? "" : entry.Actor );
			json["text"] = JsonValue.Create( entry.Message == "" ? entry.Command + " " + entry.Arguments : entry.Message );
			json["outcome"] = JsonValue.Create( entry.Outcome == "success" ? "ok" : "failed" );
			activity.Add( json );
		}

		return activity;
	}

	// Every module, briefly (the rail shows a running module's section)
	static JsonArray Modules( SuperuserHostState state, string id )
	{
		var modules = new JsonArray();
		var details = SeesModules( state, id );
		foreach ( var entry in state.Modules.Entries() )
			modules.Add( SuperuserMenuModuleLists.Summary( state, entry, details ) );

		return modules;
	}

	static bool SeesModules( SuperuserHostState state, string id )
	{
		return state.Resolver.RankGroup( id ) == SuperuserGroup.OwnerId || state.Has( id, SuperuserPermissions.ModulesManage ) || state.Has( id, SuperuserPermissions.ModulesView );
	}

	// [{"list","version"}], in a fixed order so an unchanged set compares equal
	static JsonArray Versions( SuperuserMenuHost menu, bool forPanel )
	{
		var lists = menu.ListNames();
		lists.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		var versions = new JsonArray();
		foreach ( var list in lists )
		{
			if ( forPanel && !SUNetRemoteRules.List( list ) ) continue;
			var json = new JsonObject();
			json["list"] = JsonValue.Create( list );
			json["version"] = JsonValue.Create( menu.Version( list ) );
			versions.Add( json );
		}

		return versions;
	}

	// The logs this staff member can read (the audit log: all of it with admin.audit.read, else their own actions) and, for owners, its storage
	static JsonObject Logs( SuperuserHostState state, SuperuserMenuHost menu, string id )
	{
		var json = new JsonObject();
		var kinds = new JsonArray();
		kinds.Add( JsonValue.Create( "all" ) );
		kinds.Add( JsonValue.Create( "audit" ) );
		var all = state.Has( id, SuperuserPermissions.AuditRead );
		if ( all && (state.Has( id, "canticheat.view" ) && menu.ListOwner( "canticheat.flags" ) == "canticheat" || SBEvidence.Stream( state, id, "anticheat", null )) )
			kinds.Add( JsonValue.Create( "anticheat" ) );
		if ( all ) kinds.Add( JsonValue.Create( "connections" ) );
		if ( state.Has( id, SuperuserPermissions.ChatRead ) ) kinds.Add( JsonValue.Create( "chat" ) );
		if ( all )
		{
			if ( state.Network.IsLinked ) kinds.Add( JsonValue.Create( "network" ) );
			kinds.Add( JsonValue.Create( "spawns" ) );
			kinds.Add( JsonValue.Create( "performance" ) );
			kinds.Add( JsonValue.Create( "kills" ) );
			if ( state.Activity.HasRows( "damage" ) ) kinds.Add( JsonValue.Create( "damage" ) );
			kinds.Add( JsonValue.Create( "tools" ) );
			if ( state.Activity.HasRows( "pickups" ) ) kinds.Add( JsonValue.Create( "pickups" ) );
			if ( state.Activity.HasRows( "respawns" ) ) kinds.Add( JsonValue.Create( "respawns" ) );
		}
		json["kinds"] = kinds;
		if ( state.Resolver.RankGroup( id ) == SuperuserGroup.OwnerId ) json["store"] = menu.Audit.Store( state );
		return json;
	}
}
