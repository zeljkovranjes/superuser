/// <summary>
/// Carries out what flags decided, outside the event that raised them: kicks and bans go through Superuser's own
/// (<see cref="Superuser.Kick"/>, <see cref="Superuser.Ban"/>: journaled, audited, with Superuser's ban screen), a few a
/// tick; one that doesn't happen is recorded on its flag and told to staff. Also tells staff about flags (a chat line
/// each, at most once in a while per player and check) and, unless silent, tells a blocked player why.
/// </summary>
public sealed class CAnticheatEnforcer
{
	const int MostQueued = 64;
	// Flags folded into one queued kick or ban (each reads its outcome); past this, later ones still fold, unlisted
	const int MostFolded = 32;
	const int RunsPerTick = 4;
	const double TellSeconds = 5;
	const int MostKeys = 2048;
	const string Actor = "CAnticheat";
	const string Left = "they had already left.";

	List<string> _ids = new List<string>();
	List<string> _actions = new List<string>();
	List<string> _reasons = new List<string>();
	// Each entry's flag ids, comma-separated (ids never hold a comma): the one that queued it, then those folded into it
	List<string> _flags = new List<string>();
	List<int> _folded = new List<int>();
	// When each may run (host clock): a cheat kick or ban waits a random while, so its cause can't be told from its timing
	List<double> _due = new List<double>();
	Dictionary<string, double> _alertedAt = new Dictionary<string, double>();
	Dictionary<string, double> _toldAt = new Dictionary<string, double>();

	/// <summary>
	/// Queues a kick or ban of the player (Steam ID) for flag <paramref name="flagId"/>. Null when queued (or folded into
	/// the same or a stronger one already waiting for them: its outcome is then recorded on this flag too), else why it
	/// can't be. It runs once the host clock reaches <paramref name="dueAt"/> (now or earlier: at the next tick).
	/// </summary>
	public string Queue( string steamId, string action, string reason, string flagId, double dueAt )
	{
		if ( action != CAnticheatActions.Kick && action != CAnticheatActions.Ban ) return $"'{action}' isn't a kick or a ban.";
		for ( int i = 0; i < _ids.Count; i++ )
		{
			if ( _ids[i] != steamId || CAnticheatActions.Rank( _actions[i] ) < CAnticheatActions.Rank( action ) ) continue;
			if ( _folded[i] < MostFolded )
			{
				_flags[i] = _flags[i] + "," + flagId;
				_folded[i] = _folded[i] + 1;
			}

			return null;
		}

		if ( _ids.Count >= MostQueued ) return $"{MostQueued} kicks and bans were already waiting.";
		_ids.Add( steamId );
		_actions.Add( action );
		_reasons.Add( reason );
		_flags.Add( flagId );
		_folded.Add( 0 );
		_due.Add( dueAt );
		return null;
	}

	/// <summary>Whether a kick or ban of the player is waiting.</summary>
	public bool Waiting( string steamId ) => _ids.Contains( steamId );

	/// <summary>Drops what waits for a player (staff forgave them). True when something did.</summary>
	public bool Cancel( string steamId )
	{
		var found = false;
		for ( int i = _ids.Count - 1; i >= 0; i-- )
		{
			if ( _ids[i] != steamId ) continue;
			RemoveAt( i );
			found = true;
		}

		return found;
	}

	void RemoveAt( int i )
	{
		_ids.RemoveAt( i );
		_actions.RemoveAt( i );
		_reasons.RemoveAt( i );
		_flags.RemoveAt( i );
		_folded.RemoveAt( i );
		_due.RemoveAt( i );
	}

	/// <summary>
	/// Runs a few queued actions (each tick); one that doesn't happen is recorded on every flag folded into it in
	/// <paramref name="log"/>. True when a flag changed so.
	/// </summary>
	public bool Run( CAnticheatSettings settings, CAnticheatFlagLog log )
	{
		var changed = false;
		var now = RealTime.Now;
		var ran = 0;
		for ( int i = 0; i < _ids.Count && i < MostQueued && ran < RunsPerTick; i++ )
		{
			if ( _due[i] > now ) continue;
			var id = _ids[i];
			var action = _actions[i];
			var reason = settings.Silent ? "Removed by the server." : _reasons[i];
			var flags = _flags[i];
			RemoveAt( i );
			i--;
			ran++;
			string problem;
			try
			{
				problem = action == CAnticheatActions.Ban ? Superuser.Ban( id, (long)settings.BanMinutes * 60, reason, Actor ) : Kick( id, reason );
			}
			catch ( Exception e )
			{
				problem = e.Message;
			}

			if ( problem is null && action != CAnticheatActions.Ban ) continue;
			var ids = flags.Split( ',' );
			if ( problem is null )
			{
				var state = SuperuserHost.Find( Game.ActiveScene ).State;
				var ban = state.Data.Ledger.Active( id, SuperuserModerationKind.Ban, SuperuserHostState.Now() );
				if ( ban is not null )
				{
					for ( int f = 0; f < ids.Length && f <= MostFolded; f++ ) log.LinkBan( ids[f], id, ban.Id );
					changed = true;
				}
				continue;
			}
			// Every folded flag reads the outcome; the warning and staff alert go once
			// Someone who left while their kick waited is no failure to tell staff about
			if ( problem == Left )
			{
				for ( int f = 0; f < ids.Length && f <= MostFolded; f++ ) log.Fail( ids[f], "left before the kick" );
				changed = true;
				continue;
			}

			for ( int f = 1; f < ids.Length && f <= MostFolded; f++ ) log.Fail( ids[f], $"{action} failed: {problem}" );
			Failed( settings, log, ids[0], id, action, problem );
			changed = true;
		}

		return changed;
	}

	static string Kick( string steamId, string reason )
	{
		foreach ( var connection in Connection.All )
			if ( connection.SteamId.ToString() == steamId ) return Superuser.Kick( connection, reason, Actor );
		return Left;
	}

	/// <summary>A kick or ban that didn't happen: on its flag, in the log, and to staff.</summary>
	public void Failed( CAnticheatSettings settings, CAnticheatFlagLog log, string flagId, string steamId, string action, string problem )
	{
		var why = $"{action} failed: {problem}";
		log.Fail( flagId, why );
		Log.Warning( $"CAnticheat: couldn't {action} {steamId}: {problem}" );
		Alert( settings, steamId + "|failed", $"CAnticheat couldn't {action} {steamId}: {problem}" );
	}

	/// <summary>A chat line to every online player holding canticheat.alerts, unless one went for this key lately.</summary>
	public void Alert( CAnticheatSettings settings, string key, string text )
	{
		if ( !settings.Alerts || Superuser.SettingValue( SuperuserCoreSettings.AlertsChat ) == "false" || !Due( _alertedAt, key, settings.AlertSeconds ) ) return;
		foreach ( var connection in Connection.All )
			if ( Superuser.Has( connection, "canticheat.alerts" ) ) Superuser.Notify( connection, text );
	}
	/// <summary>A chat line to the player (not in silent mode), at most once every few seconds.</summary>
	public void Tell( CAnticheatSettings settings, Connection player, string text )
	{
		if ( settings.Silent || player is null || !Due( _toldAt, player.SteamId.ToString(), TellSeconds ) ) return;
		Superuser.Notify( player, text );
	}

	static bool Due( Dictionary<string, double> times, string key, double seconds )
	{
		var now = RealTime.Now;
		if ( times.ContainsKey( key ) && now - times[key] < seconds ) return false;
		if ( times.Count >= MostKeys ) times.Clear();
		times[key] = now;
		return true;
	}
}
