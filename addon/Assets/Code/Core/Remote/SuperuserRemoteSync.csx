/// <summary>
/// Remote storage's state machine, engine-free: what to ask the service next and what its answers mean. The host
/// takes requests with <see cref="TakeOutgoing"/>, sends them, hands each back with <see cref="Heard"/>, calls
/// <see cref="Tick"/> once a frame and passes on <see cref="TakeNotice"/>. The sync keeps no callback; it writes only
/// its own files (remote.cfg, remote.pending, remote.restore) through the store it was given.
/// - Connect: cfg saved with on:false, session/init. An empty service is claimed (mode=reset) and every mirrored record
///   uploaded, the last batch marked complete, then counts compared with a fresh init: equal turns remote storage on.
///   A service holding records waits in "choose" for Upload or Restore.
/// - In use: pending paths go out in batches; a <c>seq</c> refusal runs init and continues above the service's number;
///   a <c>writer</c> refusal pauses (another server took over); no answer keeps the changes and backs off.
/// - Restore: session/claim mode=take first (the old writer's pushes stop), then records pulled page by page into the
///   staged file, each page's seq checked against the claim's; on:true, "restart". Nothing is pushed from the start
///   of a restore until the restart that loads it.
/// </summary>
public sealed class SuperuserRemoteSync
{
	public static readonly int MostFailsBeforeOn = 5;
	public static readonly int MostInFlight = 4;
	public static readonly long MostStagedRecords = 1000000;
	public static readonly long MostStagedChars = 400000000;
	public static readonly int MostPages = 100000;
	public static readonly double QuietWarningSeconds = 600.0;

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
	bool _verify;
	bool _differs;
	bool _piecesAgain;
	long _pullSeq = -1;
	SuperuserRemoteBatch _batch;
	int _mostRecords = SuperuserRemoteBatch.MostRecords;
	List<string> _pullKeys;
	List<string> _pullValues;
	HashSet<string> _pullSeen;
	string _pullAfter = "";
	int _pages;
	long _pullChars;
	int _pullSkipped;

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

	/// <summary>Whether record changes must be marked pending now.</summary>
	public bool Tracking => Config is not null && (Config.On || _upload) && State != "restart" && State != "restoring";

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

	/// <summary>Starts from the files a running server left (remote.cfg must exist). Null, or why it can't.</summary>
	public string Load( string configText, string pendingText )
	{
		try
		{
			Config = SuperuserRemoteConfig.Read( configText );
			Pending = SuperuserRemotePending.Read( pendingText );
		}
		catch ( Exception e )
		{
			Config = null;
			Pending = new SuperuserRemotePending();
			return e.Message;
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
		if ( Busy && Config is not null ) return "Remote storage is busy. Wait for it, or disconnect first.";
		var config = new SuperuserRemoteConfig();
		config.Url = SuperuserRemoteAddress.Tidy( url );
		config.Key = key;
		config.Id = Config is not null ? Config.Id : id;
		config.Seq = Config is not null ? Config.Seq : 0;
		Config = config;
		Pending = new SuperuserRemotePending();
		_upload = false;
		_verify = false;
		_differs = false;
		var failed = Write( SuperuserRemotePaths.Config, Config.Text() );
		if ( failed is not null )
		{
			Config = null;
			return "Couldn't save superuser/private/remote.cfg: " + failed;
		}
		_files.Delete( SuperuserRemotePaths.Pending );
		Begin( "connect" );
		return null;
	}

	void Begin( string step )
	{
		_open.Clear();
		_outbox.Clear();
		_batch = null;
		_retry = false;
		_stepFails = 0;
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
		_upload = false;
		_verify = false;
		_pullKeys = new List<string>();
		_pullValues = new List<string>();
		_pullSeen = new HashSet<string>();
		_pullAfter = "";
		_pages = 0;
		_pullChars = 0;
		_pullSkipped = 0;
		_pullSeq = -1;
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

	/// <summary>Tries again after a failure, a pause or while the service doesn't answer. Null, or why not.</summary>
	public string Retry()
	{
		if ( Config is null ) return "Remote storage isn't connected.";
		if ( State != "failed" && State != "paused" && State != "pending" ) return "Remote storage has nothing to retry.";
		Begin( Config.On ? "boot" : "connect" );
		return null;
	}

	/// <summary>Forgets the address, key and change list (deletes the cfg, pending and staged files). Remote and local data stay.</summary>
	public string Disconnect()
	{
		var failed = Remove( SuperuserRemotePaths.Config ) ?? Remove( SuperuserRemotePaths.Pending ) ?? Remove( SuperuserRemotePaths.Restore );
		Config = null;
		Pending = new SuperuserRemotePending();
		_open.Clear();
		_outbox.Clear();
		_batch = null;
		_step = "";
		_retry = false;
		_upload = false;
		_verify = false;
		_differs = false;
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
		if ( Config is null ) return;
		if ( _retry )
		{
			if ( !_backoff.MayStart( clock ) ) return;
			_retry = false;
			Resend( nowMs );
			return;
		}
		if ( _step == "push" )
		{
			PushMore( clock );
			return;
		}
		if ( _step != "" || _open.Count > 0 ) return;
		if ( !(Config.On || _upload) || Writer != "mine" ) return;
		if ( State != "synced" && State != "pending" && State != "uploading" ) return;
		if ( Pending.Count > 0 )
		{
			StartBatch( table, nowMs );
			return;
		}
		if ( !_verify ) return;
		_verify = false;
		_step = "verify";
		SendInit();
	}

	/// <summary>Why owners should look at remote storage now ("" when all is well): paused, or no answer for 10 minutes.</summary>
	public string Problem( double clock )
	{
		if ( Config is null ) return "";
		if ( State == "paused" ) return Error;
		if ( Config.On && _backoff.FailingSince >= 0.0 && clock - _backoff.FailingSince >= QuietWarningSeconds )
			return "The storage service hasn't answered for 10 minutes. Changes wait on this server and are sent when it answers.";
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
		Send( "pull", "records/pull", "w=" + Config.Id + "&a=" + _pullAfter, 0, -1 );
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
		var batch = SuperuserRemoteBatch.Build( Pending, table, _text, _mostRecords, _upload );
		for ( var tries = 0; tries < 12 && batch.Pieces.Count > SuperuserRemoteBatch.MostPieces && batch.Records > 1; tries++ )
		{
			_mostRecords = Math.Max( 1, batch.Records / 2 );
			batch = SuperuserRemoteBatch.Build( Pending, table, _text, _mostRecords, _upload );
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
		if ( Config is null || !_open.Remove( request.Id ) ) return;
		var reply = SuperuserRemoteReply.Read( request.Answer, request.Kind );
		if ( !reply.Readable )
		{
			Missed( request, reply.Code, clock );
			return;
		}
		_backoff.Answered();
		_stepFails = 0;
		LastOk = nowMs / 1000;
		if ( !reply.Ok )
		{
			Refused( request, reply, clock, nowMs );
			return;
		}
		if ( State == "pending" && !_differs ) SetState( "synced", "", "" );
		switch ( request.Kind )
		{
			case "init":
				Initialized( reply, table, nowMs );
				return;
			case "claim":
				Claimed( reply, table );
				return;
			case "push":
				Pushed( request, reply );
				return;
			case "pull":
				Pulled( reply, nowMs );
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
		if ( !Config.On )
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
				if ( reply.Seq > Config.Seq ) Config.Seq = reply.Seq;
				if ( !SaveConfig() ) return;
				Restart( "reseq" );
				SendInit();
				return;
			case "writer":
				Pause();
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
		_after = _step;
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
			case "setup": return "The storage service has no access key set, or one shorter than 32 characters.";
			case "clock": return "This server's clock is more than five minutes away from the storage service's.";
			case "bad": return "The storage service refused a request as malformed.";
		}
		return "The storage service refused the request.";
	}

	void Initialized( SuperuserRemoteReply reply, SuperuserRemoteTable table, long nowMs )
	{
		Remember( reply );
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
				Found( nowMs );
				return;
			case "boot":
				if ( !Config.On ) Found( nowMs );
				else Booted( table );
				return;
			case "verify":
				Verified( table );
				return;
			case "reseq":
				_step = _after;
				if ( _step != "push" )
				{
					Resend( nowMs );
					return;
				}
				if ( Writer != "mine" || _batch is null )
				{
					if ( Writer != "mine" ) Pause();
					else _step = "";
					return;
				}
				_batch.U = Config.NextU( nowMs );
				SaveConfig();
				return;
		}
	}

	void Remember( SuperuserRemoteReply reply )
	{
		Service = reply.Service;
		RemoteRecords = reply.Records;
		RemoteBytes = reply.Bytes;
		RemoteComplete = reply.Complete;
		Writer = reply.Writer == "" ? "none" : reply.Writer == Config.Id ? "mine" : "other";
	}

	// The service answered a connect: empty is filled from here, anything else waits for the owner's choice
	void Found( long nowMs )
	{
		if ( RemoteRecords == 0 )
		{
			_step = "reset";
			SendClaim( "reset", nowMs );
			return;
		}
		SetState( "choose", "", "" );
	}

	void Booted( SuperuserRemoteTable table )
	{
		if ( Writer == "other" )
		{
			Pause();
			return;
		}
		var local = table.Mirrored();
		if ( Writer == "none" || (Pending.Count == 0 && (local[0] != RemoteRecords || local[1] != RemoteBytes)) )
		{
			_differs = true;
			SetState( "pending", "The remote copy differs from this server. Use Upload to resend everything.", "" );
			return;
		}
		_differs = false;
		SetState( "synced", "", "" );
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

	void Claimed( SuperuserRemoteReply reply, SuperuserRemoteTable table )
	{
		Remember( reply );
		var step = _step;
		_step = "";
		if ( step == "reset" )
		{
			Pending.Clear();
			var paths = new List<string>();
			table.Paths( paths );
			for ( var i = 0; i < paths.Count; i++ )
				if ( SuperuserRemotePaths.IsMirrored( paths[i] ) ) Pending.Mark( paths[i] );
			SavePending();
			_upload = true;
			_mostRecords = SuperuserRemoteBatch.MostRecords;
			Done = 0;
			Total = Pending.Count;
			Writer = "mine";
			SetState( "uploading", "", "" );
			return;
		}
		if ( step != "take" ) return;
		// This server writes now: the old writer's pushes stop. The pages must all come from this seq
		Writer = "mine";
		_pullSeq = reply.Seq;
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
		if ( _upload ) Done = Math.Min( Total, Done + batch.Records );
		if ( batch.Complete ) _verify = true;
		_mostRecords = SuperuserRemoteBatch.MostRecords;
		_batch = null;
		_step = "";
		_open.Clear();
	}

	void Pulled( SuperuserRemoteReply reply, long nowMs )
	{
		_step = "";
		if ( !reply.Complete )
		{
			Fail( "The remote copy isn't complete, so it can't be restored. Upload to it from a server that has the data.", "" );
			return;
		}
		if ( reply.Seq != _pullSeq )
		{
			Fail( "The database changed while it was being read. Try Restore again.", "" );
			return;
		}
		for ( var i = 0; i < reply.Paths.Count; i++ )
		{
			var path = reply.Paths[i];
			var body = reply.Bodies[i];
			if ( !SuperuserRemotePaths.IsSafe( path ) || body.Length > SuperuserRemotePaths.MaximumBody || body.IndexOf( '\0' ) >= 0 || !_pullSeen.Add( path ) )
			{
				_pullSkipped++;
				continue;
			}
			_pullKeys.Add( path );
			_pullValues.Add( body );
			_pullChars += body.Length;
			Done++;
		}
		_pages++;
		if ( _pullKeys.Count > MostStagedRecords || _pullChars > MostStagedChars || _pages > MostPages )
		{
			Fail( "The remote copy is larger than this server can restore.", "" );
			return;
		}
		if ( reply.Next == "" )
		{
			Staged( nowMs );
			return;
		}
		if ( !_text.IsParameter( reply.Next ) || reply.Next == _pullAfter )
		{
			Fail( "The storage service sent an answer this server can't read. Check the address.", "answer" );
			return;
		}
		_pullAfter = reply.Next;
		_step = "pull";
		SendPull();
	}

	void Staged( long nowMs )
	{
		var failed = Write( SuperuserRemotePaths.Restore, SuperuserRemoteMerge.Staged( _pullKeys, _pullValues ) );
		_pullKeys = null;
		_pullValues = null;
		_pullSeen = null;
		if ( failed is not null )
		{
			Fail( "Couldn't save the restore: " + failed, "" );
			return;
		}
		if ( _pullSkipped > 0 ) Tell( "warn", "", "", $"Remote storage left out {_pullSkipped} remote record(s) it may not restore (a name it doesn't keep, or larger than 1,000,000 bytes)." );
		Config.On = true;
		if ( !SaveConfig() ) return;
		SetState( "restart", "", "" );
		Tell( "audit", "restore", "success", $"Restore staged: {Done} records. Restart the server to use them." );
	}

	void Pause()
	{
		_open.Clear();
		_outbox.Clear();
		_batch = null;
		_step = "";
		_retry = false;
		Writer = "other";
		SetState( "paused", "Another server now writes to the remote database. This server keeps its changes here and stops sending them.", "writer" );
		Tell( "audit", "paused", "failed", "Remote storage paused: another server writes to the remote database." );
	}

	void Fail( string sentence, string code )
	{
		if ( State == "restoring" ) _files.Delete( SuperuserRemotePaths.Restore );
		_open.Clear();
		_outbox.Clear();
		_batch = null;
		_step = "";
		_retry = false;
		_upload = false;
		_verify = false;
		_pullKeys = null;
		_pullValues = null;
		_pullSeen = null;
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
		var failed = Write( SuperuserRemotePaths.Config, Config.Text() );
		if ( failed is null ) return true;
		Fail( "Couldn't save superuser/private/remote.cfg: " + failed, "" );
		return false;
	}

	/// <summary>Writes the change list if it changed. A failure only means some records may be sent again.</summary>
	public void SavePending()
	{
		if ( !Pending.IsDirty ) return;
		var failed = Write( SuperuserRemotePaths.Pending, Pending.Text() );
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

	string Remove( string path ) => _files.Delete( path ) ? null : "Couldn't delete " + path + ".";
}
