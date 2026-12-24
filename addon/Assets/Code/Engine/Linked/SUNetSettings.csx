/// <summary>
/// This server's own network settings. Only its owners change them, and never from another server: nothing marked ForOwners
/// can be changed remotely.
/// </summary>
public static class SUNetSettings
{
	public const string Module = "network";
	public const string AllowLocal = "network.allow_local";
	public const string Remote = "network.remote_management";
	public const string ConfirmLocal = "network.confirm_local";
	public const string Restarts = "network.host_restarts";

	public static void DeclareAll( SuperuserHostState state )
	{
		Declare( state, AllowLocal, "false", "Allow Local/LAN Network Host",
			"Let the network's address be on this machine or your own network, over plain http. " + SUNetAddress.EngineNote );
		Declare( state, Remote, "true", "Remote management",
			"Staff with network permissions can look at and manage this server from your other linked servers. Off isolates it: no remote commands, and others see only its name and whether it is online. Bans and ranks still sync." );
		Declare( state, ConfirmLocal, "false", "Confirm local actions with Steam",
			"Restarts, map changes and module switches on this server also need the confirmation page in the Steam overlay. It helps against mistakes and misused staff accounts, not against a hacked server. Needs a linked network. Kicks, bans, gags and warnings never wait." );
		Declare( state, Restarts, "false", "My host starts this server again",
			"Superuser can only stop a server. Turn this on once you know that your host (systemd, Docker, a game panel) starts it again by itself. Restart is offered only then." );
	}

	static void Declare( SuperuserHostState state, string key, string value, string title, string description ) =>
		state.Settings.Registry.Declare( new SuperuserSettingDefinition( Module, key, "bool", value, 0, 0, "", "Network", SuperuserSettingDefinition.SharedSection, title, description, false ).ForOwners(), state.Data.Settings );

	public static bool On( SuperuserHostState state, string key ) => state.Settings.Registry.Definition( key ) is not null && state.Settings.Registry.Value( key ) == "true";
}
