/// <summary>One owner's standalone roots and their movable, awake bodies. Only real prop paths are cleanup candidates.</summary>
public sealed class SuperuserPropProtectionFootprint
{
	public int Count { get; private set; }
	public int Awake { get; private set; }
	public string TopModel { get; private set; } = "";
	public Dictionary<string, int> Models { get; private set; } = new Dictionary<string, int>();
	public Dictionary<string, int> Entities { get; private set; }
	Dictionary<string, int> _bodies = new Dictionary<string, int>();

	public void Add( string path, bool prop, int awake )
	{
		Count++;
		Awake += awake;
		if ( !prop && Entities is null ) Entities = new Dictionary<string, int>();
		var counts = prop ? Models : Entities;
		var count = counts.ContainsKey( path ) ? counts[path] + 1 : 1;
		counts[path] = count;
		if ( awake > 0 ) _bodies[path] = AwakeFor( path ) + awake;
		if ( prop && (TopModel == "" || count > Models[TopModel] || (count == Models[TopModel] && string.CompareOrdinal( path, TopModel ) < 0)) )
			TopModel = path;
	}

	public int AwakeFor( string path ) => _bodies.ContainsKey( path ) ? _bodies[path] : 0;

	public bool Matches( string lower )
	{
		foreach ( var path in Models.Keys ) if ( MatchesPath( path, lower ) ) return true;
		if ( Entities is not null )
			foreach ( var path in Entities.Keys ) if ( MatchesPath( path, lower ) ) return true;
		return false;
	}

	/// <summary>Match the path itself and words as displayed in a human-readable model title.</summary>
	public static bool MatchesPath( string path, string lower )
	{
		if ( path.Contains( lower ) ) return true;
		var normalized = path.ToLowerInvariant();
		return normalized.Contains( lower ) || (lower.Contains( ' ' ) && normalized.Replace( '_', ' ' ).Replace( '-', ' ' ).Contains( lower ));
	}
}
