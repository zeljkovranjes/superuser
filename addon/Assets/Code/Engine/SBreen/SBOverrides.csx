/// <summary>What installed modules may do outside the admin panel. Only owners change these, and a change applies at once.</summary>
public static class SBOverrides
{
	const string Group = "Module overrides";

	public static string Key( string area ) => SuperuserCoreSettings.ModerationModule + ".module_" + area;

	static string Default( string area ) => area == "images" ? "false" : "true";

	public static bool Owns( string key ) => key.StartsWith( SuperuserCoreSettings.ModerationModule + ".module_" );

	/// <summary>An unknown area is refused, so a misspelt check fails closed.</summary>
	public static bool Allowed( SuperuserHostState state, string area )
	{
		if ( state is null || !state.IsReady ) return false;
		return state.Settings.Registry.Definition( Key( area ) ) is not null && state.Settings.Registry.Value( Key( area ) ) == "true";
	}

	static void Add( SuperuserHostState state, string area, string title, string help )
	{
		var definition = new SuperuserSettingDefinition( SuperuserCoreSettings.ModerationModule, Key( area ), "bool", Default( area ), 0, 0, "", Group,
			SuperuserSettingDefinition.SharedSection, title, help, false ).ForOwners();
		state.Settings.Registry.Declare( definition, state.Data.Settings );
	}

	public static void Declare( SuperuserHostState state )
	{
		Add( state, "hud", "Custom HUD and panels", "Let modules draw their own HUD and panels outside the admin menu. Turning this off removes them for everyone." );
		Add( state, "replace_hud", "Replace the game's HUD", "Allow replacements for stock HUD pieces such as health or ammo. Chat, scoreboard and nametags have their own switches." );
		Add( state, "chat", "Replace the chatbox", "Let modules replace the game's chatbox. Turning this off brings the normal chat back." );
		Add( state, "scoreboard", "Replace the scoreboard", "Let modules replace the game's scoreboard. Turning this off brings the normal one back." );
		Add( state, "nametags", "Nametags and callouts", "Let modules show tags over players, their props and places on the map." );
		Add( state, "keys", "Key binds", "Let modules open their panels with a key. Players can change or turn off each bind." );
		Add( state, "menus", "Game menus", "Let modules add entries to the game's own menus, such as the C menu in Sandbox." );
		Add( state, "client_input", "Panel input", "Let module panels send what a player clicks or types to the server. The server still checks every request." );
		Add( state, "images", "Web images", "Let module panels show images from the internet. They load through the image relay with its size limit." );
	}
}
