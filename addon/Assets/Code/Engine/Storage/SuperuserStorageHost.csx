/// <summary>Only the original host can select local storage. A successor continues using the existing in-memory handoff.</summary>
public sealed class SuperuserStorageHost
{
	SuperuserSaveClock _clock;
	SuperuserDataStore _local;
	SuperuserStorageMigration _migration;
	string _failure;
	string _startupWarning;
	double _nextBackup;
	SuperuserRemoteHost _remote;
	// While remote storage is in use: early checkpoints after staff actions
	SuperuserRemoteSaveBudget _budget = new SuperuserRemoteSaveBudget();
	public SuperuserBufferedStore Buffered { get; private set; }
	public bool Unsaved => _clock is not null && _clock.Unsaved;

	/// <summary>A legacy host can also have records in store.db. Custom and handoff-only stores have no local file.</summary>
	public string Compact() => (Buffered is null ? _local : Buffered.Disk)?.Records.Compact();

	/// <summary>Why owners should look at remote storage now, "" when all is well (or it isn't used).</summary>
	public string RemoteProblem => _remote is null ? "" : _remote.Problem;

	public void Begin( SuperuserHostState state, SuperuserStore store )
	{
		_local = store as SuperuserDataStore;
		if ( store is SuperuserBufferedStore buffered ) Use( state, buffered );
		_startupWarning = (Buffered is null ? _local : Buffered.Disk)?.Records.Warning;
	}

	void Use( SuperuserHostState state, SuperuserBufferedStore store )
	{
		Buffered = store;
		_clock = new SuperuserSaveClock( RealTime.Now );
		if ( !state.IsMigrated ) _remote = SuperuserRemoteHost.Open( store, state.Requests );
	}

	public SuperuserCommandResult Run( SuperuserHostState state, string actor, string action, string address, string key )
	{
		var denied = SuperuserRemoteAccess.Refusal( state.Resolver, actor, action );
		if ( denied is not null ) return SuperuserCommandResult.Refused( "denied", denied );
		if ( SuperuserRemoteAccess.IsRemote( action ) ) return Remote( state, action, address, key );
		if ( action == "status" )
		{
			if ( _failure is not null ) return SuperuserCommandResult.Refused( "failed", _failure );
			var mode = state.IsMigrated ? "session" : Buffered is not null ? "sharded" : _local is null ? "custom" : _migration is null ? "legacy" : "converting";
			return SuperuserCommandResult.Success( mode );
		}
		if ( action == "flush" || action == "backup" )
		{
			if ( Buffered is null || state.IsMigrated ) return SuperuserCommandResult.Refused( "nochange", "Local database maintenance requires the original host using sharded storage." );
			if ( action == "backup" && RealTime.NowDouble < _nextBackup )
				return SuperuserCommandResult.Refused( "nochange", "Wait 30 seconds between database backups." );
			var error = state.Checkpoint() ?? Buffered.Disk.Records.Compact();
			if ( error is not null ) return SuperuserCommandResult.Refused( "storage", error );
			var warning = state.ModuleProblem is null ? "" : " Using the last saved module data: " + state.ModuleProblem;
			if ( action == "flush" ) return SuperuserCommandResult.Success( "Server changes saved." + warning );
			_nextBackup = RealTime.NowDouble + 30.0;
			var path = "superuser/exports/store-" + DateTime.UtcNow.ToString( "yyyyMMdd-HHmmss-fff" ) + ".db";
			error = Buffered.Disk.Records.Export( path );
			return error is null ? SuperuserCommandResult.Success( "Database backup saved to data/" + path + warning ) : SuperuserCommandResult.Refused( "storage", error );
		}
		if ( action != "convert" || Buffered is not null || _local is null || _migration is not null )
			return SuperuserCommandResult.Refused( "nochange", "Only an original host using legacy local storage can convert once." );
		if ( !state.Menu.CanConvert || !state.Journal.CanConvert )
			return SuperuserCommandResult.Refused( "storage", "Wait for player and audit data to finish loading and resolve any player or journal errors first." );
		_failure = null;
		_migration = new SuperuserStorageMigration( _local );
		return SuperuserCommandResult.Success( "converting" );
	}

	public void Update( SuperuserHostState state, SuperuserHost host, float now )
	{
		if ( _startupWarning is not null )
		{
			state.NotifyStaff( host, _startupWarning );
			_startupWarning = null;
		}
		if ( _migration is not null )
		{
			try
			{
				if ( !_migration.Step( state ) ) return;
			}
			catch ( Exception e )
			{
				_migration = null;
				_failure = "Conversion failed: " + e.Message;
				state.NotifyStaff( host, _failure );
				return;
			}
			state.Handoff.SwitchTo( _migration.Target );
			Use( state, _migration.Target );
			_migration = null;
			state.Menu.Audit.Converted( state );
			state.Menu.Changed();
			Log.Info( "Superuser: conversion complete. Sharded storage active." );
		}
		if ( _remote is not null ) _remote.Update( state, host, now );
		// An early checkpoint only while remote storage is in use; every checkpoint clears it, so one left due by a
		// disconnect can never make the server save each frame
		var early = _remote is not null && _remote.InUse && _budget.IsDue( now );
		if ( Buffered is null ) return;
		// Remote storage sends every saved record: there the small ones keep waiting for the checkpoint
		var small = _clock.Small( now, Buffered.SmallPending && (_remote is null || !_remote.InUse) );
		var task = _clock.Due( now, Buffered.CommandsPending, early || Buffered.DocumentsRequired );
		if ( task == SuperuserSaveClock.None && !small ) return;
		var documents = task == SuperuserSaveClock.Documents;
		var started = DateTime.UtcNow.Ticks;
		var problem = documents ? state.Checkpoint() : Buffered.FlushCommands( small );
		if ( small && !documents ) _clock.SmallTook( (DateTime.UtcNow.Ticks - started) / 10000000.0 );
		if ( documents )
		{
			if ( problem is null && _clock.Maintenance( now, Buffered.Disk.Records.Large ) ) problem = Compact();
			_budget.Checkpointed( now, (DateTime.UtcNow.Ticks - started) / 10000000.0 );
		}
		var warning = problem ?? state.ModuleProblem;
		var tell = _clock.Report( false, Buffered.CommandsPending ? problem : null );
		if ( documents && _clock.Report( true, warning ) ) tell = true;
		if ( tell )
			state.NotifyStaff( host, (problem is null ? "Module data save pending: " : "Storage flush failed; retrying: ") + warning );
	}

	/// <summary>
	/// After a staff or console action, while remote storage is in use: an early checkpoint, so the change reaches the
	/// remote copy at once (<see cref="SuperuserRemoteSaveBudget"/>: 1 s later, spaced by max( 2 s, 20 times the last
	/// checkpoint's length ), none while a checkpoint takes over half a second, at most 20 in 10 minutes; the 10 s one
	/// still runs). A checkpoint of the owner's 1 MB of records took 94 to 101 ms (2026-12-17).
	/// </summary>
	public void SaveSoon()
	{
		if ( _remote is null || !_remote.InUse || Buffered is null ) return;
		_budget.Ask( RealTime.Now );
	}

	// Remote operations are only available on the original database host.
	SuperuserCommandResult Remote( SuperuserHostState state, string action, string address, string key )
	{
		string why = null;
		if ( state.IsMigrated ) why = "Only the server that keeps the data can use remote storage. This server took over the game from its host.";
		else if ( Buffered is null ) why = "Remote storage needs database storage. Run storage convert first.";
		if ( action == "remote" ) return SuperuserCommandResult.Success( SuperuserRemoteHost.Status( _remote, Buffered, why ) );
		if ( why is not null ) return SuperuserCommandResult.Refused( "unsupported", why );
		if ( action == "connect" )
		{
			if ( address == "" || key == "" ) return SuperuserCommandResult.Refused( "invalid", "Give the address and the access key: storage connect <address> <key>." );
			_remote ??= new SuperuserRemoteHost( Buffered, state.Requests );
			var problem = _remote.Connect( address, key );
			return problem is null ? SuperuserCommandResult.Success( "connecting" ) : SuperuserCommandResult.Refused( "invalid", problem );
		}
		// A cfg this start couldn't read is still removed by disconnect
		var saved = FileSystem.Data.FileExists( SuperuserRemotePaths.Config ) || FileSystem.Data.FileExists( SuperuserRemotePaths.Config + ".bak" );
		if ( action == "disconnect" && (saved || (_remote is not null && _remote.Sync.Config is not null)) )
		{
			_remote ??= new SuperuserRemoteHost( Buffered, state.Requests );
			var failed = _remote.Disconnect();
			_remote = null;
			return failed is null ? SuperuserCommandResult.Success( "Remote storage is off. The address and key were removed; the remote and local data are unchanged." )
				: SuperuserCommandResult.Refused( "storage", failed );
		}
		if ( _remote is null || _remote.Sync.Config is null )
			return SuperuserCommandResult.Refused( "nochange", _remote is not null && _remote.Sync.Error != "" ? _remote.Sync.Error : "Remote storage isn't connected." );
		var refused = _remote.Act( action );
		if ( refused is not null ) return SuperuserCommandResult.Refused( "nochange", refused );
		if ( action == "test" ) return SuperuserCommandResult.Success( "Testing the storage connection." );
		if ( action == "upload" ) return SuperuserCommandResult.Success( "Uploading this server's records to the remote database." );
		if ( action == "restore" ) return SuperuserCommandResult.Success( "Fetching the remote records. Restart the server when it says the restore is ready." );
		return SuperuserCommandResult.Success( "Trying again." );
	}
}
