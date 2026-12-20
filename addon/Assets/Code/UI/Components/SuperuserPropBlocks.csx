/// <summary>Keep the host's spelling for removals. A rule covering many assets may only be removed as a rule.</summary>
public sealed class SuperuserPropBlocks
{
	string _kind;
	Dictionary<string, string> _stored = new Dictionary<string, string>();
	List<string> _rules = new List<string>();
	public List<string> Entries { get; private set; } = new List<string>();

	public int Limit { get; private set; }
	public bool Custom { get; private set; }

	public SuperuserPropBlocks( string kind, bool custom )
	{
		_kind = kind;
		Limit = SuperuserSettingDefinition.MaximumBlocklistItemLength;
		Custom = custom;
	}

	public void Read( string value )
	{
		Entries.Clear();
		_stored.Clear();
		if ( !Custom ) _rules = SuperuserPropProtectionBlocklist.Parse( value );
		var entries = Custom ? value.Split( ',' ) : value.Split( ',', ';', '\n' );
		foreach ( var part in entries )
		{
			var entry = part.Trim();
			if ( entry == "" ) continue;
			Entries.Add( entry );
			_stored[Identity( entry )] = entry;
		}
	}

	public string Identity( string key )
	{
		if ( Custom ) return key.ToLowerInvariant();
		if ( _kind == "exempt" ) return SuperuserPropProtectionBlocklist.ExemptionKey( key );
		if ( _kind == "tools" ) return SuperuserPropProtectionBlocklist.ToolKey( key );
		if ( _kind == "inputs" ) return key.Trim().ToLowerInvariant();
		return SuperuserPropProtectionBlocklist.Path( key );
	}

	public string Stored( string key )
	{
		if ( _stored.Count == 0 ) return "";
		var id = Identity( key );
		return _stored.ContainsKey( id ) ? _stored[id] : "";
	}

	public bool Covered( string key )
	{
		return _rules.Count != 0 && Matches( _rules, key );
	}

	bool Matches( List<string> rules, string key )
	{
		if ( _kind == "tools" ) return SuperuserPropProtectionBlocklist.BlocksTool( rules, key );
		if ( _kind == "exempt" || _kind == "inputs" ) return false;
		return _kind == "entities" || _kind == "prefabs" || _kind == "weapons" ? SuperuserPropProtectionBlocklist.BlocksPrefab( rules, key ) : SuperuserPropProtectionBlocklist.Blocks( rules, key );
	}

	// Resolve a shared rule only on click. It needs a separate confirmation, not a silent wildcard removal.
	public string CoveringRule( string key )
	{
		var rule = new List<string>();
		rule.Add( "" );
		foreach ( var entry in Entries )
		{
			rule[0] = SuperuserPropProtectionBlocklist.Path( entry );
			if ( Matches( rule, key ) ) return entry;
		}
		return "";
	}
}
