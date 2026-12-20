/// <summary>Signed-release-only, host-resolved feature submissions. No upload, credential or identity API.</summary>
public static class SBTrainingCatalog
{
	public static void Load()
	{
		SBCatalog.Add( "training.enabled", "", "bool", "any", "True only for an explicitly enrolled, pinned registry release with a live host grant and no opt-out." );
		SBCatalog.Add( "training.epoch", "", "string", "any", "Opaque collection interval or empty when disabled. Discard pending windows on every change." );
		SBCatalog.Add( "training.submit", "target:player entry:string check:string level:number samples:string weapon:string profile:string total:number", "bool", "any", "Queue one numeric window from a visible player. Semicolon-separated CSV frames, mechanical CSV, and numeric profile. An empty entry is reserved for baseline windows. Returns false if disabled or full." );
		SBCatalog.Add( "training.outcome", "entry:string decision:string", "bool", "command", "Queue a staff disposition on an existing submitted journal entry. Does not punish a player or establish a trusted label." );
	}
}
