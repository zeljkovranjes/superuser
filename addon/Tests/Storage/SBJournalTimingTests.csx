public static class SBJournalTimingTests
{
	const long Noon = 1796472000;
	const string Actor = "76561199000000001";
	const string Target = "76561199000000002";

	public static List<string> Run()
	{
		var failures = new List<string>();
		Clock( failures );
		ModuleDeadline( failures );
		Replay( failures );
		KillPoints( failures );
		FailedClaim( failures );
		UncertainClaim( failures );
		Restore( failures );
		Outage( failures );
		return failures;
	}

	static SBJournalTimingStore Start( SBInterruptedDisk disk )
	{
		var live = new SBJournalTimingStore( disk );
		live.Table.Put( "superuser/index_players.json", "[]" );
		var failed = live.Table.Save();
		if ( failed is not null ) throw new Exception( failed );
		return live;
	}

	static void Clock( List<string> failures )
	{
		var clock = new SuperuserSaveClock( 0 );
		var fast = 0;
		var documents = 0;
		for ( var frame = 0; frame <= 600; frame++ )
		{
			var task = clock.Due( frame / 10.0, true, false );
			if ( task == SuperuserSaveClock.Journal ) fast++;
			if ( task == SuperuserSaveClock.Documents ) documents++;
			if ( frame % 10 != 0 && task != SuperuserSaveClock.None ) failures.Add( "more than one append per second" );
		}
		if ( fast != 54 || documents != 6 ) failures.Add( "wrong command or playtime deadline" );
		if ( clock.Maintenance( 44, true ) || !clock.Maintenance( 45, true ) || clock.Maintenance( 46, true ) || !clock.Maintenance( 345, false ) ) failures.Add( "fast writes moved compaction" );
		clock = new SuperuserSaveClock( 0 );
		if ( clock.Due( 9.5, true, false ) != SuperuserSaveClock.Documents ) failures.Add( "late command postponed documents beyond ten seconds" );
		var disk = new SBInterruptedDisk();
		var live = Start( disk );
		// Finish bootstrap (a previously uninitialized server may create default documents).
		var initial = live.Save( true );
		if ( initial is not null ) throw new Exception( initial );
		var before = disk.Writes;
		if ( live.Save( false ) is not null || live.Save( true ) is not null || disk.Writes != before ) failures.Add( "idle server wrote records" );
	}

	static void ModuleDeadline( List<string> failures )
	{
		var clock = new SuperuserSaveClock( 0 );
		var disk = new SBInterruptedDisk();
		var live = Start( disk );
		var files = live.Data.ModuleData;
		var generation = files.NextGeneration( live, "example", "score", Noon );
		const string value = "{\"score\":12}";
		var change = SuperuserModuleChanges.Data( "example", "score", generation, value );
		var error = live.Journal.Commit( live, SuperuserJournalChange.ModuleState( change ) ) ?? files.Apply( live, "example", "score", value, generation, Noon );
		if ( error is not null ) throw new Exception( error );
		for ( var second = 1; second <= 10; second++ )
		{
			var task = clock.Due( second, live.Buffer.Pending, false );
			var small = clock.Small( second, true ) != (second == 4 || second == 8);
			if ( small || task != (second == 10 ? SuperuserSaveClock.Documents : SuperuserSaveClock.None) ) failures.Add( "module files took the wrong slot at second " + second );
			if ( task == SuperuserSaveClock.None ) continue;
			if ( live.Save( true ) is not null ) failures.Add( "module document save failed" );
		}
		var restored = new SBJournalTimingStore( disk );
		if ( disk.Appends != 1 || restored.Data.ModuleData.Read( restored, "example", "score", Noon ) != value ) failures.Add( "module data missed its ten-second save" );
	}

	static SuperuserJournalChange Ban( SBJournalTimingStore live, int n )
	{
		var id = (76561199000000002L + n).ToString();
		return SuperuserJournalChange.Record( live.Data.Ledger.DraftRestriction( "b" + n.ToString( "D8" ), SuperuserModerationKind.Ban, id, Actor, "reason", "", SuperuserDuration.Parse( "1d" ), Noon ) );
	}

	static void Replay( List<string> failures )
	{
		var disk = new SBInterruptedDisk();
		var live = Start( disk );
		var setting = SuperuserModuleChanges.Setting( "example", new List<string> { "example.maxprops" }, new List<string> { "" }, new List<string> { "20" } );
		var failed = live.Change( Ban( live, 0 ) ) ?? live.Change( SuperuserJournalChange.Rank( Target, "moderator" ) ) ?? live.Change( SuperuserJournalChange.ModuleState( setting ) );
		if ( failed is not null ) throw new Exception( failed );
		if ( new SBJournalTimingStore( disk ).Data.Ledger.Count != 0 ) failures.Add( "command leaked before the slot" );
		// The ordinary in-memory drain can finish before the first append. It must not drop these changes.
		live.Data.Checkpoint( live, live.Journal, Noon, null );
		if ( live.Save( false ) is not null || disk.Appends != 1 ) failures.Add( "command burst did not coalesce" );
		var after = new SBJournalTimingStore( disk );
		if ( after.Data.Ledger.Count != 1 || after.Data.Ranks.User( Target ) is null || after.Data.Settings.Find( "example" )?.Value( "example.maxprops" ) != "20" ) failures.Add( "crash between append and documents lost a change" );
		if ( after.Save( true ) is not null ) failures.Add( "could not checkpoint replayed changes" );
		var final = new SBJournalTimingStore( disk );
		if ( final.Data.Ledger.Count != 1 || final.Journal.Recovered != 0 || final.Table.Names( SuperuserJournalBuffer.Folder ).Count > 0 ) failures.Add( "document flush lost or replayed a drained entry" );
	}

	static void KillPoints( List<string> failures )
	{
		var disk = new SBInterruptedDisk();
		var live = Start( disk );
		var targets = new List<string> { Target };
		live.Journal.Begin( SuperuserAuditEntry.Create( "00000001", SuperuserAuditStage.Intent, Noon, Actor, "Staff", "ban", "Target 1d", targets, "", "" ) );
		var error = live.Change( Ban( live, 0 ) );
		if ( error is not null ) throw new Exception( error );
		live.Journal.End( live, SuperuserAuditEntry.Create( "00000001", SuperuserAuditStage.Outcome, Noon, Actor, "Staff", "ban", "Target 1d", targets, "success", "Banned" ) );
		if ( live.Save( false ) is not null ) throw new Exception( "command append failed" );
		var command = disk.Read( SuperuserTableLog.Path );
		if ( live.Save( true ) is not null ) throw new Exception( "document append failed" );
		var both = disk.Read( SuperuserTableLog.Path );
		if ( disk.Appends != 2 ) failures.Add( "journal and documents must each have one flush" );
		var row = SuperuserJournalBuffer.Physical( SuperuserJournal.Folder + "/000000000001.json" );
		if ( !SuperuserRemotePaths.IsRecord( row ) || SuperuserRemotePaths.IsMirrored( row ) ) failures.Add( "local journal escaped into the remote mirror" );
		// Stop at each frame boundary, in each header/body, and between the trailer bytes.
		foreach ( var length in new int[] { 0, 8, command.Length / 2, command.Length - 2, command.Length - 1, command.Length, command.Length + 8,
			(command.Length + both.Length) / 2, both.Length - 2, both.Length - 1, both.Length } )
		{
			var copy = new SBInterruptedDisk();
			copy.Write( SuperuserRecordFile.Path, disk.Read( SuperuserRecordFile.Path ) );
			copy.Write( SuperuserRecordFile.Backup, disk.Read( SuperuserRecordFile.Backup ) );
			copy.Write( SuperuserTableLog.Path, both.Substring( 0, length ) );
			var restored = new SBJournalTimingStore( copy );
			var expected = length >= command.Length ? 1 : 0;
			if ( restored.Data.Ledger.Count != expected ) failures.Add( "partial command at crash point " + length );
			if ( length >= command.Length && length < both.Length &&
				(!restored.Data.Audit.Contains( "00000001", SuperuserAuditStage.Intent ) || !restored.Data.Audit.Contains( "00000001", SuperuserAuditStage.Outcome )) )
				failures.Add( "incomplete audit replay at crash point " + length );
			if ( restored.Save( true ) is not null || new SBJournalTimingStore( copy ).Data.Ledger.Count != expected ) failures.Add( "double replay at crash point " + length );
		}
	}

	static void FailedClaim( List<string> failures )
	{
		var blank = new SBInterruptedDisk();
		var claiming = new SBJournalTimingStore( blank );
		if ( claiming.Change( SuperuserJournalChange.Claim( Actor ) ) is not null || new SBJournalTimingStore( blank ).Data.Owners.ClaimedBy != Actor ) failures.Add( "first claim needed an earlier save" );
		var disk = new SBInterruptedDisk();
		var live = Start( disk );
		disk.ReadOnly = true;
		if ( live.Change( SuperuserJournalChange.Claim( Actor ) ) is null || live.Data.Owners.Count != 0 ) failures.Add( "ownership applied on a locked disk" );
		disk.ReadOnly = false;
		disk.Cut = true;
		if ( live.Change( SuperuserJournalChange.Claim( Actor ) ) is null || live.Data.Owners.Count != 0 ) failures.Add( "ownership applied after a failed append" );
		if ( live.Change( Ban( live, 0 ) ) is not null || live.Save( false ) is not null ) failures.Add( "subsequent append blocked by refused claim" );
		var after = new SBJournalTimingStore( disk );
		if ( after.Data.Owners.Count != 0 || after.Data.Ledger.Count != 1 ) failures.Add( "abandoned claim was replayed or lost a later ban" );
		if ( after.Change( SuperuserJournalChange.Claim( Actor ) ) is not null || new SBJournalTimingStore( disk ).Data.Owners.ClaimedBy != Actor ) failures.Add( "successful claim was not immediately durable" );
	}

	static void UncertainClaim( List<string> failures )
	{
		for ( var i = 0; i < 2; i++ )
		{
			var disk = new SBInterruptedDisk();
			var live = Start( disk );
			disk.ReportFailed = i == 0;
			disk.LockedGuard = i == 1;
			var refused = live.Change( SuperuserJournalChange.Claim( Actor ) );
			if ( refused is null || live.Data.Owners.Count != 0 ) failures.Add( "unverified claim applied" );
			if ( live.Change( Ban( live, 0 ) ) is not null ) failures.Add( "refused claim blocked the next command" );
			if ( disk.LockedLog && live.Save( false ) is null ) failures.Add( "locked log lost its retry" );
			var reboot = new SBInterruptedDisk();
			foreach ( var path in disk.Memory.Keys ) reboot.Write( path, disk.Memory[path] );
			if ( new SBJournalTimingStore( reboot ).Data.Owners.Count != 0 ) failures.Add( "failed claim conferred ownership after restart" );
			disk.LockedLog = false;
			disk.LockedGuard = false;
			if ( live.Save( false ) is not null ) failures.Add( "could not settle an ambiguous claim after unlock" );
			var after = new SBJournalTimingStore( disk );
			if ( after.Data.Ledger.Count != 1 || after.Data.Owners.Count != 0 ) failures.Add( "failed claim broke the next ban" );
		}
	}

	static void Restore( List<string> failures )
	{
		var path = SuperuserJournalBuffer.Physical( SuperuserJournal.Folder + "/000000000003.json" );
		var keys = new List<string> { path, "superuser/records/bank.json.bak" };
		var values = new List<string> { "before restore", "backup" };
		SuperuserRemoteMerge.Apply( keys, values, new List<string>(), new List<string>(), new SuperuserRemoteText() );
		if ( keys.Contains( path ) || !keys.Contains( "superuser/records/bank.json.bak" ) ) failures.Add( "restore kept stale commands or lost unrelated backups" );
		var clock = new SuperuserSaveClock( 0 );
		clock.Report( true, "a module's private quota" );
		clock.Report( false, null );
		if ( clock.Unsaved ) failures.Add( "a module quota marked a saved ban as unsaved" );
		var disk = new SBInterruptedDisk();
		var live = Start( disk );
		var error = live.Change( Ban( live, 0 ) ) ?? live.Save( false );
		if ( error is not null ) throw new Exception( error );
		live.Table.Put( "superuser/index_journal-mark.b.json", "newer mark from the older release" );
		if ( live.Table.Save() is not null ) throw new Exception( "older server save failed" );
		var newer = new SBJournalTimingStore( disk );
		if ( newer.Data.Ledger.Count != 0 || newer.Buffer.Aside is null ) failures.Add( "a downgrade replayed commands over the owner's newer documents" );
		if ( newer.Change( Ban( newer, 1 ) ) is not null || newer.Save( false ) is not null || new SBJournalTimingStore( disk ).Data.Ledger.Count != 1 )
			failures.Add( "stale journal survived its replacement" );
	}

	static void Outage( List<string> failures )
	{
		var disk = new SBInterruptedDisk();
		var live = Start( disk );
		var clock = new SuperuserSaveClock( 0 );
		disk.ReadOnly = true;
		for ( var i = 0; i < 300; i++ )
		{
			if ( live.Change( Ban( live, i ) ) is not null ) { failures.Add( "outage refused ban " + i ); return; }
		}
		if ( live.Data.Ledger.Count != 300 || !clock.Report( false, live.Save( false ) ) || clock.Report( false, live.Save( false ) ) || !clock.Unsaved || !live.Buffer.Pending ) failures.Add( "disk outage did not retain changes with one warning" );
		if ( new SBJournalTimingStore( disk ).Data.Ledger.Count != 0 ) failures.Add( "unsaved bans appeared after a crash" );
		disk.ReadOnly = false;
		if ( clock.Report( false, live.Save( false ) ) || clock.Unsaved || live.Buffer.Pending || new SBJournalTimingStore( disk ).Data.Ledger.Count != 300 ) failures.Add( "journal retry did not restore all bans once" );
		if ( !clock.Report( false, "another outage" ) ) failures.Add( "second outage gave no warning" );
	}
}
