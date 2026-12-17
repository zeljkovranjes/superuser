/// <summary>
/// The sync state machine against the fake service, frame by frame: the first upload to an empty service, an
/// incremental push, a delete, a record changed while its batch is on its way, recovery from a <c>seq</c> refusal, a
/// pause on a <c>writer</c> refusal, a connect that gets no answer, a restore staged and merged, and the start after
/// the restore.
/// </summary>
public static class SuperuserRemoteSyncTests
{
	// The fake service decodes every batch with the script codec, which the game never runs
	public const int Budget = 400000000;
	const string Key = "superuser-test-access-key-000000000001";
	const string Id = "00112233445566778899aabbccddeeff";
	const string Other = "ffeeddccbbaa99887766554433221100";

	public static List<string> Run()
	{
		var failures = new List<string>();
		var store = new SuperuserMemoryStore();
		var service = new SuperuserRemoteFakeService();
		var table = Table( 450 );
		var sync = new SuperuserRemoteSync( store, new SuperuserRemoteText() );
		var clock = new double[] { 0.0 };
		FirstUpload( failures, sync, service, table, store, clock );
		Incremental( failures, sync, service, table, clock );
		Remarked( failures, sync, service, table, clock );
		SeqRefused( failures, sync, service, table, clock );
		PiecesLost( failures, sync, service, table, clock );
		WriterRefused( failures, sync, service, table, clock );
		Unanswered( failures );
		RestoreAndRestart( failures, service );
		return failures;
	}

	static SuperuserRemoteFakeTable Table( int players )
	{
		var table = new SuperuserRemoteFakeTable();
		table.Put( "superuser/records/ranks.a.json", "{\"v\":1,\"name\":\"Zo\u00EB \u2713\"}" );
		table.Put( "superuser/index_players.json.bak", "not mirrored" );
		table.Put( "superuser/backups/2026-12-01/ranks.json", "not mirrored" );
		for ( var i = 0; i < players; i++ ) table.Put( "superuser/players/" + (i % 10) + "/" + i + ".json", "{\"id\":" + i + ",\"name\":\"player " + i + "\"}" );
		table.Put( "superuser/index_players.json", "{\"v\":1,\"players\":[]}" );
		return table;
	}

	// One simulated frame a step: the sync ticks, its requests are answered by the service, the answers heard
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

	static string Same( SuperuserRemoteFakeService service, SuperuserRemoteFakeTable table )
	{
		var mirrored = 0;
		for ( var i = 0; i < table.Keys.Count; i++ )
		{
			if ( !SuperuserRemotePaths.IsMirrored( table.Keys[i] ) ) continue;
			mirrored++;
			if ( !service.Records.ContainsKey( table.Keys[i] ) || service.Records[table.Keys[i]] != table.Values[i] ) return "differs at " + table.Keys[i];
		}
		return mirrored == service.Records.Count ? null : $"{service.Records.Count} remote records, {mirrored} local";
	}

	static void FirstUpload( List<string> failures, SuperuserRemoteSync sync, SuperuserRemoteFakeService service, SuperuserRemoteFakeTable table, SuperuserMemoryStore store, double[] clock )
	{
		var problem = sync.Connect( "https://store.example.com/", Key, Id, Ms( clock ) );
		if ( problem is not null || !SuperuserRemoteConfig.Read( store.Read( SuperuserRemotePaths.Config ) ).Url.EndsWith( ".com" ) ) failures.Add( "connect: " + problem );
		if ( SuperuserRemoteConfig.Read( store.Read( SuperuserRemotePaths.Config ) ).On ) failures.Add( "the cfg was on before the upload" );
		Pump( sync, service, table, clock, 2 );
		if ( sync.State != "uploading" || sync.Total != 452 ) failures.Add( $"an empty service starts an upload: {sync.State} {sync.Total}" );
		Pump( sync, service, table, clock, 400 );
		if ( sync.State != "synced" || !sync.Config.On || sync.Pending.Count != 0 ) failures.Add( $"upload finished: {sync.State} {sync.Error}" );
		if ( service.Applied < 3 || !service.Complete || service.Writer != Id ) failures.Add( $"upload batches: {service.Applied}, complete {service.Complete}" );
		var same = Same( service, table );
		if ( same is not null ) failures.Add( "after the upload: " + same );
		if ( !SuperuserRemoteConfig.Read( store.Read( SuperuserRemotePaths.Config ) ).On ) failures.Add( "the cfg isn't on after the upload" );
		if ( sync.Service != "Fakeservice in memory" ) failures.Add( "service name cleaned: " + sync.Service );
	}

	static void Incremental( List<string> failures, SuperuserRemoteSync sync, SuperuserRemoteFakeService service, SuperuserRemoteFakeTable table, double[] clock )
	{
		var applied = service.Applied;
		table.Put( "superuser/records/ranks.a.json", "{\"v\":2}" );
		table.Put( "superuser/records/new.a.json", "{\"new\":true}" );
		table.Remove( "superuser/players/0/0.json" );
		table.Put( "superuser/backups/2026-12-02/ranks.json", "never sent" );
		if ( sync.Pending.Count != 3 ) failures.Add( "three mirrored changes pending: " + sync.Pending.Count );
		Pump( sync, service, table, clock, 5 );
		var same = Same( service, table );
		if ( same is not null || service.Applied != applied + 1 || sync.Pending.Count != 0 ) failures.Add( "incremental push and delete: " + same );
		if ( service.Records.ContainsKey( "superuser/backups/2026-12-02/ranks.json" ) ) failures.Add( "a backup was sent" );
	}

	// A record changed after its batch read it: the batch's answer must not drop it, the next batch sends the new body
	static void Remarked( List<string> failures, SuperuserRemoteSync sync, SuperuserRemoteFakeService service, SuperuserRemoteFakeTable table, double[] clock )
	{
		table.Put( "superuser/records/ranks.a.json", "{\"v\":3}" );
		clock[0] += 1.0;
		sync.Tick( table, clock[0], Ms( clock ) );
		sync.Tick( table, clock[0], Ms( clock ) );
		var request = sync.TakeOutgoing();
		table.Put( "superuser/records/ranks.a.json", "{\"v\":4}" );
		if ( request is null || request.Kind != "push" ) failures.Add( "a batch went out" );
		else
		{
			request.Answer = service.Answer( request );
			sync.Heard( request, table, clock[0], Ms( clock ) );
		}
		if ( sync.Pending.Count != 1 ) failures.Add( "a record changed during its batch stays pending" );
		Pump( sync, service, table, clock, 5 );
		if ( service.Records["superuser/records/ranks.a.json"] != "{\"v\":4}" || sync.Pending.Count != 0 ) failures.Add( "the newer body was sent" );
	}

	static void SeqRefused( List<string> failures, SuperuserRemoteSync sync, SuperuserRemoteFakeService service, SuperuserRemoteFakeTable table, double[] clock )
	{
		// Ahead of this server's clock, but within the service's five minutes
		var ahead = Ms( clock ) + 60000L;
		service.Seq = ahead;
		table.Put( "superuser/records/after.a.json", "{\"after\":1}" );
		Pump( sync, service, table, clock, 8 );
		var same = Same( service, table );
		if ( same is not null || sync.State != "synced" || sync.Config.Seq <= ahead || service.Seq != sync.Config.Seq )
			failures.Add( $"seq refusal recovered: {sync.State} {same}" );
		if ( !service.Ops.Contains( "session/init" ) ) failures.Add( "seq recovery asked init" );
	}

	// The service lost the batch's pieces: sent again whole at once; lost twice in a row, sent again after a pause
	static void PiecesLost( List<string> failures, SuperuserRemoteSync sync, SuperuserRemoteFakeService service, SuperuserRemoteFakeTable table, double[] clock )
	{
		service.LosePieces = 1;
		table.Put( "superuser/records/lost.a.json", "{\"lost\":1}" );
		Pump( sync, service, table, clock, 4 );
		if ( Same( service, table ) is not null || sync.State != "synced" ) failures.Add( "a batch whose pieces were lost went again: " + sync.State );
		service.LosePieces = 2;
		table.Put( "superuser/records/lost.a.json", "{\"lost\":2}" );
		Pump( sync, service, table, clock, 3 );
		if ( service.Records["superuser/records/lost.a.json"] != "{\"lost\":1}" ) failures.Add( "a batch lost twice was sent again at once" );
		Pump( sync, service, table, clock, 12 );
		if ( Same( service, table ) is not null || sync.State != "synced" ) failures.Add( "a batch lost twice went after a pause: " + sync.State );
	}

	static void WriterRefused( List<string> failures, SuperuserRemoteSync sync, SuperuserRemoteFakeService service, SuperuserRemoteFakeTable table, double[] clock )
	{
		service.Writer = Other;
		table.Put( "superuser/records/paused.a.json", "{}" );
		Pump( sync, service, table, clock, 5 );
		if ( sync.State != "paused" || sync.Writer != "other" || sync.Problem( clock[0], 0 ) == "" ) failures.Add( "a writer refusal pauses: " + sync.State );
		if ( service.Records.ContainsKey( "superuser/records/paused.a.json" ) || sync.Pending.Count != 1 ) failures.Add( "nothing more is sent while paused, the change is kept" );
		service.Writer = Id;
	}

	static void Unanswered( List<string> failures )
	{
		var service = new SuperuserRemoteFakeService();
		service.Offline = true;
		var store = new SuperuserMemoryStore();
		var sync = new SuperuserRemoteSync( store, new SuperuserRemoteText() );
		var clock = new double[] { 0.0 };
		sync.Connect( "https://no-such-host.invalid", "somekey-1234567890-somekey-1234567890", Id, Ms( clock ) );
		Pump( sync, service, new SuperuserRemoteFakeTable(), clock, 3 );
		if ( sync.State != "failed" || sync.Code != "offline" || sync.Error == "" || sync.Error.Contains( "somekey" ) ) failures.Add( "an unanswered connect fails: " + sync.State );
		if ( sync.Disconnect() is not null || store.Read( SuperuserRemotePaths.Config ) is not null || sync.State != "off" ) failures.Add( "disconnect removes the cfg" );
	}

	// A second server with its own data connects to the filled service, restores, applies the staged file at its next
	// start and comes back up to date
	static void RestoreAndRestart( List<string> failures, SuperuserRemoteFakeService service )
	{
		service.PageBytes = 2000;
		var store = new SuperuserMemoryStore();
		var local = new SuperuserRemoteFakeTable();
		local.Put( "superuser/records/ranks.a.json", "{\"local\":true}" );
		local.Put( "superuser/records/only-here.a.json", "{}" );
		local.Put( "superuser/index_ranks.json.bak", "kept" );
		var sync = new SuperuserRemoteSync( store, new SuperuserRemoteText() );
		var clock = new double[] { 5000.0 };
		sync.Connect( "https://store.example.com", Key, Other, Ms( clock ) );
		Pump( sync, service, local, clock, 2 );
		if ( sync.State != "choose" || sync.Writer != "mine" && sync.Writer != "other" ) failures.Add( "a filled service waits for a choice: " + sync.State );
		service.ChangeAfterPulls = 2;
		if ( sync.Restore( Ms( clock ) ) is not null ) failures.Add( "restore refused" );
		Pump( sync, service, local, clock, 10 );
		if ( sync.State != "failed" || !sync.Error.StartsWith( "The database changed while it was being read. Try Restore again." ) || store.Read( SuperuserRemotePaths.Restore ) is not null )
			failures.Add( $"a database changed during the restore stops it: {sync.State} {sync.Error}" );
		// Stopped part way, this server is the writer already: nothing goes out again until the owner chooses
		if ( sync.Retry() is null ) failures.Add( "retry after a stopped restore must be refused" );
		clock[0] += 400.0;
		Pump( sync, service, local, clock, 5 );
		if ( sync.State != "failed" ) failures.Add( $"a stopped restore doesn't start sending by itself: {sync.State}" );
		if ( sync.Restore( Ms( clock ) ) is not null ) failures.Add( "restore refused again" );
		Pump( sync, service, local, clock, 60 );
		if ( sync.State != "restart" || service.Writer != Other || !sync.Config.On ) failures.Add( $"restore staged: {sync.State} {sync.Error}" );
		if ( local.Values[0] != "{\"local\":true}" ) failures.Add( "the restore changed local records before the restart" );
		var stagedKeys = new List<string>();
		var stagedValues = new List<string>();
		SuperuserRemoteMerge.ReadStaged( store.Read( SuperuserRemotePaths.Restore ), stagedKeys, stagedValues );
		var keys = local.Keys;
		var values = local.Values;
		SuperuserRemoteMerge.Apply( keys, values, stagedKeys, stagedValues, new SuperuserRemoteText() );
		var same = Same( service, local );
		if ( same is not null || !keys.Contains( "superuser/index_ranks.json.bak" ) || keys.Contains( "superuser/records/only-here.a.json" ) ) failures.Add( "restore merged: " + same );
		var restarted = new SuperuserRemoteSync( store, new SuperuserRemoteText() );
		var loaded = restarted.Load( SuperuserRemoteCopies.Read( store, SuperuserRemotePaths.Config ), SuperuserRemoteCopies.Read( store, SuperuserRemotePaths.Pending ) );
		Pump( restarted, service, local, clock, 3 );
		if ( loaded is not null || restarted.State != "synced" || restarted.Writer != "mine" ) failures.Add( $"after the restart: {restarted.State} {restarted.Error} {loaded}" );
	}
}
