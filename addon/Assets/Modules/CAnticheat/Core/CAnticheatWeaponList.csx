/// <summary>
/// The weapons CAnticheat knows on this server, by pack: those the game lists this run (<see cref="Found"/>) and those
/// players were seen holding or firing (<see cref="Saw"/>), so packs the game can't list still show. The seen ones are
/// kept across restarts ({"kind":"canticheat-weapon-seen","schema":1,"weapons":[{"key","title","path","pack",
/// "packTitle","seen","fired"}]}). Bounded: <see cref="MostEntries"/> weapons, <see cref="MostSeen"/> of them seen,
/// <see cref="MostPacks"/> packs. Its menu list (<see cref="Page"/>) comes a page of 20 rows at a time: pack rows, and
/// with a pack opened or a search typed each pack's weapons under it (the pack's row again at the top of a page).
/// </summary>
public sealed class CAnticheatWeaponList
{
	public const int MostEntries = 2048;
	public const int MostSeen = 1024;
	public const int MostPacks = 256;
	public const int PageSize = 20;
	public const string SeenKind = "canticheat-weapon-seen";
	public const int SeenSchema = 1;
	const int MostTitle = 96;
	const int MostPath = 256;
	const int MostText = MostSeen * 640;
	// What a page row holds in place of a weapon key: its pack's row, or nothing (keeps a pack's row off a page's last line)
	const string HeaderRow = "";
	const string GapRow = "\n";

	Dictionary<string, CAnticheatWeaponEntry> _entries = new Dictionary<string, CAnticheatWeaponEntry>();
	Dictionary<string, CAnticheatWeaponPack> _packs = new Dictionary<string, CAnticheatWeaponPack>();
	int _seenCount;

	/// <summary>Goes up whenever what the menu shows changed.</summary>
	public int Version { get; private set; }

	/// <summary>Goes up whenever what is saved changed.</summary>
	public int SeenVersion { get; private set; }

	public int Count => _entries.Count;

	public int PackCount => _packs.Count;

	public CAnticheatWeaponEntry Find( string key ) => key is not null && _entries.ContainsKey( key ) ? _entries[key] : null;

	public CAnticheatWeaponPack Pack( string id ) => id is not null && _packs.ContainsKey( id ) ? _packs[id] : null;

	/// <summary>Every pack's id (a copy).</summary>
	public List<string> PackIds() => _packs.Keys.ToList();

	/// <summary>
	/// Moves every weapon of pack <paramref name="from"/> (a name group) into <paramref name="to"/> (the game mount it
	/// turned out to be). How many moved.
	/// </summary>
	public int Regroup( string from, string to, string title )
	{
		if ( from == to || !_packs.ContainsKey( from ) ) return 0;
		var moving = new List<CAnticheatWeaponEntry>();
		foreach ( var key in _entries.Keys )
		{
			var entry = _entries[key];
			if ( entry.Pack == from ) moving.Add( entry );
		}

		if ( moving.Count == 0 ) return 0;
		var where = Place( to, title );
		for ( int i = 0; i < moving.Count; i++ ) moving[i].Pack = where;
		Version++;
		SeenVersion++;
		return moving.Count;
	}

	/// <summary>The pack the weapon is listed in, or null when it isn't known.</summary>
	public string PackOf( string key )
	{
		var entry = Find( key );
		return entry is null ? null : entry.Pack;
	}

	/// <summary>
	/// A weapon the game lists: added, or brought up to date (the game's pack wins over a guessed one). Null when kept,
	/// else why not.
	/// </summary>
	public string Found( string key, string title, string path, string icon, string pack, string packTitle )
	{
		if ( !CAnticheatWeapons.IsName( key ) ) return "That isn't a weapon name.";
		var entry = Find( key );
		if ( entry is null )
		{
			if ( _entries.Count >= MostEntries ) return $"CAnticheat lists at most {MostEntries} weapons.";
			entry = Add( key );
		}

		var where = Place( pack, packTitle );
		var shown = Clip( title, MostTitle );
		var changed = !entry.Found || entry.Pack != where || (shown != "" && entry.Title != shown) || entry.Path != Clip( path, MostPath ) || entry.Icon != Clip( icon, MostPath );
		entry.Found = true;
		entry.Pack = where;
		if ( shown != "" ) entry.Title = shown;
		entry.Path = Clip( path, MostPath );
		entry.Icon = Clip( icon, MostPath );
		if ( changed ) Version++;
		return null;
	}

	/// <summary>
	/// A player held (or <paramref name="fired"/>) the weapon at <paramref name="now"/>: remembered with its path and
	/// pack when new (a pack the game listed is kept). Null when it can't be kept (a bad name, or the list is full of
	/// weapons players were seen with).
	/// </summary>
	public CAnticheatWeaponEntry Saw( string key, string path, string pack, string packTitle, long now, bool fired )
	{
		if ( !CAnticheatWeapons.IsName( key ) ) return null;
		var entry = Find( key );
		if ( entry is null )
		{
			if ( _entries.Count >= MostEntries && !DropUnseen() ) return null;
			entry = Add( key );
			entry.Title = TitleOf( key );
			entry.Path = Clip( path, MostPath );
			entry.Pack = Place( pack, packTitle );
			Version++;
		}

		if ( entry.Seen == 0L ) CountSeen( entry );
		var moved = now - entry.Seen >= 60L || (fired && now - entry.Fired >= 60L);
		entry.Seen = now;
		if ( fired ) entry.Fired = now;
		if ( entry.Path == "" && (path ?? "") != "" ) entry.Path = Clip( path, MostPath );
		if ( !moved ) return entry;
		Version++;
		SeenVersion++;
		return entry;
	}

	CAnticheatWeaponEntry Add( string key )
	{
		var entry = new CAnticheatWeaponEntry();
		entry.Key = key;
		entry.Title = TitleOf( key );
		_entries[key] = entry;
		return entry;
	}

	// A weapon newly seen: when as many are kept as can be, the one seen longest ago is forgotten (removed when the
	// game doesn't list it)
	void CountSeen( CAnticheatWeaponEntry entry )
	{
		if ( _seenCount < MostSeen )
		{
			_seenCount++;
			return;
		}

		CAnticheatWeaponEntry oldest = null;
		foreach ( var key in _entries.Keys )
		{
			var other = _entries[key];
			if ( other.Seen > 0L && (oldest is null || other.Seen < oldest.Seen) ) oldest = other;
		}

		if ( oldest is null ) return;
		oldest.Seen = 0L;
		oldest.Fired = 0L;
		if ( !oldest.Found ) _entries.Remove( oldest.Key );
	}

	// Room for a weapon seen in a player's hands: one the game lists but nobody held makes way
	bool DropUnseen()
	{
		string drop = null;
		foreach ( var key in _entries.Keys )
		{
			if ( _entries[key].Seen != 0L ) continue;
			drop = key;
			break;
		}

		if ( drop is null ) return false;
		_entries.Remove( drop );
		return true;
	}

	// The pack a weapon goes in, made when new ("other" once there are as many packs as can be)
	string Place( string id, string title )
	{
		if ( !CAnticheatWeapons.IsPack( id ) ) id = "other";
		if ( !_packs.ContainsKey( id ) && _packs.Count >= MostPacks - 1 && id != "other" ) id = "other";
		var pack = Pack( id );
		if ( pack is null )
		{
			pack = new CAnticheatWeaponPack();
			pack.Id = id;
			pack.Kind = CAnticheatWeaponPack.KindOf( id );
			pack.Title = CAnticheatWeaponPack.TitleOf( id );
			_packs[id] = pack;
		}

		var shown = Clip( title, MostTitle );
		if ( shown != "" && pack.Kind != "name" && pack.Kind != "other" ) pack.Title = shown;
		return id;
	}

	/// <summary>"dnf_flamethrower" as "Dnf Flamethrower".</summary>
	public static string TitleOf( string key )
	{
		var words = (key ?? "").Replace( '_', ' ' ).Replace( '-', ' ' ).Split( ' ' );
		var title = new StringBuilder();
		for ( int i = 0; i < words.Length && i < 16; i++ )
		{
			var word = words[i];
			if ( word == "" ) continue;
			if ( title.Length > 0 ) title.Append( ' ' );
			title.Append( char.ToUpperInvariant( word[0] ) );
			title.Append( word.Substring( 1 ) );
		}

		return Clip( title.ToString(), MostTitle );
	}

	static string Clip( string text, int most )
	{
		var value = (text ?? "").Trim();
		return value.Length > most ? value.Substring( 0, most ) : value;
	}

	/// <summary>The weapons players were seen with, as saved.</summary>
	public string WriteSeen()
	{
		var rows = new JsonArray();
		foreach ( var key in _entries.Keys )
		{
			var entry = _entries[key];
			if ( entry.Seen <= 0L ) continue;
			var pack = Pack( entry.Pack );
			var row = new JsonObject();
			row["key"] = JsonValue.Create( entry.Key );
			row["title"] = JsonValue.Create( entry.Title );
			row["path"] = JsonValue.Create( entry.Path );
			row["pack"] = JsonValue.Create( entry.Pack );
			row["packTitle"] = JsonValue.Create( pack is null ? "" : pack.Title );
			row["seen"] = JsonValue.Create( entry.Seen );
			row["fired"] = JsonValue.Create( entry.Fired );
			rows.Add( row );
		}

		var root = new JsonObject();
		root["kind"] = JsonValue.Create( SeenKind );
		root["schema"] = JsonValue.Create( SeenSchema );
		root["weapons"] = rows;
		return root.ToJsonString();
	}

	/// <summary>
	/// Takes in the saved weapons players were seen with. Throws (taking nothing) when the text isn't such a file of
	/// this schema; a row it can't read is left out. How many rows were left out.
	/// </summary>
	public int ReadSeen( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > MostText ) throw new Exception( "The seen weapons file is empty or too large." );
		var root = JsonNode.Parse( text ) as JsonObject;
		if ( root is null || Word( root["kind"] ) != SeenKind ) throw new Exception( "This isn't a CAnticheat seen weapons file." );
		if ( Word( root["schema"] ) != "1" ) throw new Exception( $"The seen weapons file has schema {Word( root["schema"] )}; this version reads {SeenSchema}." );
		var rows = root["weapons"] as JsonArray;
		var count = rows is null ? 0 : rows.Count;
		var skipped = 0;
		for ( int i = 0; i < count; i++ )
		{
			var row = rows[i] as JsonObject;
			var seen = row is null ? 0L : Number( row["seen"] );
			var key = row is null ? "" : Word( row["key"] );
			if ( i >= MostSeen || seen <= 0L || Saw( key, Word( row["path"] ), Word( row["pack"] ), Word( row["packTitle"] ), seen, false ) is null )
			{
				skipped++;
				continue;
			}

			var entry = Find( key );
			entry.Fired = Math.Max( 0L, Number( row["fired"] ) );
			var title = Clip( Word( row["title"] ), MostTitle );
			if ( title != "" ) entry.Title = title;
		}

		SeenVersion = 0;
		return skipped;
	}

	static string Word( JsonNode node )
	{
		var value = node as JsonValue;
		if ( value is null ) return "";
		try
		{
			return value.GetValue<string>();
		}
		catch ( Exception )
		{
			return value.ToJsonString();
		}
	}

	static long Number( JsonNode node )
	{
		var value = node as JsonValue;
		if ( value is null ) return 0L;
		try
		{
			return value.GetValue<long>();
		}
		catch ( Exception )
		{
			return 0L;
		}
	}

	// ---- The menu's list: {"count":N,"items":[…]}, rows of {"type":"pack"|"weapon"|"gap",…}

	/// <summary>
	/// A page of the menu's list. <paramref name="packId"/> "" lists the packs (each with its weapons under it while
	/// <paramref name="search"/> isn't empty), a pack's id lists that pack with its weapons. A search matches a
	/// weapon's key, title or path, or a pack's title (then all its weapons show).
	/// </summary>
	public string Page( CAnticheatWeapons choices, HashSet<string> exempt, HashSet<string> judged, string packId, string search, int page )
	{
		search = (search ?? "").Trim().ToLowerInvariant();
		packId = packId ?? "";
		var byPack = KeysByPack();
		var order = Order( choices );
		var rowPacks = new List<string>();
		var rowKeys = new List<string>();
		for ( int p = 0; p < order.Count; p++ )
		{
			if ( packId != "" && order[p] != packId ) continue;
			var keys = byPack.ContainsKey( order[p] ) ? byPack[order[p]] : new List<string>();
			// A pack its weapons moved out of (the game told a better one) goes, unless it has a choice to reset
			if ( keys.Count == 0 && choices.PackChoice( order[p] ) == "" && packId == "" ) continue;
			Lay( order[p], keys, packId != "" || search != "", search, rowPacks, rowKeys );
		}

		var items = new JsonArray();
		// Past the last row (a page from the client may be anything) is an empty page, never an overflow
		var start = Math.Min( Math.Max( 0, page ), MostEntries + MostPacks ) * PageSize;
		for ( int i = start; i < rowKeys.Count && items.Count < PageSize; i++ )
		{
			var key = rowKeys[i];
			if ( key == GapRow ) items.Add( Gap() );
			else if ( key == HeaderRow ) items.Add( PackRow( rowPacks[i], byPack, choices, exempt, judged ) );
			else items.Add( WeaponRow( Find( key ), choices, exempt, judged ) );
		}

		var root = new JsonObject();
		root["count"] = JsonValue.Create( rowKeys.Count );
		root["items"] = items;
		return root.ToJsonString();
	}

	/// <summary>
	/// What /acweapon's target offers as you type (<paramref name="values"/>, cleared first, with a hint each): the
	/// packs as pack:&lt;id&gt; (at most a quarter of <paramref name="most"/>) in the window's order, then their weapons
	/// by key, at most <paramref name="most"/> in all. A pack's hint is its title and count, a weapon's its title and
	/// pack; either says its own choice. Keys with spaces are left out (they can't be typed as one word).
	/// </summary>
	public void Suggestions( CAnticheatWeapons choices, int most, List<string> values, List<string> hints )
	{
		values.Clear();
		hints.Clear();
		var byPack = KeysByPack();
		var order = Order( choices );
		for ( int p = 0; p < order.Count && values.Count < most / 4; p++ )
		{
			var count = byPack.ContainsKey( order[p] ) ? byPack[order[p]].Count : 0;
			var choice = choices.PackChoice( order[p] );
			if ( count == 0 && choice == "" ) continue;
			var pack = Pack( order[p] );
			values.Add( "pack:" + order[p] );
			hints.Add( Hint( (pack is null ? CAnticheatWeaponPack.TitleOf( order[p] ) : pack.Title) + " · " + (count == 1 ? "1 weapon" : count + " weapons"), choice ) );
		}

		for ( int p = 0; p < order.Count && values.Count < most; p++ )
		{
			if ( !byPack.ContainsKey( order[p] ) ) continue;
			var keys = byPack[order[p]];
			var pack = Pack( order[p] );
			for ( int i = 0; i < keys.Count && values.Count < most; i++ )
			{
				if ( keys[i].Contains( ' ' ) ) continue;
				values.Add( keys[i] );
				hints.Add( Hint( Find( keys[i] ).Title + " · " + (pack is null ? order[p] : pack.Title), choices.WeaponChoice( keys[i] ) ) );
			}
		}
	}

	static string Hint( string text, string choice ) => Clip( choice == "" ? text : text + " · " + choice, MostTitle );

	// Each pack's weapon keys, sorted
	Dictionary<string, List<string>> KeysByPack()
	{
		var byPack = new Dictionary<string, List<string>>();
		foreach ( var key in _entries.Keys )
		{
			var pack = _entries[key].Pack;
			if ( !byPack.ContainsKey( pack ) ) byPack[pack] = new List<string>();
			byPack[pack].Add( key );
		}

		foreach ( var pack in byPack.Keys ) byPack[pack].Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		return byPack;
	}

	// The packs in the order shown: Sandbox, mounts, addons, name groups, the rest, each by title; packs with a choice
	// but no weapon known are listed too (to reset them)
	List<string> Order( CAnticheatWeapons choices )
	{
		var sorting = new List<string>();
		foreach ( var id in _packs.Keys )
		{
			var pack = _packs[id];
			sorting.Add( pack.Rank() + "\u0001" + pack.Title.ToLowerInvariant() + "\u0001" + id );
		}

		var chosen = choices is null ? new List<string>() : choices.Packs();
		for ( int i = 0; i < chosen.Count; i++ )
			if ( !_packs.ContainsKey( chosen[i] ) ) sorting.Add( "5\u0001" + chosen[i] + "\u0001" + chosen[i] );
		sorting.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		var order = new List<string>();
		for ( int i = 0; i < sorting.Count; i++ ) order.Add( sorting[i].Substring( sorting[i].LastIndexOf( '\u0001' ) + 1 ) );
		return order;
	}

	// One pack's rows: its row alone, or (weapons shown) its row and its matching weapons, the row again at the top of
	// each page they run onto, never alone on a page's last line
	void Lay( string pack, List<string> keys, bool weapons, string search, List<string> rowPacks, List<string> rowKeys )
	{
		var known = Pack( pack );
		var title = known is null ? pack : known.Title.ToLowerInvariant();
		var whole = search == "" || pack.Contains( search ) || title.Contains( search );
		var added = 0;
		for ( int i = 0; weapons && i < keys.Count && i < MostEntries; i++ )
		{
			if ( !whole && !Find( keys[i] ).Matches( search ) ) continue;
			var count = rowKeys.Count;
			if ( count % PageSize == 0 || rowPacks[count - 1] != pack ) Head( pack, rowPacks, rowKeys );
			rowPacks.Add( pack );
			rowKeys.Add( keys[i] );
			added++;
		}

		if ( added > 0 || !whole ) return;
		rowPacks.Add( pack );
		rowKeys.Add( HeaderRow );
	}

	static void Head( string pack, List<string> rowPacks, List<string> rowKeys )
	{
		if ( rowKeys.Count % PageSize == PageSize - 1 )
		{
			rowPacks.Add( pack );
			rowKeys.Add( GapRow );
		}

		rowPacks.Add( pack );
		rowKeys.Add( HeaderRow );
	}

	static JsonObject Gap()
	{
		var row = new JsonObject();
		row["type"] = JsonValue.Create( "gap" );
		return row;
	}

	JsonObject PackRow( string id, Dictionary<string, List<string>> byPack, CAnticheatWeapons choices, HashSet<string> exempt, HashSet<string> judged )
	{
		var pack = Pack( id );
		var keys = byPack.ContainsKey( id ) ? byPack[id] : new List<string>();
		var full = 0;
		var ignored = 0;
		var banned = 0;
		var own = 0;
		for ( int i = 0; i < keys.Count && i < MostEntries; i++ )
		{
			var state = choices.State( keys[i], id, exempt, judged );
			if ( state == CAnticheatWeapons.Full ) full++;
			else if ( state == CAnticheatWeapons.Ignored ) ignored++;
			else if ( state == CAnticheatWeapons.Banned ) banned++;
			if ( choices.WeaponChoice( keys[i] ) != "" || (exempt is not null && exempt.Contains( keys[i] )) || (judged is not null && judged.Contains( keys[i] )) ) own++;
		}

		var row = new JsonObject();
		row["type"] = JsonValue.Create( "pack" );
		row["id"] = JsonValue.Create( id );
		row["title"] = JsonValue.Create( pack is null ? CAnticheatWeaponPack.TitleOf( id ) : pack.Title );
		row["kind"] = JsonValue.Create( CAnticheatWeaponPack.KindOf( id ) );
		row["choice"] = JsonValue.Create( choices.PackChoice( id ) );
		row["count"] = JsonValue.Create( keys.Count );
		row["full"] = JsonValue.Create( full );
		row["ignored"] = JsonValue.Create( ignored );
		row["banned"] = JsonValue.Create( banned );
		row["basic"] = JsonValue.Create( keys.Count - full - ignored - banned );
		row["own"] = JsonValue.Create( own );
		return row;
	}

	JsonObject WeaponRow( CAnticheatWeaponEntry entry, CAnticheatWeapons choices, HashSet<string> exempt, HashSet<string> judged )
	{
		var row = new JsonObject();
		row["type"] = JsonValue.Create( "weapon" );
		row["key"] = JsonValue.Create( entry.Key );
		row["title"] = JsonValue.Create( entry.Title );
		row["path"] = JsonValue.Create( entry.Path );
		row["icon"] = JsonValue.Create( entry.Icon );
		row["pack"] = JsonValue.Create( entry.Pack );
		row["choice"] = JsonValue.Create( choices.WeaponChoice( entry.Key ) );
		row["packChoice"] = JsonValue.Create( choices.PackChoice( entry.Pack ) );
		row["state"] = JsonValue.Create( choices.State( entry.Key, entry.Pack, exempt, judged ) );
		row["why"] = JsonValue.Create( choices.Why( entry.Key, entry.Pack, exempt, judged ) );
		row["found"] = JsonValue.Create( entry.Found );
		row["seen"] = JsonValue.Create( entry.Seen );
		row["fired"] = JsonValue.Create( entry.Fired );
		return row;
	}
}
