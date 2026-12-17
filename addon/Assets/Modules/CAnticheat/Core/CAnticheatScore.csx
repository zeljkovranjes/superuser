/// <summary>
/// Suspicion per player (Steam ID): what their flags of the last minutes add up to. One check counts at most
/// <see cref="MostPerCheck"/> of its flags, so a single noisy check can never carry a player far; tripping many
/// different checks does. A player is judged against the others online (<see cref="Typical"/>): when something makes
/// everyone score (an addon, a rough map, a slow server), the bar rises with them. Times are host seconds.
/// Kept after a player leaves, until it ages out, so rejoining doesn't wipe it.
/// </summary>
public sealed class CAnticheatScore
{
	public const int MostPlayers = 512;
	public const int MostEntries = 96;
	public const int MostPerCheck = 3;
	/// <summary>How much of the other players' typical score is added to every threshold.</summary>
	public const double CrowdShare = 2.0;
	/// <summary>Fewer other players than this give no typical score (too few to compare with).</summary>
	public const int LeastCrowd = 4;

	public const int None = 0;
	public const int Watch = 1;
	public const int Kick = 2;
	public const int Ban = 3;

	Dictionary<string, List<double>> _times = new Dictionary<string, List<double>>();
	Dictionary<string, List<string>> _checks = new Dictionary<string, List<string>>();
	Dictionary<string, List<double>> _points = new Dictionary<string, List<double>>();
	Dictionary<string, List<bool>> _proof = new Dictionary<string, List<bool>>();
	Dictionary<string, int> _stage = new Dictionary<string, int>();
	Dictionary<string, double> _tally = new Dictionary<string, double>();
	Dictionary<string, int> _counts = new Dictionary<string, int>();
	List<double> _sorted = new List<double>();

	/// <summary>A flag: <paramref name="points"/> for the check <paramref name="check"/>, a proof or a hint.</summary>
	public void Add( string steamId, string check, double points, bool proof, double now )
	{
		if ( string.IsNullOrEmpty( steamId ) || string.IsNullOrEmpty( check ) || points <= 0 ) return;
		if ( !_times.ContainsKey( steamId ) )
		{
			if ( _times.Count >= MostPlayers ) DropOldest();
			_times[steamId] = new List<double>();
			_checks[steamId] = new List<string>();
			_points[steamId] = new List<double>();
			_proof[steamId] = new List<bool>();
		}

		var times = _times[steamId];
		if ( times.Count >= MostEntries ) RemoveAt( steamId, 0 );
		times.Add( now );
		_checks[steamId].Add( check );
		_points[steamId].Add( points );
		_proof[steamId].Add( proof );
	}

	/// <summary>The player's score from the last <paramref name="window"/> seconds.</summary>
	public double Value( string steamId, double now, double window )
	{
		Tally( steamId, now, window, false );
		var total = 0.0;
		foreach ( var check in _tally.Keys ) total += _tally[check];
		return total;
	}

	/// <summary>How many different checks flagged the player in the window.</summary>
	public int Checks( string steamId, double now, double window )
	{
		Tally( steamId, now, window, false );
		return _tally.Count;
	}

	/// <summary>How many different proof checks flagged the player in the window.</summary>
	public int Proofs( string steamId, double now, double window )
	{
		Tally( steamId, now, window, true );
		return _tally.Count;
	}

	/// <summary>The checks behind the score, strongest first (at most <paramref name="most"/>).</summary>
	public List<string> Reasons( string steamId, double now, double window, int most )
	{
		Tally( steamId, now, window, false );
		var reasons = new List<string>();
		for ( int n = 0; n < most && n < _tally.Count; n++ )
		{
			string best = null;
			foreach ( var check in _tally.Keys )
				if ( !reasons.Contains( check ) && (best is null || _tally[check] > _tally[best]) ) best = check;
			if ( best is null ) break;
			reasons.Add( best );
		}

		return reasons;
	}

	// Each check's share of the score: its flags in the window, at most MostPerCheck of them, strongest first
	void Tally( string steamId, double now, double window, bool proofOnly )
	{
		_tally.Clear();
		_counts.Clear();
		if ( steamId is null || !_times.ContainsKey( steamId ) ) return;
		var times = _times[steamId];
		var checks = _checks[steamId];
		var points = _points[steamId];
		var proof = _proof[steamId];
		// Newest first, so the flags counted are the latest ones
		for ( int i = times.Count - 1; i >= 0; i-- )
		{
			if ( now - times[i] > window || (proofOnly && !proof[i]) ) continue;
			var check = checks[i];
			var count = _counts.ContainsKey( check ) ? _counts[check] : 0;
			if ( count >= MostPerCheck ) continue;
			_counts[check] = count + 1;
			_tally[check] = (_tally.ContainsKey( check ) ? _tally[check] : 0.0) + points[i];
		}
	}

	/// <summary>
	/// What the other players score: the upper quartile of the scores of <paramref name="online"/> but
	/// <paramref name="except"/>; 0 with fewer than <see cref="LeastCrowd"/> of them.
	/// </summary>
	public double Typical( List<string> online, string except, double now, double window )
	{
		_sorted.Clear();
		for ( int i = 0; i < online.Count && i < MostPlayers; i++ )
		{
			if ( online[i] == except ) continue;
			_sorted.Add( Value( online[i], now, window ) );
		}

		if ( _sorted.Count < LeastCrowd ) return 0;
		_sorted.Sort();
		return _sorted[(_sorted.Count * 3) / 4];
	}

	/// <summary>
	/// The stage a score has reached: <see cref="Ban"/>, <see cref="Kick"/>, <see cref="Watch"/> or <see cref="None"/>.
	/// Each threshold (0: off) is raised by <see cref="CrowdShare"/> times <paramref name="typical"/>. Kicks and bans
	/// also need <paramref name="proofs"/> of at least one, or hints from <paramref name="hintChecks"/> different
	/// checks (0: hints alone never remove anyone).
	/// </summary>
	public static int StageFor( double value, double typical, double watchAt, double kickAt, double banAt, int proofs, int checks, int hintChecks )
	{
		var lift = CrowdShare * Math.Max( 0.0, typical );
		var acts = proofs > 0 || (hintChecks > 0 && checks >= hintChecks);
		if ( acts && banAt > 0 && value >= banAt + lift ) return Ban;
		if ( acts && kickAt > 0 && value >= kickAt + lift ) return Kick;
		if ( watchAt > 0 && value >= watchAt + lift ) return Watch;
		return None;
	}

	/// <summary>
	/// Records the stage a player is at and says whether it is new: true once each time a player climbs to a higher
	/// stage; falling back to none lets the next climb count again.
	/// </summary>
	public bool Reached( string steamId, int stage )
	{
		var was = _stage.ContainsKey( steamId ) ? _stage[steamId] : None;
		if ( stage == None )
		{
			_stage.Remove( steamId );
			return false;
		}

		if ( stage <= was ) return false;
		if ( _stage.Count >= MostPlayers * 2 ) _stage.Clear();
		_stage[steamId] = stage;
		return true;
	}

	public int StageOf( string steamId ) => steamId is not null && _stage.ContainsKey( steamId ) ? _stage[steamId] : None;

	/// <summary>Forgets a player (staff forgave them).</summary>
	public void Forget( string steamId )
	{
		if ( steamId is null ) return;
		_times.Remove( steamId );
		_checks.Remove( steamId );
		_points.Remove( steamId );
		_proof.Remove( steamId );
		_stage.Remove( steamId );
	}

	/// <summary>Drops what aged out of the window (now and then), so players long gone don't stay.</summary>
	public void Prune( double now, double window )
	{
		var gone = new List<string>();
		foreach ( var id in _times.Keys )
		{
			var times = _times[id];
			while ( times.Count > 0 && now - times[0] > window ) RemoveAt( id, 0 );
			if ( times.Count == 0 ) gone.Add( id );
		}

		for ( int i = 0; i < gone.Count; i++ ) Forget( gone[i] );
	}

	public int Count => _times.Count;

	void RemoveAt( string steamId, int index )
	{
		_times[steamId].RemoveAt( index );
		_checks[steamId].RemoveAt( index );
		_points[steamId].RemoveAt( index );
		_proof[steamId].RemoveAt( index );
	}

	void DropOldest()
	{
		string oldest = null;
		var oldestAt = double.MaxValue;
		foreach ( var id in _times.Keys )
		{
			var times = _times[id];
			var last = times.Count == 0 ? -1.0 : times[times.Count - 1];
			if ( last >= oldestAt ) continue;
			oldestAt = last;
			oldest = id;
		}

		if ( oldest is not null ) Forget( oldest );
	}
}
