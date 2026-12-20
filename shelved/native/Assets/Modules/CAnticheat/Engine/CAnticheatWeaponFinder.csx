/// <summary>
/// A source of the weapons a game offers, for CAnticheat's weapon list: every subclass among the loaded scripts is
/// asked when the list looks again (at most every few minutes, on the host). CAnticheat lists the game mounts' weapons
/// itself; its Sandbox part adds the spawn menu's weapons (<c>CAnticheatWeaponCatalog</c>). Members name only engine
/// types, so a finder in any addon can derive from it.
/// </summary>
public class CAnticheatWeaponFinder
{
	/// <summary>
	/// Adds a <c>JsonObject</c> per weapon to <paramref name="found"/>, at most <paramref name="most"/> in all: "key"
	/// (its key in CAnticheat's weapon lists, <c>CAnticheatWeapons.KeyOf</c>), "title", "path" (its prefab), "icon"
	/// (a resource whose thumbnail pictures it, or ""), "pack" (<c>CAnticheatWeapons.PackId</c>, or "sandbox") and
	/// "packTitle". Runs on the host in one go: keep it to what the game already holds in memory.
	/// </summary>
	public virtual void Find( JsonArray found, int most )
	{
	}
}
