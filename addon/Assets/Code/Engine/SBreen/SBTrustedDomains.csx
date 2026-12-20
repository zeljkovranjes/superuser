/// <summary>Read the current host policy, never a per-player override or a module's copy.</summary>
public static class SBTrustedDomains
{
	public static string Read( SuperuserHostState state )
	{
		if ( state is null || !state.IsReady ) return "";
		var registry = state.Settings.Registry;
		var definition = registry.Definition( SBTrustedList.Key );
		// Refresh validates and normalizes saved values, falling back to the empty default.
		return definition is not null && definition.OwnersOnly ? registry.Value( SBTrustedList.Key ) : "";
	}
}
