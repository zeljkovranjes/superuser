/// <summary>
/// The owner's weapon choices for CAnticheat's shot checks, by pack and by single weapon, and what they decide together
/// with the two list settings. Three states: <see cref="Full"/> (every shot check, the statistical ones too),
/// <see cref="Basic"/> (rule checks only, no statistics) and <see cref="Ignored"/> (no shot check looks at it). A
/// weapon's own choice wins over its pack's. The settings keep working as before and add to the choices: a weapon
/// canticheat.weapons.exempt names is ignored, and one canticheat.weapons.judged names gets full checks unless it is
/// ignored. A weapon nothing chooses or names gets basic checks (CAnticheat's behaviour before choices existed). A
/// fourth choice, <see cref="Banned"/>, keeps the weapon off the server (no spawning, taken from hands, its hits do
/// nothing); it wins over the list settings, and no shot check looks at a banned weapon. Saved
/// as {"kind":"canticheat-weapons","schema":1,"packs":[{"id","state"}],"weapons":[{"key","state"}]}; an entry this
/// version can't read is left out, so it decides nothing.
/// </summary>
public sealed class CAnticheatWeapons
{
	public const string Full = "full";
	public const string Basic = "basic";
	public const string Ignored = "ignored";
	public const string Banned = "banned";
	public const string Kind = "canticheat-weapons";
	public const int Schema = 1;
	/// <summary>Most packs with a choice of their own.</summary>
	public const int MostPacks = 256;
	/// <summary>Most single weapons with a choice of their own.</summary>
	public const int MostWeapons = 1024;
	/// <summary>Longest weapon key or pack id.</summary>
	public const int MostName = 96;
	/// <summary>Sandbox's own weapons (their prefab folders): the pack "sandbox" when nothing better is known.</summary>
	public const string SandboxWeapons = "camera,colt1911,crowbar,fists,grenade,m4a1,mp5,physgun,revolver,rpg,shotgun,sniper,toolgun,usp";
	const int MostText = (MostPacks + MostWeapons) * 160;

	Dictionary<string, string> _packs = new Dictionary<string, string>();
	Dictionary<string, string> _weapons = new Dictionary<string, string>();

	/// <summary>Goes up on every change (the saver writes when it moved).</summary>
	public int Version { get; private set; }

	/// <summary>How many entries of the file read were left out (unknown state, bad name, over the bounds).</summary>
	public int Skipped { get; private set; }

	/// <summary>Packs and weapons with a choice of their own.</summary>
	public int Count => _packs.Count + _weapons.Count;

	public int PackCount => _packs.Count;

	public int WeaponCount => _weapons.Count;

	public static bool IsState( string state ) => state == Full || state == Basic || state == Ignored || state == Banned;

	/// <summary>Whether any pack or weapon is banned (nothing to enforce otherwise); worked out again only after a change.</summary>
	public bool AnyBanned()
	{
		if ( _bannedVersion == Version ) return _anyBanned;
		_bannedVersion = Version;
		_anyBanned = _packs.ContainsValue( Banned ) || _weapons.ContainsValue( Banned );
		return _anyBanned;
	}

	int _bannedVersion = -1;
	bool _anyBanned;

	/// <summary>
	/// A weapon key a choice can name: lower case, 1 to <see cref="MostName"/> characters, no control characters, commas,
	/// semicolons, quotes or backslashes (what <see cref="KeyOf"/> makes of ordinary prefab and object names).
	/// </summary>
	public static bool IsName( string key )
	{
		if ( string.IsNullOrEmpty( key ) || key.Length > MostName || key.Trim() != key ) return false;
		for ( int i = 0; i < key.Length; i++ )
		{
			var c = key[i];
			if ( char.IsControl( c ) || c == ',' || c == ';' || c == '"' || c == '\'' || c == '\\' || char.ToLowerInvariant( c ) != c ) return false;
		}

		return true;
	}

	/// <summary>A pack id: a lowercase key (letters first in each part, then letters, digits, - and _, parts joined by dots).</summary>
	public static bool IsPack( string id ) => !string.IsNullOrEmpty( id ) && id.Length <= MostName && SuperuserKey.IsValid( id );

	/// <summary>
	/// A weapon's key in CAnticheat's weapon lists: its prefab's file name without the extension ("mp5" for
	/// weapons/mp5/mp5.prefab), else its object's name, lower case.
	/// </summary>
	public static string KeyOf( string source, string name )
	{
		source = source ?? "";
		if ( source == "" ) return (name ?? "").ToLowerInvariant();
		var slash = source.LastIndexOf( '/' );
		var file = slash < 0 ? source : source.Substring( slash + 1 );
		var dot = file.LastIndexOf( '.' );
		return (dot < 0 ? file : file.Substring( 0, dot )).ToLowerInvariant();
	}

	/// <summary>
	/// A pack id from its kind ("mount", "addon", "name") and a name of the engine's (a mount's ident, a package's
	/// ident, a key's first word): lower case, anything but letters, digits, - and _ made "-", a part starting with
	/// a letter. "other" when nothing is left.
	/// </summary>
	public static string PackId( string kind, string name )
	{
		var clean = new StringBuilder();
		var text = (name ?? "").ToLowerInvariant();
		for ( int i = 0; i < text.Length && clean.Length < MostName - 16; i++ )
		{
			var c = text[i];
			var plain = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-';
			clean.Append( plain ? c : '-' );
		}

		var part = clean.ToString().Trim( '-' );
		if ( part == "" ) return "other";
		if ( part[0] < 'a' || part[0] > 'z' ) part = "x" + part;
		return kind + "." + part;
	}

	/// <summary>
	/// The pack of a weapon when nothing better is known: its game mount for a mount:// prefab, "sandbox" for one of
	/// Sandbox's own weapons, the word before the first "_" of its key ("name.dnf" for dnf_flamethrower), else "other".
	/// </summary>
	public static string GuessPack( string key, string source )
	{
		key = key ?? "";
		source = source ?? "";
		if ( source.StartsWith( "mount://" ) )
		{
			var end = source.IndexOf( '/', 8 );
			return PackId( "mount", end < 0 ? source.Substring( 8 ) : source.Substring( 8, end - 8 ) );
		}

		if ( (source == "" || source.StartsWith( "weapons/" )) && IsSandbox( key ) ) return "sandbox";
		var cut = key.IndexOf( '_' );
		return cut > 0 ? PackId( "name", key.Substring( 0, cut ) ) : "other";
	}

	/// <summary>Whether the key is one of Sandbox's own weapons.</summary>
	public static bool IsSandbox( string key )
	{
		if ( string.IsNullOrEmpty( key ) || key.Contains( ',' ) ) return false;
		return ("," + SandboxWeapons + ",").Contains( "," + key + "," );
	}

	/// <summary>The pack's own choice, "" for none.</summary>
	public string PackChoice( string pack ) => pack is not null && _packs.ContainsKey( pack ) ? _packs[pack] : "";

	/// <summary>The weapon's own choice, "" for none.</summary>
	public string WeaponChoice( string key ) => key is not null && _weapons.ContainsKey( key ) ? _weapons[key] : "";

	/// <summary>The choice that applies to the weapon: its own, else its pack's, else "".</summary>
	public string Chosen( string key, string pack )
	{
		var own = WeaponChoice( key );
		return own != "" ? own : PackChoice( pack );
	}

	/// <summary>Sets a pack's choice ("" clears it). Null when done (or nothing changed), else why not in plain words.</summary>
	public string SetPack( string pack, string state )
	{
		if ( !IsPack( pack ) ) return "That isn't a pack name.";
		return Put( _packs, pack, state, MostPacks, "packs" );
	}

	/// <summary>Sets a weapon's own choice ("" clears it). Null when done (or nothing changed), else why not in plain words.</summary>
	public string SetWeapon( string key, string state )
	{
		if ( !IsName( key ) ) return "That isn't a weapon name.";
		return Put( _weapons, key, state, MostWeapons, "weapons" );
	}

	string Put( Dictionary<string, string> choices, string id, string state, int most, string noun )
	{
		state = state ?? "";
		if ( state != "" && !IsState( state ) ) return $"'{state}' isn't one of full, basic, ignored or banned.";
		if ( state == "" )
		{
			if ( choices.Remove( id ) ) Version++;
			return null;
		}

		if ( !choices.ContainsKey( id ) && choices.Count >= most ) return $"At most {most} {noun} can have a choice of their own; reset some first.";
		if ( choices.ContainsKey( id ) && choices[id] == state ) return null;
		choices[id] = state;
		Version++;
		return null;
	}

	/// <summary>Forgets every choice.</summary>
	public void Clear()
	{
		if ( Count == 0 ) return;
		_packs.Clear();
		_weapons.Clear();
		Version++;
	}

	/// <summary>The packs with a choice (a copy), for the menu and for Undo.</summary>
	public List<string> Packs() => _packs.Keys.ToList();

	/// <summary>The weapons with a choice of their own (a copy).</summary>
	public List<string> Weapons() => _weapons.Keys.ToList();

	/// <summary>
	/// What CAnticheat does with the weapon: <see cref="Banned"/>, <see cref="Ignored"/>, <see cref="Full"/> or
	/// <see cref="Basic"/>, from the weapon's or its pack's choice and the two list settings (<paramref name="exempt"/>,
	/// <paramref name="judged"/>; null for empty).
	/// </summary>
	public string State( string key, string pack, HashSet<string> exempt, HashSet<string> judged )
	{
		var chosen = Chosen( key, pack );
		if ( chosen == Banned ) return Banned;
		if ( exempt is not null && exempt.Contains( key ) ) return Ignored;
		if ( chosen == Ignored ) return Ignored;
		if ( judged is not null && judged.Contains( key ) ) return Full;
		return chosen == Full ? Full : Basic;
	}

	/// <summary>Whether no shot check may look at the weapon (ignored, or banned: its hits are refused instead).</summary>
	public bool Exempt( string key, string pack, HashSet<string> exempt, HashSet<string> judged )
	{
		var state = State( key, pack, exempt, judged );
		return state == Ignored || state == Banned;
	}

	/// <summary>Whether the weapon is banned: its own choice, else its pack's (the list settings never ban).</summary>
	public bool IsBanned( string key, string pack ) => Chosen( key, pack ) == Banned;

	/// <summary>Whether statistical shot checks may judge the weapon.</summary>
	public bool Judged( string key, string pack, HashSet<string> exempt, HashSet<string> judged ) => State( key, pack, exempt, judged ) == Full;

	/// <summary>
	/// What decided <see cref="State"/>: "exempt" or "judged" (a list setting names the weapon), "weapon" (its own
	/// choice), "pack" (its pack's choice) or "default".
	/// </summary>
	public string Why( string key, string pack, HashSet<string> exempt, HashSet<string> judged )
	{
		var own = WeaponChoice( key );
		var chosen = own != "" ? own : PackChoice( pack );
		if ( chosen == Banned ) return own != "" ? "weapon" : "pack";
		if ( exempt is not null && exempt.Contains( key ) ) return "exempt";
		if ( chosen == Ignored ) return own != "" ? "weapon" : "pack";
		if ( judged is not null && judged.Contains( key ) ) return "judged";
		if ( own != "" ) return "weapon";
		return chosen != "" ? "pack" : "default";
	}

	/// <summary>The saved form.</summary>
	public string Write()
	{
		var root = new JsonObject();
		root["kind"] = JsonValue.Create( Kind );
		root["schema"] = JsonValue.Create( Schema );
		root["packs"] = Rows( _packs, "id" );
		root["weapons"] = Rows( _weapons, "key" );
		return root.ToJsonString();
	}

	static JsonArray Rows( Dictionary<string, string> choices, string name )
	{
		var rows = new JsonArray();
		foreach ( var id in choices.Keys )
		{
			var row = new JsonObject();
			row[name] = JsonValue.Create( id );
			row["state"] = JsonValue.Create( choices[id] );
			rows.Add( row );
		}

		return rows;
	}

	/// <summary>
	/// Reads saved choices. Throws (keeping nothing) when the text isn't a choices file of this schema; an entry it
	/// can't read (unknown state, bad name, past the bounds) is left out and counted in <see cref="Skipped"/>.
	/// </summary>
	public static CAnticheatWeapons Read( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > MostText ) throw new Exception( "The weapon choices file is empty or too large." );
		var root = JsonNode.Parse( text ) as JsonObject;
		if ( root is null || Word( root["kind"] ) != Kind ) throw new Exception( "This isn't a CAnticheat weapon choices file." );
		var schema = Word( root["schema"] );
		if ( schema != Schema.ToString() ) throw new Exception( $"The weapon choices file has schema {schema}; this version reads {Schema}." );
		var weapons = new CAnticheatWeapons();
		weapons.Take( root["packs"] as JsonArray, "id", true );
		weapons.Take( root["weapons"] as JsonArray, "key", false );
		weapons.Version = 0;
		return weapons;
	}

	void Take( JsonArray rows, string name, bool packs )
	{
		var count = rows is null ? 0 : rows.Count;
		var most = packs ? MostPacks : MostWeapons;
		for ( int i = 0; i < count; i++ )
		{
			var row = rows[i] as JsonObject;
			var id = row is null ? "" : Word( row[name] );
			var state = row is null ? "" : Word( row["state"] );
			var good = i < most && IsState( state ) && (packs ? IsPack( id ) : IsName( id ));
			if ( !good )
			{
				Skipped++;
				continue;
			}

			if ( packs ) _packs[id] = state;
			else _weapons[id] = state;
		}
	}

	// A JSON value as text: a string as it is, a number as written, anything else ""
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
}
