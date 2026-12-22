/// <summary>
/// Rank bypass pairs for client prediction, swept a few pairs a frame. Buddy rights are published directly on
/// a change, never from a partially stale sweep. The host decides again on every action it sees.
/// </summary>
public sealed class SuperuserPropProtectionRules
{
	const int MaximumPlayers = 128;
	const int MaximumOwners = 256;
	const int PairsPerFrame = 256;
	const float SweepSeconds = 1f;

	List<Connection> _players = new List<Connection>();
	List<string> _ids = new List<string>();
	List<string> _owners = new List<string>();
	List<string> _away = new List<string>();
	List<string> _sorted = new List<string>();
	// One flag per (actor, owner) pair of this sweep, and the lists and flags last published: a sweep that changed
	// nothing allocates nothing
	List<bool> _allowed = new List<bool>();
	List<bool> _allowedSent = new List<bool>();
	List<string> _idsSent = new List<string>();
	List<string> _ownersSent = new List<string>();
	string _allowedText = "";
	bool _sweeping;
	int _pair;
	float _sweptAt = -100f;

	// One rules object per policy. Access depends only on the actor's current setting ranks, action and
	// two authenticated facts. A physgun grip asks every tick, so memoize those 16 possible decisions.
	Dictionary<string, List<string>> _ranks = new Dictionary<string, List<string>>();
	Dictionary<string, int> _asked = new Dictionary<string, int>();
	Dictionary<string, int> _permitted = new Dictionary<string, int>();
	bool _accessChanged;

	void TrackRank( Connection actor, string id )
	{
		var ranks = Superuser.SharedRanksOf( actor );
		if ( _ranks.ContainsKey( id ) && _ranks[id] == ranks ) return;
		if ( _ranks.Count >= MaximumOwners )
		{
			_ranks.Clear();
			_asked.Clear();
			_permitted.Clear();
		}
		_ranks[id] = ranks;
		_asked[id] = 0;
		_permitted[id] = 0;
		_accessChanged = true;
	}

	public bool Permits( SuperuserPropProtectionSettings settings, Connection actor, string id, string part, bool shared, bool bypass )
	{
		if ( !settings.Listening( "props.access" ) ) return true;
		TrackRank( actor, id );
		return Check( settings, id, part, shared, bypass );
	}

	bool Check( SuperuserPropProtectionSettings settings, string id, string part, bool shared, bool bypass )
	{
		var action = part == "physgun" ? SuperuserPropProtectionNet.GuardPhysgun : part == "tool" ? SuperuserPropProtectionNet.GuardToolgun
			: part == "use" ? SuperuserPropProtectionNet.GuardCarry : 8;
		var bit = action << ((shared ? 4 : 0) + (bypass ? 8 : 0));
		if ( (_asked[id] & bit) == 0 )
		{
			var decision = settings.Decide( "props.access", id, "",
				new List<SBValue> { SBDataValue.Text( part ), SBDataValue.Bool( shared ), SBDataValue.Bool( bypass ) } );
			_asked[id] |= bit;
			if ( !decision.Denied ) _permitted[id] |= bit;
		}
		return (_permitted[id] & bit) != 0;
	}

	// A remote tool selection can't wait for the host. Send three action masks per actor, not one per
	// (actor, owner): shared only, bypass only, and both. A buddy edit then takes effect immediately.
	const string Masks = "01234567";

	public string Prediction( SuperuserPropProtectionSettings settings )
	{
		_accessChanged = false;
		if ( !settings.Listening( "props.access" ) || Guards( settings ) == 0 ) return "";
		var text = new StringBuilder();
		var count = 0;
		foreach ( var actor in Connection.All )
		{
			if ( ++count > MaximumPlayers ) break;
			var id = actor.SteamId.ToString();
			// Track even actors without grants: a promotion can make bypass possible on the next sweep.
			TrackRank( actor, id );
			var canBypass = Superuser.Has( actor, SuperuserPropProtectionState.Bypass );
			text.Append( ',' ).Append( id ).Append( ':' );
			for ( var facts = 1; facts <= 3; facts++ )
			{
				var shared = (facts & 1) != 0;
				var bypass = (facts & 2) != 0;
				var mask = 0;
				if ( (!shared || settings.BuddiesOn) && (!bypass || canBypass) )
				{
					if ( settings.GuardPhysgun && Check( settings, id, "physgun", shared, bypass ) ) mask |= SuperuserPropProtectionNet.GuardPhysgun;
					if ( settings.GuardToolgun && Check( settings, id, "tool", shared, bypass ) ) mask |= SuperuserPropProtectionNet.GuardToolgun;
					if ( settings.GuardCarry && Check( settings, id, "use", shared, bypass ) ) mask |= SuperuserPropProtectionNet.GuardCarry;
				}
				text.Append( Masks[mask] );
			}
		}
		_accessChanged = false;
		return text.Append( ',' ).ToString();
	}

	public static bool Predicted( string text, string actor, int guard, bool shared, bool bypass )
	{
		if ( !shared && !bypass ) return false;
		if ( text == "" ) return true;
		var key = "," + actor + ":";
		var start = text.IndexOf( key, System.StringComparison.Ordinal );
		if ( start < 0 ) return false;
		var index = start + key.Length + (shared ? 1 : 0) + (bypass ? 2 : 0) - 1;
		if ( index >= text.Length ) return false;
		var mask = Masks.IndexOf( text[index] );
		return mask >= 0 && (mask & guard) != 0;
	}

	/// <summary>One frame of the sweep.</summary>
	public void Sweep( SuperuserPropProtectionState state, SuperuserPropProtectionNet net )
	{
		if ( !_sweeping )
		{
			if ( RealTime.Now - _sweptAt < SweepSeconds ) return;
			_sweptAt = RealTime.Now;
			Begin( state );
			if ( _accessChanged || !SameIds( _ids, _idsSent ) ) net.Access = Prediction( state.Settings );
		}

		var actors = _players.Count;
		var owners = _owners.Count;
		var total = actors * owners;
		var asked = 0;
		while ( asked < PairsPerFrame && _pair < total )
		{
			var actor = _pair / owners;
			var owner = _pair % owners;
			_pair++;
			asked++;
			var actorId = _ids[actor];
			var ownerId = _owners[owner];
			if ( actorId == ownerId ) continue;
			_allowed[_pair - 1] = state.MayBypass( _players[actor], ownerId );
		}

		if ( _pair < total ) return;
		_sweeping = false;
		var rosterChanged = !SameIds( _ids, _idsSent ) || !SameIds( _owners, _ownersSent );
		if ( rosterChanged ) net.PublishBuddies();
		if ( rosterChanged || !SameFlags( _allowed, _allowedSent ) )
		{
			_allowedText = Joined();
			Remember();
		}

		if ( net.Allowed != _allowedText ) net.Allowed = _allowedText;
	}

	// Actors are the players online; owners are those plus the departed owners whose props still stand
	void Begin( SuperuserPropProtectionState state )
	{
		_sweeping = true;
		_players.Clear();
		_ids.Clear();
		_owners.Clear();
		foreach ( var connection in Connection.All )
		{
			if ( _players.Count >= MaximumPlayers ) break;
			var id = connection.SteamId.ToString();
			if ( _ranks.ContainsKey( id ) && _ranks[id] != Superuser.SharedRanksOf( connection ) ) _accessChanged = true;
			_players.Add( connection );
			_ids.Add( id );
			_owners.Add( id );
		}

		state.Departures.Away( _away, MaximumOwners );
		foreach ( var id in _away )
			if ( !_owners.Contains( id ) ) _owners.Add( id );
		_allowed.Clear();
		var total = _ids.Count * _owners.Count;
		for ( var i = 0; i < total; i++ ) _allowed.Add( false );

		_pair = 0;
	}

	void Remember()
	{
		_idsSent.Clear();
		_idsSent.AddRange( _ids );
		_ownersSent.Clear();
		_ownersSent.AddRange( _owners );
		_allowedSent.Clear();
		_allowedSent.AddRange( _allowed );
	}

	static bool SameIds( List<string> a, List<string> b )
	{
		if ( a.Count != b.Count ) return false;
		for ( var i = 0; i < a.Count; i++ )
			if ( a[i] != b[i] ) return false;
		return true;
	}

	static bool SameFlags( List<bool> a, List<bool> b )
	{
		if ( a.Count != b.Count ) return false;
		for ( var i = 0; i < a.Count; i++ )
			if ( a[i] != b[i] ) return false;
		return true;
	}

	// Delimit both ends so checking an exact pair never copies the whole published list.
	string Joined()
	{
		var owners = _owners.Count;
		_sorted.Clear();
		for ( var i = 0; i < _allowed.Count; i++ )
		{
			if ( !_allowed[i] ) continue;
			_sorted.Add( _ids[i / owners] + ">" + _owners[i % owners] );
		}

		if ( _sorted.Count == 0 ) return "";
		_sorted.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		return "," + string.Join( ",", _sorted ) + ",";
	}

	/// <summary>Which grabs every machine refuses itself, from the settings.</summary>
	public static int Guards( SuperuserPropProtectionSettings settings )
	{
		var guards = 0;
		if ( settings.GuardPhysgun ) guards |= SuperuserPropProtectionNet.GuardPhysgun;
		if ( settings.GuardToolgun ) guards |= SuperuserPropProtectionNet.GuardToolgun;
		if ( settings.GuardCarry ) guards |= SuperuserPropProtectionNet.GuardCarry;
		return guards;
	}

	/// <summary>On any machine: whether a published pair list holds "a&gt;b".</summary>
	public static bool Holds( string pairs, string first, string second )
	{
		if ( string.IsNullOrEmpty( pairs ) || first is null || second is null ) return false;
		return pairs.Contains( "," + first + ">" + second + "," );
	}
}
