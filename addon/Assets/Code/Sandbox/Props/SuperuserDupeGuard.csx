/// <summary>
/// Host side of <see cref="SuperuserDupePolicy"/>. Sandbox names no Workshop number for a dupe a player loaded, so the
/// listed numbers are loaded from Steam here and compared by their text. An author's update is picked up on the next
/// refresh; versions seen earlier stay listed.
/// </summary>
public sealed class SuperuserDupeGuard
{
	const float RefreshSeconds = 1800f;
	const float RetrySeconds = 300f;
	const float Patience = 60f;
	const int Together = 4;

	SuperuserDupeVersions _versions = new SuperuserDupeVersions();
	Dictionary<string, float> _due = new Dictionary<string, float>();
	Dictionary<string, DuplicatorSpawner> _loading = new Dictionary<string, DuplicatorSpawner>();
	Dictionary<string, float> _until = new Dictionary<string, float>();
	Dictionary<string, float> _told = new Dictionary<string, float>();
	string _lists = "";
	float _next;

	/// <summary>Why this player may not load this dupe, or null.</summary>
	public string Refusal( SuperuserHostState state, Connection player, DuplicatorSpawner dupe )
	{
		var registry = state.Settings.Registry;
		var rule = SuperuserDupePolicy.RuleFor( registry, state.Resolver, SuperuserHostState.PlayerId( player ) );
		if ( rule == SuperuserDupePolicy.All || Made( dupe.Dupe ) ) return null;
		var key = SuperuserDupePolicy.ListOf( rule );
		var list = key == "" ? "" : registry.Value( key );
		var json = dupe.Json ?? "";
		System.Func<string> md5 = () => json.Md5();
		return SuperuserDupePolicy.Refusal( rule, false, _versions.Listed( list, json.Length, md5 ), _versions.Waiting( list ) );
	}

	/// <summary>Tells the player why, at most every two seconds: holding the button pastes again and again.</summary>
	public void Tell( SuperuserHostState state, SuperuserHost host, Connection player, string reason )
	{
		var id = player.SteamId.ToString();
		if ( _told.ContainsKey( id ) && RealTime.Now - _told[id] < 2f ) return;
		if ( _told.Count > 256 ) _told.Clear();
		_told[id] = RealTime.Now;
		state.Notify( host, player, reason );
	}

	// The host builds a copy made in the world from live objects, so its positions are still vectors. A dupe read from
	// text, which is all a player can send, has parsed text there.
	static bool Made( DuplicationData dupe )
		=> dupe?.Objects is not null && dupe.Objects.Count > 0 && dupe.Objects[0] is JsonObject first
			&& first["Position"] is JsonValue at && at.TryGetValue<Vector3>( out var _ );

	public void Update( SuperuserHostState state, SuperuserHost host )
	{
		if ( RealTime.Now < _next ) return;
		_next = RealTime.Now + 0.5f;
		var registry = state.Settings.Registry;
		var black = SuperuserDupePolicy.Uses( registry, "blacklist" ) ? registry.Value( SuperuserDupePolicy.Blacklist ) : "";
		var white = SuperuserDupePolicy.Uses( registry, "whitelist" ) ? registry.Value( SuperuserDupePolicy.Whitelist ) : "";
		var lists = black + "," + white;
		if ( _lists != lists ) Read( lists );
		if ( _due.Count == 0 ) return;
		foreach ( var number in _loading.Keys.ToList() ) Finish( state, host, number );
		foreach ( var number in _due.Keys.ToList() )
		{
			if ( _loading.Count >= Together ) break;
			if ( _due[number] > RealTime.Now || _loading.ContainsKey( number ) ) continue;
			_loading[number] = new DuplicatorSpawner( number, "workshop" );
			_until[number] = RealTime.Now + Patience;
		}
	}

	void Read( string lists )
	{
		_lists = lists;
		var kept = new HashSet<string>();
		foreach ( var entry in lists.Split( ',' ) )
		{
			var id = SuperuserDupePolicy.Id( entry );
			if ( !SuperuserDupePolicy.IsNumber( id ) ) continue;
			kept.Add( id );
			if ( !_due.ContainsKey( id ) ) _due[id] = 0f;
		}

		foreach ( var number in _due.Keys.ToList() )
		{
			if ( kept.Contains( number ) ) continue;
			_due.Remove( number );
			_loading.Remove( number );
			_versions.Forget( number );
		}
	}

	void Finish( SuperuserHostState state, SuperuserHost host, string number )
	{
		var dupe = _loading[number];
		// The text is there before the models and packages it uses, which aren't needed here
		if ( dupe.Json is not null )
		{
			_loading.Remove( number );
			_due[number] = RealTime.Now + RefreshSeconds;
			_versions.Learn( number, SuperuserDupePolicy.Version( dupe.Json.Length, dupe.Json.Md5() ) );
			return;
		}

		if ( !dupe.Loading.IsCompleted && RealTime.Now < _until[number] ) return;
		_loading.Remove( number );
		_due[number] = RealTime.Now + RetrySeconds;
		if ( _versions.Fail( number ) )
			state.TellHolders( host, SuperuserPermissions.SettingsEdit,
				$"Steam didn't return Workshop dupe {number}, so its list entry does nothing for now. Check that it exists and is public. Trying again every few minutes." );
	}
}
