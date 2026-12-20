/// <summary>Area rules: whom they apply to, lists, overlaps, prop-free zones brought in, saving, copying and changing several at once.</summary>
public static class SuperuserAreasRulesTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Who( failures );
		Protection( failures );
		Loadout( failures );
		Carrying( failures );
		Lists( failures );
		Overlaps( failures );
		PropZones( failures );
		Saving( failures );
		Bulk( failures );
		return failures;
	}

	static SuperuserAreaVolume Box( string name, float size )
	{
		var area = SuperuserAreaVolume.Parse( name, "box 0 0 0 " + size + " " + size + " " + size );
		return area;
	}

	static void Protection( List<string> failures )
	{
		var owner = new List<string> { "owner" };
		var staff = new List<string> { "admin" };
		var player = new List<string> { "player" };
		Check( failures, "owners bypass and staff need a grant", SuperuserAreaRule.Bypasses( owner, false ) && !SuperuserAreaRule.Bypasses( staff, false )
			&& SuperuserAreaRule.Bypasses( staff, true ) && !SuperuserAreaRule.Bypasses( null, false ) );
		var rule = new SuperuserAreaRule( "safe" );
		Check( failures, "PvP protection stops grabs and unattributed blasts, not ordinary world damage", rule.Protects( player, "", true, false )
			&& rule.Protects( player, "", false, true ) && !rule.Protects( player, "", false, false ) );
		Check( failures, "a bypass holder is still protected as a victim", rule.Protects( owner, "", true, true ) );
		rule.Set( "who", "only" );
		rule.AddWho( "player" );
		rule.Set( "mode", "all" );
		Check( failures, "a rank-specific safe zone does not protect a different rank", rule.Protects( player, "", false, false ) && !rule.Protects( staff, "", true, true ) );
	}

	static void Loadout( List<string> failures )
	{
		var rule = new SuperuserAreaRule( "weapons" );
		rule.Set( "list", "block" );
		rule.AddItem( "pistol" );
		Check( failures, "a spawn-zone hotbar keeps its pistol but the trigger is blocked",
			!rule.RefusesSpawn( "pistol", "", true ) && rule.RefusesUse( "pistol", "" ) );
		Check( failures, "the same rule stops world pickups and menu grants without touching unlisted weapons",
			rule.RefusesSpawn( "pistol", "", false ) && !rule.RefusesSpawn( "shotgun", "", false ) && !rule.RefusesUse( "shotgun", "" ) );
		rule.Set( "spawn", "off" );
		Check( failures, "an allowed pickup can still be forbidden to fire", !rule.RefusesSpawn( "pistol", "", false ) && rule.RefusesUse( "pistol", "" ) );
		rule.Set( "spawn", "on" );
		rule.Set( "use", "off" );
		Check( failures, "a spawn-only restriction leaves the held gun usable", rule.RefusesSpawn( "pistol", "", false ) && !rule.RefusesUse( "pistol", "" ) );
	}

	static void Carrying( List<string> failures )
	{
		var area = Box( "plaza", 100f );
		var rule = area.Rules.Get( "props" );
		rule.On = true;
		rule.Set( "who", "except" );
		rule.AddWho( "admin" );
		rule.Set( "list", "block" );
		rule.AddItem( "models/crate*" );
		var areas = new SuperuserAreasSet();
		areas.UseMap( "maps/x", new List<SuperuserAreaVolume> { area }, false );
		var player = new List<string> { "player" };
		var admin = new List<string> { "admin" };
		Check( failures, "a carried crate's edge is stopped even when existing props stay", areas.GuardsProps
			&& areas.PropRefusal( 99f, 5f, 5f, 150f, 10f, 10f, player, "", "models/crate1.vmdl", false ) is not null
			&& areas.PropRefusal( 99f, 5f, 5f, 150f, 10f, 10f, player, "", "models/crate1.vmdl", true ) is null );
		Check( failures, "carrier rank and model exceptions still apply",
			areas.PropRefusal( 99f, 5f, 5f, 150f, 10f, 10f, admin, "", "models/crate1.vmdl", false ) is null
			&& areas.PropRefusal( 99f, 5f, 5f, 150f, 10f, 10f, player, "", "models/table.vmdl", false ) is null );
		area.Enabled = false;
		areas.UseMap( "maps/x", new List<SuperuserAreaVolume> { area }, false );
		Check( failures, "disabled zones stop intercepting carries", !areas.GuardsProps &&
			areas.PropRefusal( 99f, 5f, 5f, 150f, 10f, 10f, player, "", "models/crate1.vmdl", false ) is null );
	}

	static void Who( List<string> failures )
	{
		var rule = new SuperuserAreaRule( "entry" );
		var admin = new List<string> { "admin" };
		var player = new List<string> { "player" };
		Check( failures, "a new rule is off and applies to everyone", !rule.On && rule.Applies( player, "" ) && rule.Applies( admin, "police" ) );
		rule.Set( "who", "except" );
		rule.AddWho( "admin" );
		rule.AddWho( "team:police" );
		Check( failures, "everyone but the listed ranks and teams",
			!rule.Applies( admin, "" ) && !rule.Applies( player, "police" ) && rule.Applies( player, "" ) && rule.Applies( player, "medic" ) );
		rule.Set( "who", "only" );
		Check( failures, "only the listed ranks and teams", rule.Applies( admin, "" ) && rule.Applies( player, "police" ) && !rule.Applies( player, "" ) );
		Check( failures, "a team entry matches nobody without teams", !rule.Applies( player, "" ) );
		Check( failures, "who entries must be keys", rule.AddWho( "Bad Rank" ) is not null && rule.AddWho( "team:" ) is not null && rule.Set( "who", "some" ) is not null );
		Check( failures, "rule changes by words", rule.Change( "on", "" ) is null && rule.On && rule.Change( "who-remove", "admin" ) is null
			&& !rule.Ranks.Contains( "admin" ) && rule.Change( "who-remove", "admin" ) is not null && rule.Change( "carry", "on" ) is null && rule.Carry );
		Check( failures, "settings only for their rule", rule.Change( "amount", "5" ) is not null && rule.Change( "clear", "on" ) is not null
			&& new SuperuserAreaRule( "damage" ).Change( "amount", "0" ) is not null && new SuperuserAreaRule( "damage" ).Change( "amount", "1001" ) is not null );
		Check( failures, "unknown rules are refused", Throws( () => { new SuperuserAreaRule( "flying" ); } ) && !SuperuserAreaRule.IsKind( "entry,safe" ) );
	}

	static void Lists( List<string> failures )
	{
		var rule = new SuperuserAreaRule( "weapons" );
		Check( failures, "all restricts everything", rule.Restricts( "mp5", "weapons/mp5/mp5.prefab" ) );
		rule.Set( "list", "block" );
		rule.AddItem( "MP5" );
		rule.AddItem( "dnf_*" );
		rule.AddItem( "mount:hl2" );
		Check( failures, "a blacklist names exact, prefixed and mounted weapons",
			rule.Restricts( "mp5", "" ) && rule.Restricts( "dnf_shotgun", "" ) && rule.Restricts( "smg1", "mount://hl2/weapons/smg1.prefab" )
			&& !rule.Restricts( "m4a1", "weapons/m4a1/m4a1.prefab" ) && !rule.Restricts( "smg1", "mount://hl2ep2/weapons/smg1.prefab" ) );
		rule.Set( "list", "allow" );
		Check( failures, "a whitelist restricts everything else", !rule.Restricts( "mp5", "" ) && rule.Restricts( "m4a1", "" ) );
		var props = new SuperuserAreaRule( "props" );
		props.Set( "list", "block" );
		props.AddItem( "models\\Dev\\Box.vmdl_c" );
		Check( failures, "model paths match in any case and slash", props.Restricts( "models/dev/box.vmdl", "models/dev/box.vmdl" ) );
		Check( failures, "bad entries are refused", rule.AddItem( "a*b" ) is not null && rule.AddItem( "*" ) is not null && rule.AddItem( "mount:" ) is not null
			&& rule.AddItem( "two words" ) is not null && new SuperuserAreaRule( "noclip" ).AddItem( "x" ) is not null );
		var full = new SuperuserAreaRule( "tools" );
		for ( var i = 0; i < SuperuserAreaRule.MaxItems; i++ ) full.AddItem( "tool" + i );
		Check( failures, "lists are bounded", full.AddItem( "one-more" ) is not null && full.Items.Count == SuperuserAreaRule.MaxItems );
	}

	static void Overlaps( List<string> failures )
	{
		var big = Box( "city", 1000f );
		var small = Box( "admin", 100f );
		var same = Box( "copy", 100f );
		big.Rules.Get( "noclip" ).On = true;
		small.Rules.Get( "entry" ).On = true;
		same.Rules.Get( "entry" ).On = true;
		var set = new SuperuserAreasSet();
		set.UseLegacy( new List<SuperuserAreaVolume> { same } );
		set.UseMap( "maps/x", new List<SuperuserAreaVolume> { big, small }, false );
		var entry = set.Winner( SuperuserAreaRules.Entry, 50f, 50f, 50f );
		var noclip = set.Winner( SuperuserAreaRules.Noclip, 50f, 50f, 50f );
		Check( failures, "each rule is decided by the smallest area that has it", noclip is not null && noclip.Name == "city" && entry is not null && entry.Name == "admin" );
		Check( failures, "the map's area wins an equal older one", entry is not null && entry.Name == "admin" );
		Check( failures, "nothing outside every area", set.Winner( SuperuserAreaRules.Noclip, 2000f, 0f, 0f ) is null );
		small.Enabled = false;
		set.UseMap( "maps/x", new List<SuperuserAreaVolume> { big, small }, false );
		var off = set.Winner( SuperuserAreaRules.Entry, 50f, 50f, 50f );
		Check( failures, "an area turned off decides nothing", off is not null && off.Name == "copy" );
		Check( failures, "only areas that do something are watched", set.Watched == 2 );
	}

	static void PropZones( List<string> failures )
	{
		var zones = "{\"map\":\"maps/x\",\"zones\":[{\"name\":\"spawn\",\"colour\":\"#39DCAC\",\"height\":256,\"points\":[0,0,100,400,0,100,400,400,100,0,400,100]},"
			+ "{\"name\":\"shop\",\"colour\":\"#FF6483\",\"height\":64,\"points\":[1000,0,0,1200,0,0,1200,200,0]}]}";
		var existing = new List<SuperuserAreaVolume> { Box( "shop", 10f ) };
		var areas = SuperuserAreasImport.PropZones( zones, "maps/x", existing );
		var spawn = areas.Count == 2 ? areas[0] : null;
		Check( failures, "zones come in as prop-free areas", spawn is not null && spawn.Name == "spawn" && SuperuserAreasImport.IsPropFree( spawn )
			&& spawn.Floor == 92f && spawn.Ceiling == 356f && spawn.Colour == "#39DCAC" );
		Check( failures, "a taken name gets -props", areas.Count == 2 && areas[1].Name == "shop-props" );
		Check( failures, "the zone's box test is kept", spawn is not null && spawn.Overlaps( 390f, 390f, 90f, 410f, 410f, 120f ) && !spawn.Overlaps( 410f, 410f, 90f, 450f, 450f, 120f )
			&& !spawn.Overlaps( 100f, 100f, 400f, 110f, 110f, 420f ) );
		var set = new SuperuserAreasSet();
		set.UseMap( "maps/x", areas, true );
		Check( failures, "imported areas clear ordinary players' props", set.PropRefusal( 10f, 10f, 100f, 20f, 20f, 110f, new List<string> { "player" }, "", "models/dev/box.vmdl", true ) is not null
			&& set.PropRefusal( 500f, 500f, 100f, 520f, 520f, 110f, null, "", "", true ) is null );
		var text = SuperuserAreasSet.PackMap( "maps/x", areas, true );
		Check( failures, "the import is marked so it happens once", SuperuserAreasSet.WasImported( text ) && !SuperuserAreasSet.WasImported( SuperuserAreasSet.PackMap( "maps/x", areas, false ) ) );
		Check( failures, "another map's zones are refused", Throws( () => { SuperuserAreasImport.PropZones( zones, "maps/y", existing ); } ) );
		Check( failures, "no zone file, no areas", SuperuserAreasImport.PropZones( null, "maps/x", existing ).Count == 0 );
		Check( failures, "each map's zone file is the Gameplay module's", SuperuserAreasImport.ZoneFile( "maps/x" ).StartsWith( "gameplay.zones_" ) );
	}

	static void Saving( List<string> failures )
	{
		var area = Box( "lobby", 100f );
		area.Title = "Welcome";
		area.Subtitle = "Be nice";
		area.Exit = "Bye";
		area.Enabled = false;
		var rule = area.Rules.Get( "props" );
		rule.On = true;
		rule.Set( "list", "allow" );
		rule.AddItem( "mount:hl2" );
		rule.AddWho( "team:builders" );
		rule.Set( "who", "except" );
		area.Rules.Get( "safe" ).Set( "mode", "all" );
		var back = SuperuserAreasSet.Clone( area );
		var props = back.Rules.Active( SuperuserAreaRules.Props );
		Check( failures, "rules and texts survive a restart", !back.Enabled && back.Title == "Welcome" && back.Subtitle == "Be nice" && back.Exit == "Bye"
			&& props is not null && props.ListMode == "allow" && props.Items.Contains( "mount:hl2" ) && props.Who == "except" && props.Ranks.Contains( "team:builders" )
			&& back.Rules.Find( SuperuserAreaRules.Safe ) is not null && back.Rules.Find( SuperuserAreaRules.Safe ).Mode == "all" && back.Rules.Active( SuperuserAreaRules.Safe ) is null );
		var plain = Box( "plain", 10f ).Write();
		Check( failures, "an area with no rules is written as before", plain["rules"] is null && plain["enabled"] is null && plain["title"] is null );
		Check( failures, "text limits", SuperuserAreaVolume.TextProblem( new string( 't', 64 ), new string( 's', 128 ), new string( 'e', 200 ) ) is null
			&& SuperuserAreaVolume.TextProblem( new string( 't', 65 ), "", "" ) is not null && SuperuserAreaVolume.TextProblem( "", new string( 's', 129 ), "" ) is not null );
		var damaged = SuperuserJson.Parse( Box( "x", 1f ).Write().ToJsonString() );
		damaged["rules"] = SuperuserJson.Parse( "{\"flying\":{\"on\":true,\"who\":\"everyone\",\"ranks\":[]}}" );
		Check( failures, "an unknown rule in a file is refused", Throws( () => { SuperuserAreaVolume.Read( damaged ); } ) );
	}

	static void Bulk( List<string> failures )
	{
		var a = Box( "a", 10f );
		var b = Box( "b", 10f );
		var c = Box( "c", 10f );
		a.Rules.Get( "safe" ).On = true;
		a.Rules.Get( "noclip" ).On = true;
		b.Rules.Get( "entry" ).On = true;
		var list = new List<SuperuserAreaVolume> { a, b, c };
		System.Func<SuperuserAreaVolume, string> copy = volume => { volume.Rules.CopyFrom( a.Rules ); return null; };
		var copied = SuperuserAreasSet.Changed( list, new List<string> { "b", "c" }, copy );
		Check( failures, "rules copy onto several, replacing theirs", copied[1].Rules.Active( SuperuserAreaRules.Safe ) is not null && copied[1].Rules.Active( SuperuserAreaRules.Entry ) is null
			&& copied[2].Rules.Active( SuperuserAreaRules.Noclip ) is not null && copied[1].Name == "b" && copied[2].Name == "c" );
		Check( failures, "the saved list is untouched until saved", b.Rules.Active( SuperuserAreaRules.Entry ) is not null && c.Rules.Active( SuperuserAreaRules.Safe ) is null );
		System.Func<SuperuserAreaVolume, string> off = volume => { volume.Enabled = false; return null; };
		var switched = SuperuserAreasSet.Changed( list, new List<string> { "a", "c", "missing" }, off );
		Check( failures, "several switched off at once, in place", !switched[0].Enabled && switched[1].Enabled && !switched[2].Enabled && switched[0].Name == "a" );
		System.Func<SuperuserAreaVolume, string> refuse = volume => volume.Rules.Get( "damage" ).Change( "amount", "0" );
		Check( failures, "one refused change stops them all", Throws( () => { SuperuserAreasSet.Changed( list, new List<string> { "a", "b" }, refuse ); } ) );
		var removed = SuperuserAreasSet.Replace( SuperuserAreasSet.Replace( list, "a", null, false ), "c", null, false );
		Check( failures, "several removed", removed.Count == 1 && removed[0].Name == "b" );
	}

	static bool Throws( System.Action action )
	{
		try
		{
			action();
			return false;
		}
		catch ( Exception )
		{
			return true;
		}
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "Area rules: " + what );
	}
}
