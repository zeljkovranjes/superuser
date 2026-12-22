/// <summary>
/// Local IPC with the separately provisioned, signature-checking relay. Its private directory is a
/// host trust boundary (not proof against a malicious operator). The VM never sees a file or a key.
/// </summary>
public sealed class SBTrainingHost
{
	const string Root = "superuser/private/training/";
	const string Grant = Root + "grant.json";
	const string Ipc = Root + "local.key";
	const string Live = Root + "live";
	const string Inbox = Root + "inbox";
	const string Queue = Root + "queue";
	const string Withdrawal = Root + "withdraw";
	const string Owner = Root + "owner";
	static readonly List<SBTrainingHost> Active = new List<SBTrainingHost>();
	SBInstance _script;
	string _optOut;
	SBTrainingWire _wire;
	string _session = "";
	string _scope;
	string _epoch;
	long _next;
	long _until;
	long _serial;
	List<string> _waiting = new List<string>();
	bool _off;
	bool _preview;
	List<string> _entries = new List<string>();
	SuperuserRateLimiter _limit = new SuperuserRateLimiter( 32, 16 );

	static long Now() => (DateTime.UtcNow.Ticks - 621355968000000000L) / 10000;
	static bool Host() => SuperuserHost.IsHostMachine() && Networking.IsHost && Networking.IsDedicatedServer;
	static SBTrainingHost Current( SBInstance script )
	{
		foreach ( var host in Active ) if ( host._script == script ) return host;
		return null;
	}

	// Only the separately enrolled server can offer this control. Keep the local preference
	// intact while the operator has the relay disabled, including a previously saved opt-out.
	public static bool Visible( string key )
	{
		if ( !key.EndsWith( ".training_opt_out" ) ) return true;
		foreach ( var host in Active )
			if ( host._optOut == key && (host._wire is not null || host._off && FileSystem.Data.FileExists( Grant )) ) return true;
		return false;
	}

	public static void Start( SBInstance script )
	{
		if ( !Host() || !script.Registry || !SBTrainingWire.Hex( script.ReleaseHash, 64 )
			|| string.IsNullOrEmpty( script.ReleaseBuild ) || script.State.IsMigrated || Current( script ) is not null ) return;
		Active.Add( new SBTrainingHost { _script = script, _optOut = script.Program.Id + ".training_opt_out", _preview = script.Starting } );
		Refresh( script );
	}

	// Read and validate the grant before start, but never touch the relay's mailbox, owner
	// or heartbeat until the whole set is durable. Reuse the session returned by epoch().
	public static void Connect( SBInstance script )
	{
		var host = Current( script );
		if ( host is null ) { Start( script ); return; }
		if ( !host._preview ) return;
		host._preview = false;
		host._next = 0;
		host.Check( Now(), true );
	}

	public static void Refresh( SBInstance script )
	{
		var host = Current( script );
		if ( host is not null ) host.Check( Now(), true );
	}

	public static void Tick()
	{
		if ( Active.Count == 0 ) return;
		var now = Now();
		foreach ( var host in Active ) if ( host.Check( now, false ) ) host.Drain( 4 );
	}

	public static void Stop( SBInstance script )
	{
		var host = Current( script );
		if ( host is null ) return;
		host.Close( false );
		Active.Remove( host );
	}

	public static void Shutdown()
	{
		if ( Active.Count == 0 ) return;
		foreach ( var host in Active ) host.Close( host.Check( Now(), true ) );
		Active.Clear();
	}

	void Close( bool flush )
	{
		if ( _wire is null ) return;
		if ( flush ) Drain( 64 );
		_wire = null;
		_waiting.Clear();
		_entries.Clear();
		_script.DropSamples();
		try { if ( !_preview ) FileSystem.Data.WriteAllText( Live, flush ? Heartbeat( Now(), "flush" ) : "stop" ); }
		catch ( Exception ) { /* A lost heartbeat also expires at the relay. */ }
		_session = "";
	}

	string Heartbeat( long now, string state ) => state + " " + _epoch + " " + _scope + " " + _session + " " + now;

	void Withdraw()
	{
		Close( false );
		// The last owner marker grants no access. It only lets that module withdraw while offline.
		if ( !FileSystem.Data.FileExists( Owner ) || FileSystem.Data.ReadAllText( Owner ) != _script.Program.Id ) return;
		// Stop transport before deleting anything. Purge even when the relay is offline.
		FileSystem.Data.WriteAllText( Live, "off" );
		// The relay acknowledges by removing this marker after purging its own in-flight state.
		// A rapid off/on switch or relay restart must not resurrect an old gzip.
		FileSystem.Data.WriteAllText( Withdrawal, "off" );
		Purge( Inbox );
		Purge( Queue );
		_off = true;
	}

	static void Purge( string folder )
	{
		if ( !FileSystem.Data.DirectoryExists( folder ) ) return;
		foreach ( var file in FileSystem.Data.FindFile( folder, "*", false ) ) FileSystem.Data.DeleteFile( folder + "/" + file );
	}

	bool Check( long now, bool force )
	{
		try
		{
			if ( !Host() || _script.State.IsMigrated || !_script.Enabled( "" ) ) { Close( false ); return false; }
			if ( !force && now < _next && (_wire is null || now < _until) ) return _wire is not null;
			var renew = now >= _next;
			if ( renew ) _next = now + 1000;
			if ( _script.State.Settings.Registry.Value( _optOut ) != "false" )
			{
				if ( !_preview && !_off ) Withdraw();
				return false;
			}
			_off = false;
			if ( !FileSystem.Data.FileExists( Grant ) || FileSystem.Data.FileSize( Grant ) > 1024 || FileSystem.Data.FileExists( Withdrawal ) ) { Close( false ); return false; }
			var grant = SuperuserJson.Parse( FileSystem.Data.ReadAllText( Grant ) );
			var text = new SuperuserRemoteNativeText();
			if ( !FileSystem.Data.FileExists( Ipc ) || FileSystem.Data.FileSize( Ipc ) != 64
				|| !SBTrainingWire.Accepts( text, FileSystem.Data.ReadAllText( Ipc ), grant, now, _script.Registry,
					_script.Program.Id, _script.Program.Version, _script.ReleaseBuild, _script.ReleaseHash ) )
			{
				Close( false );
				return false;
			}
			var epoch = grant["epoch"].GetValue<string>();
			var scope = grant["scope"].GetValue<string>();
			if ( _epoch != epoch || _scope != scope ) Close( false );
			if ( _wire is null )
			{
				_epoch = epoch;
				_scope = scope;
				_session = Guid.NewGuid().ToString( "N" );
				if ( !_preview ) FileSystem.Data.WriteAllText( Owner, _script.Program.Id );
				_wire = new SBTrainingWire( text, grant["salt"].GetValue<string>(), SuperuserReplayMap.Key( Game.ActiveScene ), Game.Ident ?? "" );
				renew = true;
			}
			_until = Math.Min( grant["expires"].GetValue<long>(), grant["stamp"].GetValue<long>() + 3000 );
			if ( renew && !_preview )
			{
				if ( _script.Starting ) FileSystem.Data.WriteAllText( Owner, _script.Program.Id );
				FileSystem.Data.WriteAllText( Live, Heartbeat( now, "active" ) );
			}
			return true;
		}
		catch ( Exception ) { Close( false ); return false; }
	}

	// A motion observer beginning with this side-effect-free early return has no work
	// off relay. Never skip an arbitrary expression, a later guard or a command.
	public static bool Guarded( SBHandler handler )
	{
		if ( handler.Name != "motion.sample" && handler.Name != "motion.tick" || handler.Body.Count == 0 ) return false;
		var first = handler.Body[0];
		if ( first.Op != "if" || first.Body.Count != 1 || first.Body[0].Op != "return" ) return false;
		var test = first.Children[0];
		if ( test.Op == "binary" && test.Name == "||" )
		{
			var setting = test.Children[0];
			if ( setting.Op != "host" || !setting.Name.StartsWith( "settings." ) || setting.Type != "bool" ) return false;
			test = test.Children[1];
		}
		return test.Op == "unary" && test.Name == "!" && test.Children[0].Op == "host" && test.Children[0].Name == "training.enabled";
	}

	public static bool Available( SBInstance script )
	{
		var host = Current( script );
		return host is not null && Allowed( host, Now() );
	}

	static bool Allowed( SBTrainingHost host, long now ) =>
		host is not null && host._wire is not null && now < host._until && Host() && !host._script.State.IsMigrated;

	public static SBValue Call( SBInstance script, string name, List<SBValue> args )
	{
		var host = Current( script );
		var now = Now();
		// No filesystem access in motion callbacks. Settings changes invalidate synchronously.
		var allowed = Allowed( host, now );
		if ( name == "training.epoch" ) return SBDataValue.Text( allowed ? host._session : "" );
		if ( name == "training.enabled" ) return SBDataValue.Bool( allowed );
		if ( !allowed || !host._limit.Allow( "rows", RealTime.NowDouble, 1 ) ) return SBDataValue.Bool( false );
		try
		{
			if ( name == "training.submit" ) return SBDataValue.Bool( host.Submit( now, args ) );
			if ( name == "training.outcome" ) return SBDataValue.Bool( host.Outcome( now, args[0].Text, args[1].Text ) );
		}
		catch ( Exception ) { /* No file contents, commands, or raw values in diagnostics. */ }
		return SBDataValue.Bool( false );
	}

	bool Submit( long now, List<SBValue> args )
	{
		var player = SBMotion.Resolve( _script, args[0] );
		if ( player is null || player.IsDedicatedServer ) return false;
		var id = SuperuserHostState.PlayerId( player );
		var entry = args[1].Text;
		if ( entry != "" )
		{
			var item = _script.Evidence?.Find( entry );
			if ( item is null || SBEvidenceJournal.Get( item, "target" ) != id || _entries.Contains( entry ) ) return false;
		}
		if ( !Write( _wire.Sample( now, id, entry, args[2].Text, args[3].Text, args[4].Text, args[5].Text, args[6].Text, args[7].Text ) ) ) return false;
		if ( entry != "" )
		{
			if ( _entries.Count == 128 ) _entries.RemoveAt( 0 );
			_entries.Add( entry );
		}
		return true;
	}

	bool Outcome( long now, string entry, string decision )
	{
		if ( !_script.IsCommand || !_entries.Contains( entry ) ) return false;
		var actor = SBMotion.Visible( _script, _script.Caller );
		var state = _script.State;
		if ( actor is null || !state.IsStaff( actor ) || !state.Has( actor, _script.Permission ) || !state.Has( actor, SuperuserPermissions.AuditRead ) ) return false;
		var item = _script.Evidence?.Find( entry );
		if ( item is null || SBEvidenceJournal.Get( item, "reviewer" ) != actor || SBEvidenceJournal.Get( item, "status" ) != decision ) return false;
		if ( decision == "confirmed_ban" && (!state.Has( actor, SuperuserPermissions.Ban ) || SBEvidenceJournal.Get( item, "ban" ) == "") ) return false;
		if ( !Write( _wire.Outcome( now, entry, decision ) ) ) return false;
		_entries.Remove( entry );
		return true;
	}

	bool Write( string fields )
	{
		if ( fields is null ) return false;
		var text = "{\"scope\":\"" + _scope + "\",\"session\":\"" + _session + "\"," + fields + "}\n";
		// A single host writes ASCII, one complete line per file. The relay moves only finished
		// lines. Its durable FIFO reserves this 64 * 16 KiB mailbox inside the overall ceiling.
		if ( text.Length > 16384 || _waiting.Count >= 64 ) return false;
		_waiting.Add( text );
		return true;
	}

	void Drain( int count )
	{
		if ( _waiting.Count == 0 ) return;
		try
		{
			var slots = 64;
			foreach ( var file in FileSystem.Data.FindFile( Inbox, "i-*.row", false ) ) if ( --slots <= 0 ) return;
			while ( slots-- > 0 && count-- > 0 && _waiting.Count > 0 )
			{
				_serial = Math.Max( _serial + 1, DateTime.UtcNow.Ticks );
				var path = Inbox + "/i-" + _serial + ".row";
				if ( FileSystem.Data.FileExists( path ) ) return;
				FileSystem.Data.WriteAllText( path, _waiting[0] );
				_waiting.RemoveAt( 0 );
			}
		}
		catch ( Exception ) { /* Retain the bounded queue until the next tick. */ }
	}
}
