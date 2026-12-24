/// <summary>
/// Remote storage on the original host in database storage mode: the sync (<see cref="SuperuserRemoteSync"/>), the
/// link it talks through, and the record table it mirrors. Made only when superuser/private/remote.cfg or remote.txt
/// exists at start, or when an owner connects: a server that never uses remote storage has none, and pays one null
/// check a frame. The access key is read once from the cfg (or the command, or remote.txt) into the link's bytes and
/// the cfg; it goes nowhere else.
/// </summary>
public sealed class SuperuserRemoteHost
{
	const long TicksAt1970 = 621355968000000000L;
	SuperuserRemoteSync _sync;
	SuperuserRemoteLink _link;
	SuperuserRecordFile _records;
	SuperuserRemoteRecords _table;
	SuperuserRemoteNativeText _text = new SuperuserRemoteNativeText();
	bool _seed;
	string _problem = "";
	// The local totals (records, bytes, skipped) and the record table version they were counted at
	long[] _totals;
	int _totalsVersion = -1;

	SuperuserRemoteBudget _budget;

	public SuperuserRemoteHost( SuperuserBufferedStore store, SuperuserRemoteBudget budget )
	{
		_budget = budget;
		_records = store.Disk.Records;
		_table = new SuperuserRemoteRecords( _records );
		_sync = new SuperuserRemoteSync( new SuperuserRemoteDisk(), _text );
	}

	public SuperuserRemoteSync Sync => _sync;

	/// <summary>Whether remote storage is in use (cfg on:true).</summary>
	public bool InUse => _sync.Config is not null && _sync.Config.On;

	/// <summary>Why owners should look at remote storage now, "" when all is well.</summary>
	public string Problem => _problem;

	/// <summary>
	/// At start, right after the store loaded: the remote host when remote.cfg (or its copy) or remote.txt exists, else
	/// null (and nothing more is done). A cfg neither copy of which reads keeps a host that says so in the menu.
	/// </summary>
	public static SuperuserRemoteHost Open( SuperuserBufferedStore store, SuperuserRemoteBudget budget )
	{
		var disk = new SuperuserRemoteDisk();
		var configs = SuperuserRemoteCopies.Read( disk, SuperuserRemotePaths.Config );
		var seeded = FileSystem.Data.FileExists( SuperuserRemotePaths.Seed );
		if ( configs.Count == 0 && !seeded ) return null;
		var remote = new SuperuserRemoteHost( store, budget );
		if ( configs.Count == 0 )
		{
			remote._seed = true;
			return remote;
		}
		if ( seeded ) Log.Warning( "Superuser: superuser/private/remote.txt was ignored: remote storage is already set up in remote.cfg. Delete remote.txt, or disconnect first to use it." );
		var problem = remote._sync.Load( configs, SuperuserRemoteCopies.Read( disk, SuperuserRemotePaths.Pending ) );
		if ( problem is not null )
		{
			Log.Warning( "Superuser: remote storage is off: " + problem );
			return remote;
		}
		if ( store.RestoreRefused is not null ) remote._sync.RestoreRefused( store.RestoreRefused );
		remote.Link();
		// Changes from here on are marked, before the first frame
		remote._records.Remote = remote._sync.Tracking ? remote._sync.Pending : null;
		return remote;
	}

	/// <summary>The local totals: mirrored records, their bytes, and records the protocol can't carry; counted again only after the table changed.</summary>
	public long[] Totals()
	{
		var version = _records.Version;
		if ( _totals is null || version != _totalsVersion )
		{
			_totals = _table.Mirrored();
			_totalsVersion = version;
		}
		return _totals;
	}

	void Link()
	{
		if ( _link is not null ) _link.Clear();
		_link = new SuperuserRemoteLink( _sync.Config.Url, _text.Utf8( _sync.Config.Key ), _budget );
	}

	static long NowMs() => (DateTime.UtcNow.Ticks - TicksAt1970) / 10000;

	/// <summary>Connects (storage connect). Null on success, else the sentence to refuse with.</summary>
	public string Connect( string url, string key )
	{
		var problem = _sync.Connect( url, key, Guid.NewGuid().ToString( "N" ), NowMs() );
		if ( problem is not null ) return problem;
		Link();
		return null;
	}

	/// <summary>Run a storage action. Null on success, else the sentence to refuse with.</summary>
	public string Act( string action )
	{
		switch ( action )
		{
			case "test": return _sync.TestConnection();
			case "upload": return _sync.Upload( NowMs() );
			case "restore": return _sync.Restore( NowMs() );
			case "retry": return _sync.Retry();
		}
		return "Unknown remote storage action.";
	}

	/// <summary>Forgets the address and key (cfg, pending and staged files). remote.txt, the owner's own file, stays.</summary>
	public string Disconnect()
	{
		if ( _link is not null ) _link.Clear();
		_link = null;
		_records.Remote = null;
		var problem = _sync.Disconnect();
		_sync.TakeNotice();
		Log.Info( "Superuser: remote storage is off. The address and key were removed from this server." );
		return problem;
	}

	/// <summary>The status JSON of storage remote, for any host (<paramref name="remote"/> null when none).</summary>
	public static string Status( SuperuserRemoteHost remote, SuperuserBufferedStore store, string why )
	{
		var local = new long[3];
		if ( remote is not null ) local = remote.Totals();
		else if ( store is not null ) local = new SuperuserRemoteRecords( store.Disk.Records ).Mirrored();
		return SuperuserRemoteStatus.Json( remote is null ? null : remote._sync, local[0], local[1], local[2], why is null, why ?? "" );
	}

	public void Update( SuperuserHostState state, SuperuserHost host, double now )
	{
		if ( _seed )
		{
			_seed = false;
			Seed( state );
		}
		if ( _link is not null ) Talk( now );
		_records.Remote = _sync.Tracking ? _sync.Pending : null;
		Tell( state );
		var problem = _sync.Problem( now, InUse ? Totals()[2] : 0 );
		if ( problem == _problem ) return;
		_problem = problem;
		state.Menu.Changed();
	}

	void Talk( double now )
	{
		var nowMs = NowMs();
		_sync.Tick( _table, now, nowMs );
		for ( var i = 0; i < 64; i++ )
		{
			var outgoing = _sync.TakeOutgoing();
			if ( outgoing is null ) break;
			_link.Send( outgoing );
		}
		_link.Tick( now );
		for ( var i = 0; i < 64; i++ )
		{
			var heard = _link.Next();
			if ( heard is null ) break;
			_sync.Heard( heard, _table, now, nowMs );
		}
	}

	// One log line per state change; audit entries for an upload finished, a restore staged, a pause
	void Tell( SuperuserHostState state )
	{
		var told = false;
		for ( var i = 0; i < 64; i++ )
		{
			var notice = _sync.TakeNotice();
			if ( notice is null ) break;
			told = true;
			if ( notice.Kind == "audit" )
				state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, SuperuserRankResolver.Console, "Remote storage", "storage",
					notice.Action, null, notice.Outcome, notice.Text );
			else if ( notice.Kind == "warn" ) Log.Warning( "Superuser: " + notice.Text );
			else Log.Info( "Superuser: " + notice.Text );
		}
		if ( told ) state.Menu.Changed();
	}

	// remote.txt at start, with no cfg: the same as storage connect, audited as the console's; used once, then deleted
	void Seed( SuperuserHostState state )
	{
		var disk = new SuperuserRemoteDisk();
		var seed = SuperuserRemoteSeed.Read( disk.Read( SuperuserRemotePaths.Seed ) );
		if ( seed.Problem is not null )
		{
			Log.Warning( "Superuser: " + seed.Problem + " The file was left as it is." );
			return;
		}
		var arguments = "connect " + SuperuserRemoteAddress.Origin( seed.Url ) + " (from file)";
		var problem = Connect( seed.Url, seed.Key );
		if ( problem is null && !disk.Delete( SuperuserRemotePaths.Seed ) )
			Log.Warning( "Superuser: couldn't delete superuser/private/remote.txt after using it. Delete it by hand: it holds the access key." );
		state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, SuperuserRankResolver.Console, "Console", "storage", arguments, null,
			problem is null ? "success" : "failed", problem ?? "connecting" );
		if ( problem is not null ) Log.Warning( "Superuser: remote.txt couldn't be used: " + problem );
	}
}
