/// <summary>
/// Answers "may A do permission P (to player B)" with a reason. Permissions are exact keys, denied until granted:
/// a direct player entry beats group entries, and among groups a deny beats an allow. Owners have every known
/// permission; the server console has every known permission and may target anyone. Against a player, the actor's
/// immunity must be higher than the target's (or equal, when <c>equalRankMayAct</c>); nobody but the console acts on an
/// owner (not even another owner: the setting is for staff ranks), and nobody on themself.
/// It works on its own copy of the ranks and owners taken when it is made: later edits to them don't reach it, so
/// apply an edit by making a new resolver and swap it in only once that succeeded. Answers are cached, so repeated
/// checks (tools, physgun, damage) don't allocate.
/// </summary>
public sealed class SuperuserRankResolver
{
	/// <summary>The actor id of the dedicated server's console (Steam IDs are digits, so it can't clash).</summary>
	public const string Console = "console";
	public const int ConsoleImmunity = 1000;
	public const int MaximumPermissions = 4096;

	/// <summary>Players and answers kept in the caches before they are cleared.</summary>
	public const int MaximumCached = 8192;

	HashSet<string> _known = new HashSet<string>();
	HashSet<string> _owners = new HashSet<string>();
	HashSet<string> _testers;
	bool _equalRankMayAct;

	// The copy of the ranks
	Dictionary<string, List<string>> _ancestors = new Dictionary<string, List<string>>();
	Dictionary<string, int> _groupImmunity = new Dictionary<string, int>();
	Dictionary<string, Dictionary<string, SuperuserPermissionEffect>> _groupEntries = new Dictionary<string, Dictionary<string, SuperuserPermissionEffect>>();
	Dictionary<string, List<string>> _userGroups = new Dictionary<string, List<string>>();
	Dictionary<string, Dictionary<string, SuperuserPermissionEffect>> _userEntries = new Dictionary<string, Dictionary<string, SuperuserPermissionEffect>>();

	// Per player, worked out on first use
	Dictionary<string, List<string>> _applicable = new Dictionary<string, List<string>>();
	Dictionary<string, int> _immunity = new Dictionary<string, int>();
	Dictionary<string, string> _rank = new Dictionary<string, string>();
	Dictionary<string, List<string>> _settingRanks = new Dictionary<string, List<string>>();
	Dictionary<string, List<string>> _directRanks = new Dictionary<string, List<string>>();
	Dictionary<string, bool> _settingsAny = new Dictionary<string, bool>();
	Dictionary<string, Dictionary<string, SuperuserRankDecision>> _decisions = new Dictionary<string, Dictionary<string, SuperuserRankDecision>>();

	// Answers against a target, per actor and permission, keyed by the target's immunity (-1: the actor themself)
	Dictionary<string, Dictionary<string, Dictionary<int, SuperuserRankDecision>>> _targetDecisions = new Dictionary<string, Dictionary<string, Dictionary<int, SuperuserRankDecision>>>();
	int _cachedDecisions;

	/// <summary>
	/// Resolves over a copy of <c>ranks</c> (validated here) and <c>owners</c>. <c>knownPermissions</c> are the keys
	/// registered by Superuser and its modules: any other key is denied to everyone. Throws when the ranks don't validate.
	/// </summary>
	/// <remarks><paramref name="network"/> gives players one more of these groups by Steam ID (their network rank); one that doesn't exist here does nothing.</remarks>
	public SuperuserRankResolver( SuperuserRanks ranks, SuperuserOwners owners, List<string> knownPermissions, bool equalRankMayAct, Dictionary<string, string> network = null )
	{
		if ( ranks is null || owners is null || knownPermissions is null ) throw new Exception( "Ranks, owners and permissions are required." );
		var problem = ranks.Validate();
		if ( problem is not null ) throw new Exception( "Invalid ranks: " + problem );
		if ( knownPermissions.Count > MaximumPermissions ) throw new Exception( $"At most {MaximumPermissions} permissions." );
		foreach ( var permission in knownPermissions )
			if ( !SuperuserKey.IsValid( permission ) || !_known.Add( permission ) ) throw new Exception( $"Permission '{permission}' is malformed or repeated." );

		foreach ( var id in owners.Ids() ) _owners.Add( id );
		foreach ( var group in ranks.Groups() )
		{
			_ancestors[group.Id] = ranks.Ancestors( group.Id );
			_groupImmunity[group.Id] = group.Immunity;
			_groupEntries[group.Id] = Copy( group.Permissions );
		}

		foreach ( var user in ranks.Users() )
		{
			_userGroups[user.SteamId] = user.Groups();
			if ( user.Permissions.Count > 0 ) _userEntries[user.SteamId] = Copy( user.Permissions );
		}
		if ( network is not null )
			foreach ( var id in network.Keys )
			{
				if ( !_groupImmunity.ContainsKey( network[id] ) ) continue;
				if ( !_userGroups.ContainsKey( id ) ) _userGroups[id] = new List<string>();
				if ( !_userGroups[id].Contains( network[id] ) ) _userGroups[id].Add( network[id] );
			}

		_equalRankMayAct = equalRankMayAct;
	}

	public bool EqualRankMayAct => _equalRankMayAct;

	// Apply to the freshly constructed snapshot only. Saved membership, grants and ownership stay intact.
	public bool TestRank( string actor, string group )
	{
		if ( !_owners.Contains( actor ) || !_groupImmunity.ContainsKey( group ) ) return false;
		_testers ??= new HashSet<string>();
		_testers.Add( actor );
		_owners.Remove( actor );
		_userGroups[actor] = new List<string> { group };
		_userEntries.Remove( actor );
		_directRanks.Remove( actor );
		_settingRanks.Remove( actor );
		_settingsAny.Remove( actor );
		_applicable.Remove( actor );
		ClearDecisions();
		return true;
	}

	public bool Testing( string actor ) => _testers is not null && _testers.Contains( actor );
	public int TargetImmunity( string target ) => Testing( target ) ? SuperuserOwners.OwnerImmunity : Immunity( target );

	/// <summary>Whether this player has only the shared player-group permissions, using the applied rank snapshot.</summary>
	public bool UsesDefaultPermissions( string actor )
		=> actor != Console && !_owners.Contains( actor ) && !_userEntries.ContainsKey( actor )
			&& (!_userGroups.ContainsKey( actor ) || _userGroups[actor].Count == 0);

	/// <summary>The highest immunity among a player's groups; owners 100, the console above all.</summary>
	public int Immunity( string actor )
	{
		if ( actor == Console ) return ConsoleImmunity;
		if ( _owners.Contains( actor ) ) return SuperuserOwners.OwnerImmunity;
		Profile( actor );
		return _immunity[actor];
	}

	/// <summary>
	/// The player's rank: their applicable group with the highest immunity (the first by id on a tie). Owners and the
	/// console answer "owner" and "console"; they have no rank limits.
	/// </summary>
	public string RankGroup( string actor )
	{
		if ( actor == Console ) return Console;
		if ( _owners.Contains( actor ) ) return SuperuserGroup.OwnerId;
		Profile( actor );
		return _rank[actor];
	}

	/// <summary>
	/// The ranks whose setting overrides apply, the one that wins first: "owner" for owners, then the groups the player
	/// is in at their highest level, then each of those groups' parents (so a rank inherits a parent's override until
	/// it sets its own), then "player" when they are in no group. Cached: the same list comes back until the resolver
	/// is replaced. Don't change it.
	/// </summary>
	public List<string> SettingRanks( string actor )
	{
		if ( _settingRanks.ContainsKey( actor ) ) return _settingRanks[actor];
		if ( _settingRanks.Count >= MaximumCached ) _settingRanks.Clear();
		var ranks = new List<string>();
		var owner = _owners.Contains( actor );
		if ( owner ) ranks.Add( SuperuserGroup.OwnerId );
		var groups = TopGroups( actor );
		ranks.AddRange( groups );
		for ( var i = 0; i < groups.Count; i++ )
		{
			if ( !_ancestors.ContainsKey( groups[i] ) ) continue;
			foreach ( var ancestor in _ancestors[groups[i]] )
			{
				if ( ancestor == groups[i] || ranks.Contains( ancestor ) ) continue;
				ranks.Add( ancestor );
			}
		}

		if ( !owner && groups.Count == 0 && actor != Console ) ranks.Add( SuperuserRanks.PlayerGroup );
		_settingRanks[actor] = ranks;
		return ranks;
	}

	/// <summary>Exact area membership, without inherited setting defaults. Shared until the next rank edit.</summary>
	public List<string> DirectRanks( string actor )
	{
		if ( _directRanks.ContainsKey( actor ) ) return _directRanks[actor];
		if ( _directRanks.Count >= MaximumCached ) _directRanks.Clear();
		var ranks = _owners.Contains( actor ) ? new List<string> { SuperuserGroup.OwnerId } : TopGroups( actor );
		if ( ranks.Count == 0 && actor != Console ) ranks.Add( SuperuserRanks.PlayerGroup );
		_directRanks[actor] = ranks;
		return ranks;
	}

	/// <summary>Whether the player is in exactly this rank, whatever other ranks they are in; a rank that inherits it doesn't count.</summary>
	public bool InRank( string actor, string rank )
	{
		var groups = _userGroups.ContainsKey( actor ) ? _userGroups[actor] : null;
		return groups is null || groups.Count == 0 ? rank == SuperuserRanks.PlayerGroup : groups.Contains( rank );
	}

	List<string> TopGroups( string actor )
	{
		var groups = new List<string>();
		if ( !_userGroups.ContainsKey( actor ) ) return groups;
		var top = -1;
		foreach ( var groupId in _userGroups[actor] )
		{
			var level = GroupLevel( groupId );
			if ( level > top ) groups.Clear();
			if ( level < top ) continue;
			groups.Add( groupId );
			top = level;
		}

		groups.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		return groups;
	}

	/// <summary>
	/// The player's groups that grant this permission (through their own or inherited entries, none of those denying
	/// it), keeping those at the highest immunity among them, by id (a copy). Rank limits come only from these, so a
	/// higher group that doesn't grant the permission can't lift the limit of the one that does. Empty for owners, the
	/// console, or when no group grants it.
	/// </summary>
	public List<string> GrantingGroups( string actor, string permission )
	{
		var granting = new List<string>();
		if ( actor == Console || _owners.Contains( actor ) || !SuperuserSteamId.IsValid( actor ) ) return granting;
		Profile( actor );
		var level = -1;
		foreach ( var groupId in _applicable[actor] )
		{
			if ( !Grants( groupId, permission ) ) continue;
			var groupLevel = GroupLevel( groupId );
			if ( groupLevel > level ) granting.Clear();
			if ( groupLevel < level ) continue;
			granting.Add( groupId );
			level = groupLevel;
		}

		return granting;
	}

	/// <summary>Whether a rank allows the permission through its own or inherited entries, none of them denying it.</summary>
	public bool RankHolds( string groupId, string permission ) => _groupImmunity.ContainsKey( groupId ) && Grants( groupId, permission );

	bool Grants( string groupId, string permission )
	{
		var ancestors = _ancestors[groupId];
		if ( DeniedAmong( ancestors, permission ) ) return false;
		foreach ( var ancestor in ancestors )
			if ( _groupEntries[ancestor].ContainsKey( permission ) ) return true;
		return false;
	}

	/// <summary>
	/// Does one of the player's groups grant this permission, with no group denying it? False when only a direct
	/// player entry allows it (rank limits then can't come from the player's own groups).
	/// </summary>
	public bool GrantedByGroups( string actor, string permission )
	{
		if ( actor == Console || _owners.Contains( actor ) ) return true;
		if ( !SuperuserSteamId.IsValid( actor ) ) return false;
		Profile( actor );
		var granted = false;
		foreach ( var groupId in _applicable[actor] )
		{
			var entries = _groupEntries[groupId];
			if ( !entries.ContainsKey( permission ) ) continue;
			if ( entries[permission] == SuperuserPermissionEffect.Deny ) return false;
			granted = true;
		}

		return granted;
	}

	/// <summary>May the actor (a Steam ID or <see cref="Console"/>) use this permission at all? Repeated answers are cached.</summary>
	public SuperuserRankDecision Explain( string actor, string permission )
	{
		if ( actor != Console && !SuperuserSteamId.IsValid( actor ) ) return Denied( "The caller couldn't be identified.", 0 );
		if ( permission is null || !_known.Contains( permission ) ) return Denied( $"'{permission}' isn't a known permission.", Immunity( actor ) );
		if ( _decisions.ContainsKey( actor ) && _decisions[actor].ContainsKey( permission ) ) return _decisions[actor][permission];

		var decision = Decide( actor, permission );
		if ( _cachedDecisions >= MaximumCached ) ClearDecisions();

		if ( !_decisions.ContainsKey( actor ) ) _decisions[actor] = new Dictionary<string, SuperuserRankDecision>();
		_decisions[actor][permission] = decision;
		_cachedDecisions++;
		return decision;
	}

	/// <summary>
	/// Whether an address ban by <c>author</c>, made at immunity <c>rank</c> (its author's then), keeps this player out:
	/// only players below that rank, or at it when equal ranks may act on each other; never the author, and never an
	/// owner, whoever made it (the console included).
	/// </summary>
	public bool KeptByAddressBan( string author, int rank, string player )
	{
		if ( player == author || !SuperuserSteamId.IsValid( player ) ) return false;
		var level = TargetImmunity( player );
		if ( level >= SuperuserOwners.OwnerImmunity ) return false;
		return level < rank || (level == rank && _equalRankMayAct);
	}

	/// <summary>
	/// May the actor use this permission against the target player (kick, ban, gag, ...)? The answer depends only on the
	/// actor, the permission and the target's immunity, so it is cached on those and repeated checks don't allocate.
	/// </summary>
	public SuperuserRankDecision MayAct( string actor, string permission, string target )
	{
		var decision = Explain( actor, permission );
		if ( !decision.IsAllowed ) return decision;
		if ( !SuperuserSteamId.IsValid( target ) ) return Denied( $"'{target}' isn't a valid Steam ID.", decision.ActorImmunity );

		var level = actor == target ? -1 : TargetImmunity( target );
		var cached = _targetDecisions.ContainsKey( actor ) && _targetDecisions[actor].ContainsKey( permission ) ? _targetDecisions[actor][permission] : null;
		if ( cached is not null && cached.ContainsKey( level ) ) return cached[level];

		var answer = Judge( actor, decision, level );
		if ( _cachedDecisions >= MaximumCached ) ClearDecisions();
		if ( !_targetDecisions.ContainsKey( actor ) ) _targetDecisions[actor] = new Dictionary<string, Dictionary<int, SuperuserRankDecision>>();
		if ( !_targetDecisions[actor].ContainsKey( permission ) ) _targetDecisions[actor][permission] = new Dictionary<int, SuperuserRankDecision>();
		_targetDecisions[actor][permission][level] = answer;
		_cachedDecisions++;
		return answer;
	}

	/// <summary>Read-only rank comparison for Check Access. Not a replacement for MayAct's permission check.</summary>
	public SuperuserRankDecision ExplainImmunity( string actor, string target )
	{
		if ( !SuperuserSteamId.IsValid( actor ) || !SuperuserSteamId.IsValid( target ) ) return Denied( "Select two valid players.", 0 );
		var own = Immunity( actor );
		var level = TargetImmunity( target );
		return Judge( actor, Allowed( $"Immunity only: {own} vs {level}. No command permission checked.", own, level ), actor == target ? -1 : level );
	}

	// The rank rules against a target of this immunity (owners are exactly OwnerImmunity; -1 is the actor themself)
	SuperuserRankDecision Judge( string actor, SuperuserRankDecision decision, int targetLevel )
	{
		var actorLevel = decision.ActorImmunity;
		if ( targetLevel < 0 ) return Result( SuperuserRankOutcome.SelfTarget, "You can't do this to yourself.", actorLevel, actorLevel );
		if ( actor == Console ) return Allowed( "The server console may target anyone.", actorLevel, targetLevel );
		if ( targetLevel == SuperuserOwners.OwnerImmunity )
			return Result( SuperuserRankOutcome.OwnerProtected, "Owners can't be targeted; remove them from the owner list first.", actorLevel, targetLevel );
		if ( targetLevel > actorLevel )
			return Result( SuperuserRankOutcome.Immune, $"The target outranks you (immunity {targetLevel}, yours {actorLevel}).", actorLevel, targetLevel );
		if ( targetLevel == actorLevel && !_equalRankMayAct )
			return Result( SuperuserRankOutcome.Immune, $"The target has your rank (immunity {targetLevel}); equal ranks can't act on each other here.", actorLevel, targetLevel );
		return Allowed( decision.Reason, actorLevel, targetLevel );
	}

	void ClearDecisions()
	{
		_decisions.Clear();
		_targetDecisions.Clear();
		_cachedDecisions = 0;
	}

	/// <summary>
	/// May the actor change rank definitions: create or delete groups, change a group's permissions, immunity or
	/// inheritance? Owners (and the console) only; <see cref="SuperuserPermissions.RanksManage"/> doesn't allow it, it
	/// only assigns ranks (<see cref="MayChangeRank"/>).
	/// </summary>
	public SuperuserRankDecision MayEditRanks( string actor )
	{
		if ( actor == Console || _owners.Contains( actor ) ) return Allowed( "Owners define the ranks.", Immunity( actor ), 0 );
		if ( !SuperuserSteamId.IsValid( actor ) ) return Denied( "The caller couldn't be identified.", 0 );
		return Denied( "Only owners can create, delete or change ranks.", Immunity( actor ) );
	}

	/// <summary>
	/// May the actor give the target this rank, or take it away? They need <see cref="SuperuserPermissions.RanksManage"/>
	/// and to outrank the target (<see cref="MayAct"/>, strictly, whatever the equal-rank setting), and the rank, counting
	/// the immunity it inherits, must sit below their own, granting no permission they lack themselves: nobody hands out
	/// or removes a rank at or above their own, or one more powerful than theirs. Owners may grant or remove any rank; only owners grant or remove
	/// <see cref="SuperuserGroup.OwnerId"/>. `player` (no rank) is always below.
	/// </summary>
	public SuperuserRankDecision MayChangeRank( string actor, string target, string groupId )
	{
		var decision = MayAct( actor, SuperuserPermissions.RanksManage, target );
		if ( !decision.IsAllowed ) return decision;
		var actorLevel = decision.ActorImmunity;
		var owner = actor == Console || _owners.Contains( actor );
		if ( groupId == SuperuserGroup.OwnerId )
			return owner ? decision : Denied( "Only owners can make or unmake owners.", actorLevel );
		if ( groupId is null || !_groupImmunity.ContainsKey( groupId ) ) return Denied( $"There is no rank '{groupId}'.", actorLevel );
		if ( owner ) return decision;
		if ( decision.TargetImmunity >= actorLevel )
			return Denied( $"You can only change the rank of players below your own (theirs has immunity {decision.TargetImmunity}).", actorLevel );
		if ( groupId == SuperuserRanks.PlayerGroup ) return decision;
		var problem = GrantProblem( actor, groupId );
		return problem == "" ? decision : Denied( problem, actorLevel );
	}

	/// <summary>Owners in force, including host and runtime grants. Never change the saved owner list from this copy.</summary>
	public HashSet<string> OwnerIds()
	{
		var owners = new HashSet<string>( _owners );
		if ( _testers is not null ) owners.UnionWith( _testers );
		return owners;
	}

	/// <summary>Rank-side restrictions for a manager choosing a group. MayChangeRank also checks the actual target.</summary>
	public string GrantProblem( string actor, string groupId )
	{
		if ( actor == Console || _owners.Contains( actor ) || groupId == SuperuserRanks.PlayerGroup ) return "";
		if ( groupId == SuperuserGroup.OwnerId ) return "Only owners can make or unmake owners.";
		var actorLevel = Immunity( actor );
		var level = GroupLevel( groupId );
		if ( level >= actorLevel ) return $"You can only give or take ranks below your own ('{groupId}' has immunity {level}, yours {actorLevel}).";
		var beyond = PowerBeyond( actor, groupId );
		return beyond is null ? "" : $"Rank '{groupId}' grants '{beyond}', which you don't have.";
	}

	/// <summary>
	/// Whether the actor may change some setting: admin.settings.edit, or any admin.settings.&lt;key&gt; their own entries
	/// or their groups' (inherited ones included) allow and nothing denies. Bounded by their entries, not by the number
	/// of settings; cached until the resolver is replaced.
	/// </summary>
	public bool MayChangeAnySetting( string actor )
	{
		if ( _settingsAny.ContainsKey( actor ) ) return _settingsAny[actor];
		if ( _settingsAny.Count >= MaximumCached ) _settingsAny.Clear();
		var any = Explain( actor, SuperuserPermissions.SettingsEdit ).IsAllowed;
		if ( !any && actor != Console && SuperuserSteamId.IsValid( actor ) )
		{
			Profile( actor );
			if ( _userEntries.ContainsKey( actor ) ) any = GrantsSetting( actor, _userEntries[actor] );
			foreach ( var groupId in _applicable[actor] )
				if ( !any ) any = GrantsSetting( actor, _groupEntries[groupId] );
		}

		_settingsAny[actor] = any;
		return any;
	}

	// An allowed, known admin.settings.* key among these entries that the actor really holds
	bool GrantsSetting( string actor, Dictionary<string, SuperuserPermissionEffect> entries )
	{
		foreach ( var key in entries.Keys )
		{
			if ( entries[key] != SuperuserPermissionEffect.Allow || !key.StartsWith( "admin.settings." ) || !_known.Contains( key ) ) continue;
			if ( Explain( actor, key ).IsAllowed ) return true;
		}

		return false;
	}

	/// <summary>A group's immunity counting what it inherits: a member gets the highest of its ancestors'. Throws for an unknown group.</summary>
	public int GroupLevel( string groupId )
	{
		var level = 0;
		foreach ( var ancestor in _ancestors[groupId] ) level = Math.Max( level, _groupImmunity[ancestor] );
		return level;
	}

	// The first known permission the group (with its ancestors, a deny beating an allow) grants that the actor lacks; null when none
	string PowerBeyond( string actor, string groupId )
	{
		var ancestors = _ancestors[groupId];
		foreach ( var ancestor in ancestors )
		{
			foreach ( var permission in _groupEntries[ancestor].Keys )
			{
				if ( !_known.Contains( permission ) || _groupEntries[ancestor][permission] != SuperuserPermissionEffect.Allow ) continue;
				if ( DeniedAmong( ancestors, permission ) ) continue;
				if ( !Explain( actor, permission ).IsAllowed ) return permission;
			}
		}

		return null;
	}

	bool DeniedAmong( List<string> groups, string permission )
	{
		foreach ( var groupId in groups )
			if ( _groupEntries[groupId].ContainsKey( permission ) && _groupEntries[groupId][permission] == SuperuserPermissionEffect.Deny ) return true;
		return false;
	}

	/// <summary>
	/// May the actor change this gamemode server setting? Either <see cref="SuperuserPermissions.SettingsEdit"/> (every
	/// setting) or the setting's own key (<see cref="SuperuserPermissions.Setting"/>, registered as a known permission).
	/// </summary>
	public SuperuserRankDecision MayChangeSetting( string actor, string convar )
	{
		var all = Explain( actor, SuperuserPermissions.SettingsEdit );
		if ( all.IsAllowed ) return all;
		var key = SuperuserPermissions.Setting( convar );
		if ( key is null ) return Denied( $"'{convar}' isn't a setting name.", all.ActorImmunity );
		var one = Explain( actor, key );
		return one.IsAllowed ? one : Denied( $"Changing '{convar}' needs '{SuperuserPermissions.SettingsEdit}' or '{key}'.", one.ActorImmunity );
	}

	SuperuserRankDecision Decide( string actor, string permission )
	{
		var level = Immunity( actor );
		if ( actor == Console ) return Allowed( "The server console has every permission.", level, 0 );
		if ( _owners.Contains( actor ) ) return Allowed( "Owners have every permission.", level, 0 );
		if ( permission == SuperuserPermissions.TestRank ) return Testing( actor )
			? Allowed( "You can end your own rank test.", level, 0 ) : Denied( "Only owners can test ranks.", level );
		if ( permission == SuperuserPermissions.StorageManage ) return Denied( "Only owners manage storage.", level );
		if ( permission == SuperuserPermissions.StorageRemote ) return Denied( "Only owners manage remote storage.", level );

		var direct = _userEntries.ContainsKey( actor ) && _userEntries[actor].ContainsKey( permission ) ? _userEntries[actor][permission] : SuperuserPermissionEffect.Unset;
		if ( direct == SuperuserPermissionEffect.Allow ) return Allowed( $"Allowed '{permission}' for this player directly.", level, 0 );
		if ( direct == SuperuserPermissionEffect.Deny ) return Denied( $"Denied '{permission}' for this player directly.", level );

		string allowedBy = null;
		foreach ( var groupId in _applicable[actor] )
		{
			var entries = _groupEntries[groupId];
			if ( !entries.ContainsKey( permission ) ) continue;
			if ( entries[permission] == SuperuserPermissionEffect.Deny ) return Denied( $"Group '{groupId}' denies '{permission}'.", level );
			if ( allowedBy is null ) allowedBy = groupId;
		}

		return allowedBy is null
			? Denied( $"No group grants '{permission}'.", level )
			: Allowed( $"Group '{allowedBy}' grants '{permission}'.", level, 0 );
	}

	// A player's applicable groups (`player`, theirs and all ancestors, by id), immunity and rank, worked out once
	void Profile( string actor )
	{
		if ( _applicable.ContainsKey( actor ) ) return;
		if ( _applicable.Count >= MaximumCached )
		{
			_applicable.Clear();
			_immunity.Clear();
			_rank.Clear();
		}

		var groups = new HashSet<string>( _ancestors[SuperuserRanks.PlayerGroup] );
		if ( _userGroups.ContainsKey( actor ) )
			foreach ( var groupId in _userGroups[actor] ) groups.UnionWith( _ancestors[groupId] );
		var applicable = groups.ToList();
		applicable.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );

		var best = SuperuserRanks.PlayerGroup;
		var level = -1;
		foreach ( var groupId in applicable )
		{
			if ( _groupImmunity[groupId] <= level ) continue;
			best = groupId;
			level = _groupImmunity[groupId];
		}

		_applicable[actor] = applicable;
		_immunity[actor] = Math.Max( 0, level );
		_rank[actor] = best;
	}

	static Dictionary<string, SuperuserPermissionEffect> Copy( SuperuserPermissionEntries entries )
	{
		var copy = new Dictionary<string, SuperuserPermissionEffect>();
		foreach ( var key in entries.Keys() ) copy[key] = entries.Effect( key );
		return copy;
	}

	static SuperuserRankDecision Allowed( string reason, int actor, int target ) => Result( SuperuserRankOutcome.Allowed, reason, actor, target );
	static SuperuserRankDecision Denied( string reason, int actor ) => Result( SuperuserRankOutcome.Denied, reason, actor, 0 );

	static SuperuserRankDecision Result( SuperuserRankOutcome outcome, string reason, int actor, int target )
		=> new SuperuserRankDecision( outcome, reason, actor, target );
}
