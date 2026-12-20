/// <summary>
/// Autocomplete for a command line (with or without its / or ! prefix): command names, then each argument by its kind
/// (player names and Steam IDs, durations, choices, true/false), with the usage and the argument's help. Engine-free,
/// so any chat box or command bar can use it; the catalog holds only the commands the caller may run.
/// </summary>
public static class SuperuserCompletion
{
	public const int MaximumSuggestions = 12;
	public const int MaximumZones = 32;
	/// <summary>Rows a saved-shape listing (/area list, /propzone list) may carry; its popup shows them in pages.</summary>
	public const int MaximumListed = 256;
	public const int MaximumCommands = 512;

	/// <summary>Suggestions for the token at <c>caret</c>. Never throws; bad input gives an empty result.</summary>
	public static SuperuserCompletionResult Suggest( string text, int caret, List<SuperuserCommandDescriptor> catalog, List<SuperuserPlayerCandidate> players )
	{
		if ( text is null || text.Length > SuperuserTokenizer.MaximumTextLength || catalog is null || catalog.Count > MaximumCommands )
			return Empty( 0 );
		var safePlayers = players is null || players.Count > SuperuserArgumentParser.MaximumOnlinePlayers ? new List<SuperuserPlayerCandidate>() : players;
		caret = Math.Clamp( caret, 0, text.Length );
		var from = text.Length > 0 && (text[0] == '/' || text[0] == '!') ? 1 : 0;
		if ( caret < from ) return Empty( caret );

		var starts = TokenStarts( text, from, caret );
		var inside = starts.Count > 0 && caret <= TokenEnd( text, starts[starts.Count - 1] );
		var tokenIndex = inside ? starts.Count - 1 : starts.Count;
		var start = inside ? starts[tokenIndex] : caret;
		var end = inside ? TokenEnd( text, start ) : caret;
		var typed = Unquote( text.Substring( start, caret - start ) ).ToLowerInvariant();

		if ( tokenIndex == 0 ) return CommandNames( catalog, typed, start, end );

		var command = Find( catalog, Unquote( text.Substring( starts[0], TokenEnd( text, starts[0] ) - starts[0] ) ).ToLowerInvariant() );
		if ( command is null ) return Empty( caret );
		var argumentIndex = tokenIndex - 1;
		var arguments = command.Arguments;
		if ( argumentIndex >= arguments.Count && arguments.Count > 0 && arguments[arguments.Count - 1].IsRemainder ) argumentIndex = arguments.Count - 1;
		if ( argumentIndex >= arguments.Count ) return new SuperuserCompletionResult( start, end, new List<string>(), command.Syntax(), "", -1 );

		var argument = arguments[argumentIndex];
		var help = command.ArgumentHelp()[argumentIndex];
		var suggestions = Values( argument, typed, safePlayers );
		if ( command.Name == "help" && argumentIndex == 0 )
			suggestions = CommandNames( catalog, typed.TrimStart( '/', '!' ), start, end ).Suggestions;
		if ( TakesSavedName( command, argumentIndex ) )
		{
			var action = Unquote( text.Substring( starts[1], TokenEnd( text, starts[1] ) - starts[1] ) ).ToLowerInvariant();
			if ( NamesAfter( command, action ) )
				suggestions = argument.Choices.Where( name => Starts( name, typed ) ).Take( MaximumZones ).ToList();
			else help = "";
		}
		if ( TakesHintedName( command, argumentIndex ) ) suggestions = HintedNames( argument, typed );
		// A remainder with suggested words (/area's rules, ranks, game mounts) offers them for each word typed
		if ( argument.IsRemainder && argument.Words.Count > 0 )
			suggestions = argument.Words.Where( word => Starts( word, typed ) ).Take( MaximumZones ).ToList();
		return new SuperuserCompletionResult( start, end, suggestions, command.Syntax(), help, argumentIndex );
	}

	/// <summary>
	/// Whether the argument at <c>argumentIndex</c> offers names with a hint each (<see cref="SuperuserArgumentDescriptor.SuggestNames"/>,
	/// e.g. /acweapon's weapons and packs).
	/// </summary>
	public static bool TakesHintedName( SuperuserCommandDescriptor command, int argumentIndex )
	{
		if ( command is null || argumentIndex < 0 ) return false;
		var arguments = command.Arguments;
		if ( argumentIndex >= arguments.Count ) return false;
		SuperuserArgumentDescriptor argument = arguments[argumentIndex];
		return argument.Kind == SuperuserArgumentKind.Text && argument.Hints.Count > 0;
	}

	// Names starting with the text first, then names or hints containing it ("flame" finds dnf_flamethrower, "duke"
	// its whole mount)
	static List<string> HintedNames( SuperuserArgumentDescriptor argument, string typed )
	{
		var names = argument.Choices;
		var hints = argument.Hints;
		var values = new List<string>();
		for ( int i = 0; i < names.Count && values.Count < MaximumSuggestions; i++ )
			if ( Starts( names[i].ToLowerInvariant(), typed ) ) values.Add( names[i] );
		for ( int i = 0; i < names.Count && values.Count < MaximumSuggestions && typed.Length > 0; i++ )
		{
			var name = names[i].ToLowerInvariant();
			var hint = i < hints.Count ? hints[i].ToLowerInvariant() : "";
			if ( !Starts( name, typed ) && (name.Contains( typed ) || hint.Contains( typed )) ) values.Add( names[i] );
		}

		return values;
	}

	/// <summary>
	/// The hint of a suggested <paramref name="value"/> for the argument at <paramref name="argumentIndex"/> of the
	/// command <paramref name="line"/> starts with ("" when it has none), for the row under it.
	/// </summary>
	public static string HintFor( string line, List<SuperuserCommandDescriptor> catalog, int argumentIndex, string value )
	{
		var text = (line ?? "").TrimStart();
		if ( text.StartsWith( "/" ) || text.StartsWith( "!" ) ) text = text.Substring( 1 );
		var space = text.IndexOf( ' ' );
		var command = catalog is null ? null : Find( catalog, (space < 0 ? text : text.Substring( 0, space )).ToLowerInvariant() );
		if ( !TakesHintedName( command, argumentIndex ) ) return "";
		SuperuserArgumentDescriptor argument = command.Arguments[argumentIndex];
		return argument.HintOf( value );
	}

	/// <summary>
	/// Whether the argument at <c>argumentIndex</c> names a saved shape, as in the builder commands (/propzone, /area):
	/// the first argument is an action offering edit and remove, the second a name. After any action but add, save,
	/// cancel and list the saved names are offered (up to <see cref="MaximumZones"/>); after those the name has no help.
	/// </summary>
	public static bool TakesSavedName( SuperuserCommandDescriptor command, int argumentIndex )
	{
		if ( command is null || argumentIndex != 1 ) return false;
		var arguments = command.Arguments;
		if ( arguments.Count < 2 || arguments[0].Kind != SuperuserArgumentKind.Choice || arguments[1].Kind != SuperuserArgumentKind.Text ) return false;
		var actions = arguments[0].Choices;
		return actions.Contains( "edit" ) && actions.Contains( "remove" );
	}

	// The actions after which the name is a saved one: every action the command has but add, save, cancel and list
	static bool NamesAfter( SuperuserCommandDescriptor command, string action )
	{
		if ( action == "add" || action == "save" || action == "cancel" || action == "list" ) return false;
		var arguments = command.Arguments;
		SuperuserArgumentDescriptor first = arguments[0];
		return first.Choices.Contains( action );
	}

	static SuperuserCompletionResult CommandNames( List<SuperuserCommandDescriptor> catalog, string typed, int start, int end )
	{
		var names = new List<string>();
		var hint = "";
		foreach ( var command in catalog )
		{
			if ( command.Name == typed ) hint = command.Syntax();
			// When two modules define heal, /hea should suggest both full names, but never an unusable /heal.
			var verb = command.Name.LastIndexOf( '.' ) + 1;
			if ( Starts( command.Name, typed ) || (verb > 0 && command.Name.Length - verb >= typed.Length
				&& string.CompareOrdinal( command.Name, verb, typed, 0, typed.Length ) == 0) ) names.Add( command.Name );
			foreach ( var alias in command.Aliases )
			{
				if ( alias == typed ) hint = command.Syntax();
				if ( Starts( alias, typed ) ) names.Add( alias );
			}
		}

		names.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		return new SuperuserCompletionResult( start, end, names.Distinct().Take( MaximumSuggestions ).ToList(), hint, "", -1 );
	}

	static List<string> Values( SuperuserArgumentDescriptor argument, string typed, List<SuperuserPlayerCandidate> players )
	{
		var values = new List<string>();
		switch ( argument.Kind )
		{
			case SuperuserArgumentKind.Player: return PlayerValues( typed, players );
			case SuperuserArgumentKind.Duration: return DurationValues( typed );
			case SuperuserArgumentKind.Boolean:
				values.Add( "true" );
				values.Add( "false" );
				break;
			case SuperuserArgumentKind.Choice:
				values.AddRange( argument.Choices );
				break;
		}

		return values.Where( value => Starts( value.ToLowerInvariant(), typed ) ).Take( MaximumSuggestions ).ToList();
	}

	// Names starting with the text first, then names containing it, then Steam IDs starting with it; quoted when needed
	static List<string> PlayerValues( string typed, List<SuperuserPlayerCandidate> players )
	{
		var sorted = players.Where( player => player.DisplayName is not null ).ToList();
		sorted.Sort( ( a, b ) => string.CompareOrdinal( a.DisplayName.ToLowerInvariant(), b.DisplayName.ToLowerInvariant() ) );
		var values = new List<string>();
		foreach ( var player in sorted )
			if ( Starts( player.DisplayName.ToLowerInvariant(), typed ) ) values.Add( Quote( player.DisplayName ) );
		foreach ( var player in sorted )
		{
			var name = player.DisplayName.ToLowerInvariant();
			if ( typed.Length > 0 && !Starts( name, typed ) && name.Contains( typed ) ) values.Add( Quote( player.DisplayName ) );
		}

		if ( SuperuserSteamId.IsDigits( typed ) )
			foreach ( var player in players )
				if ( Starts( player.SteamId, typed ) ) values.Add( player.SteamId );
		return values.Distinct().Take( MaximumSuggestions ).ToList();
	}

	// Common lengths, or the typed number with each unit: "3" offers 3m 3h 3d 3w
	static List<string> DurationValues( string typed )
	{
		var values = new List<string>();
		if ( SuperuserSteamId.IsDigits( typed ) && typed[0] != '0' && typed.Length < 10 )
		{
			foreach ( var unit in "mhdw" ) values.Add( typed + unit );
			return values;
		}

		foreach ( var common in new[] { "5m", "1h", "1d", "1w", "perm" } )
			if ( Starts( common, typed ) ) values.Add( common );
		return values;
	}

	static SuperuserCommandDescriptor Find( List<SuperuserCommandDescriptor> catalog, string name )
		=> catalog.FirstOrDefault( command => command.Answers( name ) );

	// An ordinal prefix test: string.StartsWith( string ) compares by culture, and StringComparison is out of reach
	static bool Starts( string text, string prefix )
		=> text.Length >= prefix.Length && string.CompareOrdinal( text, 0, prefix, 0, prefix.Length ) == 0;

	// Where each token starts, for tokens that start before the caret; quotes keep spaces, as the tokenizer does
	static List<int> TokenStarts( string text, int from, int caret )
	{
		var starts = new List<int>();
		var index = from;
		while ( index < caret && starts.Count <= SuperuserTokenizer.MaximumTokens )
		{
			if ( char.IsWhiteSpace( text[index] ) )
			{
				index++;
				continue;
			}

			starts.Add( index );
			index = TokenEnd( text, index );
		}

		return starts;
	}

	static int TokenEnd( string text, int start )
	{
		var quote = text[start] == '"' || text[start] == '\'' ? text[start] : ' ';
		var index = quote == ' ' ? start : start + 1;
		while ( index < text.Length )
		{
			var character = text[index];
			if ( quote == ' ' && char.IsWhiteSpace( character ) ) return index;
			if ( quote != ' ' && character == '\\' && index + 1 < text.Length )
			{
				index += 2;
				continue;
			}

			index++;
			if ( quote != ' ' && character == quote ) return index;
		}

		return index;
	}

	static string Unquote( string token )
	{
		if ( token.Length == 0 || (token[0] != '"' && token[0] != '\'') ) return token;
		var quote = token[0];
		var text = new StringBuilder();
		for ( var i = 1; i < token.Length; i++ )
		{
			if ( token[i] == quote ) break;
			if ( token[i] == '\\' && i + 1 < token.Length ) i++;
			text.Append( token[i] );
		}

		return text.ToString();
	}

	static string Quote( string name )
	{
		var plain = true;
		foreach ( var character in name )
			if ( char.IsWhiteSpace( character ) || character == '"' || character == '\'' || character == '\\' ) plain = false;
		return plain ? name : "\"" + name.Replace( "\\", "\\\\" ).Replace( "\"", "\\\"" ) + "\"";
	}

	static SuperuserCompletionResult Empty( int caret ) => new SuperuserCompletionResult( caret, caret, new List<string>(), "", "", -1 );
}
