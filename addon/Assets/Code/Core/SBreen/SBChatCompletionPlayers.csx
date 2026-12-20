/// <summary>Index of visible online players only. Duplicate names and numeric names insert a unique Steam ID.</summary>
public sealed class SBChatCompletionPlayers
{
	Dictionary<string, string> _names = new Dictionary<string, string>();
	Dictionary<string, string> _lower = new Dictionary<string, string>();
	Dictionary<string, string> _byName = new Dictionary<string, string>();
	HashSet<int> _lengths = new HashSet<int>();

	public void Add( string id, string name )
	{
		if ( _names.Count >= SuperuserArgumentParser.MaximumOnlinePlayers || string.IsNullOrWhiteSpace( name ) ) return;
		_names[id] = name;
		var lower = name.ToLowerInvariant();
		_lower[id] = lower;
		_byName[lower] = _byName.ContainsKey( lower ) ? "" : id;
		_lengths.Add( lower.Length );
	}

	public string Name( string id ) => _names[id];
	public string Target( string id ) => _byName[_lower[id]] == "" || SuperuserSteamId.IsDigits( _names[id] ) ? id : _names[id];

	// Prefix matches before substrings. Keep each player's own row, even when several share the same name.
	public void Matches( string typed, List<string> ids )
	{
		var digits = SuperuserSteamId.IsDigits( typed );
		foreach ( var id in _lower.Keys )
		{
			if ( _lower[id].StartsWith( typed ) || digits && id.StartsWith( typed ) ) ids.Add( id );
			if ( ids.Count >= SuperuserCompletion.MaximumSuggestions ) return;
		}
		if ( typed == "" ) return;
		foreach ( var id in _lower.Keys )
		{
			if ( _lower[id].Contains( typed ) && !ids.Contains( id ) ) ids.Add( id );
			if ( ids.Count >= SuperuserCompletion.MaximumSuggestions ) return;
		}
	}

	public string Mention( string line, int start )
	{
		if ( start < 0 || start + 1 >= line.Length || line[start] != '@' || start > 0 && Word( line[start - 1] ) ) return "";
		var best = "";
		var length = 0;
		var at = start + 1;
		if ( char.IsDigit( line[at] ) )
		{
			var end = at;
			while ( end < line.Length && char.IsDigit( line[end] ) ) end++;
			var id = line.Substring( at, end - at );
			if ( _names.ContainsKey( id ) && (end == line.Length || !Word( line[end] )) ) return id;
		}
		// Inspect only possible name endings, not the entire roster for each @ in an incoming message.
		foreach ( var size in _lengths )
		{
			var end = at + size;
			if ( size <= length || end > line.Length || end < line.Length && Word( line[end] ) ) continue;
			var name = line.Substring( at, size ).ToLowerInvariant();
			if ( !_byName.ContainsKey( name ) ) continue;
			length = size;
			best = _byName[name];
		}
		return best;
	}

	public int MentionLength( string line, int start )
	{
		var id = Mention( line, start );
		if ( id == "" ) return 0;
		var end = start + 1 + id.Length;
		return 1 + (end <= line.Length && (end == line.Length || !Word( line[end] )) && string.CompareOrdinal( line, start + 1, id, 0, id.Length ) == 0 ? id.Length : _names[id].Length);
	}

	static bool Word( char c ) => char.IsLetterOrDigit( c ) || c == '_';
}
