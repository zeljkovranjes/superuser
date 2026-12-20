/// <summary>Use the same host-filtered action list as Players. The host checks again on dispatch.</summary>
public static class SuperuserLogActions
{
	public static SuperuserCommandDescriptor Playback( Sandbox.UI.Panel origin, string name )
	{
		var data = SuperuserMenuSections.Data( origin );
		if ( string.IsNullOrEmpty( name ) || !data.Has( SuperuserPermissions.AuditRead ) ) return null;
		foreach ( var command in data.Commands() )
			if ( command.Name == name && SuperuserMenuCommandPages.Allowed( data, command ) ) return command;
		return null;
	}

	public static void Play( Sandbox.UI.Panel origin, string name, string id )
	{
		var command = Playback( origin, name );
		if ( command is not null && SBArchiveEntry.ValidId( id ) )
			SuperuserCommandForm.Open( origin, command, new List<string> { id }, null, true );
	}

	public static bool CanWatch( Sandbox.UI.Panel origin )
	{
		var data = SuperuserMenuSections.Data( origin );
		return data.Has( SuperuserPermissions.AuditRead ) && data.Has( "canticheat.view" );
	}

	public static bool CanManage( Sandbox.UI.Panel origin ) => CanWatch( origin ) && SuperuserMenuSections.Data( origin ).Has( "canticheat.manage" );

	public static SuperuserMenuPlayer Online( SuperuserMenuData data, string id )
	{
		var players = data.Players();
		for ( int i = 0; i < players.Count && i < SuperuserArgumentParser.MaximumOnlinePlayers; i++ )
			if ( players[i].SteamId == id && players[i].Online ) return players[i];
		return null;
	}

	public static bool CanClip( Sandbox.UI.Panel origin, string id )
	{
		if ( !SuperuserSteamId.IsValid( id ) || !CanManage( origin ) ) return false;
		var capture = SuperuserModulesDetail.Setting( SuperuserMenuSections.Data( origin ).Settings(), "canticheat.clip.capture" );
		if ( capture is not null && capture.Value == "false" ) return false;
		var player = Online( SuperuserMenuSections.Data( origin ), id );
		return player is not null && player.Actions.Contains( "acclip" );
	}

	public static void Clip( Sandbox.UI.Panel origin, string id )
	{
		if ( !CanClip( origin, id ) )
		{
			SuperuserToasts.Show( origin, SuperuserLocale.Text( "This player is no longer available to clip." ), "warn", "", null );
			return;
		}
		SuperuserMenuSections.Change( origin, "acclip " + id, "", "" );
	}

	public static void Player( Sandbox.UI.Panel origin, string id, string name, System.Action<string> filter )
	{
		if ( !SuperuserSteamId.IsValid( id ) ) return;
		var data = SuperuserMenuSections.Data( origin );
		var target = Online( data, id );
		var menu = SuperuserContextMenu.OpenAt( origin, Mouse.Position );
		menu.AddPlayerHeading( id, string.IsNullOrEmpty( name ) ? id : name );
		System.Action pivot = () => { filter( id ); };
		menu.Add( "filter", SuperuserLocale.Text( "Filter logs by this player" ), "", true, "", pivot );
		System.Action copy = () => { SuperuserPlayerMenu.Copy( origin, SuperuserLocale.Text( "Steam ID" ), id ); };
		menu.Add( "copy", SuperuserLocale.Text( "Copy Steam ID" ), "", true, "", copy );
		menu.AddSeparator();
		var stop = SuperuserSpectateHud.Watching( id );
		var mayWatch = stop || (target is not null && target.Actions.Contains( "spectate" ));
		System.Action spectate = () => { SuperuserPlayerMenu.Spectate( origin, id ); };
		menu.Add( stop ? "eye-off" : "eye", SuperuserLocale.Text( stop ? "Stop spectating" : "Spectate" ), "", mayWatch,
			SuperuserLocale.Text( target is null ? "Player is offline" : "You can't spectate this player." ), spectate );
		var historyAllowed = data.Has( SuperuserPermissions.History ) && SuperuserMenuSections.Root( origin ).Allowed( "players" );
		System.Action history = () => { SuperuserMenuSections.Go( origin, "players", "history:" + id ); };
		menu.Add( "moderation", SuperuserLocale.Text( "View player history" ), "", historyAllowed, SuperuserLocale.Text( "You can't view player history." ), history );
		if ( CanClip( origin, id ) )
		{
			System.Action clip = () => { Clip( origin, id ); };
			menu.Add( "timer", SuperuserLocale.Text( "Clip" ), "", true, "", clip );
		}
	}

	public static void Review( Sandbox.UI.Panel origin, SuperuserMenuLogEntry entry )
	{
		if ( entry.Kind == "anticheat" && CanManage( origin ) ) SuperuserLogReview.Open( origin, entry );
	}

	public static bool CanCopy( Sandbox.UI.Panel origin, List<SuperuserMenuLogEntry> entries )
	{
		if ( entries.Count == 0 ) return false;
		var data = SuperuserMenuSections.Data( origin );
		var all = data.Has( SuperuserPermissions.AuditRead );
		if ( !all && !data.Has( SuperuserPermissions.ResultsOwn ) ) return false;
		var view = all && data.Has( "canticheat.view" );
		var chat = data.Has( SuperuserPermissions.ChatRead );
		for ( int i = 0; i < entries.Count; i++ )
		{
			var row = entries[i];
			if ( !SuperuserLogFilter.CanRead( row.Kind, all, chat, view ) ) return false;
			if ( row.Kind == "audit" && !SuperuserLogFilter.CanReadAudit( data.SteamId(), row.ActorSteamId, row.Command, all, view ) ) return false;
		}
		return true;
	}

	public static void Copy( Sandbox.UI.Panel origin, List<SuperuserMenuLogEntry> entries )
	{
		if ( CanCopy( origin, entries ) ) SuperuserLogCopyPanel.Open( origin, entries );
	}
}
