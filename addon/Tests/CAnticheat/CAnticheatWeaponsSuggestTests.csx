/// <summary>
/// /acweapon's autocomplete: the host's weapon list gives packs (pack:&lt;id&gt;) and weapons with a hint each, the
/// command line offers them as you type (by name or by what the hint says), a name group that is a mount moves under
/// it, and the pack rows count banned weapons.
/// </summary>
public static class CAnticheatWeaponsSuggestTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var list = new CAnticheatWeaponList();
		list.Found( "mp5", "MP5", "weapons/mp5/mp5.prefab", "", "sandbox", "Sandbox" );
		list.Saw( "dnf_flamethrower", "", "name.dnf", "", 1000L, true );
		list.Saw( "dnf_freezer", "", "name.dnf", "", 1000L, false );
		var choices = new CAnticheatWeapons();
		choices.SetPack( "name.dnf", CAnticheatWeapons.Banned );
		var values = new List<string>();
		var hints = new List<string>();
		list.Suggestions( choices, 128, values, hints );
		Check( failures, "packs come first as pack:<id>, then weapons", values.Count == 5 && values[0] == "pack:sandbox" && values[1] == "pack:name.dnf" && values.Contains( "dnf_freezer" ) );
		Check( failures, "a hint says what each is and its choice", hints[1].Contains( "dnf_* weapons" ) && hints[1].Contains( "banned" ) && hints[values.IndexOf( "mp5" )] == "MP5 · Sandbox" );
		var small = new List<string>();
		list.Suggestions( choices, 4, small, new List<string>() );
		Check( failures, "suggestions stop at the bound", small.Count == 4 && small[0] == "pack:sandbox" );

		var catalog = new List<SuperuserCommandDescriptor> { Command( values, hints ) };
		var typed = SuperuserCompletion.Suggest( "/acweapon pack:", 15, catalog, null );
		Check( failures, "typing pack: offers the packs", typed.Suggestions.Count == 2 && typed.Suggestions[0] == "pack:sandbox" );
		var flame = SuperuserCompletion.Suggest( "/acweapon flame", 15, catalog, null );
		Check( failures, "part of a name finds the weapon", flame.Suggestions.Count == 1 && flame.Suggestions[0] == "dnf_flamethrower" );
		var byHint = SuperuserCompletion.Suggest( "/acweapon sand", 14, catalog, null );
		Check( failures, "a pack's title finds the pack and its weapons", byHint.Suggestions.Contains( "pack:sandbox" ) && byHint.Suggestions.Contains( "mp5" ) );
		Check( failures, "the row under a suggestion shows its hint", SuperuserCompletion.HintFor( "/acweapon m", catalog, 0, "mp5" ) == "MP5 · Sandbox" );
		var state = SuperuserCompletion.Suggest( "/acweapon mp5 ba", 16, catalog, null );
		Check( failures, "the state offers banned", state.Suggestions.Contains( "banned" ) && state.Suggestions.Contains( "basic" ) );

		var moved = list.Regroup( "name.dnf", "mount.dnf", "Duke Nukem Forever" );
		Check( failures, "a name group that is a mount moves under it", moved == 2 && list.PackOf( "dnf_freezer" ) == "mount.dnf" && list.Pack( "mount.dnf" ).Title == "Duke Nukem Forever" );
		choices.SetPack( "mount.dnf", CAnticheatWeapons.Banned );
		var page = JsonNode.Parse( list.Page( choices, new HashSet<string>(), new HashSet<string>(), "", "", 0 ) ) as JsonObject;
		var rows = page["items"] as JsonArray;
		JsonObject dnf = null;
		for ( int i = 0; i < rows.Count; i++ )
		{
			var row = rows[i] as JsonObject;
			if ( row["id"].GetValue<string>() == "mount.dnf" ) dnf = row;
		}

		Check( failures, "a pack row counts its banned weapons", dnf is not null && dnf["banned"].GetValue<int>() == 2 && dnf["basic"].GetValue<int>() == 0 );
		return failures;
	}

	static SuperuserCommandDescriptor Command( List<string> values, List<string> hints )
	{
		var command = new SuperuserCommandDescriptor( "acweapon", "admin.settings.edit", "Weapons.", SuperuserExecutionPolicy.ChangesState )
			.Argument( SuperuserArgumentDescriptor.Text( "target", "A weapon or pack." ) )
			.Argument( SuperuserArgumentDescriptor.Choice( "state", "The state.", new List<string> { "full", "basic", "ignored", "banned", "default" } ) );
		command.Arguments[0].SuggestNames( values, hints );
		return command;
	}

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "CAnticheatWeaponsSuggest: " + what );
	}
}
