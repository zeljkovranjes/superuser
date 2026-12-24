/// <summary>
/// Applies the parts the host pushed ({"op":"state", …}) to the menu's data: access (losing it wipes everything held),
/// the server, problems, activity, commands, modules, logs, and list versions (a list that moved goes stale).
/// </summary>
public static class SuperuserMenuHostState
{
	const int MostRows = 1024;

	public static void Apply( SuperuserMenuData menu, JsonObject message, Dictionary<string, int> versions )
	{
		if ( message["access"] is JsonObject access && !Access( menu, access, versions ) ) return;
		if ( message["network"] is JsonObject network ) menu.Network.Read( network );
		if ( message["server"] is JsonObject server ) Server( menu, server );
		if ( message["online"] is JsonArray online ) Online( menu, online );
		if ( message["problems"] is JsonArray problems ) Problems( menu, problems );
		if ( message["activity"] is JsonArray activity ) Activity( menu, activity );
		if ( message["commands"] is JsonArray commands ) Commands( menu, commands );
		if ( message["modules"] is JsonArray modules ) Modules( menu, modules );
		if ( message["views"] is JsonArray views ) menu.ReadViews( views );
		if ( message["logs"] is JsonObject logs ) Logs( menu, logs );
		if ( message["settings"] is JsonArray settings ) Settings( menu, settings );
		if ( message["registeredTools"] is JsonArray tools ) ReadTools( ToolChoices( menu ), tools );
		if ( message["versions"] is JsonArray moved ) Versions( menu, moved, versions );
		menu.Changed();
	}

	// False when access ended: everything held goes
	static bool Access( SuperuserMenuData menu, JsonObject json, Dictionary<string, int> versions )
	{
		if ( !SuperuserMenuHostRows.Bool( json, "admin" ) )
		{
			Forget( menu );
			versions.Clear();
			return false;
		}

		var owner = SuperuserMenuHostRows.Bool( json, "owner" );
		menu.SetAccess( true, owner, SuperuserMenuHostRows.Texts( json, "permissions" ) );
		menu.SetOwner( owner );
		menu.SetImmunity( SuperuserMenuHostRows.Int( json, "immunity" ) );
		menu.SetSteamId( SuperuserMenuHostRows.Text( json, "steamId" ) );
		return true;
	}

	/// <summary>Drops everything the host sent and every request.</summary>
	public static void Forget( SuperuserMenuData menu )
	{
		menu.Forget();
	}

	static void Server( SuperuserMenuData menu, JsonObject json )
	{
		var server = menu.Server();
		server.Name = SuperuserMenuHostRows.Text( json, "name" );
		server.Map = SuperuserMenuHostRows.Text( json, "map" );
		server.Players = SuperuserMenuHostRows.Int( json, "players" );
		server.MaxPlayers = SuperuserMenuHostRows.Int( json, "maxPlayers" );
		server.StartedTicks = SuperuserMenuHostRows.Long( json, "started" );
		server.Version = SuperuserMenuHostRows.Text( json, "version" );
		server.Dedicated = SuperuserMenuHostRows.Bool( json, "dedicated" );
		server.Gamemode = SuperuserMenuHostRows.Text( json, "gamemode" );
		server.Tickrate = SuperuserMenuHostRows.Float( json, "tickrate" );
		server.FrameMs = SuperuserMenuHostRows.Float( json, "frame" );
		server.MapProblem = SuperuserMenuHostRows.Text( json, "mapProblem" );
		server.RestartProblem = SuperuserMenuHostRows.Text( json, "restartProblem" );
		server.Handoff = SuperuserMenuHostRows.Text( json, "handoff" );
		server.CanEditHandoff = SuperuserMenuHostRows.Bool( json, "editHandoff" );
	}

	// Who is online, as the host saw them for this staff member (names, ranks, states, what they may do to each)
	static void Online( SuperuserMenuData menu, JsonArray array )
	{
		var players = menu.Players();
		players.Clear();
		for ( int i = 0; i < array.Count && i < MostRows; i++ )
			if ( array[i] is JsonObject json ) players.Add( SuperuserMenuHostRows.Player( json ) );
	}

	static void Problems( SuperuserMenuData menu, JsonArray array )
	{
		var problems = menu.Problems();
		problems.Clear();
		for ( int i = 0; i < array.Count && i < MostRows; i++ )
		{
			if ( array[i] is not JsonObject json ) continue;
			var problem = new SuperuserMenuProblem();
			problem.Id = SuperuserMenuHostRows.Text( json, "id" );
			problem.Severity = SuperuserMenuHostRows.Text( json, "severity" );
			problem.Title = SuperuserMenuHostRows.Text( json, "title" );
			problem.Detail = SuperuserMenuHostRows.Text( json, "detail" );
			problem.Section = SuperuserMenuHostRows.Text( json, "section" );
			problem.Key = SuperuserMenuHostRows.Text( json, "key" );
			problems.Add( problem );
		}
	}

	static void Activity( SuperuserMenuData menu, JsonArray array )
	{
		var activity = menu.Activity();
		activity.Clear();
		for ( int i = 0; i < array.Count && i < 50; i++ )
		{
			if ( array[i] is not JsonObject json ) continue;
			var entry = new SuperuserMenuActivity();
			entry.AtTicks = SuperuserMenuHostRows.Long( json, "at" );
			entry.Actor = SuperuserMenuHostRows.Text( json, "actor" );
			entry.ActorSteamId = SuperuserMenuHostRows.Text( json, "actorSteamId" );
			entry.Text = SuperuserMenuHostRows.Text( json, "text" );
			entry.Outcome = SuperuserMenuHostRows.Text( json, "outcome" );
			activity.Add( entry );
		}
	}

	static void Commands( SuperuserMenuData menu, JsonArray array )
	{
		var commands = menu.Commands();
		commands.Clear();
		for ( int i = 0; i < array.Count && i < SuperuserDispatcher.MaximumCommands; i++ )
		{
			// Another server only names Superuser's own commands
			if ( menu.Remote is not null )
			{
				var own = SuperuserCommands.Describe( SUNetJson.TextOf( array[i] ) );
				if ( own is null ) continue;
				commands.Add( own );
				menu.SetCommandInfo( new SuperuserMenuCommandInfo { Name = own.Name, Confirm = own.Name == "kick" ? "always" : own.Name == "ban" ? "perm" : "" } );
				continue;
			}
			if ( array[i] is not JsonObject json ) continue;
			var command = SuperuserMenuHostRows.Command( json );
			if ( command is null ) continue;
			commands.Add( command );
			var info = new SuperuserMenuCommandInfo();
			info.Name = command.Name;
			info.Module = SuperuserMenuHostRows.Text( json, "module" );
			info.Confirm = SuperuserMenuHostRows.Text( json, "confirm" );
			info.Open = SuperuserMenuHostRows.Bool( json, "open" );
			menu.SetCommandInfo( info );
		}

		menu.ForgetPages( "commands" );
	}

	static void Modules( SuperuserMenuData menu, JsonArray array )
	{
		var modules = menu.Modules();
		modules.Clear();
		var labels = new SBLabels();
		for ( int i = 0; i < array.Count && i < MostRows; i++ )
		{
			if ( array[i] is not JsonObject json ) continue;
			var module = SuperuserMenuHostRows.Module( json );
			module.Title = labels.Take( string.IsNullOrWhiteSpace( module.Title ) ? module.Id : module.Title );
			modules.Add( module );
		}
	}

	// The choices live only as long as a visible setting refers to them. Reuse the list so an
	// existing editor also sees a catalog update sent independently of the settings snapshot.
	static List<SuperuserSuggestion> ToolChoices( SuperuserMenuData menu )
	{
		foreach ( var setting in menu.Settings() )
			if ( setting.Autocomplete is not null ) return setting.Autocomplete;
		return null;
	}

	public static void ReadTools( List<SuperuserSuggestion> choices, JsonArray array )
	{
		if ( choices is null ) return;
		choices.Clear();
		for ( int i = 0; i < array.Count && i < SuperuserMenuParts.MostTools; i++ )
		{
			if ( array[i] is not JsonObject row ) continue;
			var key = SuperuserMenuHostRows.Text( row, "key" );
			if ( key == "" || key.Length > SuperuserSettingDefinition.MaximumBlocklistItemLength ) continue;
			var name = SuperuserMenuHostRows.Text( row, "name" );
			if ( name == "" || name.Length > SuperuserSettingDefinition.MaximumTitleLength )
			{
				var stem = key.Length > 4 && key.EndsWith( "Tool" ) ? key.Substring( 0, key.Length - 4 ) : key;
				name = stem.ToTitleCase();
			}
			var choice = new SuperuserSuggestion();
			choice.Key = key;
			choice.Name = name;
			var icon = SuperuserMenuHostRows.Text( row, "icon" );
			if ( icon != "" && SuperuserIcons.Glyph( icon ) != "" ) choice.Icon = icon;
			choices.Add( choice );
		}
	}

	// The settings this admin may change, with their values
	static void Settings( SuperuserMenuData menu, JsonArray array )
	{
		var tools = ToolChoices( menu );
		menu.ClearSettings();
		var settings = menu.Settings();
		for ( int i = 0; i < array.Count && i < SuperuserMenuParts.MostSettings; i++ )
		{
			if ( array[i] is not JsonObject json ) continue;
			var setting = new SuperuserMenuSetting();
			setting.Key = SuperuserMenuHostRows.Text( json, "key" );
			setting.Title = SuperuserMenuHostRows.Text( json, "title" );
			setting.Description = SuperuserMenuHostRows.Text( json, "description" );
			setting.Group = SuperuserMenuHostRows.Text( json, "group" );
			setting.Section = SuperuserMenuHostRows.Text( json, "section" );
			setting.Module = SuperuserMenuHostRows.Text( json, "module" );
			setting.Editor = SuperuserMenuHostRows.Text( json, "editor" );
			if ( setting.Module == "" && setting.Section != "settings" ) setting.Module = setting.Section;
			setting.Kind = SuperuserMenuHostRows.Text( json, "kind" );
			setting.Inverted = SuperuserMenuHostRows.Bool( json, "inverted" );
			setting.Document = setting.Kind == "text" && SuperuserMenuHostRows.Bool( json, "document" );
			setting.RankRule = SuperuserMenuHostRows.Bool( json, "rankRule" );
			setting.Excluded = SuperuserMenuHostRows.Text( json, "excluded" );
			setting.Catalog = SuperuserMenuHostRows.Text( json, "catalog" );
			if ( setting.Kind == "list" )
			{
				setting.ListUI = SuperuserMenuHostRows.Text( json, "listUI" );
				if ( setting.ListUI == "rule_list" )
				{
					setting.Placeholder = SuperuserMenuHostRows.Text( json, "placeholder" );
					setting.OnAdd = SuperuserMenuHostRows.Text( json, "onAdd" );
					setting.OnRemove = SuperuserMenuHostRows.Text( json, "onRemove" );
					setting.OnReset = SuperuserMenuHostRows.Text( json, "onReset" );
					if ( setting.Catalog == "registered_tools" )
					{
						tools ??= new List<SuperuserSuggestion>();
						setting.Autocomplete = tools;
					}
				}
				else if ( setting.ListUI == "asset_picker" )
				{
					setting.AllowManualId = SuperuserMenuHostRows.Bool( json, "allowManualId" );
					if ( json["picker"] is JsonObject picker )
					{
						setting.Picker = picker;
						setting.PickerLayout = picker.ToJsonString();
					}
					setting.OnToggle = SuperuserMenuHostRows.Text( json, "onToggle" );
					setting.OnClear = SuperuserMenuHostRows.Text( json, "onClear" );
				}
			}
			setting.Min = SuperuserMenuHostRows.Float( json, "min" );
			setting.Max = SuperuserMenuHostRows.Float( json, "max" );
			setting.Choices = SuperuserMenuHostRows.Texts( json, "choices" );
			setting.Labels = SuperuserMenuHostRows.Texts( json, "labels" );
			setting.Step = SuperuserMenuHostRows.Float( json, "step" );
			setting.HasDefault = json["default"] is not null;
			setting.Default = SuperuserMenuHostRows.Text( json, "default" );
			var source = json["value"] is not null ? "value" : json["last"] is not null ? "last" : "default";
			setting.Value = SuperuserMenuHostRows.Text( json, source );
			if ( json["overrides"] is JsonArray overrides )
			{
				for ( int j = 0; j < overrides.Count && j < SuperuserSettingValues.MaximumOverrides; j++ )
				{
					if ( overrides[j] is not JsonObject entry || entry["value"] is not JsonValue value ) continue;
					var rank = SuperuserMenuHostRows.Text( entry, "rank" );
					if ( rank != "" ) setting.SetOverride( rank, SuperuserMenuHostRows.Value( value ) );
				}
			}
			settings.Add( setting );
		}
	}

	// The logs this admin may read (tabs) and, for owners, the audit log's storage
	static void Logs( SuperuserMenuData menu, JsonObject json )
	{
		var kinds = menu.LogKinds();
		kinds.Clear();
		var texts = SuperuserMenuHostRows.Texts( json, "kinds" );
		for ( int i = 0; i < texts.Count && i < SuperuserUiLimits.MostChoices; i++ ) kinds.Add( texts[i] );
		if ( json["store"] is not JsonObject stored ) return;
		var store = menu.AuditStore();
		store.RetentionDays = SuperuserMenuHostRows.Int( stored, "retention" );
		store.MinimumDays = SuperuserMenuHostRows.Int( stored, "minimum" );
		store.MaximumDays = SuperuserMenuHostRows.Int( stored, "maximum" );
		store.OldestTicks = SuperuserMenuHostRows.Long( stored, "oldest" );
		store.Bytes = SuperuserMenuHostRows.Long( stored, "bytes" );
		store.LastExport = SuperuserMenuHostRows.Text( stored, "lastExport" );
		store.LastExportTicks = SuperuserMenuHostRows.Long( stored, "lastExportTicks" );
		store.LastExportFiles = SuperuserMenuHostRows.Int( stored, "lastExportFiles" );
		store.Exporting = SuperuserMenuHostRows.Bool( stored, "exporting" );
	}

	// A list whose version moved goes stale (fetched again where a screen still shows it)
	static void Versions( SuperuserMenuData menu, JsonArray array, Dictionary<string, int> versions )
	{
		for ( int i = 0; i < array.Count && i < MostRows; i++ )
		{
			if ( array[i] is not JsonObject json ) continue;
			var name = SuperuserMenuHostRows.Text( json, "list" );
			var version = SuperuserMenuHostRows.Int( json, "version" );
			if ( versions.ContainsKey( name ) && versions[name] != version )
			{
				menu.ListChanged( name );
				// The audit log's pages are the Logs section's own (Log): asked for again
				if ( name == "audit" ) menu.LogsChanged();
				// A reporter or target may have changed ranks without changing our own grants.
				if ( name == "reportAccess" && menu.Has( SuperuserPermissions.ReportsRead ) )
				{
					menu.ForgetPages( "reports" );
					menu.ForgetLogAccess();
				}
			}
			versions[name] = version;
		}
	}
}
