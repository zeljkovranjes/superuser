public static class SBStorageStartTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		Retry( failures, 2 );
		Retry( failures, 10 );
		Retry( failures, -1 );
		Retry( failures, 150 );
		return failures;
	}

	static void Retry( List<string> failures, int recovery )
	{
		var disk = new SBInterruptedDisk();
		var persisted = SuperuserDatabase.Write( new List<string> { "bans" }, new List<string> { "current" } );
		disk.Write( SuperuserRecordFile.Path, persisted );
		disk.Write( SuperuserRecordFile.Backup, persisted.Replace( "current", "expired" ) );
		var attempts = 0;
		var errors = 0;
		var ready = new SuperuserMemoryStore();
		Func<SuperuserStore> open = () =>
		{
			attempts++;
			var table = new SuperuserRecordFile( disk );
			if ( table.Get( "bans" ) != "current" ) failures.Add( "loaded a stale ban list" );
			return ready;
		};
		var start = new SuperuserStorageStart();
		for ( var t = 0; t <= 180; t++ )
		{
			disk.Unreadable = recovery < 0 || t < recovery;
			var due = t <= 30 ? t % 2 == 0 : (t - 30) % 60 == 0;
			if ( start.Due( 100 + t ) != due ) { failures.Add( "wrong retry cadence at " + t ); break; }
			if ( due )
			{
				var store = start.Open( 100 + t, open );
				if ( t == recovery )
				{
					if ( store != ready ) failures.Add( "did not recover at " + t );
					break;
				}
				if ( store is not null ) failures.Add( "started without readable bans" );
				if ( start.Error is not null )
				{
					errors++;
					if ( t != 30 || !start.Error.Contains( "store.db" ) ) failures.Add( "unclear or repeated startup failure" );
				}
			}
			if ( start.Refusal( true ) is not null || start.Refusal( false ) != (t < 30 ? "The server is still starting. Try again in a moment." : null) )
			{ failures.Add( "incorrect join gate at " + t ); break; }
		}
		disk.Unreadable = false;
		if ( disk.Read( SuperuserRecordFile.Path ) != persisted ) failures.Add( "replaced an inaccessible primary" );
		if ( attempts != (recovery == 2 ? 2 : recovery == 10 ? 6 : 18) || errors != (recovery == 2 || recovery == 10 ? 0 : 1) ) failures.Add( "incorrect retry or error count" );
	}
}
