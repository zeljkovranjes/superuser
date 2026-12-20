/// <summary>Game-owned, per-scene mechanics. Scripts use catalog field IDs, never engine property names or prefab loaders.</summary>
public class SBWeaponHost
{
	const string Missing = "This game has no weapon stat provider.";
	static SBWeaponHost Provider()
	{
		var scene = Game.ActiveScene;
		if ( SuperuserHost.IsEditing( scene ) ) return null;
		return SuperuserHost.Find( scene )?.Adapter?.ScriptWeapons();
	}

	public static List<SBStatItem> Catalog() => (SuperuserHost.IsHostMachine() ? Provider()?.Items() : null) ?? new List<SBStatItem>();
	public static Texture Thumbnail( string id ) => Provider()?.Image( id );
	public static bool LoadingImage( string id ) => Provider()?.PendingImage( id ) == true;
	public static bool Discover( Dictionary<string, Dictionary<string, string>> selection, bool refresh ) => SuperuserHost.IsHostMachine() && (Provider()?.Ready( selection, refresh ) ?? true);
	public static bool Loading() => Provider()?.Scanning() == true;
	public static string Validate( string id, Dictionary<string, string> fields ) => SuperuserHost.IsHostMachine() ? Provider()?.Check( id, fields ) ?? Missing : Missing;
	public static string Apply( Dictionary<string, Dictionary<string, string>> overrides ) => SuperuserHost.IsHostMachine() ? Provider()?.Replace( overrides ) ?? Missing : Missing;
	public static string Give( Connection actor, string id ) => actor is not null && SuperuserHost.IsHostMachine() ? Provider()?.Equip( actor, id ) ?? Missing : "A connected player is required.";
	public static void Clear()
	{
		if ( SuperuserHost.IsHostMachine() ) Provider()?.Release();
	}

	public virtual List<SBStatItem> Items() => throw new Exception( Missing );
	public virtual Texture Image( string id ) => null;
	public virtual bool PendingImage( string id ) => false;
	public virtual bool Ready( Dictionary<string, Dictionary<string, string>> selection, bool refresh ) => true;
	public virtual bool Scanning() => false;
	public virtual string Check( string id, Dictionary<string, string> fields ) => Missing;
	public virtual string Replace( Dictionary<string, Dictionary<string, string>> overrides ) => Missing;
	public virtual string Equip( Connection actor, string id ) => Missing;
	public virtual void Release() => throw new Exception( Missing );
}
