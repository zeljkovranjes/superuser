/// <summary>
/// Every request external addons accept from players' machines. All checks are here, before the addon sees anything:
/// the route exists, the sender holds its permission, the text fits, and the sender isn't asking too often.
/// </summary>
public sealed class SuperuserAddonRoutes
{
	public const int MaximumRoutes = 64;
	public const int MaximumLength = 16384;
	public const int MaximumPerMinute = 600;
	public const int MaximumAnswer = 49152;

	Dictionary<string, SuperuserAddonRoute> _routes = new Dictionary<string, SuperuserAddonRoute>();

	public int Count => _routes.Count;

	/// <summary>Null when added, else why not.</summary>
	public string Register( string owner, string name, string permission, int maximumLength, int perMinute )
	{
		if ( !SuperuserKey.IsValid( name ) || !name.StartsWith( owner + "." ) ) return $"Route '{name}' must be a lowercase key starting with '{owner}.'.";
		if ( _routes.ContainsKey( name ) ) return $"Route '{name}' is registered twice.";
		if ( maximumLength < 0 || maximumLength > MaximumLength ) return $"Route '{name}' can take 0 to {MaximumLength} characters.";
		if ( perMinute < 1 || perMinute > MaximumPerMinute ) return $"Route '{name}' can be used 1 to {MaximumPerMinute} times a minute.";
		var count = 0;
		foreach ( var route in _routes.Values ) if ( route.Owner == owner ) count++;
		if ( count >= MaximumRoutes ) return $"At most {MaximumRoutes} routes for each addon.";
		var added = new SuperuserAddonRoute { Name = name, Owner = owner, Permission = permission ?? "", MaximumLength = maximumLength };
		// A short burst, then the declared rate
		added.Limiter = new SuperuserRateLimiter( Math.Clamp( perMinute / 6, 1, 20 ), perMinute / 60.0 );
		_routes.Add( name, added );
		return null;
	}

	public void Unregister( string owner )
	{
		foreach ( var name in _routes.Keys.ToList() ) if ( _routes[name].Owner == owner ) _routes.Remove( name );
	}

	/// <summary>
	/// Whether the player may send this now: "" for yes, else the audit outcome of the refusal, which <see cref="Words"/>
	/// explains. <paramref name="has"/> answers for the sender the connection names, never for one the message names.
	/// </summary>
	public string Check( string name, string sender, string body, double now, Func<string, bool> has )
	{
		var route = Find( name );
		if ( route is null ) return "notfound";
		// The rate first: asking too often costs a sender the same whatever is wrong with the request
		if ( !route.Limiter.Allow( sender, now, 1 ) ) return "cancelled";
		if ( route.Permission != "" && !has( route.Permission ) ) return "denied";
		return body is null || body.Length > route.MaximumLength ? "invalid" : "";
	}

	/// <summary>What the sender reads about a refusal.</summary>
	public string Words( string refusal, string name )
	{
		switch ( refusal )
		{
			case "notfound": return "The server has nothing that answers this.";
			case "cancelled": return "Too many requests. Wait a moment.";
			case "denied": return "You don't have permission for this.";
		}
		return $"This takes at most {Find( name ).MaximumLength} characters.";
	}

	public SuperuserAddonRoute Find( string name ) => name is not null && _routes.ContainsKey( name ) ? _routes[name] : null;

	/// <summary>The player left: their budgets go with them.</summary>
	public void Forget( string sender )
	{
		foreach ( var route in _routes.Values ) route.Limiter.Forget( sender );
	}
}
