/// <summary>
/// Remote storage's state machine, engine-free: what to ask the service next and what its answers mean. The host
/// takes requests with <see cref="TakeOutgoing"/>, sends them, hands each back with <see cref="Heard"/>, calls
/// <see cref="Tick"/> once a frame and passes on <see cref="TakeNotice"/>. The sync keeps no callback; it writes only
/// its own files (remote.cfg, remote.pending, each with a .bak; remote.restore) through the store it was given.
/// - Connect: cfg saved with on:false, session/init. An empty service is claimed (mode=reset) and every mirrored record
///   uploaded, the last batch marked complete, then counts compared with a fresh init: equal turns remote storage on.
///   A service holding records waits in "choose" for Upload or Restore; one this server was filling (writer mine, not
///   complete) has its upload resumed.
/// - In use: pending paths go out in batches; a <c>seq</c> refusal runs init and continues above the service's number;
///   a <c>writer</c> refusal pauses (another server took over); no answer keeps the changes and backs off. A failure
///   while in use is tried again after 5 minutes.
/// - Restore: session/claim mode=take first (the old writer's pushes stop), then records pulled page by page into the
///   staged file (<see cref="SuperuserRemotePull"/>); on:true, "restart". Nothing is pushed from the start of a restore
///   until the restart that loads it.
/// </summary>
public sealed class SuperuserRemoteSync
{
	public static readonly int MostFailsBeforeOn = 5;
	public static readonly int MostInFlight = 4;
	public static readonly double QuietWarningSeconds = 600.0;
	public static readonly double StallSeconds = 60.0;
	public static readonly double FailedRetrySeconds = 300.0;
	/// <summary>How far ahead of this server's clock a service's change number may be (its own clock window).</summary>
	public static readonly long MostAheadMs = 300000;

	SuperuserStore _files;
	SuperuserRemoteText _text;
	SuperuserRemoteBackoff _backoff = new SuperuserRemoteBackoff();
	List<SuperuserRemoteRequest> _outbox = new List<SuperuserRemoteRequest>();
	HashSet<int> _open = new HashSet<int>();
	List<SuperuserRemoteNotice> _notices = new List<SuperuserRemoteNotice>();
	HashSet<string> _warned = new HashSet<string>();
	int _nextId;
	string _step = "";
	string _after = "";
	bool _retry;
	int _stepFails;
	bool _upload;
	bool _needComplete;
	bool _verify;
	bool _differs;
	bool _pendingLost;
	bool _piecesAgain;
	bool _seqAgain;
	string _broken = "";
	double _clock;
	double _active;
	double _nextTest;
	int _testId;
	public string Test { get; private set; } = "";
	double _failedAt = -1.0;
	// A restore stopped part way: nothing is sent again until the owner chooses (Restore, Upload, Retry or Connect)
	bool _restoreStopped;
	long _claimBytes;
	SuperuserRemoteBatch _batch;
	int _mostRecords = SuperuserRemoteBatch.MostRecords;
	SuperuserRemotePull _pull;

	public SuperuserRemoteSync( SuperuserStore files, SuperuserRemoteText text )
	{
		_files = files;
		_text = text;
	}

	/// <summary>The cfg file's contents; null while remote storage is off.</summary>
	public SuperuserRemoteConfig Config { get; private set; }
	public SuperuserRemotePending Pending { get; private set; } = new SuperuserRemotePending();
	public string State { get; private set; } = "off";
	public string Error { get; private set; } = "";
	public string Code { get; private set; } = "";
	public string Service { get; private set; } = "";
	/// <summary>none, mine or other.</summary>
	public string Writer { get; private set; } = "none";
	public long RemoteRecords { get; private set; }
	public long RemoteBytes { get; private set; }
	public bool RemoteComplete { get; private set; } = true;
	public int Done { get; private set; }
	public int Total { get; private set; }
	/// <summary>Unix seconds of the last answered request, 0 for never.</summary>
	public long LastOk { get; private set; }
	public int LatencyMs { get; private set; } = -1;

	/// <summary>Whether record changes must be marked pending now (also while a restore is read, so a failed one loses nothing).</summary>
	public bool Tracking => Config is not null && (Config.On || _upload) && State != "restart";

	/// <summary>Whether a request is waiting, on its way or due again.</summary>
	public bool Busy => _open.Count > 0 || _outbox.Count > 0 || _retry || _step != "";

	public SuperuserRemoteRequest TakeOutgoing()
	{
		if ( _outbox.Count == 0 ) return null;
		var request = _outbox[0];
		_outbox.RemoveAt( 0 );
		return request;
	}

	public SuperuserRemoteNotice TakeNotice()
	{
		if ( _notices.Count == 0 ) return null;
		var notice = _notices[0];
		_notices.RemoveAt( 0 );
		return notice;
	}

	/// <summary>
	/// Starts from the files a running server left: each of remote.cfg's copies, then remote.pending's (file, then .bak).
	/// No readable cfg: remote storage stays off but says so (<see cref="Problem"/>). No readable change list: it starts
	/// empty and the copies are taken to differ. Null, or why remote storage can't start.
	/// </summary>
	public string Load( List<string> configTexts, List<string> pendingTexts )
	{
		for ( var i = 0; i < configTexts.Count && Config is null; i++ )
		{
			try { Config = SuperuserRemoteConfig.Read( configTexts[i] ); }
			catch ( Exception ) { Config = null; }
		}
		if ( Config is null )
		{
			_broken = "Remote storage's settings on this server can't be read. Connect again in Storage.";
			SetState( "failed", _broken, "" );
			return _broken;
		}
		Pending = new SuperuserRemotePending();
		_pendingLost = pendingTexts.Count > 0;
		for ( var i = 0; i < pendingTexts.Count && _pendingLost; i++ )
		{
			try
			{
				Pending = SuperuserRemotePending.Read( pendingTexts[i] );
				_pendingLost = false;
			}
			catch ( Exception ) { Pending = new SuperuserRemotePending(); }
		}
		Begin( "boot" );
		return null;
	}

	/// <summary>Connects to a new address with a key (both checked here). Keeps this server's id when it had one. Null, or why not.</summary>
	public string Connect( string url, string key, string id, long nowMs )
	{
		var problem = SuperuserRemoteAddress.Problem( url ) ?? SuperuserRemoteAddress.KeyProblem( key );
		if ( problem is not null ) return problem;
		if ( !SuperuserRemoteConfig.IsId( id ) ) return "This server's id isn't valid.";
		if ( State == "restart" ) return "A restore is waiting for a restart. Disconnect to drop it.";
		if ( Busy && Config is not null ) return "Remote storage is busy. Wait for it, or disconnect first.";
		var config = new SuperuserRemoteConfig();
		config.Url = SuperuserRemoteAddress.Tidy( url );
		config.Key = key;
		config.Id = Config is not null ? Config.Id : id;
		config.Seq = Config is not null ? Config.Seq : 0;
		var failed = SuperuserRemoteCopies.Write( _files, SuperuserRemotePaths.Config, config.Text() );
		if ( failed is not null ) return "Couldn't save superuser/private/remote.cfg: " + failed;
		_restoreStopped = false;
		Config = config;
		LastOk = 0;
		LatencyMs = -1;
		Pending = new SuperuserRemotePending();
		_broken = "";
		_upload = false;
		_needComplete = false;
		_verify = false;
		_differs = false;
		_pendingLost = false;
		SuperuserRemoteCopies.Remove( _files, SuperuserRemotePaths.Pending );
		Begin( "connect" );
		return null;
	}

	/// <summary>Remote storage starts paused: a staged restore was refused when the store loaded (<paramref name="why"/>).</summary>
	public void RestoreRefused( string why )
	{
		Pause( "The restore was refused: " + why + " This server runs on its data from before the restore. Use Upload or Restore to go on.", "restore" );
	}

	void Begin( string step )
	{
		Test = "";
		_testId = 0;
		_open.Clear();
		_outbox.Clear();
		_batch = null;
		_pull = null;
		_retry = false;
		_stepFails = 0;
		_failedAt = -1.0;
		_backoff.Answered();
		SetState( "connecting", "", "" );
		_step = step;
		SendInit();
	}

	/// <summary>Replaces the remote copy with this server's records. Null, or why not now.</summary>
	public string Upload( long nowMs )
	{
		var refused = Ready( "upload" );
		if ( refused is not null ) return refused;
		_restoreStopped = false;
		_upload = false;
		_verify = false;
		_differs = false;
		_step = "reset";
		SendClaim( "reset", nowMs );
		return null;
	}

	/// <summary>Stages the remote copy to replace this server's records at the next start. Null, or why not now.</summary>
	public string Restore( long nowMs )
	{
		var refused = Ready( "restore" );
		if ( refused is not null ) return refused;
		if ( !RemoteComplete ) return "The remote copy isn't complete, so it can't be restored. Upload to it from a server that has the data.";
		_restoreStopped = false;
		_upload = false;
		_verify = false;
		Done = 0;
		Total = (int)Math.Min( RemoteRecords, 1000000L );
		SetState( "restoring", "", "" );
		_step = "take";
		SendClaim( "take", nowMs );
		return null;
	}

	string Ready( string action )
	{
		if ( Config is null ) return $"Remote storage isn't connected. Connect first, then {action}.";
		if ( State == "connecting" || State == "uploading" || State == "restoring" || _step != "" || _open.Count > 0 )
			return "Remote storage is busy. Wait until it finishes.";
		if ( State == "restart" ) return "A restore is waiting. Restart the server to use it.";
		return null;
	}

	/// <summary>One read-only init. Never enter the normal init/claim path, even with an empty database.</summary>
	public string TestConnection()
	{
		if ( Config is null ) return "Remote storage isn't connected.";
		if ( Busy ) return "Remote storage is busy. Wait until it finishes.";
		if ( _clock < _nextTest ) return "Wait five seconds between connection tests.";
		_nextTest = _clock + 5.0;
		Test = "testing";
		SendInit();
		_testId = _nextId;
		return null;
	}

	/// <summary>Tries again after a failure, a pause or while the service doesn't answer. Null, or why not.</summary>
	public string Retry()
	{
		if ( Config is null ) return "Remote storage isn't connected.";
		if ( State != "failed" && State != "paused" && State != "pending" ) return "Remote storage has nothing to retry.";
		if ( _restoreStopped ) return "The restore didn't finish. Use Restore to try again, or Upload to keep this server's records.";
		Begin( Config.On ? "boot" : "connect" );
		return null;
	}

	/// <summary>Forgets the address, key and change list (deletes the cfg, pending and staged files and their copies). Remote and local data stay.</summary>
	public string Disconnect()
	{
		// Every file is tried, whatever an earlier one did; the first problem is the one reported
		var config = SuperuserRemoteCopies.Remove( _files, SuperuserRemotePaths.Config );
		var pending = SuperuserRemoteCopies.Remove( _files, SuperuserRemotePaths.Pending );
		var staged = _files.Delete( SuperuserRemotePaths.Restore ) ? null : "Couldn't delete " + SuperuserRemotePaths.Restore + ".";
		var failed = config ?? pending ?? staged;
		Config = null;
		Pending = new SuperuserRemotePending();
		Test = "";
		_testId = 0;
		_open.Clear();
		_outbox.Clear();
		_batch = null;
		_pull = null;
		_step = "";
		_retry = false;
		_upload = false;
		_needComplete = false;
		_verify = false;
		_differs = false;
		_broken = "";
		Service = "";
		Writer = "none";
		RemoteRecords = 0;
		RemoteBytes = 0;
		RemoteComplete = true;
		Done = 0;
		Total = 0;
		SetState( "off", "", "" );
		return failed;
	}

	/// <summary>Once a frame: retries a failed step when the backoff allows, sends batch pieces, starts the next batch or check.</summary>
	public void Tick( SuperuserRemoteTable table, double clock, long nowMs )
	{
		_clock = clock;
		if ( Config is null ) return;
		// Never after a restore that stopped: this server is the writer by then, and going on would send its records
		// over the copy the owner meant to bring here
		if ( State == "failed" && Config.On && !_restoreStopped && _failedAt >= 0.0 && clock - _failedAt >= FailedRetrySeconds )
		{
			Begin( "boot" );
			return;
		}
		if ( Stalled( clock ) ) return;
		if ( _retry )
		{
			if ( !_backoff.MayStart( clock ) ) return;
			_retry = false;
			Resend( nowMs );
			return;
		}
		if ( _step == "page" )
		{
			Page( nowMs );
			return;
		}
		if ( _step == "push" )
		{
			PushMore( clock );
			return;
		}
		if ( _step != "" || _open.Count > 0 ) return;
		Idle( table, nowMs );
	}

	// Nothing on its way: the next batch (also the empty last one of a full upload), else the count check after one
	void Idle( SuperuserRemoteTable table, long nowMs )
	{
		if ( !(Config.On || _upload) || Writer != "mine" ) return;
		if ( State != "synced" && State != "pending" && State != "uploading" ) return;
		if ( Pending.All && !_differs )
		{
			// The change list overflowed: nothing can be sent piecemeal any more until a full upload
			_differs = true;
			SetState( "pending", "Too many changes waited to list them. Everything is sent again at the next start, or now with Upload.", "" );
			return;
		}
		if ( Pending.Count > 0 || _needComplete )
		{
			StartBatch( table, nowMs );
			return;
		}
		if ( !_verify ) return;
		_verify = false;
		_step = "verify";
		SendInit();
	}

	// A step with nothing on its way for a minute (an answer that never asked for more): it counts as a failure and goes again
	bool Stalled( double clock )
	{
		if ( _step == "" || _step == "page" || _open.Count > 0 || _retry || !_backoff.MayStart( clock ) || clock - _active < StallSeconds ) return false;
		_active = clock;
		_backoff.Missed( clock );
		if ( _step == "push" && _batch is not null ) _batch.Again();
		else if ( _step != "push" ) _retry = true;
		return true;
	}

	/// <summary>
	/// Why owners should look at remote storage now ("" when all is well): settings that can't be read, paused, failed or
	/// differing while in use, records it can't carry (<paramref name="skipped"/>), or no answer for 10 minutes.
	/// </summary>
	public string Problem( double clock, long skipped )
	{
		if ( _broken != "" ) return _broken;
		if ( Config is null ) return "";
		if ( State == "paused" ) return Error;
		if ( Config.On && (State == "failed" || (State == "pending" && _differs)) ) return Error;
		if ( Config.On && _backoff.FailingSince >= 0.0 && clock - _backoff.FailingSince >= QuietWarningSeconds )
			return "The storage service hasn't answered for 10 minutes. Changes wait on this server and are sent when it answers.";
		if ( Config.On && skipped > 0 )
			return $"{skipped} record(s) are larger than the service accepts (1,000,000 bytes) or hold a character it can't store. They stay on this server only.";
		return "";
	}

	void SendInit()
	{
		Send( "init", "session/init", "w=" + Config.Id, 0, -1 );
	}

	void SendClaim( string mode, long nowMs )
	{
		var u = Config.NextU( nowMs );
		if ( !SaveConfig() ) return;
		Send( "claim", "session/claim", "w=" + Config.Id + "&u=" + u + "&mode=" + mode, u, -1 );
	}

	void SendPull()
	{
		Send( "pull", "records/pull", "w=" + Config.Id + "&a=" + _pull.After, 0, -1 );
	}

	void Send( string kind, string op, string query, long u, int piece )
	{
		var request = new SuperuserRemoteRequest();
		request.Id = ++_nextId;
		request.Kind = kind;
		request.Op = op;
		request.Query = query;
		request.U = u;
		request.Piece = piece;
		_open.Add( request.Id );
		_outbox.Add( request );
		_active = _clock;
	}

	void Resend( long nowMs )
	{
		switch ( _step )
		{
			case "connect":
			case "boot":
			case "verify":
			case "reseq":
				SendInit();
				return;
			case "reset":
				SendClaim( "reset", nowMs );
				return;
			case "take":
				SendClaim( "take", nowMs );
				return;
			case "pull":
				SendPull();
				return;
		}
	}

	void StartBatch( SuperuserRemoteTable table, long nowMs )
	{
		var batch = SuperuserRemoteBatch.Build( Pending, table, _text, _mostRecords, _needComplete );
		for ( var tries = 0; tries < 12 && batch.Pieces.Count > SuperuserRemoteBatch.MostPieces && batch.Records > 1; tries++ )
		{
			_mostRecords = Math.Max( 1, batch.Records / 2 );
			batch = SuperuserRemoteBatch.Build( Pending, table, _text, _mostRecords, _needComplete );
		}
		for ( var i = 0; i < batch.Skipped.Count; i++ ) TooLarge( batch.Skipped[i] );
		if ( batch.Pieces.Count > SuperuserRemoteBatch.MostPieces )
		{
			// One record whose escaped text needs more pieces than a batch may have: it stays local
			for ( var i = 0; i < batch.Paths.Count; i++ ) TooLarge( batch.Paths[i] );
			DropAll( batch );
			return;
		}
		if ( batch.Records == 0 && !batch.Complete )
		{
			DropAll( batch );
			return;
		}
		batch.U = Config.NextU( nowMs );
		if ( !SaveConfig() ) return;
		_batch = batch;
		_step = "push";
		_active = _clock;
	}

	void DropAll( SuperuserRemoteBatch batch )
	{
		for ( var i = 0; i < batch.Paths.Count; i++ ) Pending.Drop( batch.Paths[i], batch.Stamps[i] );
		SavePending();
	}

	void TooLarge( string path )
	{
		if ( !_warned.Add( path ) || _warned.Count > 1000 ) return;
		Tell( "warn", "", "", $"Remote storage left out {path}: it is larger than the service accepts (1,000,000 bytes) or holds a character it can't store. It stays on this server only." );
	}

	// The pieces before the last go out as they may (up to 4 on their way, one at a time while failing); the last once
	// every other piece is acknowledged
	void PushMore( double clock )
	{
		var batch = _batch;
		if ( batch is null || !_backoff.MayStart( clock ) ) return;
		var limit = _backoff.Fails > 0 ? 1 : MostInFlight;
		var last = batch.Pieces.Count - 1;
		for ( var i = 0; i < last && _open.Count < limit; i++ )
		{
			if ( batch.States[i] != 0 ) continue;
			batch.States[i] = 1;
			SendPiece( batch, i );
		}
		if ( _open.Count > 0 || batch.States[last] != 0 || !batch.ReadyForLast() ) return;
		batch.States[last] = 1;
		SendPiece( batch, last );
	}

	void SendPiece( SuperuserRemoteBatch batch, int index )
	{
		var query = "w=" + Config.Id + "&u=" + batch.U + "&i=" + index + "&c=" + batch.Pieces.Count + "&d=" + batch.Pieces[index];
		Send( "push", "records/push", query, batch.U, index );
	}

	/// <summary>The answer to a request this sync made (<see cref="SuperuserRemoteRequest.Answer"/>, "" when nothing came).</summary>
	public void Heard( SuperuserRemoteRequest request, SuperuserRemoteTable table, double clock, long nowMs )
	{
		_clock = clock;
		if ( Config is null || !_open.Remove( request.Id ) ) return;
		_active = clock;
		var reply = SuperuserRemoteReply.Read( request.Answer, request.Kind );
		if ( request.Id == _testId )
		{
			_testId = 0;
			Test = reply.Readable && reply.Ok ? "ok" : "failed";
			LatencyMs = reply.Readable ? request.LatencyMs : -1;
			if ( Test == "ok" ) LastOk = nowMs / 1000;
			return;
		}
		// The last piece must apply the batch: "stored" for it is no answer the protocol gives
		var lastPiece = request.Kind == "push" && _batch is not null && request.U == _batch.U && request.Piece == _batch.Pieces.Count - 1;
		if ( !reply.Readable || (reply.Ok && lastPiece && !reply.Done) )
		{
			Missed( request, reply.Readable ? "answer" : reply.Code, clock );
			return;
		}
		_backoff.Answered();
		_stepFails = 0;
		LastOk = nowMs / 1000;
		LatencyMs = request.LatencyMs;
		if ( !reply.Ok )
		{
			Refused( request, reply, clock, nowMs );
			return;
		}
		if ( State == "pending" && !_differs ) SetState( "synced", "", "" );
		Answered( request, reply, table, nowMs );
	}

	void Answered( SuperuserRemoteRequest request, SuperuserRemoteReply reply, SuperuserRemoteTable table, long nowMs )
	{
		switch ( request.Kind )
		{
			case "init":
				Initialized( reply, table, nowMs );
				return;
			case "claim":
				_seqAgain = false;
				Claimed( reply, table, nowMs );
				return;
			case "push":
				Pushed( request, reply );
				return;
			case "pull":
				Pulled( reply );
				return;
		}
	}

	// Nothing came, or nothing readable: keep everything and try again later. While connecting that is the end of it;
	// before remote storage is on, a few tries; once on, for as long as it takes
	void Missed( SuperuserRemoteRequest request, string code, double clock )
	{
		_backoff.Missed( clock );
		if ( request.Kind == "push" )
		{
			if ( _batch is not null && request.U == _batch.U && request.Piece >= 0 && request.Piece < _batch.States.Count ) _batch.States[request.Piece] = 0;
		}
		else _retry = true;
		var sentence = code == "answer"
			? "The storage service sent an answer this server can't read. Check the address."
			: "The storage service didn't answer. Check the address and that the service is running.";
		if ( _step == "connect" )
		{
			Fail( sentence, code );
			return;
		}
		if ( !Config.On || State == "restoring" )
		{
			_stepFails++;
			if ( _stepFails >= MostFailsBeforeOn ) Fail( sentence, code );
			return;
		}
		if ( State == "synced" || State == "pending" || State == "connecting" )
			SetState( "pending", code == "answer" ? sentence : "The storage service isn't answering. Changes wait on this server and are sent when it answers.", code );
	}

	void Refused( SuperuserRemoteRequest request, SuperuserRemoteReply reply, double clock, long nowMs )
	{
		switch ( reply.Code )
		{
			case "seq":
				SeqRefused( reply, clock, nowMs );
				return;
			case "writer":
				Pause( "Another server now writes to the remote database. This server keeps its changes here and stops sending them.", "writer" );
				return;
			case "busy":
				_backoff.Missed( clock );
				if ( request.Kind == "push" && _batch is not null && request.Piece >= 0 && request.Piece < _batch.States.Count ) _batch.States[request.Piece] = 0;
				else if ( request.Kind != "push" ) _retry = true;
				return;
			case "pieces":
				if ( request.Kind != "push" || _batch is null ) break;
				PiecesLost( clock, nowMs );
				return;
			case "size":
				if ( request.Kind != "push" || _batch is null ) break;
				Shrink();
				return;
		}
		Fail( reply.Error != "" ? reply.Error : Explain( reply.Code ), reply.Code );
	}

	// The change number was taken: init, then go on above the service's number. A number more than the clock window
	// ahead is refused (it would make every later change "clock"); a second refusal in a row waits for the backoff
	void SeqRefused( SuperuserRemoteReply reply, double clock, long nowMs )
	{
		if ( !Ahead( reply.Seq, nowMs ) ) return;
		if ( reply.Seq > Config.Seq ) Config.Seq = reply.Seq;
		if ( !SaveConfig() ) return;
		Restart( "reseq" );
		if ( _seqAgain )
		{
			_backoff.Missed( clock );
			_retry = true;
			return;
		}
		_seqAgain = true;
		SendInit();
	}

	// False (and failed) when a service's change number is too far ahead of this server's clock to take
	bool Ahead( long seq, long nowMs )
	{
		if ( seq <= nowMs + MostAheadMs ) return true;
		Fail( "The storage service's change number is more than five minutes ahead of this server's clock. Check the clocks of both.", "clock" );
		return false;
	}

	// The service lost part of the batch: it goes again whole with a new number; a second loss in a row is a failure
	// (backed off, and counted before remote storage is on)
	void PiecesLost( double clock, long nowMs )
	{
		_open.Clear();
		if ( _piecesAgain )
		{
			_piecesAgain = false;
			_backoff.Missed( clock );
			if ( !Config.On && ++_stepFails >= MostFailsBeforeOn )
			{
				Fail( "The storage service keeps losing parts of the upload.", "pieces" );
				return;
			}
		}
		else _piecesAgain = true;
		_batch.Again();
		_batch.U = Config.NextU( nowMs );
		SaveConfig();
	}

	// After a seq refusal: drop what is on its way and run init; the step goes on above the service's number
	void Restart( string step )
	{
		_open.Clear();
		_outbox.Clear();
		if ( _step != "reseq" ) _after = _step;
		_step = step;
		if ( _batch is not null ) _batch.Again();
	}

	void Shrink()
	{
		var batch = _batch;
		_batch = null;
		_step = "";
		_open.Clear();
		if ( batch.Records > 1 )
		{
			_mostRecords = Math.Max( 1, batch.Records / 2 );
			return;
		}
		for ( var i = 0; i < batch.Paths.Count; i++ ) TooLarge( batch.Paths[i] );
		DropAll( batch );
	}

	static string Explain( string code )
	{
		switch ( code )
		{
			case "auth": return "The storage service refused the access key. Check the key and connect again.";
			case "setup": return "The storage service has no usable access key set (32 to 128 letters, digits and - . _ ~ + / =).";
			case "clock": return "This server's clock is more than five minutes away from the storage service's.";
			case "bad": return "The storage service refused a request as malformed.";
		}
		return "The storage service refused the request.";
	}

	void Initialized( SuperuserRemoteReply reply, SuperuserRemoteTable table, long nowMs )
	{
		Remember( reply );
		if ( !Ahead( reply.Seq, nowMs ) ) return;
		if ( reply.Seq > Config.Seq )
		{
			Config.Seq = reply.Seq;
			if ( !SaveConfig() ) return;
		}
		var step = _step;
		_step = "";
		switch ( step )
		{
			case "connect":
				Found( table, nowMs );
				return;
			case "boot":
				if ( !Config.On ) Found( table, nowMs );
				else Booted( table, nowMs );
				return;
			case "verify":
				Verified( table );
				return;
			case "reseq":
				Reseq( nowMs );
				return;
		}
	}

	// After the init a seq refusal asked for: the step that was refused goes on, a batch with a new number
	void Reseq( long nowMs )
	{
		_step = _after;
		if ( _step != "push" )
		{
			Resend( nowMs );
			return;
		}
		if ( Writer != "mine" )
		{
			Pause( "Another server now writes to the remote database. This server keeps its changes here and stops sending them.", "writer" );
			return;
		}
		if ( _batch is null )
		{
			_step = "";
			return;
		}
		_batch.U = Config.NextU( nowMs );
		SaveConfig();
	}

	void Remember( SuperuserRemoteReply reply )
	{
		Service = reply.Service;
		RemoteRecords = reply.Records;
		RemoteBytes = reply.Bytes;
		RemoteComplete = reply.Complete;
		Writer = reply.Writer == "" ? "none" : reply.Writer == Config.Id ? "mine" : "other";
	}

	// The service answered a connect: empty is filled from here, an upload of ours that stopped goes on, anything else
	// waits for the owner's choice
	void Found( SuperuserRemoteTable table, long nowMs )
	{
		if ( RemoteRecords == 0 )
		{
			_step = "reset";
			SendClaim( "reset", nowMs );
			return;
		}
		if ( Writer == "mine" && !RemoteComplete && !Thin( table.Mirrored() ) )
		{
			FullUpload( table );
			return;
		}
		SetState( "choose", "", "" );
	}

	// Whether this server holds nothing, or under half the records the remote copy does
	bool Thin( long[] local ) => RemoteRecords > 0 && (local[0] == 0 || local[0] * 2 < RemoteRecords);

	void Booted( SuperuserRemoteTable table, long nowMs )
	{
		if ( Writer == "other" )
		{
			Pause( "Another server now writes to the remote database. This server keeps its changes here and stops sending them.", "writer" );
			return;
		}
		var local = table.Mirrored();
		// Nothing is sent by itself from a server that holds far less than the remote copy (a lost or new disk with the
		// old settings): the owner chooses which side is right
		if ( Thin( local ) )
		{
			_differs = true;
			SetState( "pending", "This server holds far fewer records than the remote copy. Use Restore to bring them here, or Upload to replace the remote copy.", "" );
			return;
		}
		if ( (Pending.All || !RemoteComplete) && Writer == "mine" )
		{
			// Too many changes waited to list them, or an upload of ours stopped: everything is sent again over what is
			// there. Never a reset by itself: the copy stays restorable while it runs, and the count check afterwards
			// tells the owner when records deleted here are still there
			FullUpload( table );
			return;
		}
		if ( Writer == "none" || _pendingLost || (Pending.Count == 0 && (local[0] != RemoteRecords || local[1] != RemoteBytes)) )
		{
			_differs = true;
			SetState( "pending", "The remote copy differs from this server. Use Upload to resend everything.", "" );
			return;
		}
		_differs = false;
		SetState( "synced", "", "" );
	}

	// Every mirrored record pending, the last batch marked complete, then the count check (a new upload after the claim,
	// or one of ours the service still calls incomplete)
	void FullUpload( SuperuserRemoteTable table )
	{
		var paths = new List<string>();
		table.Paths( paths );
		var mirrored = new List<string>();
		var held = new HashSet<string>();
		for ( var i = 0; i < paths.Count; i++ )
		{
			if ( !SuperuserRemotePaths.IsMirrored( paths[i] ) ) continue;
			mirrored.Add( paths[i] );
			held.Add( paths[i] );
		}
		// Records deleted here since they were sent still wait as deletes: they are kept, after everything else
		var gone = new List<string>();
		for ( var i = 0; i < Pending.Count; i++ )
			if ( !held.Contains( Pending.At( i ) ) ) gone.Add( Pending.At( i ) );
		Pending.MarkAll( mirrored );
		for ( var i = 0; i < gone.Count; i++ ) Pending.Mark( gone[i] );
		SavePending();
		_upload = true;
		_needComplete = true;
		_verify = false;
		_differs = false;
		_pendingLost = false;
		_mostRecords = SuperuserRemoteBatch.MostRecords;
		Done = 0;
		Total = Pending.Count;
		Writer = "mine";
		SetState( "uploading", "", "" );
	}

	void Verified( SuperuserRemoteTable table )
	{
		if ( Pending.Count > 0 )
		{
			_verify = true;
			return;
		}
		var local = table.Mirrored();
		if ( local[0] != RemoteRecords || local[1] != RemoteBytes )
		{
			Fail( $"After the upload the remote copy holds {RemoteRecords} records ({RemoteBytes} bytes) and this server {local[0]} ({local[1]} bytes). Use Upload to try again.", "" );
			return;
		}
		Config.On = true;
		if ( !SaveConfig() ) return;
		_upload = false;
		_differs = false;
		SetState( "synced", "", "" );
		Tell( "audit", "upload", "success", $"Upload finished: {local[0]} records." );
	}

	void Claimed( SuperuserRemoteReply reply, SuperuserRemoteTable table, long nowMs )
	{
		Remember( reply );
		var step = _step;
		_step = "";
		if ( step == "reset" )
		{
			FullUpload( table );
			return;
		}
		if ( step != "take" ) return;
		// This server writes now: the old writer's pushes stop. The pages must all come from this seq
		Writer = "mine";
		_pull = new SuperuserRemotePull( reply.Seq, reply.Bytes );
		_step = "pull";
		SendPull();
	}

	void Pushed( SuperuserRemoteRequest request, SuperuserRemoteReply reply )
	{
		var batch = _batch;
		if ( batch is null || request.U != batch.U ) return;
		if ( !reply.Done )
		{
			if ( request.Piece >= 0 && request.Piece < batch.States.Count ) batch.States[request.Piece] = 2;
			return;
		}
		DropAll( batch );
		_piecesAgain = false;
		_seqAgain = false;
		if ( _upload ) Done = Math.Min( Total, Done + batch.Records );
		if ( batch.Complete )
		{
			_needComplete = false;
			_verify = true;
		}
		_mostRecords = SuperuserRemoteBatch.MostRecords;
		_batch = null;
		_step = "";
		_open.Clear();
	}

	// A page came: checked over the next frames (Page), then the next page or the staged file
	void Pulled( SuperuserRemoteReply reply )
	{
		var problem = _pull.Take( reply );
		if ( problem is not null )
		{
			Fail( problem, "" );
			return;
		}
		_step = "page";
	}

	void Page( long nowMs )
	{
		_active = _clock;
		var checkedPage = _pull.Step( _text, SuperuserRemotePull.CheckedAFrame );
		Done = _pull.Keys.Count;
		if ( checkedPage is null ) return;
		if ( checkedPage != "" )
		{
			Fail( checkedPage, "" );
			return;
		}
		var next = _pull.Next( _text );
		if ( next is null )
		{
			Fail( "The storage service sent an answer this server can't read. Check the address.", "answer" );
			return;
		}
		if ( next == "" )
		{
			Staged();
			return;
		}
		_step = "pull";
		SendPull();
	}

	void Staged()
	{
		_step = "";
		var pull = _pull;
		_pull = null;
		var failed = Write( SuperuserRemotePaths.Restore, SuperuserRemoteMerge.Staged( pull.Keys, pull.Values ) );
		if ( failed is not null )
		{
			Fail( "Couldn't save the restore: " + failed, "" );
			return;
		}
		if ( pull.Skipped > 0 ) Tell( "warn", "", "", $"Remote storage left out {pull.Skipped} remote record(s) it may not restore (a name it doesn't keep, or a body it can't carry)." );
		Config.On = true;
		if ( !SaveConfig() ) return;
		SetState( "restart", "", "" );
		Tell( "audit", "restore", "success", $"Restore staged: {pull.Keys.Count} records. Restart the server to use them." );
	}

	void Pause( string sentence, string code )
	{
		_open.Clear();
		_outbox.Clear();
		_batch = null;
		_pull = null;
		_step = "";
		_retry = false;
		if ( code == "writer" ) Writer = "other";
		SetState( "paused", sentence, code );
		Tell( "audit", "paused", "failed", code == "writer" ? "Remote storage paused: another server writes to the remote database." : "Remote storage paused: " + sentence );
	}

	void Fail( string sentence, string code )
	{
		if ( State == "restoring" )
		{
			_files.Delete( SuperuserRemotePaths.Restore );
			_restoreStopped = true;
			sentence += " The restore didn't finish: use Restore to try again, or Upload to keep this server's records.";
			// Kept across a restart: this server is the writer by now, and one still marked in use would send its
			// waiting changes over the copy the owner meant to bring here. Not in use, it asks again (choose)
			if ( Config is not null && Config.On )
			{
				Config.On = false;
				SuperuserRemoteCopies.Write( _files, SuperuserRemotePaths.Config, Config.Text() );
			}
		}
		_open.Clear();
		_outbox.Clear();
		_batch = null;
		_pull = null;
		_step = "";
		_retry = false;
		_upload = false;
		_verify = false;
		_failedAt = _clock;
		SetState( "failed", sentence, code );
	}

	void SetState( string state, string error, string code )
	{
		var changed = state != State || error != Error;
		State = state;
		Error = error;
		Code = code;
		if ( !changed ) return;
		var warn = state == "failed" || state == "paused" || (state == "pending" && error != "");
		Tell( warn ? "warn" : "info", "", "", Describe() );
	}

	string Describe()
	{
		switch ( State )
		{
			case "off": return "Remote storage is off.";
			case "connecting": return "Remote storage: connecting to " + SuperuserRemoteAddress.Origin( Config.Url ) + ".";
			case "choose": return $"Remote storage: the remote database already holds {RemoteRecords} records. Use storage upload to replace them, or storage restore to bring them here.";
			case "uploading": return $"Remote storage: uploading {Total} records.";
			case "synced": return "Remote storage is in use and up to date.";
			case "restoring": return "Remote storage: restoring from the remote database.";
			case "restart": return "Remote storage: the restore is ready. Restart the server to use it.";
		}
		return "Remote storage: " + Error;
	}

	void Tell( string kind, string action, string outcome, string text )
	{
		var notice = new SuperuserRemoteNotice();
		notice.Kind = kind;
		notice.Action = action;
		notice.Outcome = outcome;
		notice.Text = text;
		if ( _notices.Count < 64 ) _notices.Add( notice );
	}

	bool SaveConfig()
	{
		var failed = SuperuserRemoteCopies.Write( _files, SuperuserRemotePaths.Config, Config.Text() );
		if ( failed is null ) return true;
		Fail( "Couldn't save superuser/private/remote.cfg: " + failed, "" );
		return false;
	}

	/// <summary>Writes the change list (and its copy) if it changed. A failure only means some records may be sent again.</summary>
	public void SavePending()
	{
		if ( !Pending.IsDirty ) return;
		var failed = SuperuserRemoteCopies.Write( _files, SuperuserRemotePaths.Pending, Pending.Text() );
		if ( failed is null )
		{
			Pending.Saved();
			return;
		}
		if ( _warned.Add( "pending" ) ) Tell( "warn", "", "", "Couldn't save superuser/private/remote.pending: " + failed );
	}

	string Write( string path, string text )
	{
		var failed = _files.Write( path, text );
		if ( failed is not null ) return failed;
		return _files.Read( path ) == text ? null : "it didn't read back as written.";
	}
}
