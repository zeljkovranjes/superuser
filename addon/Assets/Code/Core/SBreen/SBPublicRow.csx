/// <summary>Server sample. Absence is distinct from every scalar, including zero and false.</summary>
public sealed class SBPublicRow
{
	public Dictionary<string, string> Values = new Dictionary<string, string>();
	public Dictionary<string, string> Gates = new Dictionary<string, string>();
	// Compact, unsigned whole readings. Zero on the wire means unavailable, one means a real zero.
	public const int Fast = 8;
	public const int Health = 0, Armor = 1, Ammo = 2, Reserve = 3, Speed = 4, Ping = 5, Kills = 6, Deaths = 7;
	static readonly string[] Fields = new string[] { "health", "armor", "ammo", "reserve", "speed", "ping", "kills", "deaths" };
	public int Used;
	public int Slot = -1;
	public string Ticket;
	public int[] Previous = new int[Fast];
	public int PriorUsed, Changed, Round, SentRevision = -1;
	// Withdrawn as a whole. A player who returns starts with the next update, not halfway through this one.
	public bool New, Gone;
	public static readonly string[] Common = new string[] { "role", "roles", "rank", "team", "buddy", "weapon", "playtime", "stamina", "name", "prefix", "prefixTitle", "ink" };
	public int[] Numbers = new int[Fast];
	public int Revision;
	Dictionary<string, string> _previous, _permissions;
	readonly List<string> _names = new List<string>();
	public readonly List<string> Delta = new List<string>();
	public bool Stable;

	// Compare the shared cold sample once, not once per key per viewer.
	public void Begin()
	{
		var values = Values;
		var gates = Gates;
		Values = _previous ?? new Dictionary<string, string>();
		Gates = _permissions ?? new Dictionary<string, string>();
		_previous = values;
		_permissions = gates;
		Values.Clear();
		Gates.Clear();
		for ( int i = 0; i < Used; i++ ) Numbers[i] = 0;
		Used = 0;
	}

	public void End()
	{
		// Breen boxes dictionary enumerators. Reuse this index while the key set is stable.
		Delta.Clear();
		Stable = Values.Count == _names.Count && Gates.Count == _permissions.Count;
		if ( Stable )
			for ( int i = 0; i < _names.Count; i++ )
			{
				var key = _names[i];
				if ( !Values.ContainsKey( key ) || Gates.Count > 0 && Gate( key ) != (_permissions.ContainsKey( key ) ? _permissions[key] : "") )
				{
					Stable = false;
					break;
				}
				if ( Values[key] != _previous[key] ) Delta.Add( key );
			}
		if ( !Stable )
		{
			_names.Clear();
			foreach ( var key in Values.Keys ) _names.Add( key );
		}
		if ( Delta.Count != 0 || !Stable ) Revision++;
	}

	// Take a value back out of a sample that is still being sent. The next sample compares every key again.
	public void Withhold( string key )
	{
		if ( key == "" ) { Changed = 0; Gone = true; return; }
		var index = Index( key );
		if ( index >= 0 )
		{
			Numbers[index] = Previous[index] = 0;
			Changed &= ~(1 << index);
		}
		Values.Remove( key );
		Gates.Remove( key );
		_names.Clear();
	}

	public static int Index( string key )
	{
		for ( int i = 0; i < Fast; i++ ) if ( Fields[i] == key ) return i;
		return -1;
	}

	public bool Has( string key )
	{
		var i = Index( key );
		return i >= 0 && Numbers[i] != 0 || Values.ContainsKey( key );
	}

	// Direct memberships precede inherited defaults. Never disclose saved roles while testing another rank.
	public static string Roles( SuperuserRankResolver resolver, SuperuserRanks ranks, string id )
	{
		var roles = new List<string> { resolver.RankGroup( id ) };
		foreach ( var rank in resolver.DirectRanks( id ) ) if ( !roles.Contains( rank ) ) roles.Add( rank );
		var user = ranks.User( id );
		if ( user is not null && !resolver.Testing( id ) )
			foreach ( var rank in user.Groups() ) if ( !roles.Contains( rank ) ) roles.Add( rank );
		for ( int i = 0; i < roles.Count; i++ )
		{
			var group = ranks.Group( roles[i] );
			if ( group is null ) continue;
			foreach ( var parent in group.Parents() ) if ( !roles.Contains( parent ) ) roles.Add( parent );
		}
		var text = string.Join( ",", roles );
		return text.Length <= 256 ? text : text.Substring( 0, text.LastIndexOf( ',', 256 ) );
	}

	// An alias is available only after owner consent for the complete path; inherit that path's gate.
	public static string Alias( string field )
	{
		switch ( field )
		{
			case "Stamina": case "CurrentStamina": case "StaminaRemaining": return "stamina";
			case "Health": return "health";
			case "MaxHealth": return "maxHealth";
			case "Armour": case "Armor": return "armor";
			case "Ammo": return "ammo";
			case "Reserve": return "reserve";
			case "WeaponName": return "weapon";
			case "Team": case "TeamName": return "team";
			case "Kills": return "kills";
			case "Deaths": return "deaths";
			case "Speed": return "speed";
		}
		return "";
	}

	public void Clear()
	{
		Revision++;
		Values.Clear();
		Gates.Clear();
		for ( int i = 0; i < Used; i++ ) Numbers[i] = 0;
		Used = 0;
	}

	public string Gate( string key ) => Gates.ContainsKey( key ) ? Gates[key] : "";

	public void Set( string key, string text, string gate = "" )
	{
		if ( text is null ) return;
		if ( _previous is null ) Revision++;
		Values[key] = SBChatText.Clean( text, 256 );
		if ( gate != "" ) Gates[key] = gate;
		else Gates.Remove( key );
	}

	// The five common readings travel together. A single script call for a pawn also permits a
	// missing inventory to clear both ammo cells rather than retaining the last weapon's count.
	public void Vitals( double health, double armor, int ammo, int reserve, double speed )
	{
		var numbers = Numbers;
		if ( Used < 5 ) Used = 5;
		numbers[0] = health >= 0 && health < 32767.5 ? (int)(health + 0.5) + 1 : 0;
		numbers[1] = armor >= 0 && armor < 32767.5 ? (int)(armor + 0.5) + 1 : 0;
		numbers[2] = ammo >= 0 && ammo <= 32767 ? ammo + 1 : 0;
		numbers[3] = reserve >= 0 && reserve <= 32767 ? reserve + 1 : 0;
		numbers[4] = speed >= 0 && speed < 32767.5 ? (int)(speed + 0.5) + 1 : 0;
		if ( health >= 32767.5 ) Number( Health, health );
		if ( armor >= 32767.5 ) Number( Armor, armor );
		if ( ammo > 32767 ) Number( Ammo, ammo );
		if ( reserve > 32767 ) Number( Reserve, reserve );
		if ( speed >= 32767.5 ) Number( Speed, speed );
	}

	public void Number( int index, double value )
	{
		if ( value >= 0 && value < 32767.5 )
		{
			if ( Used <= index ) Used = index + 1;
			Numbers[index] = 1 + (int)(value + 0.5);
			return;
		}
		if ( double.IsFinite( value ) && Math.Abs( value ) <= SuperuserArgumentParser.MaximumMagnitude )
			Set( Fields[index], SuperuserArgumentParser.Format( Math.Round( value ) ) );
	}
}
