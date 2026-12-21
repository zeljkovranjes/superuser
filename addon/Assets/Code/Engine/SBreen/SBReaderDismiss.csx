/// <summary>Keep one local preference per server and reader. Explicit commands are never suppressed.</summary>
public static class SBReaderDismiss
{
	public static string Key( SBInstance script, SBPageBundle bundle )
	{
		bundle.Automatic = script.IsJoin;
		if ( bundle.Style is null || !bundle.Style.HideToday ) return "";
		var registry = script.State.Settings.Registry;
		var key = script.Program.Id + ".reader_revision";
		var revision = registry.Definition( key )?.Kind == "integer" ? registry.Value( key ) : "0";
		var server = (Connection.Host?.SteamId.ToString() ?? "") + "\n" + Game.Ident + "\n" + Networking.ServerName;
		return SBRegistryHost.Hash( server + "\n" + script.Program.Id ) + ":" + revision;
	}

	static string Preference( string key )
	{
		if ( key is null || key.Length < 66 || key.Length > 75 || key[64] != ':' ) return "";
		var digest = key.Substring( 0, 64 );
		return SBRegistryWire.Digest( digest ) ? "reader.today." + digest : "";
	}

	static string Stamp( string key ) => SuperuserHostState.Now() / 86400 + key.Substring( 64 );

	public static bool Skips( string key )
	{
		var preference = Preference( key );
		return preference != "" && SuperuserUiMemory.Get( preference, "" ) == Stamp( key );
	}

	public static void Set( string key, bool skip )
	{
		var preference = Preference( key );
		if ( preference == "" ) return;
		SuperuserUiMemory.Set( preference, skip ? Stamp( key ) : "" );
		SuperuserUiMemory.Flush( true );
	}
}
