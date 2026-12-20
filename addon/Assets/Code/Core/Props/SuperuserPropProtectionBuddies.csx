/// <summary>
/// Each player's buddies: the players they let touch their props. One way: adding someone doesn't make you theirs.
/// A grant is a mask of actions, never a permission to bypass protection or to act on the owner.
/// </summary>
public sealed class SuperuserPropProtectionBuddies
{
	public const int Version = 2;
	public const int MaximumBuddies = 64;
	public const int MaximumOwners = 4096;
	const int MaximumIdLength = 20;

	// One hex digit on disk and on the wire. Zero is never a grant.
	const string Masks = "0123456789abcdef";
	public const int All = 15;
	Dictionary<string, Dictionary<string, int>> _lists = new Dictionary<string, Dictionary<string, int>>();

	static int ActionBit( string action )
	{
		switch ( action )
		{
			case "physgun": return 1;
			case "tool": return 2;
			case "use": return 4;
			case "damage": return 8;
			default: return 0;
		}
	}

	/// <summary>Accept all or a nonempty list of distinct actions. An invalid item invalidates the entire grant.</summary>
	public static int ParseAccess( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > 64 ) return 0;
		if ( text == "all" ) return All;
		var single = ActionBit( text );
		if ( single != 0 ) return single;
		text = text.Trim().ToLowerInvariant();
		if ( text == "all" ) return All;
		var mask = 0;
		foreach ( var name in text.Split( text.Contains( '+' ) ? '+' : ',' ) )
		{
			var bit = ActionBit( name.Trim() );
			if ( bit == 0 || (mask & bit) != 0 ) return 0;
			mask |= bit;
		}
		return mask;
	}

	public static string Describe( int mask )
	{
		if ( mask == All ) return "all";
		if ( mask == 0 ) return "none";
		var names = new List<string>();
		foreach ( var name in new[] { "physgun", "tool", "use", "damage" } )
			if ( (mask & ActionBit( name )) != 0 ) names.Add( name );
		return string.Join( "+", names );
	}

	public static bool Shares( string share, string action ) => (ParseAccess( share ) & ActionBit( action )) != 0;

	public int Access( string owner, string buddy )
	{
		if ( owner is null || buddy is null || !_lists.ContainsKey( owner ) ) return 0;
		var list = _lists[owner];
		return list.ContainsKey( buddy ) ? list[buddy] : 0;
	}

	public bool Has( string owner, string buddy ) => Access( owner, buddy ) != 0;

	public bool Allows( string owner, string buddy, string share, string action )
		=> Shares( share, action ) && (Access( owner, buddy ) & ActionBit( action )) != 0;

	/// <summary>A copy of the owner's buddies, in the order they were added.</summary>
	public List<string> Of( string owner ) => owner is not null && _lists.ContainsKey( owner ) ? _lists[owner].Keys.ToList() : new List<string>();

	public string Add( string owner, string buddy ) => Has( owner, buddy ) ? "They are already your buddy." : Set( owner, buddy, All );

	string Set( string owner, string buddy, int access )
	{
		if ( !SuperuserSteamId.IsValid( owner ) || !SuperuserSteamId.IsValid( buddy ) ) return "That isn't a valid Steam ID.";
		if ( owner == buddy ) return "You can always touch your own props.";
		if ( access <= 0 || access > All ) return "Invalid buddy access.";
		if ( !_lists.ContainsKey( owner ) )
		{
			if ( _lists.Count >= MaximumOwners ) return "The server's buddy list is full.";
			_lists[owner] = new Dictionary<string, int>();
		}

		var list = _lists[owner];
		if ( list.Count >= MaximumBuddies && !list.ContainsKey( buddy ) ) return $"You have {MaximumBuddies} buddies already; remove one first.";
		list[buddy] = access;
		return null;
	}

	public bool Remove( string owner, string buddy )
	{
		if ( !Has( owner, buddy ) ) return false;
		// Keep the old list intact for rollback, and don't let the next addition reuse a hole in insertion order.
		var list = _lists[owner];
		if ( list.Count == 1 ) _lists.Remove( owner );
		else
		{
			var kept = new Dictionary<string, int>();
			foreach ( var id in list.Keys )
				if ( id != buddy ) kept[id] = list[id];
			_lists[owner] = kept;
		}
		return true;
	}

	/// <summary>Zero revokes. Keep the exact previous rights and order unless the journal accepts this change.</summary>
	public string SaveChange( string owner, string buddy, int access, Func<string, string> save )
	{
		var old = Access( owner, buddy );
		Dictionary<string, int> removedFrom = null;
		if ( access == 0 )
		{
			if ( old == 0 ) return "They aren't your buddy.";
			removedFrom = _lists[owner];
			Remove( owner, buddy );
		}
		else
		{
			var problem = Set( owner, buddy, access );
			if ( problem is not null ) return problem;
		}

		var saved = false;
		try
		{
			var error = save( Write() );
			saved = error is null;
			return error;
		}
		finally
		{
			if ( !saved )
			{
				if ( removedFrom is not null ) _lists[owner] = removedFrom;
				else if ( old != 0 ) _lists[owner][buddy] = old;
				else Remove( owner, buddy );
			}
		}
	}

	/// <summary>Only online actors and present or departed owners. Never publish a grant above the server policy.</summary>
	public string Pairs( HashSet<string> online, List<string> away, string share )
	{
		var limit = ParseAccess( share );
		if ( limit == 0 || _lists.Count == 0 ) return "";
		var pairs = new StringBuilder();
		foreach ( var owner in online ) AppendPairs( pairs, owner, online, limit );
		foreach ( var owner in away )
			if ( !online.Contains( owner ) ) AppendPairs( pairs, owner, online, limit );
		return pairs.ToString();
	}

	void AppendPairs( StringBuilder pairs, string owner, HashSet<string> online, int limit )
	{
		if ( !_lists.ContainsKey( owner ) ) return;
		var list = _lists[owner];
		foreach ( var buddy in list.Keys )
		{
			var mask = list[buddy] & limit;
			if ( mask == 0 || !online.Contains( buddy ) ) continue;
			pairs.Append( ',' ).Append( owner ).Append( '>' ).Append( buddy ).Append( ':' ).Append( Masks[mask] );
		}
	}

	public static bool AllowsPair( string pairs, string owner, string buddy, string action )
	{
		if ( string.IsNullOrEmpty( pairs ) ) return false;
		var pair = "," + owner + ">" + buddy + ":";
		var at = pairs.IndexOf( pair, System.StringComparison.Ordinal );
		if ( at < 0 ) return false;
		var digit = at + pair.Length;
		if ( digit >= pairs.Length || (digit + 1 < pairs.Length && pairs[digit + 1] != ',') ) return false;
		var mask = Masks.IndexOf( pairs[digit] );
		return mask > 0 && (mask & ActionBit( action )) != 0;
	}

	public string Write()
	{
		var owners = new JsonArray();
		var ids = _lists.Keys.ToList();
		ids.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		foreach ( var id in ids )
		{
			// "id:mask,id:mask" costs no more than the v1 ["id","id"] at the module file size limit.
			var list = _lists[id];
			var grants = new StringBuilder();
			foreach ( var buddy in list.Keys )
			{
				if ( grants.Length != 0 ) grants.Append( ',' );
				grants.Append( buddy ).Append( ':' ).Append( Masks[list[buddy]] );
			}
			var item = new JsonObject();
			item["steamId"] = JsonValue.Create( id );
			item["buddies"] = JsonValue.Create( grants.ToString() );
			owners.Add( item );
		}

		var root = new JsonObject();
		root["version"] = JsonValue.Create( Version );
		root["owners"] = owners;
		return root.ToJsonString();
	}

	/// <summary>Reads a saved list; throws an Exception naming the problem.</summary>
	public static SuperuserPropProtectionBuddies Read( string text )
	{
		var root = SuperuserJson.Parse( text );
		SuperuserJson.Fields( root, "version,owners", "buddies" );
		var version = SuperuserJson.Long( root, "version", "buddies" );
		if ( version != 1 && version != Version ) throw new Exception( $"buddies: version {version} isn't supported (this is version {Version})." );

		var buddies = new SuperuserPropProtectionBuddies();
		var owners = SuperuserJson.Array( root, "owners", MaximumOwners, "buddies" );
		for ( var i = 0; i < owners.Count; i++ )
		{
			var where = $"buddies: owner {i + 1}";
			var item = SuperuserJson.Item( owners, i, "buddies" );
			SuperuserJson.Fields( item, "steamId,buddies", where );
			var owner = SuperuserJson.Text( item, "steamId", MaximumIdLength, where );
			if ( !SuperuserSteamId.IsValid( owner ) || buddies._lists.ContainsKey( owner ) ) throw new Exception( $"{where}: invalid or repeated owner." );
			if ( version == 1 )
			{
				foreach ( var buddy in SuperuserJson.Texts( item, "buddies", MaximumBuddies, MaximumIdLength, where ) )
				{
					var problem = buddies.Add( owner, buddy );
					if ( problem is not null ) throw new Exception( $"{where}: {buddy}: {problem}" );
				}
				continue;
			}

			var grants = SuperuserJson.Text( item, "buddies", MaximumBuddies * (MaximumIdLength + 3), where );
			foreach ( var grant in grants.Split( ',' ) )
			{
				var colon = grant.Length - 2;
				if ( colon < 1 || grant[colon] != ':' ) throw new Exception( $"{where}: expected Steam ID:access mask." );
				var buddy = grant.Substring( 0, colon );
				if ( buddies.Has( owner, buddy ) ) throw new Exception( $"{where}: repeated buddy." );
				var problem = buddies.Set( owner, buddy, Masks.IndexOf( grant[colon + 1] ) );
				if ( problem is not null ) throw new Exception( $"{where}: {buddy}: {problem}" );
			}
		}

		return buddies;
	}
}
