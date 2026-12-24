/// <summary>Command-line parsing, quoting, flags, key=value pairs and argument matching.</summary>
public static class SBChatToolsCmd
{
	sealed class SBCmdToken
	{
		public string Text;
		public int RawStart;
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		var text = args[0].Text;
		switch ( name )
		{
			case "cmdtext.valid":
				return SBDataValue.Bool( TryTokenize( text, out _, out _ ) );
			case "cmdtext.split":
				if ( !SBDatasets.ValidText( text ) ) throw new Exception( "Command text contains invalid Unicode." );
				var splitTokens = RequireTokens( text );
				if ( splitTokens.Count > SBVm.MaximumItems ) throw new Exception( "Command has more than 32 tokens." );
				var packed = new List<string>( splitTokens.Count );
				foreach ( var t in splitTokens ) packed.Add( t.Text );
				return SBDataValue.Text( SBDatasets.Pack( packed ) );
			case "cmdtext.count":
				return SBDataValue.Int( RequireTokens( text ).Count );
			case "cmdtext.arg":
				var argTokens = RequireTokens( text );
				var argIndex = SBChatTools.Integer( args[1] );
				return SBDataValue.Text( argIndex >= 0 && argIndex < argTokens.Count ? argTokens[(int)argIndex].Text : "" );
			case "cmdtext.rest":
				var restTokens = RequireTokens( text );
				var restIndex = SBChatTools.Integer( args[1] );
				return SBDataValue.Text( restIndex >= 0 && restIndex < restTokens.Count ? text.Substring( restTokens[(int)restIndex].RawStart ) : "" );
			case "cmdtext.name":
				return SBDataValue.Text( Verb( text, true ) );
			case "cmdtext.args_line":
				return SBDataValue.Text( Verb( text, false ) );
			case "cmdtext.quote":
				return SBDataValue.Text( QuoteToken( text ) );
			case "cmdtext.unquote":
				return SBDataValue.Text( UnquoteToken( text ) );
			case "cmdtext.join":
				var fields = SBDatasets.Fields( text );
				var start = args.Count > 1 ? SBChatTools.Integer( args[1] ) : 0L;
				if ( start < 0 ) throw new Exception( "Start index cannot be negative." );
				return SBDataValue.Text( JoinTokens( fields, start >= fields.Count ? fields.Count : (int)start ) );
			case "cmdtext.has_flag":
				var hasFlag = RequireFlagName( args[1].Text );
				var ignoreCase = args.Count > 2 && SBChatTools.Flag( args[2] );
				return SBDataValue.Bool( HasFlag( RequireTokens( text ), hasFlag, ignoreCase ) );
			case "cmdtext.flag_value":
				var valFlag = RequireFlagName( args[1].Text );
				var fallback = args.Count > 2 ? args[2].Text : "";
				return SBDataValue.Text( FlagValue( RequireTokens( text ), valFlag, fallback ) );
			case "cmdtext.strip_flags":
				return SBDataValue.Text( StripFlags( RequireTokens( text ) ) );
			case "cmdtext.match_choice":
				return SBDataValue.Text( MatchChoice( text, SBDatasets.Fields( args[1].Text ) ) );
			case "cmdtext.match_score":
				return SBDataValue.Int( MatchScore( text, args[1].Text ) );
			case "cmdtext.suggest":
				return SBDataValue.Text( Suggest( text, SBDatasets.Fields( args[1].Text ) ) );
			case "cmdtext.parse_kv":
				return SBDataValue.Text( ParseKv( text ) );
		}
		throw new Exception( "Unknown command-text tool." );
	}

	static bool HasBadControl( string text )
	{
		foreach ( var c in text )
			if ( char.IsControl( c ) && c != '\t' ) return true;
		return false;
	}

	static List<SBCmdToken> RequireTokens( string line )
	{
		if ( !TryTokenize( line, out var tokens, out var error ) ) throw new Exception( error );
		return tokens;
	}

	static bool TryTokenize( string text, out List<SBCmdToken> tokens, out string error )
	{
		tokens = new List<SBCmdToken>();
		error = null;
		if ( text.Length > SuperuserTokenizer.MaximumTextLength || HasBadControl( text ) )
		{
			error = "Command text is oversized or contains control characters.";
			return false;
		}
		var index = 0;
		while ( index < text.Length )
		{
			if ( char.IsWhiteSpace( text[index] ) ) { index++; continue; }
			if ( tokens.Count >= SuperuserTokenizer.MaximumTokens )
			{
				error = "Too many command tokens.";
				return false;
			}
			var rawStart = index;
			var quoted = text[index] == '\'' || text[index] == '"';
			var quote = quoted ? text[index] : ' ';
			if ( quoted ) index++;
			var token = new StringBuilder();
			var closed = !quoted;
			while ( index < text.Length )
			{
				var c = text[index++];
				if ( quoted && c == quote )
				{
					closed = true;
					if ( index < text.Length && !char.IsWhiteSpace( text[index] ) )
					{
						error = "A closing quote must be followed by whitespace or the end of input.";
						return false;
					}
					break;
				}
				if ( !quoted && char.IsWhiteSpace( c ) ) break;
				if ( !quoted && (c == '\'' || c == '"') )
				{
					error = "Quotes must surround a complete token.";
					return false;
				}
				if ( quoted && c == '\\' )
				{
					if ( index >= text.Length || (text[index] != '\\' && text[index] != quote) )
					{
						error = "Inside quotes, escape only the matching quote or a backslash.";
						return false;
					}
					c = text[index++];
				}
				token.Append( c == '\t' ? ' ' : c );
				if ( token.Length > SuperuserTokenizer.MaximumTokenLength )
				{
					error = "A command token exceeds 512 characters.";
					return false;
				}
			}
			if ( !closed )
			{
				error = "Unterminated quoted token.";
				return false;
			}
			tokens.Add( new SBCmdToken { Text = token.ToString(), RawStart = rawStart } );
		}
		return true;
	}

	static string Verb( string line, bool wantName )
	{
		if ( HasBadControl( line ) ) throw new Exception( "Command text contains control characters." );
		var at = 0;
		while ( at < line.Length && char.IsWhiteSpace( line[at] ) ) at++;
		if ( at == line.Length ) return "";
		if ( line[at] == '/' || line[at] == '!' )
		{
			if ( at + 1 >= line.Length || char.IsWhiteSpace( line[at + 1] ) ) return "";
			at++;
		}
		var start = at;
		while ( at < line.Length && !char.IsWhiteSpace( line[at] ) )
		{
			if ( line[at] == '\'' || line[at] == '"' ) throw new Exception( "Command verb cannot contain quotes." );
			at++;
		}
		if ( wantName ) return line.Substring( start, at - start ).ToLowerInvariant();
		while ( at < line.Length && char.IsWhiteSpace( line[at] ) ) at++;
		return at >= line.Length ? "" : line.Substring( at );
	}

	static bool NeedsQuotes( string token )
	{
		if ( token == "" ) return true;
		foreach ( var c in token )
			if ( char.IsWhiteSpace( c ) || c == '"' || c == '\'' || c == '\\' ) return true;
		return false;
	}

	static string QuoteToken( string value )
	{
		if ( HasBadControl( value ) ) throw new Exception( "Token cannot contain control characters." );
		if ( !NeedsQuotes( value ) ) return value;
		var extra = 2;
		foreach ( var c in value )
			if ( c == '"' || c == '\\' ) extra++;
		SBChatTools.CheckLength( value.Length + extra );
		var output = new StringBuilder( value.Length + extra );
		output.Append( '"' );
		foreach ( var c in value )
		{
			if ( c == '"' || c == '\\' ) output.Append( '\\' );
			output.Append( c == '\t' ? ' ' : c );
		}
		output.Append( '"' );
		return output.ToString();
	}

	static string UnquoteToken( string raw )
	{
		if ( HasBadControl( raw ) ) throw new Exception( "Token cannot contain control characters." );
		var text = raw.Trim();
		if ( text == "" ) return "";
		var first = text[0];
		if ( first != '"' && first != '\'' )
		{
			if ( text.Contains( '"' ) || text.Contains( '\'' ) ) throw new Exception( "Quotes must surround a complete token." );
			return text.Replace( '\t', ' ' );
		}
		if ( text.Length < 2 || text[text.Length - 1] != first ) throw new Exception( "Unterminated quoted token." );
		var output = new StringBuilder( text.Length - 2 );
		for ( var i = 1; i < text.Length - 1; i++ )
		{
			var c = text[i];
			if ( c == first ) throw new Exception( "Unescaped quote inside token." );
			if ( c == '\\' )
			{
				if ( i + 1 >= text.Length - 1 || (text[i + 1] != '\\' && text[i + 1] != first) )
					throw new Exception( "Inside quotes, escape only the matching quote or a backslash." );
				c = text[++i];
			}
			output.Append( c == '\t' ? ' ' : c );
		}
		return output.ToString();
	}

	static string JoinTokens( List<string> tokens, int start )
	{
		var output = new StringBuilder();
		for ( var i = start; i < tokens.Count; i++ )
		{
			var quoted = QuoteToken( tokens[i] );
			var needed = (output.Length > 0 ? 1 : 0) + quoted.Length;
			SBChatTools.CheckLength( output.Length + needed );
			if ( output.Length > 0 ) output.Append( ' ' );
			output.Append( quoted );
		}
		return output.ToString();
	}

	static string RequireFlagName( string flag )
	{
		if ( flag.Length == 0 || flag.Length > 64 || !SBDatasets.ValidText( flag ) )
			throw new Exception( "Flag name must be 1 to 64 valid characters." );
		foreach ( var c in flag )
			if ( char.IsWhiteSpace( c ) || char.IsControl( c ) ) throw new Exception( "Flag name cannot contain whitespace or controls." );
		return flag;
	}

	static bool HasFlag( List<SBCmdToken> tokens, string flag, bool ignoreCase )
	{
		var cmp = ignoreCase ? System.StringComparison.OrdinalIgnoreCase : System.StringComparison.Ordinal;
		foreach ( var token in tokens )
		{
			if ( token.Text == "--" ) break;
			if ( string.Equals( token.Text, flag, cmp ) ) return true;
			if ( token.Text.Length > flag.Length && token.Text[flag.Length] == '=' && token.Text.StartsWith( flag, cmp ) ) return true;
		}
		return false;
	}

	static string FlagValue( List<SBCmdToken> tokens, string flag, string fallback )
	{
		for ( var i = 0; i < tokens.Count; i++ )
		{
			var text = tokens[i].Text;
			if ( text == "--" ) break;
			if ( text.Length > flag.Length && text[flag.Length] == '=' && text.StartsWith( flag, System.StringComparison.Ordinal ) )
				return text.Substring( flag.Length + 1 );
			if ( text == flag )
			{
				if ( i + 1 < tokens.Count && tokens[i + 1].Text != "--" && !tokens[i + 1].Text.StartsWith( "-" ) )
					return tokens[i + 1].Text;
				return fallback;
			}
		}
		return fallback;
	}

	static string StripFlags( List<SBCmdToken> tokens )
	{
		var kept = new List<string>();
		var after = false;
		foreach ( var token in tokens )
		{
			if ( !after )
			{
				if ( token.Text == "--" ) { after = true; continue; }
				if ( token.Text.Length >= 2 && token.Text[0] == '-' ) continue;
			}
			kept.Add( token.Text );
		}
		return JoinTokens( kept, 0 );
	}

	static string MatchChoice( string input, List<string> choices )
	{
		if ( input == "" || choices.Count == 0 ) return "";
		string prefix = null;
		var prefixCount = 0;
		foreach ( var choice in choices )
		{
			if ( string.Equals( input, choice, System.StringComparison.OrdinalIgnoreCase ) ) return choice;
			if ( choice.StartsWith( input, System.StringComparison.OrdinalIgnoreCase ) )
			{
				prefix = choice;
				prefixCount++;
			}
		}
		return prefixCount == 1 ? prefix : "";
	}

	static int MatchScore( string query, string candidate )
	{
		if ( query == "" || candidate == "" ) return 0;
		if ( query == candidate ) return 100;
		if ( string.Equals( query, candidate, System.StringComparison.OrdinalIgnoreCase ) ) return 90;
		if ( candidate.StartsWith( query, System.StringComparison.OrdinalIgnoreCase ) ) return 75;
		for ( var i = 1; i <= candidate.Length - query.Length; i++ )
		{
			var prev = candidate[i - 1];
			if ( prev != '.' && prev != '_' && prev != '-' && prev != ' ' ) continue;
			if ( string.Compare( candidate, i, query, 0, query.Length, System.StringComparison.OrdinalIgnoreCase ) == 0 ) return 50;
		}
		if ( candidate.IndexOf( query, System.StringComparison.OrdinalIgnoreCase ) >= 0 ) return 25;
		return 0;
	}

	static string Suggest( string query, List<string> candidates )
	{
		if ( query == "" || candidates.Count == 0 ) return "";
		var best = "";
		var bestScore = 0;
		foreach ( var candidate in candidates )
		{
			var score = MatchScore( query, candidate );
			if ( score > bestScore || (score == bestScore && score > 0 && candidate.Length < best.Length) )
			{
				bestScore = score;
				best = candidate;
			}
		}
		return best;
	}

	static bool ValidKvKeyChar( char c ) => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '_' || c == '.' || c == '-';

	static bool ValidKvKey( string key )
	{
		if ( key.Length == 0 || key.Length > 32 ) return false;
		foreach ( var c in key )
			if ( !ValidKvKeyChar( c ) ) return false;
		return true;
	}

	static void PutKv( List<string> keys, List<string> values, string key, string value )
	{
		if ( !SBDatasets.ValidText( value ) ) throw new Exception( "Pair value contains invalid Unicode." );
		for ( var i = 0; i < keys.Count; i++ )
		{
			if ( keys[i] == key ) { values[i] = value; return; }
		}
		SBDatasets.CheckCount( keys.Count + 1 );
		keys.Add( key );
		values.Add( value );
	}

	static string ParseKv( string line )
	{
		if ( HasBadControl( line ) ) throw new Exception( "Command text contains control characters." );
		var keys = new List<string>();
		var values = new List<string>();
		var i = 0;
		while ( i < line.Length )
		{
			while ( i < line.Length && char.IsWhiteSpace( line[i] ) ) i++;
			if ( i == line.Length ) break;
			if ( line[i] == '\'' || line[i] == '"' )
			{
				var quote = line[i++];
				var buf = new StringBuilder();
				var closed = false;
				while ( i < line.Length )
				{
					var c = line[i++];
					if ( c == quote )
					{
						closed = true;
						if ( i < line.Length && !char.IsWhiteSpace( line[i] ) ) throw new Exception( "A closing quote must be followed by whitespace or the end of input." );
						break;
					}
					if ( c == '\\' )
					{
						if ( i >= line.Length || (line[i] != '\\' && line[i] != quote) ) throw new Exception( "Inside quotes, escape only the matching quote or a backslash." );
						c = line[i++];
					}
					buf.Append( c == '\t' ? ' ' : c );
				}
				if ( !closed ) throw new Exception( "Unterminated quoted token." );
				var token = buf.ToString();
				var eq = token.IndexOf( '=' );
				if ( eq > 0 )
				{
					var key = token.Substring( 0, eq );
					if ( ValidKvKey( key ) ) PutKv( keys, values, key, token.Substring( eq + 1 ) );
				}
				continue;
			}
			var start = i;
			var eqAt = -1;
			while ( i < line.Length && !char.IsWhiteSpace( line[i] ) )
			{
				if ( line[i] == '=' && eqAt < 0 )
				{
					eqAt = i;
					if ( i + 1 < line.Length && (line[i + 1] == '"' || line[i + 1] == '\'') ) break;
				}
				else if ( line[i] == '\'' || line[i] == '"' ) throw new Exception( "Unexpected quote in token." );
				i++;
			}
			if ( eqAt > start && eqAt + 1 < line.Length && (line[eqAt + 1] == '"' || line[eqAt + 1] == '\'') )
			{
				var key = line.Substring( start, eqAt - start );
				var quote = line[eqAt + 1];
				i = eqAt + 2;
				var val = new StringBuilder();
				var closed = false;
				while ( i < line.Length )
				{
					var c = line[i++];
					if ( c == quote )
					{
						closed = true;
						if ( i < line.Length && !char.IsWhiteSpace( line[i] ) ) throw new Exception( "A closing quote must be followed by whitespace or the end of input." );
						break;
					}
					if ( c == '\\' )
					{
						if ( i >= line.Length || (line[i] != '\\' && line[i] != quote) ) throw new Exception( "Inside quotes, escape only the matching quote or a backslash." );
						c = line[i++];
					}
					val.Append( c == '\t' ? ' ' : c );
				}
				if ( !closed ) throw new Exception( "Unterminated quoted value." );
				if ( ValidKvKey( key ) ) PutKv( keys, values, key, val.ToString() );
				continue;
			}
			if ( eqAt > start )
			{
				var key = line.Substring( start, eqAt - start );
				if ( ValidKvKey( key ) ) PutKv( keys, values, key, line.Substring( eqAt + 1, i - eqAt - 1 ) );
			}
		}
		return SBDatasetJsonWriter.Strings( keys, values );
	}
}
