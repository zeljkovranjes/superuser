/// <summary>Compatibility depends on host contracts, not a game title or a client's library.</summary>
public static class SBRequirements
{
	public static string Feature( string capability )
	{
		if ( SBWorldSignalCatalog.Uses( capability ) ) return SBWorldSignalCatalog.Optional( capability ) ? "" : "worlds";
		if ( capability == "menu.context" || capability == "menu.bar" || capability == "menu.tab" ) return "menus";
		if ( capability == "tag:prop" || capability == "events.prop.removed" ) return "props";
		if ( capability == "events.player.death" ) return "worlds";
		if ( capability.StartsWith( "session." ) || capability.StartsWith( "grip." ) || capability == "events.grip.input" ) return "interactions";
		if ( capability.StartsWith( "events.contact." ) || capability == "records.travel" ) return "contacts";
		if ( capability == "events.damage.applied" ) return "damage";
		if ( capability == "events.player.spawned" || capability == "events.weapon.acquired" ) return "activity";
		if ( capability == "events.prop_spawn" ) return "spawn";
		if ( capability == "events.tool" ) return "tools";
		if ( capability == "events.physgun" || capability == "events.carry" || capability == "space.owner" ) return "ownership";
		if ( capability == "stats.publish" || capability == "stats.expose" ) return "";
		if ( capability.StartsWith( "events.weapon." ) || capability.StartsWith( "stats." ) || capability == "ui.statEditor" ) return "weapons";
		if ( capability.StartsWith( "events.props." ) || capability.StartsWith( "events.wire." ) || capability.StartsWith( "events.world." )
			|| capability.StartsWith( "rule." ) || capability.StartsWith( "ownership." ) || capability.StartsWith( "physics." )
			|| capability.StartsWith( "performance." ) || capability == "presets.set" ) return "props";
		if ( capability.StartsWith( "props." ) || capability.EndsWith( "PropCount" ) || capability == "game.propCount" ) return "props";
		if ( capability.StartsWith( "maps." ) || capability == "game.map" || capability == "game.mapKey" || capability == "game.mapSeconds" || capability == "game.pendingMap" ) return "maps";
		if ( capability == "server.lock" || capability == "server.unlock" || capability == "game.lockSeconds" ) return "access";
		if ( capability == "hud.meters" ) return "meters";
		if ( capability == "space.position" || capability == "space.aim" || capability == "space.pick" || capability == "hud.names" || capability == "hud.badge" ) return "bodies";
		if ( capability == "game.property" || capability.StartsWith( "game.property:" ) ) return "";
		if ( capability == "players.gag" || capability == "players.ungag" ) return "gag";
		if ( capability == "game.require" || capability == "players.kick" || capability == "players.warn" || capability == "players.read" ) return "";
		if ( capability.StartsWith( "players." ) || capability.StartsWith( "game." ) ) return "players";
		return "";
	}

	public static bool IsIdent( string ident ) => SuperuserKey.IsValid( ident ) && ident.IndexOf( '.' ) > 0 && ident.IndexOf( '.' ) == ident.LastIndexOf( '.' );

	// Both a live server check and an owner reviewing a host snapshot use the same identity rules.
	public static string AddonProblem( SBProgram program, System.Func<string, bool> active, System.Func<string, bool> appearance )
	{
		var found = false;
		foreach ( var ident in program.RequiredAddons.Keys )
		{
			if ( !active.Invoke( ident ) )
			{
				var addon = program.RequiredAddons[ident] + " (" + ident + ")";
				return addon + " hasn't registered with Superuser. Enable it on the server or update it to a compatible version.";
			}
			if ( !program.NeedsAppearance || !appearance.Invoke( ident ) ) continue;
			if ( found ) return "Only one required addon can provide player appearance controls. Choose one provider.";
			found = true;
		}
		return !program.NeedsAppearance || found ? "" : "The required addons are active but don't provide player appearance controls. Update the provider on the server.";
	}

	public static string Problem( SBProgram program, List<string> features, List<string> pins, bool author )
	{
		if ( program.Game != "" && !features.Contains( "game:" + program.Game ) ) return "Requires game " + program.Game + ".";
		if ( program.Collection?.Spatial == true && !features.Contains( "contacts" ) )
			return "Spatial collections are not available in this game: no contact tracking.";
		if ( program.RequiredAddons.Count != 0 || program.NeedsAppearance )
		{
			System.Func<string, bool> active = ident => features.Contains( "addon:" + ident );
			System.Func<string, bool> appearance = ident => features.Contains( "appearance:" + ident );
			var problem = AddonProblem( program, active, appearance );
			if ( problem != "" ) return problem;
		}
		foreach ( var cap in program.Capabilities )
		{
			var feature = Feature( cap );
			if ( feature != "" && !features.Contains( feature ) ) return "This game lacks " + feature + " support for " + cap + ".";
		}
		foreach ( var pin in program.Addons.Keys )
			if ( program.Addons[pin] && !pins.Contains( pin ) ) return "Missing or incompatible addon export: " + pin + ".";
		return "";
	}

	// Only exact, static references. No computed names, version ranges, path traversal or code lookup.
	public static bool IsPin( string pin )
	{
		if ( string.IsNullOrEmpty( pin ) || pin.Length > 160 || pin.Contains( ".." ) || pin.Contains( "//" ) ) return false;
		var at = pin.IndexOf( '@' );
		if ( at <= 0 || at != pin.LastIndexOf( '@' ) || at == pin.Length - 1 || pin[at - 1] == '/' || pin[0] == '/' ) return false;
		for ( int i = 0; i < pin.Length; i++ )
		{
			if ( i == at ) continue;
			var c = pin[i];
			if ( (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-' || c == '_' || c == '.' || (i < at && c == '/') ) continue;
			return false;
		}
		return true;
	}
}
