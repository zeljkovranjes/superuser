/// <summary>SBHub.Ask authorizes and charges the caller, then returns this page privately through Reply.</summary>
public static class SBStudioInventory
{
	public static string Read( SuperuserHost host, string actor, JsonObject input )
	{
		var state = host.State;
		var page = SBStudioInventoryPage.Read( state.Resolver.RankGroup( actor ), input );
		if ( page is null ) return SBHub.Failure( "Unavailable inventory." );
		var group = page.Group;
		var module = page.Module;
		if ( group == "game.permissions" )
		{
			foreach ( var key in state.KnownPermissions() )
				if ( (module == "" || key.StartsWith( module + "." )) && page.Add( key, state.Has( actor, key ) ) ) page.Describe( key, state.PermissionTitle( key ) );
		}
		else if ( group == "game.ranks" )
		{
			foreach ( var id in SuperuserMenuRankLists.Ids( state ) )
				if ( page.Add( id, true ) ) page.Describe( id, SuperuserMenuJson.Title( state, id ) );
		}
		else if ( group == "game.commands" )
		{
			foreach ( var command in state.Dispatcher.Catalog( state.Resolver, actor ) )
			{
				if ( module != "" && !command.Name.StartsWith( module + "." ) ) continue;
				var name = module == "" ? command.Name : command.Name.Substring( module.Length + 1 );
				if ( page.Add( name, true ) ) page.Describe( name, command.Description );
			}
		}
		else if ( group == "game.settings" ) Settings( host, actor, module, page );
		else if ( group == "game.channels" ) Channels( state, actor, page );
		else if ( group == "game.addons" )
		{
			foreach ( var feature in SBAddons.Get( host, true ).ActiveFeatures() )
				if ( feature.StartsWith( "addon:" ) ) page.Add( feature.Substring( 6 ), true );
		}
		else if ( group == "pins" ) page.Filter( SBAddons.Get( host, true ).Pins );
		else Exports( state, group, module, page );
		var result = new JsonObject();
		result["ok"] = JsonValue.Create( true );
		result["names"] = SuperuserJson.TextArray( page.Values );
		result["total"] = JsonValue.Create( page.Total );
		var help = new JsonObject();
		foreach ( var item in page.Help ) help[item.Key] = JsonValue.Create( item.Value );
		result["help"] = help;
		return result.ToJsonString();
	}

	static void Settings( SuperuserHost host, string actor, string module, SBStudioInventoryPage page )
	{
		var state = host.State;
		foreach ( var setting in state.Settings.Registry.Definitions( module ) )
		{
			if ( setting.OwnersOnly || !SBTrainingHost.Visible( setting.Key ) || !SBAssetService.Allowed( state, actor, setting ) ) continue;
			if ( module != "" && !setting.Key.StartsWith( module + "." ) ) continue;
			var name = module == "" ? setting.Key : setting.Key.Substring( module.Length + 1 );
			if ( page.Add( name, state.Resolver.MayChangeSetting( actor, setting.Key ).IsAllowed ) ) page.Describe( name, setting.Title );
		}
		if ( module != "" ) return;
		foreach ( var item in state.Settings.GameSettings( host ) )
		{
			var key = SuperuserSettings.Text( item, "key" );
			if ( page.Add( key, state.Resolver.MayChangeSetting( actor, key ).IsAllowed ) ) page.Describe( key, SuperuserSettings.Text( item, "title" ) );
		}
	}

	static void Channels( SuperuserHostState state, string actor, SBStudioInventoryPage page )
	{
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( !script.Enabled( "" ) ) continue;
			foreach ( var spec in script.Program.Ui )
			{
				if ( spec.Kind != "chat.channel" ) continue;
				var view = new SBViewWire { Spec = spec };
				var route = new SBChatChannel { Module = script, Permission = view.Arg( "perm", 2, "" ) };
				page.Add( view.Arg( "id", 0, "" ), route.Allows( state, actor ) );
			}
		}
	}

	static void Exports( SuperuserHostState state, string group, string module, SBStudioInventoryPage page )
	{
		foreach ( var project in state.Modules.Scripts.Projects.Values )
		{
			var program = project.Program;
			if ( program is null || program.Id == module || group.StartsWith( "game.exports." ) && group != "game.exports." + program.Id ) continue;
			var pin = program.Id + "@" + program.Version;
			if ( group == "modules" ) { page.Add( pin, true ); continue; }
			var names = group == "slots" ? program.Slots : group == "labels" ? program.Labels : program.Exports;
			foreach ( var name in names )
			{
				if ( group == "hooks" && program.Labels.Contains( name ) ) continue;
				page.Add( pin + "/" + name, true );
			}
		}
	}
}
