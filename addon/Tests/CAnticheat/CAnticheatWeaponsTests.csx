/// <summary>
/// Weapon choices: stock guns keep full checks out of the box, a pack's choice reaches its weapons, a weapon's own
/// choice wins over its pack's, the two list settings still exempt and judge what they name, a bad or unknown file
/// changes nothing, and the choices stay within their bounds.
/// </summary>
public static class CAnticheatWeaponsTests
{
	const string Stock = "colt1911,crowbar,fists,m4a1,mp5,revolver,shotgun,sniper,usp";

	public static List<string> Run()
	{
		var failures = new List<string>();
		Defaults( failures );
		Packs( failures );
		Settings( failures );
		Files( failures );
		Bounds( failures );
		Bans( failures );
		return failures;
	}

	static void Bans( List<string> failures )
	{
		var choices = new CAnticheatWeapons();
		var judged = Set( Stock + ",dnf_sniper" );
		var exempt = Set( "dnf_freezer" );
		Check( failures, "nothing is banned out of the box", !choices.AnyBanned() && !choices.IsBanned( "mp5", "sandbox" ) );
		Check( failures, "a whole mount can be banned", choices.SetPack( "mount.dnf", CAnticheatWeapons.Banned ) is null && choices.AnyBanned() );
		Check( failures, "a banned pack bans its weapons, whatever the lists say", choices.IsBanned( "dnf_freezer", "mount.dnf" ) && choices.State( "dnf_freezer", "mount.dnf", exempt, judged ) == CAnticheatWeapons.Banned
			&& choices.State( "dnf_sniper", "mount.dnf", exempt, judged ) == CAnticheatWeapons.Banned && choices.Why( "dnf_sniper", "mount.dnf", exempt, judged ) == "pack" );
		Check( failures, "no shot check looks at a banned weapon", choices.Exempt( "dnf_m16", "mount.dnf", exempt, judged ) && !choices.Judged( "dnf_sniper", "mount.dnf", exempt, judged ) );
		choices.SetWeapon( "dnf_m16", CAnticheatWeapons.Full );
		Check( failures, "one gun of a banned mount can be allowed", !choices.IsBanned( "dnf_m16", "mount.dnf" ) && choices.State( "dnf_m16", "mount.dnf", exempt, judged ) == CAnticheatWeapons.Full );
		choices.SetWeapon( "dnf_freezer", CAnticheatWeapons.Basic );
		Check( failures, "an allowed gun the exempt list names is still ignored", choices.State( "dnf_freezer", "mount.dnf", exempt, judged ) == CAnticheatWeapons.Ignored );
		choices.SetWeapon( "mp5", CAnticheatWeapons.Banned );
		Check( failures, "a single weapon can be banned in an allowed pack", choices.IsBanned( "mp5", "sandbox" ) && choices.Why( "mp5", "sandbox", exempt, judged ) == "weapon" && !choices.IsBanned( "usp", "sandbox" ) );
		var copy = CAnticheatWeapons.Read( choices.Write() );
		Check( failures, "bans are saved and read back", copy.IsBanned( "mp5", "sandbox" ) && copy.IsBanned( "dnf_pistol", "mount.dnf" ) && !copy.IsBanned( "dnf_m16", "mount.dnf" ) && copy.Skipped == 0 );
		copy.SetWeapon( "mp5", "" );
		copy.SetPack( "mount.dnf", "" );
		Check( failures, "reset, nothing is banned", !copy.AnyBanned() && !copy.IsBanned( "dnf_pistol", "mount.dnf" ) );
		var old = CAnticheatWeapons.Read( "{\"kind\":\"canticheat-weapons\",\"schema\":1,\"packs\":[{\"id\":\"mount.dnf\",\"state\":\"ignored\"}],\"weapons\":[]}" );
		Check( failures, "a file from before bans still reads", old.Count == 1 && !old.AnyBanned() );
	}

	static void Defaults( List<string> failures )
	{
		var choices = new CAnticheatWeapons();
		var judged = Set( Stock );
		var none = Set( "" );
		Check( failures, "a stock gun gets full checks out of the box", choices.State( "mp5", "sandbox", none, judged ) == CAnticheatWeapons.Full );
		Check( failures, "a pack gun gets basic checks out of the box", choices.State( "dnf_m16", "mount.dnf", none, judged ) == CAnticheatWeapons.Basic );
		Check( failures, "a stock tool that statistics never judged keeps basic checks", choices.State( "physgun", "sandbox", none, judged ) == CAnticheatWeapons.Basic );
		Check( failures, "the old lists decide alone while nothing is chosen", !choices.Exempt( "dnf_m16", "mount.dnf", none, judged ) && !choices.Judged( "dnf_m16", "mount.dnf", none, judged ) );
		Check( failures, "the key is the prefab's file name", CAnticheatWeapons.KeyOf( "weapons/mp5/mp5.prefab", "Mp5 (Clone)" ) == "mp5" );
		Check( failures, "the key is the object's name without a prefab", CAnticheatWeapons.KeyOf( "", "DNF_Freezer" ) == "dnf_freezer" );
		Check( failures, "a mount's weapon goes in its mount's pack", CAnticheatWeapons.GuessPack( "weapon_smg1", "mount://hl2/weapons/weapon_smg1.prefab" ) == "mount.hl2" );
		Check( failures, "a weapon from nowhere known is grouped by its first word", CAnticheatWeapons.GuessPack( "dnf_flamethrower", "" ) == "name.dnf" );
		Check( failures, "Sandbox's own weapon goes in Sandbox", CAnticheatWeapons.GuessPack( "mp5", "weapons/mp5/mp5.prefab" ) == "sandbox" );
		Check( failures, "a pack id is a key whatever the engine calls it", CAnticheatWeapons.PackId( "addon", "Org.Weapon Pack!" ) == "addon.org-weapon-pack" && CAnticheatWeapons.PackId( "mount", "1999" ) == "mount.x1999" );
	}

	static void Packs( List<string> failures )
	{
		var choices = new CAnticheatWeapons();
		var judged = Set( Stock );
		var none = Set( "" );
		Check( failures, "a pack choice is accepted", choices.SetPack( "mount.dnf", CAnticheatWeapons.Ignored ) is null );
		Check( failures, "a pack choice reaches its weapons", choices.Exempt( "dnf_flamethrower", "mount.dnf", none, judged ) && choices.Why( "dnf_freezer", "mount.dnf", none, judged ) == "pack" );
		Check( failures, "a pack choice stays in its pack", choices.State( "mp5", "sandbox", none, judged ) == CAnticheatWeapons.Full );
		choices.SetWeapon( "dnf_m16", CAnticheatWeapons.Full );
		Check( failures, "a weapon's own choice beats its pack's", choices.Judged( "dnf_m16", "mount.dnf", none, judged ) && choices.Why( "dnf_m16", "mount.dnf", none, judged ) == "weapon" );
		choices.SetWeapon( "dnf_m16", "" );
		Check( failures, "reset, a weapon follows its pack again", choices.Exempt( "dnf_m16", "mount.dnf", none, judged ) );
		choices.SetPack( "mount.dnf", CAnticheatWeapons.Full );
		Check( failures, "a pack set to full checks has statistics judge its guns", choices.Judged( "dnf_pistol", "mount.dnf", none, judged ) );
		Check( failures, "an unknown state is refused", choices.SetWeapon( "dnf_m16", "strict" ) is not null && choices.WeaponChoice( "dnf_m16" ) == "" );
		Check( failures, "a bad weapon name is refused", choices.SetWeapon( "a,b", CAnticheatWeapons.Full ) is not null && choices.SetPack( "Mount DNF", CAnticheatWeapons.Full ) is not null );
	}

	static void Settings( List<string> failures )
	{
		var choices = new CAnticheatWeapons();
		var judged = Set( Stock + ",dnf_sniper" );
		var exempt = Set( "dnf_flamethrower" );
		choices.SetPack( "mount.dnf", CAnticheatWeapons.Full );
		choices.SetWeapon( "dnf_flamethrower", CAnticheatWeapons.Full );
		Check( failures, "the exempt list still exempts what it names, whatever is chosen", choices.Exempt( "dnf_flamethrower", "mount.dnf", exempt, judged ) && choices.Why( "dnf_flamethrower", "mount.dnf", exempt, judged ) == "exempt" );
		choices.SetPack( "mount.dnf", CAnticheatWeapons.Basic );
		Check( failures, "the judged list still judges what it names", choices.Judged( "dnf_sniper", "mount.dnf", exempt, judged ) && choices.Why( "dnf_sniper", "mount.dnf", exempt, judged ) == "judged" );
		choices.SetWeapon( "mp5", CAnticheatWeapons.Ignored );
		Check( failures, "ignoring a judged weapon exempts it", choices.Exempt( "mp5", "sandbox", exempt, judged ) && !choices.Judged( "mp5", "sandbox", exempt, judged ) );
		Check( failures, "a weapon on both lists is exempt", choices.State( "usp", "sandbox", Set( "usp" ), judged ) == CAnticheatWeapons.Ignored );
	}

	static void Files( List<string> failures )
	{
		var choices = new CAnticheatWeapons();
		choices.SetPack( "mount.dnf", CAnticheatWeapons.Ignored );
		choices.SetWeapon( "dnf_m16", CAnticheatWeapons.Full );
		var copy = CAnticheatWeapons.Read( choices.Write() );
		Check( failures, "saved choices read back", copy.PackChoice( "mount.dnf" ) == CAnticheatWeapons.Ignored && copy.WeaponChoice( "dnf_m16" ) == CAnticheatWeapons.Full && copy.Count == 2 );
		var odd = CAnticheatWeapons.Read( "{\"kind\":\"canticheat-weapons\",\"schema\":1,\"packs\":[{\"id\":\"mount.dnf\",\"state\":\"strict\"},7],\"weapons\":[{\"key\":\"dnf_m16\",\"state\":\"basic\"},{\"key\":\"A,B\",\"state\":\"full\"}]}" );
		Check( failures, "entries this version can't read are left out", odd.Count == 1 && odd.Skipped == 3 && odd.PackChoice( "mount.dnf" ) == "" );
		Check( failures, "a pack left out falls back to today's behaviour", odd.State( "dnf_pistol", "mount.dnf", Set( "" ), Set( Stock ) ) == CAnticheatWeapons.Basic );
		Check( failures, "a newer schema is refused", Refused( "{\"kind\":\"canticheat-weapons\",\"schema\":2,\"packs\":[],\"weapons\":[]}" ) );
		Check( failures, "another file is refused", Refused( "{\"kind\":\"canticheat-strikes\",\"schema\":1}" ) );
		Check( failures, "damaged text is refused", Refused( "{\"kind\":" ) );
	}

	static void Bounds( List<string> failures )
	{
		var choices = new CAnticheatWeapons();
		for ( int i = 0; i < CAnticheatWeapons.MostPacks; i++ ) choices.SetPack( "name.p" + i, CAnticheatWeapons.Basic );
		Check( failures, "packs with a choice stop at the bound", choices.SetPack( "name.extra", CAnticheatWeapons.Basic ) is not null && choices.PackCount == CAnticheatWeapons.MostPacks );
		Check( failures, "a pack at the bound can still change", choices.SetPack( "name.p0", CAnticheatWeapons.Full ) is null && choices.PackChoice( "name.p0" ) == CAnticheatWeapons.Full );
		for ( int i = 0; i < CAnticheatWeapons.MostWeapons + 8; i++ ) choices.SetWeapon( "gun_" + i, CAnticheatWeapons.Ignored );
		Check( failures, "weapons with a choice stop at the bound", choices.WeaponCount == CAnticheatWeapons.MostWeapons && choices.WeaponChoice( "gun_" + CAnticheatWeapons.MostWeapons ) == "" );
		var rows = new StringBuilder();
		for ( int i = 0; i < CAnticheatWeapons.MostWeapons + 5; i++ ) rows.Append( (i == 0 ? "" : ",") + "{\"key\":\"w" + i + "\",\"state\":\"full\"}" );
		var big = CAnticheatWeapons.Read( "{\"kind\":\"canticheat-weapons\",\"schema\":1,\"packs\":[],\"weapons\":[" + rows + "]}" );
		Check( failures, "a file over the bound keeps the first ones", big.WeaponCount == CAnticheatWeapons.MostWeapons && big.Skipped == 5 );
		Check( failures, "a long name is refused", choices.SetWeapon( new string( 'a', CAnticheatWeapons.MostName + 1 ), CAnticheatWeapons.Full ) is not null );
	}

	static bool Refused( string text )
	{
		try
		{
			CAnticheatWeapons.Read( text );
			return false;
		}
		catch ( Exception )
		{
			return true;
		}
	}

	static HashSet<string> Set( string words )
	{
		var set = new HashSet<string>();
		foreach ( var word in words.Split( ',' ) )
			if ( word != "" ) set.Add( word );
		return set;
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "CAnticheatWeapons: " + what );
	}
}
