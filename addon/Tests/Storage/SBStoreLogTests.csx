public static class SBStoreLogTests
{
	const string A = "superuser/records/modules/test/a.json";
	const string B = "superuser/records/modules/test/b.json";
	const string Manifest = "superuser/index_modules.json";

	public static List<string> Run()
	{
		var failures = new List<string>();
		Crash( failures );
		WrongBase( failures );
		Unsealed( failures );
		FirstCheckpoint( failures );
		Competing( failures );
		Mirror( failures );
		Unavailable( failures );
		Reordered( failures );
		PaddedTail( failures );
		ReadOnly( failures );
		Upgrade( failures );
		Retry( failures );
		Damage( failures );
		Order( failures );
		Writers( failures );
		return failures;
	}

	static SuperuserRecordFile Seed( SuperuserTableIO disk )
	{
		var table = new SuperuserRecordFile( disk );
		table.Put( A, "first" );
		table.Put( B, "second" );
		var problem = table.Save();
		if ( problem is not null ) throw new Exception( problem );
		return table;
	}

	static void Crash( List<string> failures )
	{
		var disk = new SuperuserTableIO();
		var table = Seed( disk );
		var checkpoint = disk.Read( SuperuserRecordFile.Path );
		table.Put( A, "after\n!\nchange" );
		table.Remove( B );
		if ( table.Save() is not null || disk.Read( SuperuserRecordFile.Path ) != checkpoint ) failures.Add( "small commit rewrote the table" );
		var good = disk.Read( SuperuserTableLog.Path );
		table.Put( B, "re-added" );
		table.Put( A, "later" );
		if ( table.Save() is not null ) failures.Add( "second append failed" );
		var all = disk.Read( SuperuserTableLog.Path );
		disk.Write( SuperuserTableLog.Path, all.Substring( 0, all.Length - 1 ) );
		var torn = new SuperuserRecordFile( disk );
		if ( torn.Get( A ) != "after\n!\nchange" || torn.Contains( B ) || torn.Warning is null ) failures.Add( "torn tail was not atomic" );
		disk.Write( SuperuserRecordFile.Path, checkpoint );
		disk.Write( SuperuserTableLog.Path, all );
		var before = new SuperuserRecordFile( disk );
		if ( before.Get( A ) != "later" || before.Get( B ) != "re-added" ) failures.Add( "pre-compaction replay" );
		var compacted = disk.Read( SuperuserRecordFile.Path );
		if ( compacted == checkpoint || disk.Read( SuperuserTableLog.Path ) is not null ) failures.Add( "log not retired on restart" );
		disk.Write( SuperuserTableLog.Path, all );
		var after = new SuperuserRecordFile( disk );
		if ( after.Get( B ) != "re-added" || after.Get( A ) != "later" || after.Count != 2 ) failures.Add( "post-compaction replay" );
		disk.Write( SuperuserRecordFile.Backup, checkpoint );
		disk.Write( SuperuserRecordFile.Path, "SUTR1\npath\n" );
		disk.Write( SuperuserTableLog.Path, good );
		var recovered = new SuperuserRecordFile( disk );
		if ( recovered.Get( A ) != "after\n!\nchange" || recovered.Contains( B ) ) failures.Add( "backup plus redo" );
	}

	static void WrongBase( List<string> failures )
	{
		var disk = new SuperuserTableIO();
		var table = Seed( disk );
		table.Put( A, "logged" );
		table.Save();
		var log = disk.Read( SuperuserTableLog.Path );
		var unrelated = SuperuserDatabase.Write( new List<string> { A, B }, new List<string> { "foreign", "keep" } );
		disk.Write( SuperuserRecordFile.Path, unrelated );
		disk.Write( SuperuserRecordFile.Backup, unrelated );
		var saved = SuperuserTableLog.Path + "." + disk.Stamp( SuperuserTableLog.Path ) + ".orphan";
		try
		{
			var restored = new SuperuserRecordFile( disk );
			if ( restored.Get( A ) != "foreign" || restored.Warning is null || !restored.Warning.Contains( saved ) ) failures.Add( "foreign log overrode an unrelated checkpoint or was not reported" );
		}
		catch ( Exception e ) { failures.Add( "foreign log prevented startup: " + e.Message ); }
		if ( disk.Read( SuperuserRecordFile.Path ) != unrelated || disk.Read( saved ) != log || disk.Read( SuperuserTableLog.Path ) is not null ) failures.Add( "mismatch did not preserve the unrelated log separately" );
	}

	static void Unsealed( List<string> failures )
	{
		var disk = new SBInterruptedDisk();
		var table = Seed( disk );
		table.Put( A, "second" );
		table.Save();
		disk.NoTables = true;
		if ( table.Compact() is null ) failures.Add( "reported a failed checkpoint as completed" );
		table.Put( A, "third" );
		if ( table.Save() is not null || new SuperuserRecordFile( disk ).Get( A ) != "third" ) failures.Add( "failed checkpoint blocked a small append" );
		disk.NoTables = false;
		if ( table.Compact() is not null || new SuperuserRecordFile( disk ).Get( A ) != "third" ) failures.Add( "checkpoint retry lost newest append" );
	}

	static void FirstCheckpoint( List<string> failures )
	{
		var disk = new SuperuserTableIO();
		var text = SuperuserDatabase.Write( new List<string> { A }, new List<string> { "first" } );
		disk.Write( SuperuserRecordFile.Temporary, text );
		disk.Write( SuperuserRecordFile.Path, text.Substring( 0, 11 ) );
		try
		{
			var recovered = new SuperuserRecordFile( disk );
			if ( recovered.Get( A ) != "first" || disk.Read( SuperuserRecordFile.Backup ) != text ) failures.Add( "first checkpoint lost its verified temporary" );
		}
		catch ( Exception e ) { failures.Add( "torn first checkpoint prevented startup: " + e.Message ); }
		var previous = new SuperuserTableIO();
		previous.Write( SuperuserRecordFile.Temporary, text );
		previous.Write( SuperuserRecordFile.Backup, text.Substring( 0, 11 ) );
		try
		{
			var restored = new SuperuserRecordFile( previous );
			if ( restored.Get( A ) != "first" ) failures.Add( "torn first backup lost the verified temporary" );
		}
		catch ( Exception e ) { failures.Add( "torn first backup prevented startup: " + e.Message ); }
	}

	static void Mirror( List<string> failures )
	{
		var disk = new SBInterruptedDisk();
		var table = Seed( disk );
		if ( disk.Read( SuperuserRecordFile.Backup ) != disk.Read( SuperuserRecordFile.Path ) ) failures.Add( "initial backup mismatch" );
		disk.MirrorFirst = true;
		table.Put( A, "after" );
		if ( table.Compact() is not null || disk.Problem is not null || disk.Read( SuperuserRecordFile.Backup ) != disk.Read( SuperuserRecordFile.Path ) ) failures.Add( "no verified backup before replacing the primary" );
		disk.Write( SuperuserRecordFile.Path, "broken" );
		if ( new SuperuserRecordFile( disk ).Get( A ) != "after" ) failures.Add( "post-checkpoint backup did not contain last change" );
	}

	static void Competing( List<string> failures )
	{
		var disk = new SuperuserTableIO();
		var one = Seed( disk );
		var two = new SuperuserRecordFile( disk );
		two.Open();
		one.Put( A, "concurrent" );
		one.Compact();
		two.Put( B, "local" );
		if ( two.Save() is null || new SuperuserRecordFile( disk ).Get( A ) != "concurrent" ) failures.Add( "overwrote another writer's checkpoint" );
	}

	static void Unavailable( List<string> failures )
	{
		var disk = new SBInterruptedDisk();
		Seed( disk );
		var primary = disk.Read( SuperuserRecordFile.Path );
		disk.Write( SuperuserRecordFile.Backup, primary.Replace( "first", "older" ) );
		disk.Unreadable = true;
		try { new SuperuserRecordFile( disk ).Open(); failures.Add( "accepted an unreadable primary" ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "read" ) ) failures.Add( e.Message ); }
		disk.Unreadable = false;
		if ( disk.Read( SuperuserRecordFile.Path ) != primary ) failures.Add( "replaced an unreadable primary with stale data" );
		disk.Write( SuperuserRecordFile.Path, "damaged record" );
		if ( new SuperuserRecordFile( disk ).Get( A ) != "older" || disk.Read( "superuser/store.db.damaged" ) != "damaged record" ) failures.Add( "damaged primary wasn't kept aside" );
	}

	static void Reordered( List<string> failures )
	{
		var disk = new SuperuserTableIO();
		var table = Seed( disk );
		table.Put( A, "old" );
		table.Save();
		var first = disk.Read( SuperuserTableLog.Path );
		table.Put( A, "new" );
		table.Save();
		var second = disk.Read( SuperuserTableLog.Path ).Substring( first.Length );
		var changed = second + first;
		disk.Write( SuperuserTableLog.Path, changed );
		table.Put( B, "local" );
		if ( table.Save() is null ) failures.Add( "accepted another writer's same-length log" );
		try { new SuperuserRecordFile( disk ).Open(); failures.Add( "reordered log restored a superseded record" ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "order" ) ) failures.Add( e.Message ); }
		if ( disk.Read( SuperuserTableLog.Path ) != changed ) failures.Add( "modified a reordered log" );
	}

	static void PaddedTail( List<string> failures )
	{
		var disk = new SuperuserTableIO();
		var table = Seed( disk );
		table.Put( A, "committed" );
		table.Save();
		table.Remove( B );
		table.Save();
		var log = disk.Read( SuperuserTableLog.Path );
		disk.Write( SuperuserTableLog.Path, log.Substring( 0, log.Length - 7 ) + new string( '\0', 7 ) );
		try
		{
			var partial = new SuperuserRecordFile( disk );
			if ( partial.Get( A ) != "committed" || partial.Get( B ) != "second" || partial.Warning is null ) failures.Add( "zero-filled final entry wasn't atomic" );
		}
		catch ( Exception e ) { failures.Add( "zero-filled final entry blocked recovery: " + e.Message ); }
	}

	static void ReadOnly( List<string> failures )
	{
		var disk = new SBInterruptedDisk();
		var table = Seed( disk );
		table.Put( A, "committed" );
		table.Save();
		var log = disk.Read( SuperuserTableLog.Path ) + "SUL1 ";
		disk.Write( SuperuserTableLog.Path, log );
		disk.ReadOnly = true;
		try
		{
			var restored = new SuperuserRecordFile( disk );
			if ( restored.Get( A ) != "committed" || restored.Warning is null ) failures.Add( "read-only startup hid committed data or checkpoint warning" );
			restored.Put( A, "updated" );
			if ( restored.Save() is null || disk.Read( SuperuserTableLog.Path ) != log ) failures.Add( "reported a read-only save as successful or damaged the log" );
			disk.ReadOnly = false;
			if ( restored.Save() is not null || new SuperuserRecordFile( disk ).Get( A ) != "updated" ) failures.Add( "recovery retry lost new edits after the disk became writable" );
		}
		catch ( Exception e ) { failures.Add( "read-only disk prevented reading committed data: " + e.Message ); }
	}

	static void Upgrade( List<string> failures )
	{
		var disk = new SuperuserTableIO();
		Seed( disk );
		var current = disk.Read( SuperuserRecordFile.Path );
		var previous = SuperuserDatabase.Write( new List<string> { B }, new List<string> { "earlier" } );
		disk.Write( SuperuserRecordFile.Backup, previous );
		var upgraded = new SuperuserRecordFile( disk );
		upgraded.Open();
		if ( disk.Read( SuperuserRecordFile.Backup ) != previous || disk.Read( SuperuserRecordFile.Path ) != current ) failures.Add( "opening wrote to an existing SUTR1 database" );
		upgraded.Put( B, "new" );
		if ( upgraded.Save() is not null ) failures.Add( "first upgraded append" );
		disk.Write( SuperuserRecordFile.Path, "broken" );
		var fallback = new SuperuserRecordFile( disk );
		if ( fallback.Get( A ) != "first" || fallback.Get( B ) != "new" ) failures.Add( "upgrade lost an untouched row after primary damage" );
		fallback.Put( A, new string( 'a', SuperuserTableLog.Threshold ) );
		if ( fallback.Save() is not null || disk.Read( SuperuserTableLog.Path ) is not null
			|| new SuperuserRecordFile( disk ).Get( A ).Length != SuperuserTableLog.Threshold ) failures.Add( "size threshold didn't checkpoint" );
	}

	static void Retry( List<string> failures )
	{
		var disk = new SBInterruptedDisk();
		var table = Seed( disk );
		table.Put( A, "interrupted" );
		disk.Cut = true;
		if ( table.Save() is null ) failures.Add( "partial append reported success" );
		table.Put( A, "newest" );
		table.Remove( B );
		if ( table.Save() is not null ) failures.Add( "retry of interrupted append failed" );
		var read = new SuperuserRecordFile( disk );
		if ( read.Get( A ) != "newest" || read.Contains( B ) ) failures.Add( "retry lost changes made after the interruption" );
	}

	static void Damage( List<string> failures )
	{
		var disk = new SuperuserTableIO();
		var table = Seed( disk );
		table.Put( B, "body" );
		table.Save();
		var bad = disk.Read( SuperuserTableLog.Path ).Replace( "\nbody\n!", "\nbodz\n!" );
		disk.Write( SuperuserTableLog.Path, bad );
		try { new SuperuserRecordFile( disk ).Open(); failures.Add( "bad checksum accepted" ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "checksum" ) ) failures.Add( e.Message ); }
		if ( disk.Read( SuperuserTableLog.Path ) != bad ) failures.Add( "damaged evidence lost" );
		disk.Delete( SuperuserTableLog.Path );
		disk.Write( SuperuserRecordFile.Path, "broken" );
		disk.Write( SuperuserRecordFile.Backup, "broken too" );
		try { new SuperuserRecordFile( disk ).Open(); failures.Add( "both damaged copies opened as empty" ); }
		catch ( Exception e ) { if ( !e.Message.Contains( "damaged" ) ) failures.Add( e.Message ); }
		disk.Write( SuperuserRecordFile.Path, "SUDB1\n1\n3\nold\n4\nkept\n" );
		var legacy = new SuperuserRecordFile( disk );
		if ( legacy.Get( "old" ) != "kept" || !legacy.Legacy || !disk.Read( SuperuserRecordFile.Path ).StartsWith( "SUTR1\n" ) ) failures.Add( "legacy import" );
	}

	static void Order( List<string> failures )
	{
		var disk = new SuperuserTableIO();
		var table = Seed( disk );
		table.Remote = new SuperuserRemotePending();
		table.Put( A, "changed" );
		table.Put( Manifest, "index" );
		table.Remove( B );
		if ( table.Save() is not null ) failures.Add( "remote commit" );
		var log = disk.Read( SuperuserTableLog.Path );
		if ( log.IndexOf( "+" + A ) >= log.IndexOf( "+" + Manifest ) || log.IndexOf( "+" + Manifest ) >= log.IndexOf( "-" + B ) ) failures.Add( "commit order" );
		var pending = SuperuserRemotePending.Read( disk.Read( SuperuserRemotePaths.Pending ) );
		if ( pending.Count != 3 || pending.At( 0 ) != A || pending.At( 1 ) != Manifest || pending.At( 2 ) != B ) failures.Add( "remote marks" );
		if ( table.Export( "export" ) is not null || !disk.Read( "export" ).Contains( "changed" ) || disk.Read( "export" ).Contains( B ) ) failures.Add( "export missed log" );
		table.Put( B, "again" );
		table.Put( B + "/sub/child", "nested" );
		table.Put( "superuser/records/modules/test2/a.json", "neighbor" );
		if ( table.Names( "superuser/records/modules/test" ).Count != 2 || table.Folders( "superuser/records/modules/test" )[0] != "b.json" ) failures.Add( "direct folder listing" );
		table.RemovePrefix( "superuser/records/modules/test/" );
		if ( table.Contains( A ) || table.Contains( B ) || table.Count != 2 || !table.Contains( Manifest ) ) failures.Add( "prefix deleted sibling or retained descendant" );
		if ( table.Compact() is not null || new SuperuserRecordFile( disk ).Get( Manifest ) != "index" ) failures.Add( "clean shutdown" );
	}

	static void Writers( List<string> failures )
	{
		var disk = new SuperuserTableIO();
		var table = Seed( disk );
		var other = new SuperuserRecordFile( disk );
		other.Put( Manifest, "elsewhere" );
		other.Compact();
		table.Remove( A );
		table.Put( B, "here" );
		if ( table.Save() is not null ) failures.Add( "merge foreign addition" );
		var read = new SuperuserRecordFile( disk );
		if ( read.Get( Manifest ) != "elsewhere" || read.Get( B ) != "here" || read.Contains( A ) ) failures.Add( "foreign addition lost or delete revived" );
		var writer = new SuperuserRecordFile( disk );
		writer.Put( B, "concurrent" );
		writer.Save();
		read.Put( A, "later" );
		if ( read.Save() is null || new SuperuserRecordFile( disk ).Get( B ) != "concurrent" ) failures.Add( "concurrent log overwritten" );
	}
}
