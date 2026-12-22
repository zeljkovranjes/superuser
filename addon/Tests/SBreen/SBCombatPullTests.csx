public static class SBCombatPullTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Zones( failures );
		OrderAndPellets( failures );
		Contracts( failures );
		return failures;
	}

	static void Check( List<string> failures, bool ok, string message ) { if ( !ok ) failures.Add( message ); }

	static void Zones( List<string> failures )
	{
		Check( failures, SBCombatPulls.ResolveZone( "", new[] { "arm right upper" } ) == 5
			&& SBCombatPulls.ResolveZone( "", new[] { "arm left lower" } ) == 4
			&& SBCombatPulls.ResolveZone( "", new[] { "leg right upper" } ) == 7
			&& SBCombatPulls.ResolveZone( "", new[] { "leg left lower" } ) == 6
			&& SBCombatPulls.ResolveZone( "", new[] { "hand right" } ) == 5
			&& SBCombatPulls.ResolveZone( "", new[] { "foot left" } ) == 6
			&& SBCombatPulls.ResolveZone( "", new[] { "arm", "left", "upper" } ) == 4
			&& SBCombatPulls.ResolveZone( "", new[] { "neck", "head" } ) == 1
			&& SBCombatPulls.ResolveZone( "", new[] { "head", "neck" } ) == 1,
			"Client limb tags must map cleanly to left/right arm and leg." );
		Check( failures, SBCombatPulls.ResolveZone( "head", null ) == 0
			&& SBCombatPulls.ResolveZone( "neck_0", null ) == 1
			&& SBCombatPulls.ResolveZone( "spine_2", null ) == 2
			&& SBCombatPulls.ResolveZone( "pelvis", null ) == 3
			&& SBCombatPulls.ResolveZone( "bip01_r_upperarm", null ) == 5
			&& SBCombatPulls.ResolveZone( "unknown_bone", null ) == 8,
			"Bone fallbacks must resolve all standard zones." );
	}

	static void OrderAndPellets( List<string> failures )
	{
		var pulls = new SBCombatPulls();
		var batch = new List<SBCombatPull>();
		var a = "76561198000000001";
		var b = "76561198000000002";

		// 1. Real engine one-shot kill order: Damage -> Death -> Fired.
		pulls.RecordDamage( 5.0, a, "w_sniper", "Sniper", b, 150, "", new[] { "head" }, 800, false, false, false, 45.0, true );
		pulls.RecordDeath( 5.0, b, a, "w_sniper", "Sniper", "", new[] { "head" }, false );
		pulls.RecordShot( 5.0, a, "w_sniper", "Sniper", false, false, false, 45.0 );
		pulls.Step( 5.2 );
		Check( failures, pulls.TakeBatch( batch, 16 ) == 1
			&& batch[0].Shot && batch[0].Target == b && batch[0].Kill && batch[0].Opening
			&& batch[0].Zone == 0 && batch[0].ThroughWorld && batch[0].Ttk == 0.0,
			"Damage -> Death -> Fired must join into one opening shot kill with 0s TTK." );

		// 2. Two bullets in one host frame: Fired1, Fired2, Damage1, Damage2.
		pulls.RecordShot( 10.0, a, "w_rifle", "Rifle", false, true, false, 5.0 );
		pulls.RecordShot( 10.0, a, "w_rifle", "Rifle", false, true, false, 5.0 );
		pulls.RecordDamage( 10.0, a, "w_rifle", "Rifle", b, 25, "", new[] { "chest" }, 300, false, true, false, 5.0, false );
		pulls.RecordDamage( 10.0, a, "w_rifle", "Rifle", b, 25, "", new[] { "stomach" }, 300, false, true, false, 5.0, false );
		pulls.Step( 10.2 );
		Check( failures, pulls.TakeBatch( batch, 16 ) == 2
			&& batch[0].Target == b && batch[0].Zone == 2 && batch[0].Opening
			&& batch[1].Target == b && batch[1].Zone == 3 && !batch[1].Opening,
			"Two bullets in one frame must match 1-to-1 with opening then follow-up." );

		// 3. Shotgun: 7 chest pellets (10 dmg) + 1 head pellet (20 dmg) -> chest by damage weight.
		pulls.RecordShot( 15.0, a, "w_shotgun", "Shotgun", false, false, true, 12.0 );
		for ( int i = 0; i < 7; i++ )
			pulls.RecordDamage( 15.0, a, "w_shotgun", "Shotgun", b, 10, "", new[] { "chest" }, 120, false, false, true, 12.0, false );
		pulls.RecordDamage( 15.0, a, "w_shotgun", "Shotgun", b, 20, "", new[] { "head" }, 120, false, false, true, 12.0, false );
		pulls.Step( 15.2 );
		Check( failures, pulls.TakeBatch( batch, 16 ) == 1
			&& batch[0].Zone == 2 && batch[0].Damage == 90.0 && batch[0].Airborne,
			"Shotgun pellets must merge and choose body zone by damage weight." );

		// 4. Multi-shot TTK + explosive non-shot damage + ForgetPlayer cleanup.
		pulls.RecordDamage( 35.0, a, "w_rpg", "RPG", b, 60, "", new[] { "blast" }, 250, false, false, false, 0.0, false );
		pulls.RecordDamage( 35.5, a, "w_rpg", "RPG", b, 60, "", new[] { "blast" }, 250, false, false, false, 0.0, false );
		pulls.RecordDeath( 35.5, b, a, "w_rpg", "RPG", "", new[] { "blast" }, false );
		pulls.Step( 35.7 );
		Check( failures, pulls.TakeBatch( batch, 16 ) == 2
			&& batch[0].Explosive && !batch[0].Shot
			&& batch[1].Kill && batch[1].Ttk == 0.5 && batch[1].Explosive,
			"Explosive hits without shots must stay non-shot/explosive and compute multi-shot TTK." );
		pulls.RecordShot( 40.0, a, "w_rifle", "Rifle", false, false, false, 0.0 );
		pulls.ForgetPlayer( a );
		Check( failures, pulls.PendingCount == 0, "ForgetPlayer must clear/finalize pending state." );
	}

	static void Contracts( List<string> failures )
	{
		var okBatch = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "on(\"combat.batch\")(n) { let s = combat.pull(0, \"shooter\"); let f = combat.pullNum(0, \"flags\"); }" } } );
		Check( failures, okBatch.Program is not null && okBatch.Program.MinSuperuser == SBProgram.LiveViews,
			"combat.batch and combat.pull must compile and require 0.1.20." );

		var badPull = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "on(\"start\")() { let s = combat.pull(0, \"shooter\"); }" } } );
		Check( failures, badPull.Program is null, "combat.pull must be rejected outside combat.batch." );

		var okStop = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "data server { saved:int = 0 } on(\"stop\")() { data.setServer(\"saved\", 1); }" } } );
		var badStop = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "on(\"stop\")() { chat.broadcast(\"bye\"); }" } } );
		Check( failures, okStop.Program is not null && badStop.Program is null && SBEventBudget.Begin( "stop" ) is not null,
			"stop must allow data calls, reject chat calls, and share one event budget." );

		var badAnim = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "ui.page(\"P\") { ui.animatedList(\"A\", []); }" } } );
		var badDeck = SBCompiler.Project( new Dictionary<string, string> { { "main.sbreen",
			"module \"c\" { title:\"C\", version:\"1.0.0\", author:\"a\", description:\"d\" } "
			+ "ui.page(\"P\") { ui.mentionDeck(\"M\", []); }" } } );
		Check( failures, badAnim.Program is null && badDeck.Program is null,
			"Empty lists must stay rejected on ui.animatedList and ui.mentionDeck." );
	}
}
