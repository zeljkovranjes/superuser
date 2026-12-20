/// <summary>
/// What CAnticheat makes of flags over time. Hints are held a moment and dropped when the same check noted several
/// players at once (the server did it, <see cref="CAnticheatCrowd"/>); the rest are recorded quietly and add to the
/// player's suspicion score (<see cref="CAnticheatScore"/>), as proofs do. A score that reaches a stage raises the
/// score check's flag: watch, kick or ban. Also asks every player for a routine screenshot now and then, thrown away
/// unless they are under watch, so being asked for one says nothing.
/// </summary>
public sealed class CAnticheatJudge
{
	const int MostHeld = 64;
	const int ReleasesPerTick = 4;
	const double PruneSeconds = 60;
	const double RoutineSeconds = 1;
	const int MostRoutine = 32;
	const int MostReasons = 5;
	const string TuningFile = "canticheat.tuning";

	public CAnticheatScore Score { get; private set; } = new CAnticheatScore();
	public CAnticheatCrowd Crowd { get; private set; } = new CAnticheatCrowd();

	List<CAnticheatCheck> _heldCheck = new List<CAnticheatCheck>();
	List<Connection> _heldPlayer = new List<Connection>();
	List<string> _heldReason = new List<string>();
	List<string> _heldBundle = new List<string>();
	List<double> _heldAt = new List<double>();
	List<long> _heldUnix = new List<long>();
	Dictionary<string, double> _routineAt = new Dictionary<string, double>();
	List<string> _routineIds = new List<string>();
	List<string> _routineOf = new List<string>();
	List<string> _online = new List<string>();
	double _prunedAt = -1000;
	double _routineTickedAt = -1000;
	// This server's own trim of the kick and ban scores (0.92 to 1), so no cheat can be tuned to sit just under them.
	// No lower: Strict's kick score of 12 must stay above the 11 the highest honest player reached (live server,
	// 2026-12-16, replayed with the trim at 0.85, 0.93 and 1: nobody honest was removed at any of them)
	double _trim = 1.0;

	/// <summary>Reads this server's trim, making it on the first start (kept in the module's data, never in the scripts).</summary>
	public void Load()
	{
		try
		{
			var text = Superuser.ModuleRead( TuningFile );
			var root = string.IsNullOrEmpty( text ) ? null : JsonNode.Parse( text ) as JsonObject;
			var trim = root is null || root["trim"] is null ? 0.0 : root["trim"].GetValue<double>();
			if ( trim >= 0.92 && trim <= 1.0 )
			{
				_trim = trim;
				return;
			}
		}
		catch ( Exception )
		{
		}

		_trim = Math.Round( (0.92 + (double)Game.Random.Float( 0f, 0.08f )) * 1000.0 ) / 1000.0;
		var made = new JsonObject();
		made["trim"] = JsonValue.Create( _trim );
		var problem = Superuser.ModuleWrite( TuningFile, made.ToJsonString() );
		if ( problem is not null ) Log.Warning( "CAnticheat: its tuning couldn't be saved: " + problem );
	}

	/// <summary>Holds a hint until it is known whether the server caused it. <paramref name="bundle"/>: its evidence, taken now.</summary>
	public void Hold( CAnticheatCheck check, Connection player, string reason, string bundle, double now, long unix )
	{
		Crowd.Note( check.Id(), player.SteamId.ToString(), now );
		if ( _heldCheck.Count >= MostHeld ) return;
		_heldCheck.Add( check );
		_heldPlayer.Add( player );
		_heldReason.Add( reason );
		_heldBundle.Add( bundle );
		_heldAt.Add( now );
		_heldUnix.Add( unix );
	}

	/// <summary>A flag that counts towards the score was recorded for the player.</summary>
	public void Count( CAnticheatModule module, CAnticheatCheck check, string strength, Connection player, double now, CAnticheatFlag flag )
	{
		var points = strength == check.Strength() ? check.Points() : strength == "hint" ? 1.0 : strength == "proof" ? 4.0 : 0.0;
		if ( points <= 0 || player is null ) return;
		// A hint and a proof of one check are different things to have noticed: they count apart
		var family = strength == check.Strength() ? check.Family() : check.Family() + "." + strength;
		if ( CAnticheatClipThreshold.Add( Score, flag.SteamId, family, points, strength == "proof", now, Window( module ), module.Config.ClipVL ) )
			module.CaptureCrossing( player, flag );
		Assess( module, player, now );
	}

	/// <summary>Once a host frame: lets go of held hints, prunes, and runs the routine screenshots.</summary>
	public void Tick( CAnticheatModule module, double now )
	{
		var released = 0;
		while ( _heldAt.Count > 0 && released < ReleasesPerTick && now - _heldAt[0] >= CAnticheatCrowd.Span )
		{
			released++;
			var check = _heldCheck[0];
			var player = _heldPlayer[0];
			var reason = _heldReason[0];
			var bundle = _heldBundle[0];
			var at = _heldAt[0];
			var unix = _heldUnix[0];
			_heldCheck.RemoveAt( 0 );
			_heldPlayer.RemoveAt( 0 );
			_heldReason.RemoveAt( 0 );
			_heldBundle.RemoveAt( 0 );
			_heldAt.RemoveAt( 0 );
			_heldUnix.RemoveAt( 0 );
			if ( Crowd.Drops( check.Id(), at ) ) continue;
			var flag = module.Quiet( check, player, reason, bundle, unix );
			module.Recorder.Incident( player, flag.Check, at );
			Count( module, check, "hint", player, now, flag );
		}

		if ( now - _prunedAt >= PruneSeconds )
		{
			_prunedAt = now;
			Score.Prune( now, Window( module ) );
		}

		if ( now - _routineTickedAt >= RoutineSeconds )
		{
			_routineTickedAt = now;
			Routine( module, now );
		}
	}

	static double Window( CAnticheatModule module )
	{
		var check = module.ScoreCheck;
		var minutes = check is null ? 10.0 : check.Number( "window" );
		return Math.Max( 2.0, minutes ) * 60.0;
	}

	/// <summary>Whether the player's score reached a new stage, and what follows.</summary>
	public void Assess( CAnticheatModule module, Connection player, double now )
	{
		var check = module.ScoreCheck;
		if ( check is null || player is null || !module.Watching( check, player ) ) return;
		var steamId = player.SteamId.ToString();
		var window = Window( module );
		var value = Score.Value( steamId, now, window );
		_online.Clear();
		foreach ( var connection in Connection.All )
			if ( !connection.IsHost && _online.Count < CAnticheatScore.MostPlayers ) _online.Add( connection.SteamId.ToString() );
		var typical = Score.Typical( _online, steamId, now, window );
		var proofs = Score.Proofs( steamId, now, window );
		var checks = Score.Checks( steamId, now, window );
		var stage = CAnticheatScore.StageFor( value, typical, check.Number( "watch" ), check.Number( "kick" ) * _trim, check.Number( "ban" ) * _trim, proofs, checks, (int)check.Number( "hints" ) );
		// The score may do no more than its action allows: log stops at watch, kick at kick
		var allowed = CAnticheatActions.Rank( module.ActionOf( check ) );
		if ( stage == CAnticheatScore.Ban && allowed < CAnticheatActions.Rank( CAnticheatActions.Ban ) ) stage = CAnticheatScore.Kick;
		if ( stage == CAnticheatScore.Kick && allowed < CAnticheatActions.Rank( CAnticheatActions.Kick ) ) stage = CAnticheatScore.Watch;
		if ( !Score.Reached( steamId, stage ) ) return;
		var names = new List<string>();
		foreach ( var family in Score.Reasons( steamId, now, window, MostReasons ) )
			if ( !names.Contains( module.FamilyName( family ) ) ) names.Add( module.FamilyName( family ) );
		var action = stage == CAnticheatScore.Ban ? CAnticheatActions.Ban : stage == CAnticheatScore.Kick ? CAnticheatActions.Kick : CAnticheatActions.Log;
		var facts = new CAnticheatFacts()
			.Add( "score", Math.Round( value * 10.0 ) / 10.0 )
			.Add( "other players' typical score", Math.Round( typical * 10.0 ) / 10.0 )
			.Add( "different checks", (double)checks )
			.Add( "proofs among them", (double)proofs )
			.Add( "minutes counted", Math.Round( window / 60.0 ) );
		var from = string.Join( ", ", names );
		var reason = $"score {Math.Round( value )} from {from} in {Math.Round( window / 60.0 )} min (others are around {Math.Round( typical )})";
		module.Staged( check, player, action, reason, facts.Json() );
	}

	/// <summary>Staff forgave the player: their score and anything held about them goes.</summary>
	public void Forgive( string steamId )
	{
		Score.Forget( steamId );
		for ( int i = _heldPlayer.Count - 1; i >= 0; i-- )
		{
			if ( _heldPlayer[i].SteamId.ToString() != steamId ) continue;
			_heldCheck.RemoveAt( i );
			_heldPlayer.RemoveAt( i );
			_heldReason.RemoveAt( i );
			_heldBundle.RemoveAt( i );
			_heldAt.RemoveAt( i );
			_heldUnix.RemoveAt( i );
		}
	}

	// One routine screenshot a second at most; each player's next one comes at a random time around the interval
	void Routine( CAnticheatModule module, double now )
	{
		Settle();
		var settings = module.Config;
		var check = module.ScoreCheck;
		if ( settings.RoutineMinutes <= 0 || settings.DryRun || !settings.Screenshot || check is null ) return;
		var interval = settings.RoutineMinutes * 60.0;
		if ( _routineAt.Count >= CAnticheatScore.MostPlayers ) _routineAt.Clear();
		foreach ( var player in Connection.All )
		{
			if ( !module.Watching( check, player ) ) continue;
			var steamId = player.SteamId.ToString();
			if ( !_routineAt.ContainsKey( steamId ) )
			{
				_routineAt[steamId] = now + interval * (double)Game.Random.Float( 0.2f, 1.2f );
				continue;
			}

			if ( now < _routineAt[steamId] || _routineIds.Count >= MostRoutine ) continue;
			_routineAt[steamId] = now + interval * (double)Game.Random.Float( 0.5f, 1.5f );
			var id = Superuser.RequestRoutineScreenshot( player, "CAnticheat routine check" );
			if ( string.IsNullOrEmpty( id ) ) return;
			_routineIds.Add( id );
			_routineOf.Add( steamId );
			return;
		}
	}

	// A routine screenshot that arrived is thrown away, unless its player is under watch by now
	void Settle()
	{
		for ( int i = _routineIds.Count - 1; i >= 0; i-- )
		{
			if ( Superuser.ScreenshotStatus( _routineIds[i] ) == "waiting" ) continue;
			if ( Score.StageOf( _routineOf[i] ) < CAnticheatScore.Watch ) Superuser.DiscardScreenshot( _routineIds[i] );
			_routineIds.RemoveAt( i );
			_routineOf.RemoveAt( i );
		}
	}

	/// <summary>
	/// A flag needs a screenshot of the player while a routine one is on its way or just came: that one's id (it is
	/// kept from now on, no longer thrown away), or "" when there is none.
	/// </summary>
	public string Adopt( string steamId )
	{
		for ( int i = 0; i < _routineIds.Count; i++ )
		{
			if ( _routineOf[i] != steamId ) continue;
			var id = _routineIds[i];
			_routineIds.RemoveAt( i );
			_routineOf.RemoveAt( i );
			return id;
		}

		return "";
	}

	/// <summary>A player left: their next routine screenshot is forgotten (their score stays until it ages out).</summary>
	public void Left( Connection player )
	{
		_routineAt.Remove( player.SteamId.ToString() );
	}

	/// <summary>The highest scores now, for /ac: "name 12, name 9" (at most <paramref name="most"/>; "" when nobody scores).</summary>
	public string Top( CAnticheatModule module, double now, int most )
	{
		var window = Window( module );
		var names = new List<string>();
		var values = new List<double>();
		foreach ( var connection in Connection.All )
		{
			if ( connection.IsHost ) continue;
			var value = Score.Value( connection.SteamId.ToString(), now, window );
			if ( value <= 0 ) continue;
			var at = 0;
			while ( at < values.Count && values[at] >= value ) at++;
			values.Insert( at, value );
			names.Insert( at, connection.DisplayName );
		}

		var parts = new List<string>();
		for ( int i = 0; i < names.Count && i < most; i++ ) parts.Add( $"{names[i]} {Math.Round( values[i] )}" );
		return string.Join( ", ", parts );
	}
}
