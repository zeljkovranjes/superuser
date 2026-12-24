/// <summary>
/// What this server knows of the network: every punishment in force, the staff, the servers, the network's settings and the
/// latest log entries. Joining and chatting ask only this, so nothing waits for the backend. Kept apart from the
/// moderation ledger, which holds this server's own records and stops at 5,000: a network may have many more.
/// Saved in <see cref="Buckets"/> files of punishments and one of everything else, under superuser/private/network/ (it is
/// a copy, so it is in no backup). The cursor is saved last: after a crash the changes since then simply come again, and
/// the higher <c>seq</c> always wins.
/// </summary>
public sealed class SUNetBook
{
	public const string Folder = "superuser/private/network";
	public const string Main = Folder + "/book.json";
	public const int Buckets = 64;
	public const int MostEntries = 200;

	Dictionary<string, SUNetPunishment> _rows = new Dictionary<string, SUNetPunishment>();
	Dictionary<string, List<SUNetPunishment>> _byPlayer = new Dictionary<string, List<SUNetPunishment>>();
	Dictionary<string, SUNetStaff> _staff = new Dictionary<string, SUNetStaff>();
	Dictionary<string, SUNetServer> _servers = new Dictionary<string, SUNetServer>();
	List<SUNetEntry> _entries = new List<SUNetEntry>();
	HashSet<string> _entryIds = new HashSet<string>();
	HashSet<int> _dirty = new HashSet<int>();
	const int MostFilters = 8;
	const long MostRows = 1 << 20;
	SUNetFilter _all = new SUNetFilter();
	List<SUNetFilter> _filters = new List<SUNetFilter>();
	long _added;
	bool _mainDirty;

	public SUNetRules Rules { get; private set; } = new SUNetRules();

	/// <summary>The last change of the network this book holds.</summary>
	public long Cursor { get; private set; }

	/// <summary>Goes up with every change, for screens.</summary>
	public int Version { get; private set; }

	public int Count => _rows.Count;
	public bool IsDirty => _dirty.Count > 0 || _mainDirty;

	// ---- Asking

	public SUNetPunishment ById( string id ) => id is not null && _rows.ContainsKey( id ) ? _rows[id] : null;

	/// <summary>The player's ban or gag that counts here now, the longest one; null for none.</summary>
	public SUNetPunishment Active( string steamId, string type, string here, long now )
	{
		if ( steamId is null || !_byPlayer.ContainsKey( steamId ) ) return null;
		SUNetPunishment found = null;
		foreach ( var row in _byPlayer[steamId] )
		{
			if ( row.Type != type || !row.InForce( now ) || !row.Counts( here ) ) continue;
			if ( found is null || row.Expires == 0 || found.Expires != 0 && row.Expires > found.Expires ) found = row;
		}
		return found;
	}

	/// <summary>The player's punishments that are in force anywhere (the book's own list: read it, never change it); null for none.</summary>
	public List<SUNetPunishment> Of( string steamId ) => steamId is not null && _byPlayer.ContainsKey( steamId ) ? _byPlayer[steamId] : null;

	public List<SUNetPunishment> All() => _rows.Values.ToList();

	/// <summary>The rows that a list shows. The same filter again gives the same list, kept up to date.</summary>
	public SUNetFilter Filter( SUNetFilter wanted, long now )
	{
		for ( var i = 0; i < _filters.Count; i++ )
		{
			var known = _filters[i];
			if ( known.Key != wanted.Key || known.Ledger != wanted.Ledger ) continue;
			if ( known.Next == 0 || known.Next > now ) return known;
			_filters.RemoveAt( i );
			break;
		}
		wanted.Fill( _all, now );
		if ( _filters.Count >= MostFilters ) _filters.RemoveAt( 0 );
		_filters.Add( wanted );
		return wanted;
	}

	/// <summary>What the lists of this server's bans and gags leave out changed: they are worked out again when asked for.</summary>
	public void ForgetHere()
	{
		for ( var i = _filters.Count - 1; i >= 0; i-- )
			if ( _filters[i].Here != "" ) _filters.RemoveAt( i );
	}

	public SUNetStaff Staff( string steamId ) => steamId is not null && _staff.ContainsKey( steamId ) ? _staff[steamId] : null;
	public List<SUNetStaff> AllStaff() => _staff.Values.ToList();
	public SUNetServer Server( string id ) => id is not null && _servers.ContainsKey( id ) ? _servers[id] : null;
	public List<SUNetServer> Servers() => _servers.Values.ToList();
	public List<SUNetEntry> Entries() => _entries;

	/// <summary>A server's name, or "" for one this book never heard of.</summary>
	public string ServerName( string id ) => Server( id )?.Name ?? "";

	// ---- Taking in changes

	/// <summary>A punishment as the backend has it now. Null when this changed nothing, else the row.</summary>
	public SUNetPunishment Take( JsonArray json )
	{
		var row = SUNetPunishment.Read( json );
		if ( row is null ) return null;
		var old = ById( row.Id );
		if ( old is not null && old.Seq >= row.Seq ) return null;
		if ( old is not null ) Remove( old );
		else if ( row.Revoked ) return row;
		_dirty.Add( Bucket( row.Id ) );
		Version++;
		if ( !row.Revoked ) Add( row );
		return row;
	}

	/// <summary>Forgets one that ran out.</summary>
	public void Drop( SUNetPunishment row )
	{
		Remove( row );
		_dirty.Add( Bucket( row.Id ) );
		Version++;
	}

	// Kept a day longer, so a list open at the moment still finds it
	const int Slice = 100;
	List<SUNetPunishment> _sweep;
	int _sweepAt;
	double _sweepNext;

	/// <summary>Forgets what ran out more than a day ago: looks at a few rows a frame, at all of them every ten minutes.</summary>
	public void Sweep( long now, double clock )
	{
		if ( _sweep is null )
		{
			if ( clock < _sweepNext ) return;
			_sweepNext = clock + 600.0;
			_sweep = All();
			_sweepAt = 0;
		}
		var end = Math.Min( _sweep.Count, _sweepAt + Slice );
		for ( ; _sweepAt < end; _sweepAt++ )
		{
			var row = _sweep[_sweepAt];
			if ( row.Expires != 0 && row.Expires < now - SuperuserDuration.Day && ById( row.Id )?.Seq == row.Seq ) Drop( row );
		}
		if ( _sweepAt >= _sweep.Count ) _sweep = null;
	}

	void Add( SUNetPunishment row )
	{
		_rows[row.Id] = row;
		// By time, and apart when made in the same second
		row.Order = row.Created * MostRows + _added++ % MostRows;
		_all.Put( row );
		foreach ( var filter in _filters ) filter.Take( row );
		if ( !_byPlayer.ContainsKey( row.SteamId ) ) _byPlayer[row.SteamId] = new List<SUNetPunishment>();
		_byPlayer[row.SteamId].Add( row );
	}

	void Remove( SUNetPunishment row )
	{
		row = _rows[row.Id];
		_rows.Remove( row.Id );
		_all.Remove( row );
		foreach ( var filter in _filters ) filter.Remove( row );
		if ( !_byPlayer.ContainsKey( row.SteamId ) ) return;
		var list = _byPlayer[row.SteamId];
		for ( var i = list.Count - 1; i >= 0; i-- )
			if ( list[i].Id == row.Id ) list.RemoveAt( i );
		if ( list.Count == 0 ) _byPlayer.Remove( row.SteamId );
	}

	/// <summary>Everything of an answer but its punishments. True when someone's network rank or the rules changed.</summary>
	public bool TakeRest( JsonObject answer, double now )
	{
		var ranks = false;
		var staff = SUNetJson.List( answer, "staff" );
		if ( staff is not null )
			for ( var i = 0; i < staff.Count; i++ )
			{
				var row = SUNetStaff.Read( staff[i] as JsonArray );
				if ( row is null || Staff( row.SteamId ) is SUNetStaff old && old.Seq >= row.Seq && !old.Waiting ) continue;
				if ( row.Rank == "" ) _staff.Remove( row.SteamId );
				else _staff[row.SteamId] = row;
				ranks = true;
			}
		var servers = SUNetJson.List( answer, "servers" );
		if ( servers is not null )
			for ( var i = 0; i < servers.Count; i++ )
			{
				var row = servers[i] is JsonObject json ? SUNetServer.Read( json ) : null;
				if ( row is null ) continue;
				row.TakeLive( Server( row.Id ) );
				_servers[row.Id] = row;
			}
		var audit = SUNetJson.List( answer, "audit" );
		if ( audit is not null )
			for ( var i = 0; i < audit.Count; i++ ) Log( SUNetEntry.Read( audit[i] as JsonArray ) );
		if ( SuperuserRemoteReply.Field( answer, "config" ) is JsonObject rules )
		{
			Rules = SUNetRules.Read( rules );
			ranks = true;
		}
		if ( !ranks && servers is null && audit is null ) return false;
		_mainDirty = true;
		Version++;
		return ranks;
	}

	/// <summary>The live state of the servers someone looks at.</summary>
	public void TakeLive( JsonArray live, double now )
	{
		for ( var i = 0; i < live.Count; i++ )
			if ( live[i] is JsonObject json ) Server( SUNetJson.Text( json, "server_id" ) )?.ReadLive( json, now );
		Version++;
	}

	/// <summary>A network rank given or taken here and still on its way: it counts at once.</summary>
	public void Expect( SUNetStaff staff )
	{
		staff.Waiting = true;
		if ( staff.Rank == "" ) _staff.Remove( staff.SteamId );
		else _staff[staff.SteamId] = staff;
		_mainDirty = true;
		Version++;
	}

	void Log( SUNetEntry entry )
	{
		if ( entry is null || !_entryIds.Add( entry.Id ) ) return;
		_entries.Add( entry );
		if ( _entries.Count <= MostEntries ) return;
		_entryIds.Remove( _entries[0].Id );
		_entries.RemoveAt( 0 );
	}

	/// <summary>Everything up to <paramref name="cursor"/> is in the book now.</summary>
	public void Advance( long cursor )
	{
		if ( cursor <= Cursor ) return;
		Cursor = cursor;
		_mainDirty = true;
	}

	/// <summary>Forgets everything (unlinked, or before a full load).</summary>
	public void Clear()
	{
		_rows.Clear();
		_all = new SUNetFilter();
		_filters.Clear();
		_byPlayer.Clear();
		_staff.Clear();
		_servers.Clear();
		_entries.Clear();
		_entryIds.Clear();
		Rules = new SUNetRules();
		Cursor = 0;
		for ( var i = 0; i < Buckets; i++ ) _dirty.Add( i );
		_mainDirty = true;
		Version++;
	}

	// ---- Saving

	// Ids are random hex, so their first two digits spread them evenly
	static int Bucket( string id ) => (Digit( id[0] ) * 16 + (id.Length > 1 ? Digit( id[1] ) : 0)) / 4;

	static int Digit( char c ) => c >= '0' && c <= '9' ? c - '0' : c >= 'a' && c <= 'f' ? c - 'a' + 10 : 0;

	static string BucketPath( int bucket ) => Folder + "/book." + bucket.ToString( "D2" );

	/// <summary>Saves one file that changed; the main one, with the cursor, only after all others. Null when it worked or there was nothing to do.</summary>
	public string SaveNext( SuperuserStore files )
	{
		if ( _dirty.Count > 0 )
		{
			var bucket = -1;
			foreach ( var one in _dirty )
			{
				bucket = one;
				break;
			}
			var text = new StringBuilder();
			foreach ( var row in _rows.Values )
				if ( Bucket( row.Id ) == bucket ) text.Append( row.Text ).Append( '\n' );
			var failed = text.Length == 0 ? (files.Delete( BucketPath( bucket ) ) ? null : "Couldn't delete " + BucketPath( bucket )) : files.Write( BucketPath( bucket ), text.ToString() );
			if ( failed is not null ) return failed;
			_dirty.Remove( bucket );
			return null;
		}
		if ( !_mainDirty ) return null;
		var problem = files.Write( Main, MainText() );
		if ( problem is null ) _mainDirty = false;
		return problem;
	}

	string MainText()
	{
		var json = new JsonObject();
		json["v"] = JsonValue.Create( 1 );
		json["cursor"] = JsonValue.Create( Cursor );
		var staff = new JsonArray();
		foreach ( var row in _staff.Values ) staff.Add( row.Write() );
		json["staff"] = staff;
		var servers = new JsonArray();
		foreach ( var server in _servers.Values ) servers.Add( JsonNode.Parse( server.Text ) );
		json["servers"] = servers;
		var audit = new JsonArray();
		foreach ( var entry in _entries ) audit.Add( entry.Row.DeepClone() );
		json["audit"] = audit;
		if ( Rules.Text != "" ) json["config"] = JsonNode.Parse( Rules.Text );
		return json.ToJsonString();
	}

	/// <summary>
	/// Reads step <paramref name="step"/> (0 is the main file, then a bucket each); true after the last. A file that can't be
	/// read sets the cursor back to 0, so the network is loaded again.
	/// </summary>
	public bool LoadStep( SuperuserStore files, int step )
	{
		if ( step == 0 )
		{
			var json = SuperuserRemoteReply.Parse( files.Read( Main ) );
			if ( json is null ) return true;
			TakeRest( json, 0.0 );
			Cursor = SUNetJson.Long( json, "cursor" );
			_mainDirty = false;
			return false;
		}
		var text = files.Read( BucketPath( step - 1 ) );
		if ( text is not null )
			foreach ( var line in text.Split( '\n' ) )
			{
				if ( line == "" ) continue;
				var row = SUNetPunishment.Read( ParseRow( line ) );
				if ( row is null ) Cursor = 0;
				else Add( row );
			}
		return step >= Buckets;
	}

	static JsonArray ParseRow( string line )
	{
		try
		{
			return JsonNode.Parse( line ) as JsonArray;
		}
		catch ( Exception )
		{
			return null;
		}
	}

	/// <summary>Deletes every file (unlinked).</summary>
	public static void Delete( SuperuserStore files )
	{
		files.Delete( Main );
		for ( var i = 0; i < Buckets; i++ ) files.Delete( BucketPath( i ) );
	}
}
