/// <summary>Gameplay: who is protected from whom, weapon and tool lists, damage scaling and the movement text players read.</summary>
public static class SuperuserGameplayTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Overrides( failures );
		Check( failures, "players aren't protected from each other", !SuperuserGameplayImmunity.Refuses( 0, 0, false ) && !SuperuserGameplayImmunity.Refuses( 10, 0, false ) );
		Check( failures, "a higher rank is protected", SuperuserGameplayImmunity.Refuses( 0, 10, true ) && SuperuserGameplayImmunity.Refuses( 10, 50, true ) );
		Check( failures, "equal staff ranks follow the setting", SuperuserGameplayImmunity.Refuses( 50, 50, false ) && !SuperuserGameplayImmunity.Refuses( 50, 50, true ) );
		Check( failures, "owners are protected even from owners", SuperuserGameplayImmunity.Refuses( 100, 100, true ) && !SuperuserGameplayImmunity.Refuses( 100, 50, false ) );

		Check( failures, "names match in any form", SuperuserGameplayNames.Normal( "weapons/M4a1/m4a1.prefab" ) == "m4a1" && SuperuserGameplayNames.Normal( "RemoverTool" ) == "remover" && SuperuserGameplayNames.Normal( "Tool" ) == "tool" );
		Check( failures, "installed addon modes do not collide on the namespace", !SuperuserGameplayNames.Allows( "Pack.LaunchTool", "", "launch" )
			&& SuperuserGameplayNames.Allows( "Pack.OtherTool", "", "Pack.LaunchTool" ) );
		Check( failures, "long install paths preserve the weapon id", SuperuserGameplayNames.Normal( "mount://" + new string( 'a', 140 ) + "/addon.v2.prefab_c" ) == "addon.v2" );
		Check( failures, "a denied name loses to the allow list", !SuperuserGameplayNames.Allows( "M4a1Weapon", "m4a1, physgun", "M4A1" ) );
		Check( failures, "an allow list keeps everything else out", SuperuserGameplayNames.Allows( "physgun", " physgun ,toolgun", "" ) && !SuperuserGameplayNames.Allows( "rpg", "physgun", "" ) && SuperuserGameplayNames.Allows( "rpg", "", "" ) );

		Check( failures, "damage scales multiply", Near( SuperuserGameplayDamage.Scaled( 10f, 2f, 0.5f, true, 3f ), 30f ) && Near( SuperuserGameplayDamage.Scaled( 10f, 2f, 0.5f, false, 3f ), 10f ) );
		Check( failures, "bad damage numbers can't heal or break", SuperuserGameplayDamage.Scaled( float.NaN, 1f, 1f, false, 1f ) == 0f && SuperuserGameplayDamage.Scaled( -5f, 1f, 1f, false, 1f ) == 0f
			&& Near( SuperuserGameplayDamage.Scaled( 10f, float.NaN, -1f, false, 1f ), 10f ) && SuperuserGameplayDamage.Scaled( float.PositiveInfinity, 100f, 100f, true, 100f ) == SuperuserGameplayDamage.MaximumDamage );

		var values = new int[SuperuserGameplayMovement.Values];
		var text = SuperuserGameplayMovement.Entry( "76561199000000011", new[] { 200, 400, 0, 500, 250, 0, 0 } ) + ";" + SuperuserGameplayMovement.Entry( "76561199000000001", new[] { 1, 2, 3, 4, 5, -9, 175 } );
		Check( failures, "movement round trip", SuperuserGameplayMovement.Find( text, "76561199000000001", values ) && values[0] == 1 && values[5] == 0 && values[6] == 175 );
		Check( failures, "movement finds whole ids only", !SuperuserGameplayMovement.Find( text, "6561199000000001", values ) && SuperuserGameplayMovement.Find( text, "76561199000000011", values ) && values[3] == 500 );
		Check( failures, "zero speed stops movement but missing settings restore it", SuperuserGameplayMovement.Value( values, SuperuserGameplayMovement.Crouch, 110f ) == 0f
			&& SuperuserGameplayMovement.Value( null, SuperuserGameplayMovement.Crouch, 110f ) == 110f );
		Check( failures, "movement timing uses milliseconds or the controller default", Near( SuperuserGameplayMovement.Value( values, SuperuserGameplayMovement.Acceleration, 0.05f ), 0.25f )
			&& Near( SuperuserGameplayMovement.Value( values, SuperuserGameplayMovement.Deceleration, 0.05f ), 0.05f ) );
		Check( failures, "malformed movement is ignored", !SuperuserGameplayMovement.Find( "1:1,2,x,4,5,6,7", "1", values ) && values[0] == 0 );

		var ranks = new SuperuserGameplayRanks();
		var read = ranks.Read( "{\"players\":[{\"steamId\":\"1\",\"rank\":\"admin\",\"immunity\":50}]}" );
		Check( failures, "ranks are read", read is null && ranks.Immunity( "1" ) == 50 && ranks.Rank( "1" ) == "admin" && ranks.Immunity( "2" ) == 0 );
		Check( failures, "unreadable ranks protect nobody", ranks.Read( "{\"players\":5}" ) is not null && ranks.Immunity( "1" ) == 0 );
		return failures;
	}

	static void Overrides( List<string> failures )
	{
		const string lift = "gameplay.lift_players";
		const string cap = "gameplay.max_props";
		const string block = "gameplay.weapons_denied";
		var files = new SuperuserSettingsFiles();
		var saved = files.Module( "gameplay" );
		var registry = new SuperuserSettingRegistry();
		foreach ( var key in new[] { lift, SuperuserGameplayPolicy.Rules, SuperuserGameplayPolicy.Limits } )
			registry.Declare( new SuperuserSettingDefinition( "gameplay", key, "bool", "false", 0, 0, "", "", "", "Switch", "", false ), files );
		registry.Declare( new SuperuserSettingDefinition( "gameplay", cap, "integer", "8", 0, 100, "", "", "", "Limit", "", false ), files );
		registry.Declare( new SuperuserSettingDefinition( "gameplay", block, "list", "rpg", 0, 0, "", "", "", "Weapons", "", false ), files );
		var owner = new List<string> { "owner", "admin", "player" };
		var staff = new List<string> { "admin", "player" };
		var player = new List<string> { "player" };
		saved.Set( lift, "player", "false" );
		saved.Set( cap, "player", "1" );
		saved.Set( cap, "owner", "invalid" );
		registry.Refresh( files, "gameplay" );
		Check( failures, "owners alone bypass defaults and inherited limits, including after an invalid override",
			SuperuserGameplayPolicy.Allows( registry, owner, lift ) && SuperuserGameplayPolicy.Limit( registry, owner, cap ) < 0
			&& SuperuserGameplayPolicy.Items( registry, owner, block ) == "" && !SuperuserGameplayPolicy.Allows( registry, staff, lift )
			&& SuperuserGameplayPolicy.Limit( registry, staff, cap ) == 1 && SuperuserGameplayPolicy.Items( registry, staff, block ) == "rpg" );
		saved.Set( lift, "admin", "true" );
		saved.Set( cap, "admin", "50" );
		saved.Set( block, "admin", "" );
		saved.Set( cap, "owner", "0" );
		saved.Set( lift, "owner", "false" );
		saved.Set( block, "owner", "physgun" );
		registry.Refresh( files, "gameplay" );
		Check( failures, "specific grant, larger limit and explicit empty exclusion list apply only to that rank",
			SuperuserGameplayPolicy.Allows( registry, staff, lift ) && SuperuserGameplayPolicy.Limit( registry, staff, cap ) == 50
			&& SuperuserGameplayPolicy.Items( registry, staff, block ) == "" && !SuperuserGameplayPolicy.Allows( registry, player, lift )
			&& SuperuserGameplayPolicy.Limit( registry, player, cap ) == 1 && SuperuserGameplayPolicy.Items( registry, player, block ) == "rpg" );
		Check( failures, "explicit owner denials and zero limits still bind", !SuperuserGameplayPolicy.Allows( registry, owner, lift )
			&& SuperuserGameplayPolicy.Limit( registry, owner, cap ) == 0 && SuperuserGameplayPolicy.Items( registry, owner, block ) == "physgun" );
		saved.Set( cap, "owner", null );
		saved.Set( SuperuserGameplayPolicy.Limits, "owner", "false" );
		saved.Set( SuperuserGameplayPolicy.Limits, "player", "true" );
		registry.Refresh( files, "gameplay" );
		Check( failures, "opting owners back in restores normal inheritance; a blanket bypass cannot hide a specific cap",
			SuperuserGameplayPolicy.Limit( registry, owner, cap ) == 50 && SuperuserGameplayPolicy.Limit( registry, staff, cap ) == 50 );
		saved.Set( SuperuserGameplayPolicy.Limits, "owner", null );
		registry.Refresh( files, "gameplay" );
		Check( failures, "resetting the owner exemption restores its default", SuperuserGameplayPolicy.Limit( registry, owner, cap ) < 0 );
	}

	static bool Near( float a, float b ) => Math.Abs( a - b ) < 0.001f;

	static void Check( List<string> failures, string what, bool ok )
	{
		if ( !ok ) failures.Add( "Gameplay: " + what );
	}
}
