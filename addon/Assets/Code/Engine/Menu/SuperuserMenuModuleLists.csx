/// <summary>
/// Modules for viewers and managers (switching them takes admin.modules.manage), and the
/// lists modules register for their own menu sections (Superuser.MenuList): the host checks the list's permission,
/// then asks the module for the page (SuperuserModule.MenuPage) and passes on only a well-formed, bounded answer.
/// </summary>
public static class SuperuserMenuModuleLists
{
	const int MaximumModuleAnswer = 49152;

	public static JsonObject Answer( SuperuserHostState state, string actor, SuperuserMenuRequest request )
	{
		var owner = state.Resolver.RankGroup( actor ) == SuperuserGroup.OwnerId;
		if ( !owner && !state.Has( actor, SuperuserPermissions.ModulesManage ) && !state.Has( actor, SuperuserPermissions.ModulesView ) )
			return SuperuserMenuJson.Failed( "You can't see the modules." );
		var entries = state.Modules.Entries();
		if ( request.List == "module" )
		{
			foreach ( var entry in entries )
				if ( (entry.Id == "" ? entry.TypeName : entry.Id) == request.Key ) return SuperuserMenuJson.One( Module( state, entry, true ) );
			return SuperuserMenuJson.Failed( $"There is no module '{request.Key}'." );
		}

		// Apply every filter before paging. Only count settings this viewer could actually open.
		var search = request.Search.ToLowerInvariant();
		var filters = request.Key.Split( ':' );
		var tab = filters[0];
		var source = filters.Length > 1 ? filters[1] : "";
		HashSet<string> configured = null;
		if ( filters.Length > 2 && filters[2] == "settings" )
		{
			configured = new HashSet<string>();
			foreach ( var setting in state.Settings.Registry.Definitions( "" ) )
			{
				if ( configured.Contains( setting.Module ) || SuperuserSettingActions.OwnersRefusal( state, actor, setting ) is not null ) continue;
				if ( state.Resolver.MayChangeSetting( actor, setting.Key ).IsAllowed ) configured.Add( setting.Module );
			}
		}
		var matches = new List<SuperuserModuleEntry>();
		foreach ( var entry in entries )
		{
			var failed = Failed( entry );
			if ( tab == "running" && !entry.IsRunning || tab == "off" && (entry.IsRunning || failed) || tab == "failed" && !failed ) continue;
			// "modules" is everything sBreen: the other half of the external addons
			if ( source == "modules" ? entry.External : source != "" && source != Source( state, entry ) ) continue;
			if ( configured is not null && (!entry.IsRunning || !configured.Contains( entry.Id )) ) continue;
			if ( search != "" && !Matches( state, entry, search ) ) continue;
			matches.Add( entry );
		}
		var items = new JsonArray();
		var first = SuperuserMenuJson.First( matches.Count, request.Page );
		for ( var i = first; i < matches.Count && i < first + SuperuserMenuHost.PageSize; i++ ) items.Add( Module( state, matches[i], false ) );
		return SuperuserMenuJson.Page( items, matches.Count );
	}

	static bool Failed( SuperuserModuleEntry entry ) => entry.State == "skipped" || entry.State == "failed";

	static bool Matches( SuperuserHostState state, SuperuserModuleEntry entry, string search )
	{
		if ( entry.Id.Contains( search ) || entry.Title.ToLowerInvariant().Contains( search ) || entry.Author.ToLowerInvariant().Contains( search ) ) return true;
		if ( entry.IsRunning )
			foreach ( var name in state.Dispatcher.Names( entry.Id ) )
				if ( name.Contains( search ) ) return true;
		return false;
	}

	static string Source( SuperuserHostState state, SuperuserModuleEntry entry )
	{
		if ( entry.External ) return "external";
		var projects = state.Modules.Scripts.Projects;
		return projects.ContainsKey( entry.Id ) && projects[entry.Id].Registry ? "registry" : "local";
	}

	/// <summary>Only module viewers receive configuration, dependencies and failure reasons. Other staff just need the rail.</summary>
	public static JsonObject Summary( SuperuserHostState state, SuperuserModuleEntry entry, bool details )
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( entry.Id == "" ? entry.TypeName : entry.Id );
		json["title"] = JsonValue.Create( entry.Title );
		json["version"] = JsonValue.Create( entry.Version );
		json["author"] = JsonValue.Create( entry.Author );
		json["running"] = JsonValue.Create( entry.IsRunning );
		var projects = state.Modules.Scripts.Projects;
		if ( entry.External )
		{
			json["external"] = JsonValue.Create( true );
			// An addon that wants an entry in the sidebar registers a page
			json["sidebar"] = JsonValue.Create( false );
			// Whoever runs one of its commands reads what that may do
			json["declared"] = JsonValue.Create( entry.Declared );
		}
		else if ( projects.ContainsKey( entry.Id ) && projects[entry.Id].Program is SBProgram program && !program.Sidebar )
			json["sidebar"] = JsonValue.Create( false );
		if ( !details ) return json;
		json["problem"] = JsonValue.Create( Failed( entry ) ? entry.Reason : "" );
		json["description"] = JsonValue.Create( entry.External ? entry.Description : state.Modules.Describe( entry.Id ) );
		json["source"] = JsonValue.Create( Source( state, entry ) );
		json["enabled"] = JsonValue.Create( entry.Id != "" && state.Modules.IsEnabled( state, entry ) );
		json["requires"] = SuperuserMenuJson.Texts( entry.Requires );
		if ( !entry.External ) return json;
		json["workshop"] = JsonValue.Create( entry.Package );
		json["notice"] = JsonValue.Create( entry.Notice );
		return json;
	}

	/// <summary>A module as the menu shows it: the summary, or with <paramref name="full"/> what it added and its errors.</summary>
	public static JsonObject Module( SuperuserHostState state, SuperuserModuleEntry entry, bool full )
	{
		var json = Summary( state, entry, true );
		var commands = state.Dispatcher.Names( entry.Id );
		var permissions = state.ModulePermissions( entry.Id );
		// Gameplay overrides extend native rules rather than registering a second grant.
		if ( entry.Id == SuperuserSettings.NoclipProvider && SuperuserSettings.RankNoclip( state ) )
			permissions.Add( SuperuserSettingsFiles.AllowNoclip );
		json["added"] = JsonValue.Create( Added( commands.Count, permissions.Count ) );
		if ( !full ) return json;
		json["package"] = JsonValue.Create( entry.External ? entry.Package : state.Modules.PackageIdent( entry.Id ) );
		json["commands"] = SuperuserMenuJson.Texts( commands );
		json["permissions"] = SuperuserMenuJson.Texts( permissions );
		json["sections"] = SuperuserMenuJson.Texts( state.Menu.Lists( entry.Id ) );
		json["errors"] = SuperuserMenuJson.Texts( state.Modules.Errors( entry.Id ) );
		json["website"] = JsonValue.Create( "" );
		return json;
	}

	static string Added( int commands, int permissions )
	{
		return commands + (commands == 1 ? " cmd" : " cmds") + " · " + permissions + (permissions == 1 ? " perm" : " perms");
	}

	/// <summary>A module's own list: permission first, then the module's page, checked before it goes out.</summary>
	public static JsonObject Owned( SuperuserHostState state, Connection caller, string actor, SuperuserMenuRequest request )
	{
		var owner = state.Menu.ListOwner( request.List );
		if ( owner is null ) return SuperuserMenuJson.Failed( $"There is no list '{request.List}'." );
		var permission = state.Menu.ListPermission( request.List );
		// "" is anyone who may see the players lists, never any staff member at all
		if ( permission == "" ? !state.SeesPlayers( actor ) : !state.Has( actor, permission ) ) return SuperuserMenuJson.Failed( "You can't see that list." );
		var text = state.Modules.MenuPage( owner, caller, request.List, request.Key, request.Search, request.Page );
		if ( text is null ) return SuperuserMenuJson.Failed( $"The module {owner} didn't answer '{request.List}'." );
		// Multi-player replay pages are private and explicit; ordinary module lists keep their smaller cap.
		var clips = owner == "canticheat" && request.List == "canticheat.clip";
		var limit = clips ? 131072 : MaximumModuleAnswer;
		if ( text.Length > limit ) return SuperuserMenuJson.Failed( $"The module {owner} answered '{request.List}' with too much." );
		try
		{
			var answer = SuperuserJson.Parse( text );
			SuperuserJson.Fields( answer, "count,items", request.List );
			var count = SuperuserJson.Long( answer, "count", request.List );
			var items = SuperuserJson.Array( answer, "items", SuperuserMenuHost.PageSize, request.List );
			for ( var i = 0; i < items.Count; i++ ) SuperuserJson.Item( items, i, request.List );
			if ( count < items.Count || count > int.MaxValue ) throw new Exception( "'count' is out of range." );
			// A copy: a node can't move to another parent
			var copy = JsonNode.Parse( items.ToJsonString() ) as JsonArray;
			if ( clips )
			{
				// A client can know this map by another name, so the host says whether a clip belongs to it.
				var map = SuperuserReplayMap.Key( Game.ActiveScene );
				foreach ( var item in copy )
					if ( item is JsonObject clip ) clip["here"] = JsonValue.Create( map != "" && SuperuserMenuHostRows.Text( clip, "map" ) == map );
			}
			return SuperuserMenuJson.Page( copy, (int)count );
		}
		catch ( Exception e )
		{
			return SuperuserMenuJson.Failed( $"The module {owner} answered '{request.List}' badly: {e.Message}" );
		}
	}
}
