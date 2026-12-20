/// <summary>On-demand host samples shared by all viewers. Visibility, including a model's rank and dominant owner, is decided anew for each page.</summary>
public sealed class SuperuserPropProtectionDiagnostics
{
	const int OverviewSize = 10;
	const int PageSize = 20;
	const double SampleSeconds = 1.0;
	const double ConfirmSeconds = 60.0;
	const int MaximumViewers = 128;

	double _countedAt = -1.0;
	int _version;
	Dictionary<string, SuperuserPropProtectionFootprint> _owners = new Dictionary<string, SuperuserPropProtectionFootprint>();
	Dictionary<string, int> _spawns = new Dictionary<string, int>();
	HashSet<string> _online = new HashSet<string>();
	HashSet<string> _matches = new HashSet<string>();
	Dictionary<string, bool> _allowed = new Dictionary<string, bool>();
	Dictionary<string, int> _totals = new Dictionary<string, int>();
	List<string> _visible = new List<string>();
	List<string> _ranked = new List<string>();
	Dictionary<Guid, Dictionary<string, string>> _tokens = new Dictionary<Guid, Dictionary<string, string>>();
	Dictionary<Guid, double> _shownAt = new Dictionary<Guid, double>();

	// Player, model and inspector pages consume the same physics pass, never one pass per viewer.
	void Sample( SuperuserPropProtectionProps registry, double now )
	{
		if ( now - _countedAt < SampleSeconds && (registry.Cleaning || _version == registry.RemovalVersion) ) return;
		registry.CountFootprints( _owners );
		registry.Activity.Recent( SuperuserPropProtectionState.Now(), _spawns );
		foreach ( var id in _spawns.Keys )
			if ( !_owners.ContainsKey( id ) ) _owners[id] = new SuperuserPropProtectionFootprint();
		_version = registry.RemovalVersion;
		_countedAt = now;
	}

	/// <summary>The overview is just the ten largest live owners. Full pages also include people whose last spawn was removed.</summary>
	public string Owners( SuperuserPropProtectionProps registry, Connection caller, string key, string search, int page )
	{
		if ( key != "" && key != "props" && key != "awake" && key != "spawns" ) return null;
		Sample( registry, RealTime.NowDouble );
		var overview = key == "";
		var lower = search.ToLowerInvariant();
		_totals.Clear();
		_ranked.Clear();
		foreach ( var id in _owners.Keys )
		{
			var owned = _owners[id];
			if ( (overview && owned.Count == 0) || Superuser.IsHidden( id, caller ) ) continue;
			if ( lower != "" && !MatchesOwner( id, lower ) && !owned.Matches( lower ) ) continue;
			_totals[id] = key == "awake" ? owned.Awake : key == "spawns" ? Value( _spawns, id ) : owned.Count;
			_ranked.Add( id );
		}
		Rank();
		var count = overview ? Math.Min( OverviewSize, _ranked.Count ) : _ranked.Count;
		var first = First( page, count );
		var items = new JsonArray();
		_online.Clear();
		foreach ( var connection in Connection.All ) _online.Add( connection.SteamId.ToString() );
		for ( var i = first; i < count && i < first + PageSize; i++ )
		{
			var id = _ranked[i];
			var owned = _owners[id];
			var item = new JsonObject();
			item["id"] = JsonValue.Create( id );
			item["name"] = JsonValue.Create( Name( id ) );
			item["props"] = JsonValue.Create( owned.Count );
			item["awake"] = JsonValue.Create( owned.Awake );
			item["spawns"] = JsonValue.Create( Value( _spawns, id ) );
			item["topModel"] = JsonValue.Create( owned.TopModel );
			item["online"] = JsonValue.Create( _online.Contains( id ) );
			item["canManage"] = JsonValue.Create( owned.Count > 0 && SuperuserPropProtectionProps.MayClean( caller, id, false ) );
			items.Add( item );
		}
		return Page( items, count );
	}

	static bool MatchesOwner( string id, string lower ) => id.Contains( lower ) || Name( id ).ToLowerInvariant().Contains( lower );

	/// <summary>Only visible owners contribute, even when a search hits an owner rather than a model.</summary>
	public string Models( SuperuserPropProtectionProps registry, Connection caller, string key, string search, int page )
	{
		if ( key != "" && !SuperuserSteamId.IsValid( key ) ) return null;
		var now = RealTime.NowDouble;
		Sample( registry, now );
		var lower = search.ToLowerInvariant();
		_totals.Clear();
		_ranked.Clear();
		if ( key != "" ) return Detail( caller, key, lower, page );

		_visible.Clear();
		_matches.Clear();
		_allowed.Clear();
		foreach ( var id in _owners.Keys )
		{
			var models = _owners[id].Models;
			if ( models.Count == 0 || Superuser.IsHidden( id, caller ) ) continue;
			_visible.Add( id );
			var matches = lower != "" && MatchesOwner( id, lower );
			foreach ( var path in models.Keys )
			{
				_totals[path] = Value( _totals, path ) + models[path];
				if ( matches ) _matches.Add( path );
			}
		}
		foreach ( var path in _totals.Keys )
			if ( lower == "" || _matches.Contains( path ) || SuperuserPropProtectionFootprint.MatchesPath( path, lower ) ) _ranked.Add( path );
		Rank();

		var previous = Tokens( caller, now );
		var current = new Dictionary<string, string>();
		var first = First( page, _ranked.Count );
		var items = new JsonArray();
		var clean = Superuser.Has( caller, SuperuserPropProtectionModule.CleanPermission );
		for ( var i = first; i < _ranked.Count && i < first + PageSize; i++ )
		{
			items.Add( ModelRow( _ranked[i], caller, clean, previous, current ) );
		}
		if ( !_tokens.ContainsKey( caller.Id ) && _tokens.Count >= MaximumViewers )
		{
			_tokens.Clear();
			_shownAt.Clear();
		}
		_tokens[caller.Id] = current;
		_shownAt[caller.Id] = now;
		return Page( items, _ranked.Count );
	}

	// A player's breakdown can include entities without a model. It never issues a global cleanup token.
	string Detail( Connection caller, string id, string lower, int page )
	{
		Left( caller );
		var items = new JsonArray();
		if ( !_owners.ContainsKey( id ) || Superuser.IsHidden( id, caller ) ) return Page( items, 0 );
		var owned = _owners[id];
		var all = lower == "" || MatchesOwner( id, lower );
		foreach ( var path in owned.Models.Keys ) _totals[path] = owned.Models[path];
		if ( owned.Entities is not null )
			foreach ( var path in owned.Entities.Keys ) _totals[path] = owned.Entities[path];
		foreach ( var path in _totals.Keys )
			if ( all || SuperuserPropProtectionFootprint.MatchesPath( path, lower ) ) _ranked.Add( path );
		Rank();
		var first = First( page, _ranked.Count );
		var name = Name( id );
		for ( var i = first; i < _ranked.Count && i < first + PageSize; i++ )
		{
			var path = _ranked[i];
			items.Add( Row( path, id, name, owned.AwakeFor( path ), "" ) );
		}
		return Page( items, _ranked.Count );
	}

	JsonObject ModelRow( string path, Connection caller, bool clean, Dictionary<string, string> previous, Dictionary<string, string> current )
	{
		var first = "";
		var second = "";
		var owners = 0;
		var awake = 0;
		var canClean = false;
		foreach ( var id in _visible )
		{
			var owned = _owners[id];
			if ( !owned.Models.ContainsKey( path ) ) continue;
			owners++;
			awake += owned.AwakeFor( path );
			if ( clean && !canClean )
			{
				if ( !_allowed.ContainsKey( id ) ) _allowed[id] = SuperuserPropProtectionProps.MayClean( caller, id, true );
				canClean = _allowed[id];
			}
			if ( Ahead( id, first, path ) )
			{
				second = first;
				first = id;
			}
			else if ( Ahead( id, second, path ) ) second = id;
		}
		var summary = Name( first );
		if ( second != "" ) summary += $" ({_owners[first].Models[path]}), {Name( second )} ({_owners[second].Models[path]})";
		if ( owners > 2 ) summary += $" +{owners - 2}";
		var token = "";
		if ( canClean )
		{
			token = previous is not null && previous.ContainsKey( path ) ? previous[path] : Guid.NewGuid().ToString( "N" );
			current[path] = token;
		}
		return Row( path, first, summary, awake, token );
	}

	JsonObject Row( string path, string first, string summary, int awake, string token )
	{
		var item = new JsonObject();
		item["model"] = JsonValue.Create( path );
		item["title"] = JsonValue.Create( Title( path ) );
		item["count"] = JsonValue.Create( _totals[path] );
		item["awake"] = JsonValue.Create( awake );
		item["owners"] = JsonValue.Create( summary );
		item["id"] = JsonValue.Create( first );
		item["token"] = JsonValue.Create( token );
		return item;
	}

	bool Ahead( string id, string other, string path )
	{
		if ( other == "" ) return true;
		var count = _owners[id].Models[path];
		var compared = _owners[other].Models[path];
		return count > compared || (count == compared && string.CompareOrdinal( id, other ) < 0);
	}

	// Only the last displayed page of this connection can be confirmed. A refresh keeps a token only for the very same path.
	Dictionary<string, string> Tokens( Connection caller, double now )
	{
		if ( caller is null || !_shownAt.ContainsKey( caller.Id ) || now - _shownAt[caller.Id] > ConfirmSeconds ) return null;
		return _tokens[caller.Id];
	}

	/// <summary>Consumes a host-issued token once. Never interpret an argument as a path or a partial match.</summary>
	public string TakeModel( Connection caller, string token )
	{
		var tokens = Tokens( caller, RealTime.NowDouble );
		if ( tokens is null ) return null;
		string selected = null;
		foreach ( var path in tokens.Keys )
		{
			if ( tokens[path] != token ) continue;
			selected = path;
			break;
		}
		if ( selected is not null ) tokens.Remove( selected );
		return selected;
	}

	public void Left( Connection player )
	{
		_tokens.Remove( player.Id );
		_shownAt.Remove( player.Id );
	}

	public static string Events( SuperuserPropProtectionActivity activity )
	{
		var items = activity.Events( SuperuserPropProtectionState.Now(), PageSize );
		return Page( items, items.Count );
	}

	static int First( int page, int count ) => Math.Clamp( page, 0, Math.Max( 0, (count - 1) / PageSize ) ) * PageSize;

	static int Value( Dictionary<string, int> counts, string key ) => counts.ContainsKey( key ) ? counts[key] : 0;

	void Rank()
	{
		_ranked.Sort( ( a, b ) => _totals[a] == _totals[b] ? string.CompareOrdinal( a, b ) : _totals[b] - _totals[a] );
	}

	static string Name( string id )
	{
		var name = Superuser.SeenName( id );
		return string.IsNullOrEmpty( name ) ? id : name;
	}

	static string Title( string path )
	{
		var name = path.Substring( path.LastIndexOf( '/' ) + 1 );
		var extension = name.LastIndexOf( '.' );
		if ( extension > 0 ) name = name.Substring( 0, extension );
		return name.Replace( '_', ' ' ).Replace( '-', ' ' ).ToTitleCase();
	}

	static string Page( JsonArray items, int count )
	{
		var result = new JsonObject();
		result["count"] = JsonValue.Create( count );
		result["items"] = items;
		return result.ToJsonString();
	}
}
