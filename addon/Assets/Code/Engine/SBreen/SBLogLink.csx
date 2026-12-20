/// <summary>A navigation request, never a log reader. The regular host log query still checks every stream and row.</summary>
public static class SBLogLink
{
	public static int Limit( List<SBValue> args ) => args.Count == 0 ? SuperuserActivityLog.Most
		: (int)Math.Clamp( SuperuserArgumentParser.ReadInteger( args[0].Text ), 1L, SuperuserActivityLog.Most );

	public static SBValue Open( SBInstance instance, SBValue target )
	{
		var caller = instance.Caller;
		var state = instance.State;
		var id = SuperuserHostState.PlayerId( caller );
		if ( !instance.IsCommand || !SuperuserHost.IsHostMachine() || id is null || target.Kind != "player" || !instance.Named( target )
			|| state.FindPlayer( id ) != caller || !state.IsStaff( id ) || !state.Has( id, SuperuserPermissions.AuditRead )
			|| state.FindPlayer( target.Text ) is null || SuperuserMenuPlayerLists.Hidden( state, id, target.Text ) ) return SBDataValue.Bool( false );
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State != state || !state.IsReady ) return SBDataValue.Bool( false );
		if ( Connection.Local is not null && caller.Id == Connection.Local.Id ) return SBDataValue.Bool( Show( host.Scene, target.Text ) );
		var hub = SBHub.Ensure( host );
		using ( Rpc.FilterInclude( caller ) ) hub.ShowPlayerLogs( target.Text );
		return SBDataValue.Bool( true );
	}

	public static bool Show( Scene scene, string target )
	{
		if ( !SuperuserSteamId.IsValid( target ) ) return false;
		foreach ( var menu in scene.GetAllComponents<SuperuserMenu>() )
		{
			if ( !menu.IsValid() || !menu.Data.Has( SuperuserPermissions.AuditRead ) || !menu.OpenNow() || !menu.Root.Allowed( "logs" ) ) continue;
			menu.Root.Go( "logs", "player/" + target + "/" );
			return true;
		}
		return false;
	}
}
