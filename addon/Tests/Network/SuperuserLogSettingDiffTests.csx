public static class SuperuserLogSettingDiffTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Check( failures, "sandbox.allow-killplayer true was false", "sandbox.allow-killplayer", "false", "true" );
		Check( failures, "sandbox.allow-killplayer true: sandbox.allow-killplayer is now true (was false).", "sandbox.allow-killplayer", "false", "true" );
		Check( failures, "canticheat.clip.limit 64: Maximum saved replays (canticheat.clip.limit) is now 64 (was 48).", "canticheat.clip.limit", "48", "64" );
		Check( failures, "server.name: Name (server.name) is back to its default, Local host (was Private Server).", "server.name", "Private Server", "Local host" );
		if ( SuperuserLogSettingDiff.Read( "joined" ) is not null || SuperuserLogSettingDiff.Read( "disconnected" ) is not null
			|| SuperuserLogSettingDiff.Read( "server.name is now Local host. The game doesn't say what it was before, so there's no Undo." ) is not null
			|| SuperuserLogSettingDiff.Read( "chat.text text was true was false" ) is not null || SuperuserLogSettingDiff.Read( "prop.limit is now 5 (was )." ) is not null )
			failures.Add( "Simple events, incomplete replies and ambiguous values must not manufacture a diff" );
		return failures;
	}

	static void Check( List<string> failures, string raw, string key, string old, string value )
	{
		var result = SuperuserLogSettingDiff.Read( raw );
		if ( result is null || result.Key != key || result.Old != old || result.Value != value ) failures.Add( "Expected old → new for: " + raw );
	}
}
