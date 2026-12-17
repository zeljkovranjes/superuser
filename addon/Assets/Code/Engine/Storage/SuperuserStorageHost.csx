/// <summary>Only the original host can select local storage. A successor continues using the existing in-memory handoff.</summary>
public sealed class SuperuserStorageHost
{
	const float Interval = 45f;
	SuperuserDataStore _local;
	SuperuserStorageMigration _migration;
	string _failure;
	string _lastWarning;
	float _due;
	SuperuserRemoteHost _remote;
	// While remote storage is in use: an early checkpoint after staff actions (-1 when none is due), and how long the last checkpoint took
	float _soon = -1f;
	float _checkpointed;
	double _checkpointSeconds;
	public SuperuserBufferedStore Buffered { get; private set; }

	/// <summary>Why owners should look at remote storage now, "" when all is well (or it isn't used).</summary>
	public string RemoteProblem => _remote is null ? "" : _remote.Problem;

	public void Begin( SuperuserHostState state, SuperuserStore store )
	{
		_local = store as SuperuserDataStore;
		if ( store is SuperuserBufferedStore buffered ) Use( state, buffered );
	}

	void Use( SuperuserHostState state, SuperuserBufferedStore store )
	{
		Buffered = store;
		_due = RealTime.Now + Interval;
		state.Data.Audit.Daily = entry => store.Logs.Append( entry );
		if ( !state.IsMigrated ) _remote = SuperuserRemoteHost.Open( store );
	}

	public SuperuserCommandResult Run( SuperuserHostState state, string actor, string action, string address, string key )
	{
		if ( !state.Resolver.MayEditRanks( actor ).IsAllowed ) return SuperuserCommandResult.Refused( "denied", "Only owners manage storage." );
		if ( action != "status" && action != "flush" && action != "convert" ) return Remote( state, action, address, key );
		if ( action == "status" )
		{
			if ( _failure is not null ) return SuperuserCommandResult.Refused( "failed", _failure );
			var mode = state.IsMigrated ? "session" : Buffered is not null ? "sharded" : _local is null ? "custom" : _migration is null ? "legacy" : "converting";
			return SuperuserCommandResult.Success( mode );
		}
		if ( action == "flush" )
		{
			if ( Buffered is null ) return SuperuserCommandResult.Refused( "nochange", "Manual flush requires sharded storage." );
			var error = state.Checkpoint();
			return error is null ? SuperuserCommandResult.Success( "Pending changes saved." ) : SuperuserCommandResult.Refused( "storage", error );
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
		if ( Buffered is null || (now < _due && (_soon < 0f || now < _soon)) ) return;
		_soon = -1f;
		var started = _remote is null ? 0L : DateTime.UtcNow.Ticks;
		var problem = state.Checkpoint();
		if ( _remote is not null )
		{
			_checkpointSeconds = (DateTime.UtcNow.Ticks - started) / 10000000.0;
			_checkpointed = now;
		}
		_due = now + (problem is null ? Interval : 5f);
		if ( problem is not null && problem != _lastWarning ) state.NotifyStaff( host, "Storage flush failed; retrying: " + problem );
		_lastWarning = problem;
	}

	/// <summary>
	/// After a staff action, while remote storage is in use: a checkpoint 1 s from now (actions in that second share it),
	/// so the change reaches the remote copy at once. Never sooner than max( 2 s, 20 times the last checkpoint's length )
	/// after the last one, and none at all while a checkpoint takes over half a second (the 45 s one still runs).
	/// A checkpoint of the owner's 1 MB of records took 94 to 101 ms (2026-12-17): staff actions are rare, so one such
	/// save an action is the same cost the 45 s save already has, never more than a twentieth of the time.
	/// </summary>
	public void SaveSoon()
	{
		if ( _remote is null || !_remote.InUse || Buffered is null || _soon >= 0f || _checkpointSeconds > 0.5 ) return;
		var earliest = _checkpointed + (float)Math.Max( 2.0, 20.0 * _checkpointSeconds );
		_soon = Math.Max( RealTime.Now + 1f, earliest );
	}

	// Remote storage (storage remote|connect|upload|restore|disconnect|retry): only the original host, only database storage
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
			_remote ??= new SuperuserRemoteHost( Buffered );
			var problem = _remote.Connect( address, key );
			return problem is null ? SuperuserCommandResult.Success( "connecting" ) : SuperuserCommandResult.Refused( "invalid", problem );
		}
		// A cfg this start couldn't read is still removed by disconnect
		var saved = FileSystem.Data.FileExists( SuperuserRemotePaths.Config );
		if ( action == "disconnect" && (saved || (_remote is not null && _remote.Sync.Config is not null)) )
		{
			_remote ??= new SuperuserRemoteHost( Buffered );
			var failed = _remote.Disconnect();
			_remote = null;
			return failed is null ? SuperuserCommandResult.Success( "Remote storage is off. The address and key were removed; the remote and local data are unchanged." )
				: SuperuserCommandResult.Refused( "storage", failed );
		}
		if ( _remote is null || _remote.Sync.Config is null ) return SuperuserCommandResult.Refused( "nochange", "Remote storage isn't connected." );
		var refused = _remote.Act( action );
		if ( refused is not null ) return SuperuserCommandResult.Refused( "nochange", refused );
		if ( action == "upload" ) return SuperuserCommandResult.Success( "Uploading this server's records to the remote database." );
		if ( action == "restore" ) return SuperuserCommandResult.Success( "Fetching the remote records. Restart the server when it says the restore is ready." );
		return SuperuserCommandResult.Success( "Trying again." );
	}
}
