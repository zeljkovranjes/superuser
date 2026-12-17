/// <summary>
/// The weapons CAnticheat knows: what players held is kept across restarts and joins its real pack once the game
/// lists it, the menu's pages keep each pack's row above its weapons, and the list stays within its bounds.
/// </summary>
public static class CAnticheatWeaponsListTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Learning( failures );
		Pages( failures );
		Bounds( failures );
		return failures;
	}

	static void Learning( List<string> failures )
	{
		var list = new CAnticheatWeaponList();
		list.Saw( "dnf_flamethrower", "", "name.dnf", "", 1000L, true );
		Check( failures, "a weapon a player fired is remembered in a guessed pack", list.PackOf( "dnf_flamethrower" ) == "name.dnf" && list.Pack( "name.dnf" ).Title == "dnf_* weapons" );
		list.Found( "dnf_flamethrower", "Flamethrower", "mount://dnf/weapons/dnf_flamethrower.prefab", "", "mount.dnf", "Duke Nukem Forever" );
		Check( failures, "the game's pack wins over a guess", list.PackOf( "dnf_flamethrower" ) == "mount.dnf" && list.Pack( "mount.dnf" ).Title == "Duke Nukem Forever" );
		list.Found( "mp5", "MP5", "weapons/mp5/mp5.prefab", "entities/weapons/mp5.sent", "sandbox", "Sandbox" );
		var copy = new CAnticheatWeaponList();
		var skipped = copy.ReadSeen( list.WriteSeen() );
		var entry = copy.Find( "dnf_flamethrower" );
		Check( failures, "only weapons players held are kept, with when", skipped == 0 && copy.Count == 1 && entry is not null && entry.Fired == 1000L && entry.Pack == "mount.dnf" );
		Check( failures, "a kept weapon keeps its pack's title", copy.Pack( "mount.dnf" ) is not null && copy.Pack( "mount.dnf" ).Title == "Duke Nukem Forever" );
		var refused = false;
		try
		{
			copy.ReadSeen( "{\"kind\":\"canticheat-weapon-seen\",\"schema\":9,\"weapons\":[]}" );
		}
		catch ( Exception )
		{
			refused = true;
		}

		Check( failures, "a seen file of another schema is refused", refused );
	}

	static void Pages( List<string> failures )
	{
		var list = new CAnticheatWeaponList();
		for ( int i = 0; i < 30; i++ ) list.Found( "dnf_gun" + (i < 10 ? "0" : "") + i, "", "", "", "mount.dnf", "Duke Nukem Forever" );
		list.Found( "mp5", "MP5", "weapons/mp5/mp5.prefab", "", "sandbox", "Sandbox" );
		var choices = new CAnticheatWeapons();
		choices.SetWeapon( "dnf_gun05", CAnticheatWeapons.Ignored );
		var none = new HashSet<string>();
		var judged = new HashSet<string> { "mp5" };
		var packs = Parse( list.Page( choices, none, judged, "", "", 0 ) );
		var first = Items( packs );
		Check( failures, "the pack list has one row a pack, Sandbox first", Count( packs ) == 2 && first.Count == 2 && Text( first, 0, "id" ) == "sandbox" && Text( first, 1, "id" ) == "mount.dnf" );
		Check( failures, "a pack row counts its weapons and their states", Text( first, 1, "count" ) == "30" && Text( first, 1, "ignored" ) == "1" && Text( first, 1, "own" ) == "1" && Text( first, 0, "full" ) == "1" );
		var opened = Parse( list.Page( choices, none, judged, "mount.dnf", "", 1 ) );
		var second = Items( opened );
		Check( failures, "an opened pack's next page starts with its row again", Count( opened ) == 32 && Text( second, 0, "type" ) == "pack" && Text( second, 1, "key" ) == "dnf_gun19" );
		var found = Items( Parse( list.Page( choices, none, judged, "", "gun05", 0 ) ) );
		Check( failures, "a search shows the matching weapons under their pack", found.Count == 2 && Text( found, 0, "id" ) == "mount.dnf" && Text( found, 1, "state" ) == "ignored" && Text( found, 1, "why" ) == "weapon" );
		var byTitle = Parse( list.Page( choices, none, judged, "", "duke", 0 ) );
		Check( failures, "a search for a pack's title shows all its weapons", Count( byTitle ) == 32 );
		var near = new CAnticheatWeaponList();
		for ( int i = 0; i < 18; i++ ) near.Found( "a_gun" + (i < 10 ? "0" : "") + i, "", "", "", "name.a", "" );
		near.Found( "b_gun", "", "", "", "name.b", "" );
		var turn = Items( Parse( near.Page( choices, none, judged, "", "gun", 0 ) ) );
		Check( failures, "a pack's row never sits alone on a page's last line", turn.Count == 20 && Text( turn, 19, "type" ) == "gap" );
	}

	static void Bounds( List<string> failures )
	{
		var list = new CAnticheatWeaponList();
		for ( int i = 0; i < CAnticheatWeaponList.MostEntries; i++ ) list.Found( "found_" + i, "", "", "", "other", "" );
		Check( failures, "the game's weapons stop at the bound", list.Found( "found_more", "", "", "", "other", "" ) is not null && list.Count == CAnticheatWeaponList.MostEntries );
		Check( failures, "a weapon a player holds makes room among the unheld", list.Saw( "held_gun", "", "name.held", "", 5000L, false ) is not null && list.Count == CAnticheatWeaponList.MostEntries );
		var seen = new CAnticheatWeaponList();
		for ( int i = 0; i < CAnticheatWeaponList.MostSeen + 10; i++ ) seen.Saw( "seen_" + i, "", "other", "", 10000L + i, false );
		Check( failures, "weapons seen stop at the bound, the oldest go", seen.Count == CAnticheatWeaponList.MostSeen && seen.Find( "seen_0" ) is null && seen.Find( "seen_" + (CAnticheatWeaponList.MostSeen + 9) ) is not null );
		var packs = new CAnticheatWeaponList();
		for ( int i = 0; i < CAnticheatWeaponList.MostPacks + 20; i++ ) packs.Found( "p" + i + "_gun", "", "", "", "name.p" + i, "" );
		Check( failures, "packs stop at the bound, the rest go to Other", packs.PackCount == CAnticheatWeaponList.MostPacks && packs.PackOf( "p" + (CAnticheatWeaponList.MostPacks + 19) + "_gun" ) == "other" );
	}

	static JsonObject Parse( string text ) => JsonNode.Parse( text ) as JsonObject;

	static JsonArray Items( JsonObject page ) => page["items"] as JsonArray;

	static int Count( JsonObject page ) => page["count"].GetValue<int>();

	static string Text( JsonArray items, int index, string name )
	{
		var row = items[index] as JsonObject;
		var value = row is null ? null : row[name] as JsonValue;
		if ( value is null ) return "";
		return value.ToJsonString().Trim( '"' );
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "CAnticheatWeaponList: " + what );
	}
}
