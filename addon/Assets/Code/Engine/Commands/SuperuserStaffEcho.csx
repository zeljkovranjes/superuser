/// <summary>Optional chat line after a successful staff command.</summary>
public static class SuperuserStaffEcho
{
	public static void After( SuperuserHostState state, SuperuserHost host, string actor, string actorName, string command )
	{
		var registry = state.Settings.Registry;
		if ( registry.Definition( SuperuserCoreSettings.StaffEcho ) is null ) return;
		var mode = registry.Value( SuperuserCoreSettings.StaffEcho );
		if ( mode != "anonymous" && mode != "named" ) return;
		if ( command == "claim" || command == "report" || command == "reports" || command == "vanish" || command == "unvanish" ) return;
		if ( actor != SuperuserRankResolver.Console && !state.IsStaff( actor ) ) return;
		// Even a successful reply can identify the caller or contain private notes, settings or module data.
		var who = mode == "named" && !string.IsNullOrWhiteSpace( actorName )
			? SuperuserAuditEntry.Brief( actorName, SuperuserAuditEntry.MaximumNameLength ) : "Staff";
		state.TellHoldersAbout( host, SuperuserPermissions.AuditRead, actor, $"{who}: /{command}" );
	}
}
