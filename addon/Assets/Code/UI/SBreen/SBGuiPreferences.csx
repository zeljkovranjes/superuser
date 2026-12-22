/// <summary>Persistent private choice; an emergency Escape hold only lasts for this scene.</summary>
public sealed class SBGuiPreferences : GameObjectSystem
{
	public const string Key = "menu/hide-module-panels";
	bool _session;

	public SBGuiPreferences( Scene scene ) : base( scene ) { }

	static SBGuiPreferences Current()
	{
		var scene = Game.ActiveScene;
		return scene is null ? null : scene.GetSystem<SBGuiPreferences>();
	}

	public static bool Hidden() => SuperuserUiMemory.GetFlag( Key, false ) || Current()?._session == true;

	public static void Set( bool hide, bool persistent )
	{
		var owner = Current();
		if ( owner is null ) return;
		owner._session = hide && !persistent;
		if ( persistent )
		{
			SuperuserUiMemory.SetFlag( Key, hide );
			SuperuserUiMemory.Flush( true );
		}
		var hub = SBHub.Find();
		if ( hub is not null ) hub.Gui.Preference( hide );
		Sandbox.Platform.Chat.AddText( hide ? "Module panels hidden. Type /panels on to show them." : "Module panels enabled." );
	}

	public static bool TryCommand( string text )
	{
		var line = text.Trim();
		if ( !line.Equals( "/panels", StringComparison.OrdinalIgnoreCase ) && !line.StartsWith( "/panels ", StringComparison.OrdinalIgnoreCase ) ) return false;
		Command( line.Substring( 7 ).Trim().ToLowerInvariant() );
		return true;
	}

	public static void Command( string argument )
	{
		if ( argument == "on" || argument == "off" || argument == "" ) Set( argument == "off" || argument == "" && !Hidden(), true );
		else Sandbox.Platform.Chat.AddText( "Use /panels, /panels off or /panels on." );
	}
}
