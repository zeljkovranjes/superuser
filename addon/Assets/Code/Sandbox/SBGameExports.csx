/// <summary>Inspect the same local catalog as the spawn menu. Never fetch missing packages or instantiate a tool.</summary>
public static class SBGameExports
{
	public static void Collect( SBAddons inventory )
	{
		inventory.Features.Add( "worlds" );
		foreach ( var item in new List<string> { "players", "spawn", "tools", "ownership", "weapons", "maps", "access", "bodies", "meters", "props", "contacts", "interactions", "damage", "activity" } ) inventory.Features.Add( item );
		foreach ( var type in TypeLibrary.GetTypes<ToolMode>().Take( 256 ) )
		{
			var name = type.ToString().ToLowerInvariant();
			if ( name == "toolmode" || name == "baseconstrainttoolmode" || name == "baselengthconstrainttool" || name.Contains( '`' ) ) continue;
			var key = "tool/" + name;
			// This identifies the tool event contract, not the release of the addon that supplied it.
			inventory.Add( key + "@tool-v1", key );
		}

		var seen = new HashSet<string>();
		foreach ( var folder in FileSystem.Mounted.FindDirectory( "weapons", "*", false ).Take( 192 ) )
			Weapon( inventory, seen, "weapons/" + folder + "/" + folder + ".prefab" );

		var scene = Game.ActiveScene;
		if ( scene is not null && !scene.IsLoading )
		{
			foreach ( var weapon in scene.GetAllComponents<BaseCombatWeapon>().Take( 192 ) )
				Weapon( inventory, seen, Path( weapon.GameObject ) );

			// Breen cannot enumerate ResourceLibrary. The local menu also knows nonstandard prefab
			// paths, but it needs a UI and must not prevent the host from starting.
			if ( !Networking.IsDedicatedServer && Connection.Local is not null && !Connection.Local.IsDedicatedServer )
			{
				try { MenuWeapons( inventory, seen ); }
				catch ( Exception e ) { Log.Warning( "Superuser: spawn menu inventory unavailable: " + e.Message ); }
			}
		}
		inventory.Manifests();
	}

	// TypeDescription exposes only ToString to Breen. The host may already have a toolgun with
	// localized titles, even on a dedicated server. Only the type library decides which IDs exist.
	public static string RegisteredTools( Scene scene )
	{
		var names = new Dictionary<string, string>();
		foreach ( var player in scene.GetAllComponents<Player>().Take( 32 ) )
		{
			var gun = player.GetComponentInChildren<Toolgun>( true );
			if ( gun is null || !gun.IsValid() ) continue;
			foreach ( var tool in gun.GetComponents<ToolMode>( true ).Take( SuperuserMenuParts.MostTools ) )
			{
				if ( !tool.IsValid() || tool.TypeDescription is null ) continue;
				var key = tool.TypeDescription.ToString();
				try
				{
					var name = tool.Name;
					if ( string.IsNullOrWhiteSpace( name ) || name.Length > SuperuserSettingDefinition.MaximumTitleLength
						|| name.StartsWith( "#" ) || name.StartsWith( "tool.name." ) || SuperuserPrefixTemplate.HasControl( name ) ) continue;
					names[key] = name;
				}
				catch ( Exception e ) { Log.Warning( "Superuser: cannot read tool title for " + key + ": " + e.Message ); }
			}
			break;
		}

		var seen = new HashSet<string>();
		var text = new StringBuilder();
		text.Append( "[" );
		foreach ( var type in TypeLibrary.GetTypes<ToolMode>().Take( SuperuserMenuParts.MostTools ) )
		{
			var key = type.ToString();
			if ( string.IsNullOrWhiteSpace( key ) || key.Length > SuperuserSettingDefinition.MaximumBlocklistItemLength
				|| key == "ToolMode" || key == "BaseConstraintToolMode" || key == "BaseLengthConstraintTool" || key == "WirePlacementTool"
				|| key.Contains( '`' ) || key.Contains( ',' ) || key.Contains( ';' ) || SuperuserPrefixTemplate.HasControl( key ) || !seen.Add( key.ToLowerInvariant() ) ) continue;
			var row = new JsonObject();
			row["key"] = JsonValue.Create( key );
			if ( names.ContainsKey( key ) ) row["name"] = JsonValue.Create( names[key] );
			var json = row.ToJsonString();
			if ( text.Length + json.Length > SuperuserMenuHost.MaximumMessage - 128 ) break;
			if ( text.Length > 1 ) text.Append( "," );
			text.Append( json );
		}
		text.Append( "]" );
		return text.ToString();
	}

	static void MenuWeapons( SBAddons inventory, HashSet<string> seen )
	{
		var source = new Sandbox.EntityListLocal();
		try
		{
			source.Category = "Weapon";
			System.Func<ScriptedEntity, bool> collect = entity =>
			{
				if ( entity is not null && entity.Prefab is not null ) Weapon( inventory, seen, entity.Prefab.ResourcePath );
				return false;
			};
			source.Where = collect;
			source.LanguageChanged();
		}
		finally { source.Delete( true ); }
	}

	static void Weapon( SBAddons inventory, HashSet<string> seen, string path )
	{
		if ( string.IsNullOrEmpty( path ) || path.Length > 120 || inventory.Pins.Count >= 416 ) return;
		path = path.TrimStart( '/' ).ToLowerInvariant();
		var key = "weapon/" + path;
		if ( !path.EndsWith( ".prefab" ) || !SBRequirements.IsPin( key + "@file" ) || !seen.Add( path ) ) return;
		try
		{
			var file = FileSystem.Mounted.FileExists( path + "_c" ) ? path + "_c" : path;
			if ( !FileSystem.Mounted.FileExists( file ) ) return;
			var size = FileSystem.Mounted.FileSize( file );
			if ( size <= 0 || size > 2097152 ) return;
			var crc = FileSystem.Mounted.GetCrc( file );
			if ( crc != 0 ) inventory.Add( key + "@c" + crc, key );
		}
		catch ( Exception e ) { Log.Warning( "Superuser: cannot read mounted weapon " + path + ": " + e.Message ); }
	}

	public static string Path( GameObject item )
	{
		if ( item is null || !item.IsValid() ) return "";
		var source = item.PrefabInstanceSource;
		if ( string.IsNullOrEmpty( source ) && item is PrefabScene template && template.Source is not null ) source = template.Source.ResourcePath;
		return (source ?? "").TrimStart( '/' ).ToLowerInvariant();
	}

	public static GameObject Aim( SuperuserSandboxAdapter adapter, Connection player )
	{
		var body = adapter.Body( player );
		if ( body is null || !body.IsValid() ) return null;
		var controller = body.Components.Get<PlayerController>( FindMode.EnabledInSelfAndDescendants );
		if ( controller is null ) return null;
		var start = controller.EyePosition;
		var trace = body.Scene.Trace.Ray( start, start + controller.EyeAngles.ToRotation().Forward * 65536f ).IgnoreGameObjectHierarchy( body ).WithoutTags( "trigger" ).Run();
		return trace.Hit && !trace.StartedSolid ? trace.GameObject : null;
	}
}
