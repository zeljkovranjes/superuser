/// <summary>
/// Heartbeat: CAnticheat's part on each player's machine must answer the host's challenges. A machine that stops
/// answering (the client part removed or blocked), answers with a proof that doesn't match, answers a challenge twice
/// or one never sent, or keeps answering late, is flagged. The time allowed grows with the player's ping, misses must
/// come several in a row, and a hotload or restart of CAnticheat starts a new run whose old answers are ignored, so
/// lag, a stalled or unfocused game and reloads don't flag anyone.
/// </summary>
public sealed class CAnticheatHeartbeatCheck : CAnticheatCheck
{
	const int MostJudged = 64;
	const int MostPlayers = 256;
	const double PingFactor = 4;
	const double MostPingAllowance = 8;
	// A tick this long after the last (the check was off, or the host stalled) starts a new run: what was open then is
	// nobody's fault, and answers to it are ignored
	const double GapSeconds = 1;
	// A game that stays silent is flagged again only this much later (live server, 2026-12-16: every 15 s before)
	const double RepeatSeconds = 300;
	// The shortest time to a first answer, whatever is set: servers that loaded a preset before 2026-12 still hold 45 to 90 s
	const double LeastGrace = 120;

	CAnticheatBeatBook _book;
	// When the player's body was first seen (their game had loaded the scene), and who has answered in time at least once
	Dictionary<Guid, double> _seenAt = new Dictionary<Guid, double>();
	Dictionary<Guid, double> _askAt = new Dictionary<Guid, double>();
	Dictionary<Guid, string> _keys = new Dictionary<Guid, string>();
	HashSet<Guid> _answered = new HashSet<Guid>();
	// Who was noted for never answering (once), and when each player was last flagged for silence
	HashSet<Guid> _noted = new HashSet<Guid>();
	Dictionary<Guid, double> _missedAt = new Dictionary<Guid, double>();
	List<Connection> _online = new List<Connection>();
	int _next;
	double _tickedAt = -100;

	public override string Id() => "heartbeat";
	public override string Title() => "Heartbeat";
	public override string Description() => "Every player's game must answer the server's challenges: a game that stops answering, or answers with forged, repeated or made-up replies, has had CAnticheat's part removed or tampered with.";
	public override string Actions() => "log,kick,ban";
	// A slow or stalled game misses answers too: a hint. A forged, repeated or made-up answer is proof (see Forged)
	public override string Strength() => "hint";

	public override void Define()
	{
		Setting( "interval", "integer", "Seconds between challenges", "About how often each player's game is challenged (the exact time varies, so it can't be predicted).", 2, 60, "10", "5", "3", false );
		Setting( "misses", "integer", "Missed answers in a row", "Challenges left unanswered in time, in a row, before a flag.", 2, 20, "5", "3", "2", false );
		Setting( "answer", "integer", "Seconds to answer", "Time a game has to answer a challenge, plus four times its ping.", 3, 60, "20", "12", "8", true );
		// Live server, 2026-12-16: most honest flags were players in their first two minutes (60 s then)
		Setting( "grace", "integer", "Seconds to first answer", "After a player's body first appears, their game has this long to answer for the first time (a slow load), at least 120 s; until then missed answers don't count. A game that never answers is noted once for staff.", 5, 600, "300", "180", "120", true );
	}

	public override void OnTick( int budget )
	{
		var scene = Game.ActiveScene;
		var beat = SuperuserViewSync.Ensure( scene );
		if ( beat is null ) return;
		beat.KeepBeat();
		var now = (double)RealTime.Now;
		if ( _book is null || now - _tickedAt > GapSeconds )
		{
			_book = new CAnticheatBeatBook( Guid.NewGuid().ToString( "N" ).Substring( 0, 8 ) );
			_askAt.Clear();
		}

		_tickedAt = now;
		Judge( beat, now );
		_online.Clear();
		foreach ( var connection in Connection.All )
		{
			if ( _online.Count >= MostPlayers ) break;
			if ( Watching( connection ) ) _online.Add( connection );
		}

		if ( _online.Count == 0 ) return;
		var looked = Math.Min( budget, _online.Count );
		for ( int i = 0; i < looked; i++ ) Look( beat, _online[(_next + i) % _online.Count], now );
		_next = (_next + looked) % _online.Count;
	}

	void Look( SuperuserViewSync beat, Connection player, double now )
	{
		var id = player.Id;
		// Not in the game yet (no body recorded): the game may still be loading and can't receive challenges
		if ( !_seenAt.ContainsKey( id ) )
		{
			if ( History( player ) is null ) return;
			_seenAt[id] = now;
		}

		var key = Key( id );
		var misses = _book.Expire( key, now );
		if ( !_answered.Contains( id ) && now - _seenAt[id] < Math.Max( Number( "grace" ), LeastGrace ) )
		{
			_book.Clear( key );
			misses = 0;
		}

		if ( misses >= (int)Number( "misses" ) ) Missing( player, key, misses, now );
		if ( _askAt.ContainsKey( id ) && now < _askAt[id] ) return;
		// A quarter either way: a cheat can't time what it does between two challenges
		_askAt[id] = now + Number( "interval" ) * (double)Game.Random.Float( 0.75f, 1.25f );
		var due = now + Number( "answer" ) + Math.Min( player.Ping * PingFactor / 1000.0, MostPingAllowance );
		var nonce = _book.Ask( key, now, due, Guid.NewGuid().ToString( "N" ).Substring( 0, 8 ) );
		if ( nonce is not null ) beat.SendAsk( player, nonce );
	}

	void Missing( Connection player, string key, int misses, double now )
	{
		var lates = _book.Lates( key );
		var silent = Math.Round( Number( "answer" ) + Math.Max( 0, misses - 1 ) * Number( "interval" ) );
		var facts = new CAnticheatFacts()
			.Add( "missed in a row", misses )
			.Add( "of them answered late", lates )
			.Add( "last late answer (s past due)", Math.Round( _book.LateBy( key ) * 10.0 ) / 10.0 )
			.Add( "last round trip (ms)", Math.Round( _book.RoundTrip( key ) * 1000.0 ) )
			.Add( "ping (ms)", (double)player.Ping )
			.Add( "seconds to answer", Number( "answer" ) );
		var reason = $"never answered a heartbeat in {Math.Round( now - _seenAt[player.Id] )} s since their body appeared";
		if ( lates > 0 ) reason = $"answered {misses} heartbeats in a row too late ({lates} came late, the last {Math.Round( _book.LateBy( key ) )} s past due)";
		else if ( _answered.Contains( player.Id ) ) reason = $"didn't answer {misses} heartbeats in a row ({silent} s)";
		_book.Clear( key );
		var id = player.Id;
		if ( _missedAt.ContainsKey( id ) && now - _missedAt[id] < RepeatSeconds ) return;
		_missedAt[id] = now;
		// Never a single answer: most likely CAnticheat's part didn't load on their machine. Staff are told once;
		// a game that stays silent after that is a hint each time, like one that stopped answering
		if ( !_answered.Contains( id ) && lates == 0 && !_noted.Contains( id ) )
		{
			_noted.Add( id );
			NoteAs( player, reason + " (CAnticheat's part may not have loaded on their machine)", facts.Json(), "rule" );
			return;
		}

		FlagWith( player, reason, facts.Json() );
	}

	// Answers that came since the last tick: anything but an answer in time (or another run's) is a flag
	void Judge( SuperuserViewSync beat, double now )
	{
		var count = Math.Min( beat.Waiting, MostJudged );
		for ( int i = 0; i < count; i++ )
		{
			var player = beat.From( i );
			if ( player is null || !Watching( player ) ) continue;
			var nonce = beat.Nonce( i );
			var view = beat.Reported( i );
			var expected = CAnticheatProof.Of( nonce, view.x, view.y, view.z );
			var verdict = _book.Answer( Key( player.Id ), nonce, beat.Proof( i ), expected, beat.At( i ) );
			if ( verdict == CAnticheatBeatBook.Ok )
			{
				_answered.Add( player.Id );
				_missedAt.Remove( player.Id );
			}

			if ( verdict == CAnticheatBeatBook.Forged ) Forged( player, "answered a heartbeat with a forged proof", nonce );
			else if ( verdict == CAnticheatBeatBook.Replayed ) Forged( player, "answered the same heartbeat twice", nonce );
			else if ( verdict == CAnticheatBeatBook.Unknown ) Forged( player, "answered a heartbeat the server never sent", nonce );
		}

		beat.Take( count );
	}

	void Forged( Connection player, string reason, string nonce )
	{
		var facts = new CAnticheatFacts().Text( "challenge", nonce ?? "" ).Add( "ping (ms)", (double)player.Ping );
		FlagAs( player, reason, facts.Json(), "proof" );
	}

	string Key( Guid id )
	{
		if ( _keys.ContainsKey( id ) ) return _keys[id];
		var text = id.ToString();
		if ( _keys.Count < MostPlayers ) _keys[id] = text;
		return text;
	}

	public override void OnLeave( Connection player )
	{
		var id = player.Id;
		var key = _keys.ContainsKey( id ) ? _keys[id] : id.ToString();
		_seenAt.Remove( id );
		_askAt.Remove( id );
		_keys.Remove( id );
		_answered.Remove( id );
		_noted.Remove( id );
		_missedAt.Remove( id );
		if ( _book is not null ) _book.Forget( key );
		var beat = SuperuserViewSync.Find( Game.ActiveScene );
		if ( beat is not null ) beat.Forget( player );
	}

	public override void OnStop()
	{
		SuperuserViewSync.Remove( Game.ActiveScene );
		_book = null;
		_askAt.Clear();
	}
}
