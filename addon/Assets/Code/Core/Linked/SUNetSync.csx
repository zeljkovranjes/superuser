/// <summary>
/// The talk with the network's backend (services/network/README.md, "Protocol"), engine-free: which request goes out when,
/// and what an answer means. The engine side gives it time, sends <see cref="TakeOutgoing"/> over the link and hands back
/// what was heard.
/// - One sync is usually on its way, held open by the backend until something changes. A change made here doesn't wait for
///   it: an upload goes out beside it at once, and its answer brings news too.
/// - No answer means offline: everything known stays in force, uploads wait, and it tries again after 5 s, then up to every
///   minute.
/// - A full load reads its pages side by side into a new book, which replaces the old one once it is whole.
/// Nothing here ever puts a secret into a query or an error.
/// </summary>
public sealed class SUNetSync
{
	public const int HoldMs = 15000;
	public const int PieceSize = 6000;
	public const int MostPieces = 64;
	/// <summary>Punishments taken into the book in one frame.</summary>
	public const int RowsAFrame = 60;
	const double MostBackoff = 60.0;
	const double PairSeconds = 300.0;
	const int MostEarly = 4;

	public const string Unlinked = "unlinked";
	public const string Pairing = "pairing";
	public const string Loading = "loading";
	public const string Linked = "linked";
	public const string Revoked = "revoked";

	SuperuserRemoteText _text;
	SuperuserRemoteHash _hash = new SuperuserRemoteHash();
	List<SuperuserRemoteRequest> _outgoing = new List<SuperuserRemoteRequest>();
	List<SUNetPage> _pages = new List<SUNetPage>();
	List<SUNetReply> _replies = new List<SUNetReply>();
	int _nextId = 1;

	// Linking: the secret only until the first answer, then the token
	string _secret = "";
	string _device = "";
	double _pairUntil;
	double _pairPollAt;

	SUNetBook _next;
	List<string> _missing = new List<string>();
	int _loadingPages;
	long _loadSeq;

	bool _polling;
	// Something new to say while the backend holds a request, and the request that says it
	bool _urgent;
	bool _asking;
	double _pollAt;
	double _pollSent;
	double _intervalAt;
	int _early;
	int _fails;
	double _holdUntil;

	List<string> _pieces;
	int _piecesOut;
	bool _pushing;
	bool _lastPieceOut;
	long _upload;
	SUNetBatch _batch;
	string _pushQuery = "";

	public SUNetSync( SuperuserRemoteText text )
	{
		_text = text;
	}

	public string State { get; private set; } = Unlinked;
	public SUNetConfig Config { get; private set; }
	public SUNetBook Book { get; private set; } = new SUNetBook();
	public SUNetOutbox Outbox { get; set; } = new SUNetOutbox();
	public SUNetCarry Carry { get; private set; } = new SUNetCarry();

	/// <summary>The last request was answered.</summary>
	public bool Online { get; private set; }
	/// <summary>When the last sync was answered (the caller's clock); -1 for never.</summary>
	public double SyncedAt { get; private set; } = -1.0;
	/// <summary>The interval the backend asks for.</summary>
	public long PollMs { get; private set; } = 15000;
	/// <summary>Someone on another server looks at this one now: it listens like a server with players.</summary>
	public bool Watched { get; set; }
	/// <summary>Requests the whole network made today.</summary>
	public long Used { get; private set; }
	/// <summary>Why it isn't working, in a sentence; "" when it is.</summary>
	public string Error { get; private set; } = "";
	/// <summary>While linking: the code both screens show and the page to open.</summary>
	public string Code { get; private set; } = "";
	public string SignInUrl { get; private set; } = "";
	/// <summary>Goes up when the address or key changed: the engine side then makes its link again.</summary>
	public int LinkVersion { get; private set; }
	/// <summary>Goes up with every change a screen may show.</summary>
	public int Version { get; private set; }

	/// <summary>Something for this server alone changed; the last number seen.</summary>
	public long InboxNumber { get; private set; } = -1;
	/// <summary>The newest inbox, live server list and looks, for the engine side to take.</summary>
	public JsonObject Inbox { get; set; }
	/// <summary>When the request whose answer brought <see cref="Inbox"/> was sent: what a command's remaining time counts from.</summary>
	public double InboxSent { get; private set; }
	public JsonObject LiveAnswer { get; set; }

	/// <summary>Panels the backend no longer has a viewer for.</summary>
	public List<string> Gone { get; private set; } = new List<string>();

	/// <summary>Punishments that just changed, for kicking and gags, and whether ranks did.</summary>
	public List<SUNetPunishment> Touched { get; private set; } = new List<SUNetPunishment>();
	public bool RanksChanged { get; set; }
	/// <summary>Outbox entries the backend refused: id, code, sentence.</summary>
	public List<JsonArray> Refused { get; private set; } = new List<JsonArray>();
	/// <summary>The outbox changed and has to be saved.</summary>
	public bool OutboxChanged { get; set; }
	/// <summary>The link was just made: the config has to be saved.</summary>
	public bool JustLinked { get; set; }

	public bool IsLinked => Config is not null && State != Unlinked && State != Pairing;
	public string Here => Config is null ? "" : Config.Id;
	/// <summary>The key requests are signed with; "" while there is none.</summary>
	public string Key => State == Pairing && _device == "" ? _secret : Config is null ? "" : Config.Token;

	// ---- Linking

	/// <summary>Continues a link this server had before it restarted.</summary>
	public void Resume( SUNetConfig config, SUNetBook book )
	{
		Config = config;
		Book = book;
		State = book.Cursor > 0 ? Linked : Loading;
		LinkVersion++;
		Version++;
		if ( State == Loading ) _missing.Add( "0:0" );
	}

	/// <summary>Starts linking. Null when it started, else why not. The secret is used for this one request and not kept.</summary>
	public string Link( string url, bool local, string secret, string steamId, string name, double now )
	{
		if ( IsLinked ) return "This server is already linked. Unlink it first.";
		var problem = SUNetAddress.Problem( url, local );
		if ( problem is not null ) return problem;
		if ( (secret ?? "").Length < 16 ) return "The pairing secret has at least 16 characters.";
		Drop();
		Config = new SUNetConfig { Url = SUNetAddress.Tidy( url, local ) };
		_secret = secret;
		_pairUntil = now + PairSeconds;
		State = Pairing;
		LinkVersion++;
		Send( "pair/start", "steam=" + steamId + "&name=" + Text64( name, 128 ) + "&address=", "start" );
		return null;
	}

	/// <summary>Stops linking, or forgets the link and everything of the network.</summary>
	public void Drop()
	{
		_outgoing.Clear();
		_pages.Clear();
		_missing.Clear();
		_secret = "";
		_device = "";
		_next = null;
		_loadingPages = 0;
		_polling = false;
		_asking = false;
		_urgent = false;
		_pollAt = 0.0;
		_fails = 0;
		_holdUntil = 0.0;
		EndPush( false );
		Carry = new SUNetCarry();
		Config = null;
		Code = "";
		SignInUrl = "";
		Error = "";
		Online = false;
		SyncedAt = -1.0;
		InboxNumber = -1;
		Inbox = null;
		LiveAnswer = null;
		State = Unlinked;
		LinkVersion++;
		Version++;
	}

	/// <summary>Tells the backend this server leaves. The engine side waits for the answer a moment, then calls <see cref="Drop"/>.</summary>
	public void Leave() => Send( "leave", "w=" + Here, "leave" );

	// ---- Asking for something

	/// <summary>Reads or does one thing; the answer arrives as a reply named <paramref name="tag"/>.</summary>
	public void Ask( string op, string more, string tag ) => Send( op, "w=" + Here + more, "ask:" + tag );

	/// <summary>
	/// An owner's action, proven with the pairing secret: used for this one proof, never kept or sent. The answer arrives as a
	/// reply named <paramref name="tag"/>.
	/// </summary>
	public void AskOwner( JsonObject what, string secret, string tag )
	{
		var query = "w=" + Here + "&d=" + _text.Text64( what.ToJsonString() ) + "&k=" + Guid.NewGuid().ToString( "N" );
		var proof = _text.Hex( _hash.Hmac( _text.Utf8( secret ), _text.Utf8( "owner/owner?" + query ) ) );
		Send( "owner", query + "&p=" + proof, "ask:" + tag );
	}

	/// <summary>Asks for something that needs a body. False when it doesn't fit into one request.</summary>
	public bool AskWith( string op, JsonObject body, string tag )
	{
		var text = _text.Text64( body.ToJsonString() );
		if ( text.Length > PieceSize ) return false;
		Send( op, "w=" + Here + "&u=1&i=0&c=1&d=" + text, "ask:" + tag );
		return true;
	}

	public SUNetReply TakeReply()
	{
		if ( _replies.Count == 0 ) return null;
		var reply = _replies[0];
		_replies.RemoveAt( 0 );
		return reply;
	}

	/// <summary>The value as a parameter: base64url of its UTF-8, cut to <paramref name="most"/> characters.</summary>
	public string Text64( string value, int most )
	{
		var text = value ?? "";
		return _text.Text64( text.Length > most ? text.Substring( 0, most ) : text );
	}

	// ---- Syncing

	/// <summary>Asks at once instead of at the next turn (a player joined, someone pressed Sync Now).</summary>
	public void SyncNow()
	{
		_pollAt = 0.0;
		_holdUntil = 0.0;
		// The request the backend holds knows nothing of what is new here: another one goes past it
		_urgent = _polling;
	}

	/// <summary>Whether a request should go out now. <paramref name="owes"/>: this server has changes to send.</summary>
	public bool Wants( double now, bool owes )
	{
		if ( State != Linked || now < _holdUntil || _pages.Count > 0 ) return false;
		return owes && !_pushing || _urgent && !_asking || !_polling && now >= _pollAt;
	}

	/// <summary>
	/// Sends what is due: the changes as an upload, else a sync. <paramref name="view"/> is what someone here looks at
	/// ("-" for nothing).
	/// </summary>
	public void Sync( double now, long nowMs, SUNetBeat beat, SUNetBatch batch, string view )
	{
		var hold = (beat.Players > 0 || Watched) && SyncedAt >= 0.0 ? HoldMs : 0;
		if ( (batch.Changes.Count > 0 || batch.Ids.Count > 0 || Carry.Any) && !_pushing )
		{
			var json = new JsonObject();
			if ( batch.Changes.Count > 0 ) json["changes"] = batch.Changes;
			Carry.Take( json, MostPieces * PieceSize * 3 / 4 - 100000 );
			_batch = batch;
			_pieces = _text.Pieces( _text.Text64( json.ToJsonString() ), PieceSize );
			_upload = Math.Max( _upload + 1, nowMs );
			_pushing = true;
			_urgent = false;
			_lastPieceOut = false;
			_pushQuery = SyncQuery( beat, 0, view );
			_piecesOut = _pieces.Count - 1;
			for ( var i = 0; i < _pieces.Count - 1; i++ ) Send( "piece", "w=" + Here + Piece( i ), "piece" );
			if ( _piecesOut == 0 ) SendLast( now );
			return;
		}
		if ( _polling )
		{
			if ( !_urgent || _asking ) return;
			_urgent = false;
			_asking = true;
			Send( "sync", SyncQuery( beat, 0, view ) + "&u=0&i=0&c=0&d=", "now" ).Started = now;
			return;
		}
		_urgent = false;
		_polling = true;
		_pollSent = now;
		if ( now >= _intervalAt )
		{
			_intervalAt = now + PollMs / 1000.0;
			_early = 0;
		}
		Send( "sync", SyncQuery( beat, hold, view ) + "&u=0&i=0&c=0&d=", "poll" ).Started = now;
	}

	string SyncQuery( SUNetBeat beat, int hold, string view ) => "w=" + Here + "&s=" + Book.Cursor + "&x=" + InboxNumber + "&h=" + hold + "&v=" + (view == "-" ? "-" : _text.Text64( view ))
		+ "&b=" + _text.Text64( beat.Text() );

	string Piece( int index ) => "&u=" + _upload + "&i=" + index + "&c=" + _pieces.Count + "&d=" + _pieces[index];

	void SendLast( double now )
	{
		_lastPieceOut = true;
		Send( "sync", _pushQuery + Piece( _pieces.Count - 1 ), "push" ).Started = now;
	}

	SuperuserRemoteRequest Send( string op, string query, string kind )
	{
		var request = new SuperuserRemoteRequest { Id = _nextId++, Op = op, Query = query, Kind = kind };
		_outgoing.Add( request );
		return request;
	}

	public SuperuserRemoteRequest TakeOutgoing()
	{
		if ( _outgoing.Count == 0 ) return null;
		var request = _outgoing[0];
		_outgoing.RemoveAt( 0 );
		return request;
	}

	/// <summary>Every frame: polls a sign-in, asks for missing pages and takes a frame's worth of rows into the book.</summary>
	public void Tick( double now )
	{
		if ( State == Pairing )
		{
			if ( now > _pairUntil ) FailPairing( "The sign-in took longer than five minutes. Start again." );
			else if ( _device != "" && now >= _pairPollAt )
			{
				_pairPollAt = now + 2.0;
				Send( "pair/poll", "w=" + Config.Id + "&device=" + _device, "paired" );
			}
			return;
		}
		if ( _missing.Count > 0 && now >= _holdUntil )
		{
			foreach ( var range in _missing )
			{
				var parts = range.Split( ':' );
				Send( "load", "w=" + Here + "&a=" + parts[0] + "&z=" + parts[1], range == "0:0" ? "load" : "page:" + range );
			}
			_missing.Clear();
		}
		if ( _pages.Count > 0 ) TakeRows( now );
	}

	void TakeRows( double now )
	{
		var page = _pages[0];
		var book = page.Cursor == 0 ? _next : Book;
		if ( book is null )
		{
			_pages.RemoveAt( 0 );
			return;
		}
		var end = page.Rows is null ? 0 : Math.Min( page.Rows.Count, page.At + RowsAFrame );
		for ( ; page.At < end; page.At++ )
		{
			var row = book.Take( page.Rows[page.At] as JsonArray );
			if ( row is not null && page.Cursor > 0 ) Touched.Add( row );
		}
		if ( page.Rows is not null && page.At < page.Rows.Count ) return;
		_pages.RemoveAt( 0 );
		if ( page.Rest is not null && book.TakeRest( page.Rest, now ) ) RanksChanged = true;
		if ( page.Cursor > 0 ) book.Advance( page.Cursor );
		else if ( --_loadingPages == 0 ) FinishLoad();
		Version++;
	}

	void FinishLoad()
	{
		_next.Advance( _loadSeq );
		Book = _next;
		_next = null;
		State = Linked;
		RanksChanged = true;
		foreach ( var row in Book.All() ) Touched.Add( row );
		SyncNow();
	}

	/// <summary>Loads the whole network again, keeping the old copy in force meanwhile.</summary>
	public void Reload()
	{
		if ( !IsLinked || State == Revoked ) return;
		State = Loading;
		_pages.Clear();
		_missing.Clear();
		_missing.Add( "0:0" );
		Version++;
	}

	// ---- Answers

	public void Heard( SuperuserRemoteRequest request, double now )
	{
		var json = SuperuserRemoteReply.Parse( request.Answer );
		var ok = json is not null && SUNetJson.Flag( json, "ok" );
		var code = json is null ? "" : SUNetJson.Text( json, "code" );
		var error = json is null ? "The network can't be reached." : SUNetJson.Text( json, "error" );
		Version++;

		if ( request.Kind == "start" || request.Kind == "paired" )
		{
			HeardPairing( request.Kind, json, ok, code, error, now );
			return;
		}
		if ( request.Kind.StartsWith( "ask:" ) || request.Kind == "leave" )
		{
			_replies.Add( new SUNetReply { Tag = request.Kind == "leave" ? "leave" : request.Kind.Substring( 4 ), Ok = ok, Code = code, Error = ok ? "" : error, Json = json } );
			if ( code == "revoked" ) BeRevoked( error );
			return;
		}
		if ( ok ) Answered();
		else if ( code == "revoked" )
		{
			BeRevoked( error );
			return;
		}
		else Missed( code, error, now );

		if ( request.Kind == "load" ) HeardPlan( json, ok );
		else if ( request.Kind.StartsWith( "page:" ) )
		{
			if ( !ok ) _missing.Add( request.Kind.Substring( 5 ) );
			else if ( _next is not null ) _pages.Add( new SUNetPage { Rows = SUNetJson.List( json, "punishments" ) } );
		}
		else if ( request.Kind == "piece" ) HeardPiece( ok, now );
		else if ( request.Kind == "push" )
		{
			if ( ok ) HeardResults( json );
			if ( ok ) foreach ( var view in SUNetJson.Texts( SuperuserRemoteReply.Field( json, "gone" ), 64 ) ) Gone.Add( view );
			EndPush( ok );
			if ( ok ) TakeAnswer( json, request.Started, now );
		}
		else if ( request.Kind == "now" )
		{
			_asking = false;
			if ( ok ) TakeAnswer( json, request.Started, now );
		}
		else if ( request.Kind == "poll" )
		{
			_polling = false;
			if ( !ok ) return;
			var news = TakeAnswer( json, request.Started, now );
			_pollAt = _pollSent + PollMs / 1000.0;
			// Answered early because something changed: listen again at once, a few times per interval
			if ( news && now < _pollAt && _early < MostEarly )
			{
				_early++;
				_pollAt = now;
			}
		}
	}

	void HeardPairing( string kind, JsonObject json, bool ok, string code, string error, double now )
	{
		if ( State != Pairing ) return;
		if ( !ok )
		{
			// While waiting for the sign-in a lost poll is only tried again
			if ( kind == "paired" && (json is null || code == "busy") ) return;
			FailPairing( json is null ? "The network can't be reached. Check the address." : error );
			return;
		}
		if ( kind == "start" )
		{
			Config.Id = SUNetJson.Text( json, "server_id" );
			Config.Token = SUNetJson.Text( json, "token" );
			_device = SUNetJson.Text( json, "device" );
			_secret = "";
			Code = SUNetJson.Text( json, "code" );
			SignInUrl = SUNetJson.Text( json, "url" );
			_pairPollAt = now + 2.0;
			LinkVersion++;
			if ( !SuperuserRemoteConfig.IsId( Config.Id ) || !Config.Token.StartsWith( Config.Id + "." ) || !SignInUrl.StartsWith( Config.Url + "/" ) )
				FailPairing( "The address answered, but not as a Superuser network." );
			return;
		}
		if ( !SUNetJson.Flag( json, "linked" ) ) return;
		Code = "";
		SignInUrl = "";
		_device = "";
		JustLinked = true;
		State = Loading;
		Online = true;
		_missing.Add( "0:0" );
	}

	void FailPairing( string error )
	{
		Drop();
		Error = error;
	}

	void HeardPlan( JsonObject json, bool ok )
	{
		if ( !ok )
		{
			_missing.Add( "0:0" );
			return;
		}
		_next = new SUNetBook();
		_next.Clear();
		_pages.Clear();
		_loadSeq = SUNetJson.Long( json, "seq" );
		var marks = SUNetJson.List( json, "marks" );
		long from = 0;
		_loadingPages = 1;
		_pages.Add( new SUNetPage { Rest = json } );
		for ( var i = 0; i <= (marks is null ? 0 : marks.Count); i++ )
		{
			var to = marks is not null && i < marks.Count ? SUNetJson.LongOf( marks[i] ) : _loadSeq;
			if ( to > from )
			{
				_missing.Add( from + ":" + to );
				_loadingPages++;
			}
			from = to;
		}
	}

	void HeardPiece( bool ok, double now )
	{
		if ( !_pushing ) return;
		if ( !ok ) EndPush( false );
		else if ( --_piecesOut == 0 && !_lastPieceOut ) SendLast( now );
	}

	// Entries the backend took are done. One it refused is for the engine side to settle
	void HeardResults( JsonObject json )
	{
		var refused = SUNetJson.List( json, "refused" );
		var kept = new HashSet<string>();
		if ( refused is not null )
			for ( var i = 0; i < refused.Count; i++ )
				if ( refused[i] is JsonArray row && row.Count == 3 )
				{
					Refused.Add( row );
					kept.Add( SUNetJson.TextOf( row[0] ) );
				}
		if ( _batch is null ) return;
		foreach ( var id in _batch.Ids )
			if ( !kept.Contains( id ) ) Outbox.Remove( id );
		if ( _batch.Ids.Count > 0 ) OutboxChanged = true;
	}

	void EndPush( bool landed )
	{
		if ( _pushing )
		{
			if ( landed ) Carry.Landed();
			else Carry.Lost();
		}
		_pushing = false;
		_batch = null;
		_pieces = null;
		_piecesOut = 0;
	}

	// Whether it brought anything new
	bool TakeAnswer( JsonObject json, double started, double now )
	{
		SyncedAt = now;
		PollMs = Math.Max( 1000, SUNetJson.Long( json, "next_poll_ms" ) );
		Used = SUNetJson.Long( json, "used" );
		if ( SUNetJson.Flag( json, "reset" ) )
		{
			Reload();
			return true;
		}
		var news = false;
		var cursor = SUNetJson.Long( json, "cursor" );
		if ( cursor > Book.Cursor )
		{
			_pages.Add( new SUNetPage { Rows = SUNetJson.List( json, "punishments" ), Rest = json, Cursor = cursor } );
			news = true;
		}
		if ( SuperuserRemoteReply.Field( json, "inbox" ) is JsonObject inbox )
		{
			var number = SUNetJson.Long( inbox, "number" );
			if ( number >= InboxNumber )
			{
				news = news || number != InboxNumber;
				InboxNumber = number;
				Inbox = inbox;
				InboxSent = started;
			}
		}
		if ( SUNetJson.List( json, "live" ) is not null || SUNetJson.List( json, "looks" ) is not null ) LiveAnswer = json;
		if ( SUNetJson.Flag( json, "more" ) ) SyncNow();
		return news;
	}

	void Answered()
	{
		Online = true;
		Error = "";
		_fails = 0;
		_holdUntil = 0.0;
	}

	void Missed( string code, string error, double now )
	{
		Online = false;
		Error = error;
		_fails++;
		// A key the backend doesn't know isn't fixed by asking often
		var pause = code == "auth" || code == "setup" ? 300.0 : Math.Min( MostBackoff, 5.0 * Math.Pow( 2.0, Math.Min( _fails - 1, 6 ) ) );
		_holdUntil = Math.Max( _holdUntil, now + pause );
	}

	void BeRevoked( string error )
	{
		State = Revoked;
		Online = false;
		Error = error;
		_polling = false;
		_asking = false;
		_urgent = false;
		_missing.Clear();
		_pages.Clear();
		EndPush( false );
		RanksChanged = true;
	}
}
