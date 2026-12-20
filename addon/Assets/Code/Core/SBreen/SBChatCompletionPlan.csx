/// <summary>One edit at a UTF-16 caret. Only the host-filtered catalog may supply commands and their arguments.</summary>
public sealed class SBChatCompletionPlan
{
	string _line;
	int _start;
	int _end;
	public string Kind = "";
	public string Typed = "";
	public string Usage = "";
	public string Help = "";
	public SuperuserCommandDescriptor Command;
	public List<string> Values = new List<string>();
	public int After;

	public SBChatCompletionPlan( string line, int caret, List<SuperuserCommandDescriptor> catalog )
	{
		_line = line;
		if ( string.IsNullOrEmpty( line ) || line.Length > SuperuserTokenizer.MaximumTextLength || caret <= 0 || caret > line.Length ) return;
		var from = 0;
		while ( from < caret && char.IsWhiteSpace( line[from] ) ) from++;
		if ( from == caret ) return;
		if ( line[from] == '!' || line[from] == '/' )
		{
			// The command bar already handles aliases, module-qualified names, quoting, choices and remainder hints.
			var result = SuperuserCompletion.Suggest( line.Substring( from ), caret - from, catalog, null );
			_start = from + result.ReplaceStart;
			_end = from + result.ReplaceEnd;
			// At the very start of an existing token the shared matcher has no typed prefix. Use its
			// quote-aware extent too, so picking a replacement never pushes the old token into the next argument.
			if ( _start == caret && _end == caret && caret < line.Length && !char.IsWhiteSpace( line[caret] ) )
				_end = from + SuperuserCompletion.Suggest( line.Substring( from ), caret - from + 1, catalog, null ).ReplaceEnd;
			Values = result.Suggestions;
			if ( result.ArgumentIndex < 0 )
			{
				if ( Values.Count > 0 ) Kind = "command";
				return;
			}
			Usage = line[from] + result.Hint;
			Help = result.ArgumentHint;
			var name = result.Hint.Substring( 0, result.Hint.IndexOf( ' ' ) );
			Command = catalog.First( item => item.Name == name );
			SuperuserArgumentDescriptor argument = Command.Arguments[result.ArgumentIndex];
			Typed = line.Substring( _start, caret - _start ).Trim( '"', '\'' ).ToLowerInvariant();
			Kind = "value";
			if ( argument.Kind == SuperuserArgumentKind.Player )
			{
				Kind = "player";
				Typed = Typed.TrimStart( '@' ).Replace( "\\\"", "\"" ).Replace( "\\\\", "\\" );
			}
			else if ( argument.Kind == SuperuserArgumentKind.Duration ) Durations();
			else if ( argument.Kind == SuperuserArgumentKind.Text && argument.Name == "rank" )
			{
				var choices = argument.Choices;
				if ( choices.Count == 0 ) Kind = "rank";
				else if ( argument.Hints.Count == 0 )
					Values = choices.Where( id => id.StartsWith( Typed ) ).Take( SuperuserCompletion.MaximumSuggestions ).ToList();
			}
			else if ( Command.Name == "help" && result.ArgumentIndex == 0 ) Kind = "command";
			else if ( argument.IsRemainder && Values.Count == 0 ) Inline( caret );
			return;
		}
		Inline( caret );
	}

	void Durations()
	{
		Kind = "duration";
		Values.Clear();
		if ( SuperuserSteamId.IsDigits( Typed ) )
		{
			foreach ( var unit in "smhdw" )
			{
				var value = Typed + unit;
				if ( SuperuserDuration.Parse( value ) is not null ) Values.Add( value );
			}
			return;
		}
		if ( Typed != "" && SuperuserDuration.Parse( Typed ) is not null ) { Values.Add( Typed ); return; }
		foreach ( var value in new[] { "30s", "1m", "5m", "15m", "1h", "1d", "7d", "30d", "permanent" } )
			if ( value.StartsWith( Typed ) ) Values.Add( value );
	}

	static bool Code( char c ) => char.IsLetterOrDigit( c ) || c == '_' || c == '-' || c == '+';
	static bool Boundary( string line, int at ) => at == 0 || char.IsWhiteSpace( line[at - 1] ) || "([{\"'".Contains( line[at - 1] );

	void Inline( int caret )
	{
		var at = caret - 1;
		if ( _line[at] == ':' && !Boundary( _line, at ) ) at--;
		while ( at >= 0 && Code( _line[at] ) ) at--;
		if ( at >= 0 && _line[at] == ':' && Boundary( _line, at ) )
		{
			Kind = "emote";
			_start = at;
			_end = caret;
			if ( caret == at + 1 || _line[caret - 1] != ':' )
			{
				while ( _end < _line.Length && Code( _line[_end] ) ) _end++;
				if ( _end < _line.Length && _line[_end] == ':' ) _end++;
			}
			Typed = _line.Substring( at + 1, caret - at - 1 ).TrimEnd( ':' ).ToLowerInvariant();
			return;
		}
		// Keep matching across spaces inside a display name, but not after a completed mention's separator.
		if ( char.IsWhiteSpace( _line[caret - 1] ) ) return;
		at = _line.LastIndexOf( '@', caret - 1 );
		if ( at < 0 || !Boundary( _line, at ) ) return;
		Kind = "mention";
		_start = at;
		_end = caret;
		while ( _end < _line.Length && Code( _line[_end] ) ) _end++;
		Typed = _line.Substring( at + 1, caret - at - 1 ).ToLowerInvariant();
	}

	public void Emotes( Dictionary<string, string> emotes )
	{
		// An exact code always wins, even when a longer prefix match comes first in the tray.
		if ( emotes.ContainsKey( Typed ) ) Values.Add( Typed );
		foreach ( var code in emotes.Keys )
		{
			if ( Values.Count == SuperuserCompletion.MaximumSuggestions ) break;
			if ( code != Typed && code.StartsWith( Typed ) ) Values.Add( code );
		}
	}

	public void Players( SBChatCompletionPlayers players )
	{
		if ( Kind == "mention" ) _end = Math.Max( _end, _start + players.MentionLength( _line, _start ) );
		players.Matches( Typed, Values );
	}

	/// <summary>Keep the rest of the draft, including its spacing and punctuation. After is the new caret.</summary>
	public string Replace( string value )
	{
		var tail = _line.Substring( _end );
		After = _start + value.Length;
		if ( tail == "" ) { tail = " "; After++; }
		else if ( char.IsWhiteSpace( tail[0] ) ) After++;
		else if ( Kind != "mention" && Kind != "emote" ) { tail = " " + tail; After++; }
		return _line.Substring( 0, _start ) + value + tail;
	}
}
