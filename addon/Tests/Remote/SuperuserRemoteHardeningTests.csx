/// <summary>
/// Remote storage under the cases a security review found: early saves budgeted, an interrupted full upload resumed
/// (also an empty one), cut-short cfg and change-list files, failures surfaced and retried, a service's change number
/// far ahead or stuck, a last piece answered "stored", restore limits, a waiting restore, records the protocol can't
/// carry, an overflowing change list, and the load check of a restored table.
/// </summary>
public static class SuperuserRemoteHardeningTests
{
	public const int Budget = 400000000;
	const string Key = "superuser-test-access-key-000000000001";
	const string Id = "00112233445566778899aabbccddeeff";

	public static List<string> Run()
	{
		var failures = new List<string>();
		foreach ( var name in "budget,resumed,empty,retried,copies,failed,seq,stored,pull,restore,stopped,carried,overflow,load,access".Split( ',' ) )
		{
			// One case at a time: an exception fails it by name and the rest still run
			try { Case( failures, name ); }
			catch ( Exception e ) { failures.Add( name + ": " + e.Message ); }
		}
		return failures;
	}

	static void Case( List<string> failures, string name )
	{
		switch ( name )
		{
			case "budget": SaveBudget( failures ); return;
			case "resumed": ResumedUpload( failures ); return;
			case "empty": EmptyUpload( failures ); return;
			case "retried": RetriedUpload( failures ); return;
			case "copies": Copies( failures ); return;
			case "failed": FailedInUse( failures ); return;
			case "seq": StuckSeq( failures ); return;
			case "stored": LastPieceStored( failures ); return;
			case "pull": PullLimits( failures ); return;
			case "restore": RestoreRules( failures ); return;
			case "stopped": StoppedRestore( failures ); return;
			case "carried": Carried( failures ); return;
			case "overflow": Overflow( failures ); return;
			case "load": LoadCheck( failures ); return;
			case "access": Access( failures ); return;
		}
	}

	// Remote storage is the owners' and the console's only: a direct grant or a rank at immunity 99 listing the key is not enough
	static void Access( List<string> failures )
	{
		var owner = "76561199000000001";
		var granted = "76561199000000002";
		var senior = "76561199000000003";
		var ranks = SuperuserDefaultRanks.Create();
		ranks.AddGroup( new SuperuserGroup( "senior", 99 ).Allow( SuperuserPermissions.StorageRemote ).Allow( SuperuserPermissions.StorageManage ) );
		var direct = new SuperuserRankUser( granted );
		direct.Permissions.Set( SuperuserPermissions.StorageRemote, SuperuserPermissionEffect.Allow );
		ranks.AddUser( direct );
		ranks.AddUser( new SuperuserRankUser( senior ).Join( "senior" ) );
		var owners = new SuperuserOwners();
		owners.Add( owner );
		var resolver = new SuperuserRankResolver( ranks, owners, SuperuserPermissions.All(), false );
		foreach ( var action in "remote,test,connect,upload,restore,disconnect,retry,status,flush,backup,convert".Split( ',' ) )
		{
			if ( SuperuserRemoteAccess.Refusal( resolver, owner, action ) is not null || SuperuserRemoteAccess.Refusal( resolver, SuperuserRankResolver.Console, action ) is not null )
				failures.Add( "an owner or the console was refused: " + action );
			if ( SuperuserRemoteAccess.Refusal( resolver, granted, action ) is null || SuperuserRemoteAccess.Refusal( resolver, senior, action ) is null )
				failures.Add( "a player holding the key, or a rank at 99 listing it, was let in: " + action );
		}
		var explained = resolver.Explain( senior, SuperuserPermissions.StorageRemote );
		if ( explained.IsAllowed || explained.Reason != "Only owners manage remote storage." || resolver.Explain( granted, SuperuserPermissions.StorageRemote ).Reason != "Only owners manage remote storage." )
			failures.Add( "explain gives the owner-only sentence: " + explained.Reason );
		if ( !SuperuserPermissions.All().Contains( SuperuserPermissions.StorageRemote ) || !SuperuserPermissions.Staff().Contains( SuperuserPermissions.StorageRemote ) )
			failures.Add( "the key is listed" );
	}

	static void Pump( SuperuserRemoteSync sync, SuperuserRemoteFakeService service, SuperuserRemoteFakeTable table, double[] clock, int frames )
	{
		for ( var frame = 0; frame < frames; frame++ )
		{
			clock[0] += 1.0;
			sync.Tick( table, clock[0], Ms( clock ) );
			table.Marking = sync.Tracking ? sync.Pending : null;
			for ( var i = 0; i < 64; i++ )
			{
				var request = sync.TakeOutgoing();
				if ( request is null ) break;
				request.Answer = service.Answer( request );
				sync.Heard( request, table, clock[0], Ms( clock ) );
			}
			table.Marking = sync.Tracking ? sync.Pending : null;
			for ( var i = 0; i < 64 && sync.TakeNotice() is not null; i++ ) { }
		}
	}

	static long Ms( double[] clock ) => 1797500000000L + (long)(clock[0] * 1000.0);

	static SuperuserRemoteFakeTable Table( int records )
	{
		var table = new SuperuserRemoteFakeTable();
		for ( var i = 0; i < records; i++ ) table.Put( "superuser/records/r" + i + ".a.json", "{\"i\":" + i + "}" );
		table.Put( "superuser/index_players.json.bak", "not mirrored" );
		return table;
	}

	static bool Same( SuperuserRemoteFakeService service, SuperuserRemoteFakeTable table )
	{
		var mirrored = 0;
		for ( var i = 0; i < table.Keys.Count; i++ )
		{
			if ( !SuperuserRemotePaths.IsMirrored( table.Keys[i] ) ) continue;
			mirrored++;
			if ( !service.Records.ContainsKey( table.Keys[i] ) || service.Records[table.Keys[i]] != table.Values[i] ) return false;
		}
		return mirrored == service.Records.Count;
	}

	// A synced server: connected to an empty service and uploaded
	static SuperuserRemoteSync Synced( SuperuserMemoryStore store, SuperuserRemoteFakeService service, SuperuserRemoteFakeTable table, double[] clock )
	{
		var sync = new SuperuserRemoteSync( store, new SuperuserRemoteText() );
		sync.Connect( "https://store.example.com", Key, Id, Ms( clock ) );
		Pump( sync, service, table, clock, 10 );
		return sync;
	}

	static SuperuserRemoteSync Restarted( SuperuserMemoryStore store )
	{
		var sync = new SuperuserRemoteSync( store, new SuperuserRemoteText() );
		sync.Load( SuperuserRemoteCopies.Read( store, SuperuserRemotePaths.Config ), SuperuserRemoteCopies.Read( store, SuperuserRemotePaths.Pending ) );
		return sync;
	}

	// A restore that stops after this server became the writer, on a server already in use: no longer in use, on disk
	// too, so neither a retry nor a restart sends its waiting changes over the copy the owner wanted
	static void StoppedRestore( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var service = new SuperuserRemoteFakeService();
		var table = Table( 6 );
		var clock = new double[] { 0.0 };
		var sync = Synced( store, service, table, clock );
		if ( sync.State != "synced" || !sync.Config.On ) failures.Add( "in use before the restore: " + sync.State );
		service.PageBytes = 10;
		service.ChangeAfterPulls = 1;
		if ( sync.Restore( Ms( clock ) ) is not null ) failures.Add( "restore refused" );
		Pump( sync, service, table, clock, 20 );
		if ( sync.State != "failed" || sync.Config.On ) failures.Add( "a stopped restore leaves the server not in use: " + sync.State );
		var applied = service.Applied;
		table.Put( "superuser/records/r0.a.json", "{\"changed\":true}" );
		sync.Pending.Mark( "superuser/records/r0.a.json" );
		sync.SavePending();
		var again = Restarted( store );
		if ( again.Config is null || again.Config.On ) failures.Add( "the stopped restore is remembered across a restart" );
		Pump( again, service, table, clock, 10 );
		if ( again.State != "choose" || service.Applied != applied ) failures.Add( $"after a restart nothing is sent, the owner chooses: {again.State} {service.Applied - applied} batches" );
	}

	// M1: 1 s after the action, spaced by the last checkpoint's length, none past half a second, at most 20 in 10 minutes
	static void SaveBudget( List<string> failures )
	{
		var budget = new SuperuserRemoteSaveBudget();
		budget.Checkpointed( 100.0, 0.25 );
		if ( !budget.Ask( 101.0 ) || budget.Due != 105.0 || budget.IsDue( 104.9 ) || !budget.IsDue( 105.0 ) ) failures.Add( "spaced by 20 times the last checkpoint" );
		budget.Ask( 101.5 );
		if ( budget.Due != 105.0 ) failures.Add( "actions in the same second share one checkpoint" );
		budget.Checkpointed( 105.0, 0.6 );
		if ( budget.Ask( 200.0 ) ) failures.Add( "an early checkpoint after one that took over half a second" );
		budget = new SuperuserRemoteSaveBudget();
		budget.Checkpointed( 300.0, 0.01 );
		var granted = 0;
		for ( var i = 0; i < 40; i++ )
		{
			var now = 400.0 + i * 5.0;
			if ( budget.Ask( now ) ) granted++;
			budget.Checkpointed( now + 1.0, 0.01 );
		}
		if ( granted != 20 ) failures.Add( "at most 20 early checkpoints in 10 minutes: " + granted );
		if ( !budget.Ask( 400.0 + 601.0 ) ) failures.Add( "early checkpoints come back after 10 minutes" );
	}

	// M2: a re-upload that stopped (the service says not complete, this server writes) goes on as a full upload at the next start
	static void ResumedUpload( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var service = new SuperuserRemoteFakeService();
		var table = Table( 30 );
		var clock = new double[] { 0.0 };
		Synced( store, service, table, clock );
		service.Complete = false;
		service.Records.Remove( "superuser/records/r3.a.json" );
		var sync = Restarted( store );
		Pump( sync, service, table, clock, 2 );
		if ( sync.State != "uploading" ) failures.Add( "an incomplete database of ours resumes the upload at start: " + sync.State );
		Pump( sync, service, table, clock, 10 );
		if ( sync.State != "synced" || !service.Complete || !Same( service, table ) ) failures.Add( $"the resumed upload finished complete: {sync.State} {service.Complete}" );
	}

	// M2: a full upload with nothing to send still sends one empty batch marked complete
	static void EmptyUpload( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var service = new SuperuserRemoteFakeService();
		var clock = new double[] { 0.0 };
		var sync = Synced( store, service, Table( 0 ), clock );
		if ( sync.State != "synced" || !service.Complete || service.Applied != 1 || !sync.Config.On ) failures.Add( $"an empty upload: {sync.State} complete {service.Complete} batches {service.Applied}" );
	}

	// M2: storage retry after an upload that failed goes on with it
	static void RetriedUpload( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var service = new SuperuserRemoteFakeService();
		var table = Table( 300 );
		var clock = new double[] { 0.0 };
		var sync = new SuperuserRemoteSync( store, new SuperuserRemoteText() );
		sync.Connect( "https://store.example.com", Key, Id, Ms( clock ) );
		Pump( sync, service, table, clock, 4 );
		if ( service.Records.Count == 0 || service.Complete ) failures.Add( "the first batch of the upload went" );
		service.Offline = true;
		Pump( sync, service, table, clock, 400 );
		if ( sync.State != "failed" || sync.Config.On ) failures.Add( "an upload the service stopped answering fails: " + sync.State );
		service.Offline = false;
		service.Complete = false;
		if ( sync.Retry() is not null ) failures.Add( "retry refused" );
		Pump( sync, service, table, clock, 12 );
		if ( sync.State != "synced" || !service.Complete || !Same( service, table ) ) failures.Add( $"a retried upload finished: {sync.State} {sync.Error}" );
	}

	// M4: both copies written; a cut-short file falls back to its .bak; no readable cfg says so; a lost change list differs
	static void Copies( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var service = new SuperuserRemoteFakeService();
		var table = Table( 5 );
		var clock = new double[] { 0.0 };
		Synced( store, service, table, clock );
		var config = store.Read( SuperuserRemotePaths.Config );
		if ( store.Read( SuperuserRemotePaths.Config + ".bak" ) != config ) failures.Add( "remote.cfg has its copy" );
		store.Write( SuperuserRemotePaths.Config, config.Substring( 0, config.Length / 2 ) );
		var sync = Restarted( store );
		Pump( sync, service, table, clock, 2 );
		if ( sync.Config is null || sync.State != "synced" ) failures.Add( "a cut-short cfg falls back to its copy: " + sync.State );
		store.Write( SuperuserRemotePaths.Config + ".bak", "{" );
		store.Write( SuperuserRemotePaths.Config, "" );
		var broken = Restarted( store );
		if ( broken.Config is not null || broken.Problem( clock[0], 0 ) != "Remote storage's settings on this server can't be read. Connect again in Storage." )
			failures.Add( "a cfg with no readable copy says so" );
		SuperuserRemoteCopies.Write( store, SuperuserRemotePaths.Config, config );
		store.Write( SuperuserRemotePaths.Pending, "SURP1\n3\nsuperuser/a.json\n" );
		store.Write( SuperuserRemotePaths.Pending + ".bak", "SURP" );
		var lost = Restarted( store );
		Pump( lost, service, table, clock, 2 );
		if ( lost.State != "pending" || lost.Problem( clock[0], 0 ) == "" ) failures.Add( "an unreadable change list starts empty and differs: " + lost.State );
		lost.Disconnect();
		if ( store.Read( SuperuserRemotePaths.Config + ".bak" ) is not null || store.Read( SuperuserRemotePaths.Pending + ".bak" ) is not null ) failures.Add( "disconnect removes the copies" );
	}

	// L1, L3: a refusal while in use fails, shows in Problem and is tried again after 5 minutes; a change number far
	// ahead of this server's clock is refused
	static void FailedInUse( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var service = new SuperuserRemoteFakeService();
		var table = Table( 5 );
		var clock = new double[] { 0.0 };
		var sync = Synced( store, service, table, clock );
		service.Seq = Ms( clock ) + 3600000L;
		table.Put( "superuser/records/r1.a.json", "{\"changed\":1}" );
		Pump( sync, service, table, clock, 3 );
		if ( sync.State != "failed" || sync.Code != "clock" || sync.Config.Seq >= service.Seq ) failures.Add( "a change number an hour ahead is refused: " + sync.State + " " + sync.Code );
		if ( sync.Problem( clock[0], 0 ) != sync.Error ) failures.Add( "a failure while in use shows as a problem" );
		service.Seq = Ms( clock ) - 1000L;
		Pump( sync, service, table, clock, 280 );
		if ( sync.State != "failed" ) failures.Add( "retried before 5 minutes" );
		Pump( sync, service, table, clock, 30 );
		if ( sync.State != "synced" || !Same( service, table ) ) failures.Add( "a failure while in use is retried after 5 minutes: " + sync.State );
	}

	// L3: a service that keeps refusing with seq is asked again on the backoff, not in a loop
	static void StuckSeq( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var service = new SuperuserRemoteFakeService();
		var table = Table( 3 );
		var clock = new double[] { 0.0 };
		var sync = Synced( store, service, table, clock );
		service.AlwaysSeq = true;
		table.Put( "superuser/records/r0.a.json", "{\"again\":1}" );
		var before = service.Ops.Count;
		Pump( sync, service, table, clock, 4 );
		var pushes = 0;
		for ( var i = before; i < service.Ops.Count; i++ ) if ( service.Ops[i] == "records/push" ) pushes++;
		if ( pushes > 2 ) failures.Add( "a stuck seq is asked again at once: " + pushes );
		service.AlwaysSeq = false;
		Pump( sync, service, table, clock, 20 );
		if ( !Same( service, table ) ) failures.Add( "the change went once the service moved on" );
	}

	// L2: a last piece answered "stored" is no answer: sent again after the backoff
	static void LastPieceStored( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var service = new SuperuserRemoteFakeService();
		var table = Table( 3 );
		var clock = new double[] { 0.0 };
		var sync = Synced( store, service, table, clock );
		service.NotDoneLast = 1;
		table.Put( "superuser/records/r2.a.json", "{\"stored\":1}" );
		Pump( sync, service, table, clock, 12 );
		if ( !Same( service, table ) || sync.Pending.Count != 0 ) failures.Add( "a last piece answered stored went again" );
		if ( SuperuserRemoteReply.Read( "{\"ok\":true,\"ok\":false,\"done\":true,\"seq\":1}", "push" ).Readable ) failures.Add( "an answer with a repeated name was read" );
	}

	// L4: a page must say complete and carry the claim's seq; bodies within the claim's bytes; a page that isn't the last
	// must add a record; at most 2,000 records a page
	static void PullLimits( List<string> failures )
	{
		var text = new SuperuserRemoteText();
		var pull = new SuperuserRemotePull( 7, 100 );
		if ( pull.Limit != 100 + 25 + 1048576 ) failures.Add( "the restore limit is the claim's bytes and a quarter, plus 1 MB" );
		if ( new SuperuserRemotePull( 7, 1000000000L ).Limit != SuperuserRemotePull.MostBytes ) failures.Add( "the restore limit is at most 128 MB" );
		if ( pull.Take( Page( true, 8, "superuser/a.json", "{}", "" ) ) is null ) failures.Add( "a page from another seq was taken" );
		if ( pull.Take( Page( false, 7, "superuser/a.json", "{}", "" ) ) is null ) failures.Add( "an incomplete page was taken" );
		if ( pull.Take( Page( true, 7, "superuser/logs/2026-12-01.ndjson", "x", "YQ" ) ) is not null || pull.Step( text, 250 ) != "" || pull.Next( text ) is not null )
			failures.Add( "a page that isn't the last and adds nothing stops the restore" );
		var large = new SuperuserRemotePull( 7, 10000000 );
		large.Take( Page( true, 7, "superuser/a.json", new string( '\u00E9', 600000 ), "" ) );
		if ( large.Step( text, 250 ) != "" || large.Keys.Count != 0 || large.Skipped != 1 ) failures.Add( "a body over 1,000,000 bytes was taken" );
		var small = new SuperuserRemotePull( 7, 0 );
		small.Take( Page( true, 7, "superuser/a.json", new string( 'x', 900000 ), "YQ" ) );
		if ( small.Step( text, 250 ) != "" || small.Next( text ) != "YQ" ) failures.Add( "a page within the limit" );
		small.Take( Page( true, 7, "superuser/b.json", new string( 'x', 200000 ), "" ) );
		var over = small.Step( text, 250 );
		if ( over is null || over == "" ) failures.Add( "a restore larger than the claim's bytes and 1 MB was taken" );
		var json = new StringBuilder( "{\"ok\":true,\"complete\":true,\"seq\":7,\"next\":\"\",\"records\":[" );
		for ( var i = 0; i < 2001; i++ ) json.Append( i == 0 ? "" : "," ).Append( "[\"superuser/r" + i + ".json\",\"{}\"]" );
		if ( SuperuserRemoteReply.Read( json.Append( "]}" ).ToString(), "pull" ).Readable ) failures.Add( "a page of 2,001 records was read" );
	}

	// A pull answer as a service writes it (UTF-8 kept as it is, so a large body stays under the answer limit)
	static SuperuserRemoteReply Page( bool complete, long seq, string path, string body, string next )
	{
		var text = new SuperuserRemoteText();
		var json = "{\"ok\":true,\"complete\":" + (complete ? "true" : "false") + ",\"seq\":" + seq + ",\"records\":[[" + text.Quote( path ) + ","
			+ text.Quote( body ) + "]],\"next\":" + text.Quote( next ) + "}";
		return SuperuserRemoteReply.Read( json, "pull" );
	}

	// L6, L9, L11: no restore from an incomplete copy; changes stay tracked while a restore is read; no connect while a
	// restore waits
	static void RestoreRules( List<string> failures )
	{
		var store = new SuperuserMemoryStore();
		var service = new SuperuserRemoteFakeService();
		var table = Table( 5 );
		var clock = new double[] { 0.0 };
		var mine = Synced( store, service, table, clock );
		service.Complete = false;
		var other = new SuperuserRemoteSync( new SuperuserMemoryStore(), new SuperuserRemoteText() );
		other.Connect( "https://store.example.com", Key, "ffeeddccbbaa99887766554433221100", Ms( clock ) );
		Pump( other, service, new SuperuserRemoteFakeTable(), clock, 2 );
		if ( other.State != "choose" || other.Restore( Ms( clock ) ) is null || service.Writer != Id ) failures.Add( "a restore from an incomplete copy was started: " + other.State );
		service.Complete = true;
		if ( mine.Restore( Ms( clock ) ) is not null || !mine.Tracking ) failures.Add( "changes are tracked while a restore is read" );
		Pump( mine, service, table, clock, 6 );
		if ( mine.State != "restart" ) failures.Add( "restore staged: " + mine.State );
		if ( mine.Connect( "https://other.example.com", Key, Id, Ms( clock ) ) != "A restore is waiting for a restart. Disconnect to drop it." ) failures.Add( "connect while a restore waits" );
		mine.Disconnect();
		if ( store.Read( SuperuserRemotePaths.Restore ) is not null ) failures.Add( "disconnect drops the waiting restore" );
	}

	// L7: records the protocol can't carry are counted, shown, and kept when a restore is applied
	static void Carried( List<string> failures )
	{
		var table = Table( 2 );
		table.Put( "superuser/records/nul.a.json", "{\"a\":\"x\u0000\"}" );
		var totals = table.Mirrored();
		if ( totals[0] != 2 || totals[2] != 1 ) failures.Add( "a record holding U+0000 is counted as skipped" );
		var keys = new List<string>( table.Keys );
		var values = new List<string>( table.Values );
		SuperuserRemoteMerge.Apply( keys, values, new List<string> { "superuser/records/r0.a.json" }, new List<string> { "{\"remote\":1}" }, new SuperuserRemoteText() );
		if ( !keys.Contains( "superuser/records/nul.a.json" ) || keys.Contains( "superuser/records/r1.a.json" ) ) failures.Add( "a restore keeps the local records it couldn't have" );
		var store = new SuperuserMemoryStore();
		var clock = new double[] { 0.0 };
		var sync = Synced( store, new SuperuserRemoteFakeService(), Table( 1 ), clock );
		if ( !sync.Problem( clock[0], 3 ).StartsWith( "3 record(s)" ) ) failures.Add( "skipped records are a problem while in use" );
	}

	// L8: past the limit the change list becomes "everything again", which the next start turns into a full upload
	static void Overflow( List<string> failures )
	{
		var pending = new SuperuserRemotePending();
		for ( var i = 0; i <= SuperuserRemotePending.MostMarked; i++ ) pending.Mark( "superuser/records/p" + i + ".a.json" );
		if ( !pending.All || pending.Count != 0 || pending.Text() != "SURP1\nall\n" || !SuperuserRemotePending.Read( pending.Text() ).All )
			failures.Add( "an overflowing change list becomes everything again" );
		var store = new SuperuserMemoryStore();
		var service = new SuperuserRemoteFakeService();
		var table = Table( 4 );
		var clock = new double[] { 0.0 };
		Synced( store, service, table, clock );
		SuperuserRemoteCopies.Write( store, SuperuserRemotePaths.Pending, "SURP1\nall\n" );
		var sync = Restarted( store );
		Pump( sync, service, table, clock, 10 );
		if ( sync.State != "synced" || !Same( service, table ) ) failures.Add( "everything again is a full upload at start: " + sync.State );

		// A record the service still holds that this server deleted meanwhile: sent over, never wiped, and the owner is told
		service.Records["superuser/records/stale.a.json"] = "{}";
		SuperuserRemoteCopies.Write( store, SuperuserRemotePaths.Pending, "SURP1\nall\n" );
		var resets = service.Resets;
		sync = Restarted( store );
		Pump( sync, service, table, clock, 10 );
		if ( service.Resets != resets || !service.Records.ContainsKey( "superuser/records/stale.a.json" ) )
			failures.Add( "everything again never resets the remote copy by itself" );
		if ( sync.State != "failed" || !sync.Error.StartsWith( "After the upload the remote copy holds" ) )
			failures.Add( "a remote record this server no longer has is reported: " + sync.State + " " + sync.Error );
	}

	// M3: a restored table the loader couldn't hold is refused before it replaces store.db
	static void LoadCheck( List<string> failures )
	{
		var keys = new List<string>();
		var values = new List<string>();
		for ( var i = 0; i < 513; i++ )
		{
			keys.Add( "superuser/records/modules/m" + i + "/data.a.json" );
			values.Add( "{}" );
		}
		if ( SuperuserRemoteMerge.Problem( keys, values ) is null ) failures.Add( "513 module folders were accepted" );
		keys.RemoveAt( 0 );
		values.RemoveAt( 0 );
		if ( SuperuserRemoteMerge.Problem( keys, values ) is not null ) failures.Add( "512 module folders were refused" );
	}
}
