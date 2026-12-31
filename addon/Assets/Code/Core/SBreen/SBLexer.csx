/// <summary>Linear scan. Only ASCII identifiers are syntax; quoted punctuation is never a token of that kind.</summary>
public sealed class SBLexer
{
	string _source;
	int _index;
	int _line = 1;
	int _lineStart;
	bool _hole;
	public bool Extended;

	public SBLexer( string source )
	{
		_source = source;
	}

	static bool Digit( char c ) => c >= '0' && c <= '9';
	static bool Letter( char c ) => c >= 'a' && c <= 'z' || c >= 'A' && c <= 'Z' || c == '_';

	public static bool HasIdentity( string value )
	{
		if ( value.Length < 5 ) return false;
		if ( value.Contains( ":" ) )
		{
			var lower = value.ToLowerInvariant();
			if ( lower.Contains( "steam_" ) || lower.Contains( "[u:1:" ) ) return true;
		}
		if ( value.Length < 17 ) return false;
		var run = 0;
		foreach ( var c in value )
		{
			if ( Digit( c ) ) run++;
			else run = 0;
			if ( run >= 17 ) return true;
		}
		return false;
	}

	public static string Quote( string value )
	{
		return "\"" + value.Replace( "\\", "\\\\" ).Replace( "\"", "\\\"" ).Replace( "\n", "\\n" ).Replace( "\r", "\\r" ).Replace( "\t", "\\t" ) + "\"";
	}

	// A joined project may contain incomplete drafts. Check only the lexical boundary,
	// leaving diagnostics for every other token to the normal parser.
	public static int OpenComment( string source )
	{
		if ( !source.Contains( "/*" ) ) return -1;
		for ( int i = 0; i + 1 < source.Length; i++ )
		{
			if ( source[i] == '"' )
			{
				while ( ++i < source.Length && source[i] != '"' && source[i] != '\n' ) if ( source[i] == '\\' ) i++;
			}
			else if ( source[i] == '/' && source[i + 1] == '/' )
			{
				i = source.IndexOf( '\n', i + 2 );
				if ( i < 0 ) return -1;
			}
			else if ( source[i] == '/' && source[i + 1] == '*' )
			{
				var end = source.IndexOf( "*/", i + 2, System.StringComparison.Ordinal );
				if ( end < 0 ) return i;
				i = end + 1;
			}
		}
		return -1;
	}

	public List<SBToken> Scan()
	{
		var tokens = new List<SBToken>();
		ScanUntil( tokens, _source.Length );
		tokens.Add( new SBToken( "eof", "", _line, _index - _lineStart + 1 ) );
		return tokens;
	}

	// Combine has already rejected open block comments across file boundaries. Scan the joined
	// source, including each separator, so even unfinished strings and token-limit errors report
	// the same site as a cold compile. Only complete, error-free scans enter the draft cache.
	public List<SBToken> ScanProject( Dictionary<string, string> files, List<string> paths, Dictionary<string, SBStudioTokens> cache )
	{
		var tokens = new List<SBToken>();
		var extended = false;
		foreach ( var path in paths )
		{
			var text = files[path];
			var start = _index;
			var line = _line;
			var final = path == paths[paths.Count - 1];
			var end = start + text.Length + (final ? 0 : 1);
			var saved = cache.ContainsKey( path ) ? cache[path] : null;
			if ( saved is not null && saved.Text == text && saved.Final == final && tokens.Count + saved.Tokens.Count <= 36864 )
			{
				saved.Append( tokens, start, line );
				_index = end;
				_line += saved.Breaks;
				_lineStart = start + saved.LastStart;
				extended = extended || saved.Extended;
				continue;
			}
			var first = tokens.Count;
			Extended = false;
			ScanUntil( tokens, end );
			cache[path] = new SBStudioTokens
			{
				Text = text, Start = start, Line = line, Breaks = _line - line, LastStart = _lineStart - start,
				Final = final, Extended = Extended, Tokens = tokens.GetRange( first, tokens.Count - first )
			};
			extended = extended || Extended;
		}
		Extended = extended;
		tokens.Add( new SBToken( "eof", "", _line, _index - _lineStart + 1 ) );
		return tokens;
	}

	void ScanUntil( List<SBToken> tokens, int limit )
	{
		while ( _index < limit )
		{
			var start = _index;
			var line = _line;
			var column = start - _lineStart + 1;
			var c = _source[_index++];
			if ( c == '\n' )
			{
				_line++;
				_lineStart = _index;
				continue;
			}
			if ( c == ' ' || c == '\t' || c == '\r' ) continue;
			var next = _index < _source.Length ? _source[_index] : '\0';
			if ( c == '/' && next == '/' )
			{
				while ( _index < _source.Length && _source[_index] != '\n' ) _index++;
				continue;
			}
			if ( c == '/' && next == '*' )
			{
				_index++;
				while ( _index + 1 < _source.Length && !(_source[_index] == '*' && _source[_index + 1] == '/') )
				{
					if ( _source[_index++] != '\n' ) continue;
					_line++;
					_lineStart = _index;
				}
				if ( _index + 1 >= _source.Length ) throw new Exception( line + ":" + column + ": Unclosed block comment." );
				_index += 2;
				continue;
			}
			if ( tokens.Count >= 36864 ) throw new Exception( line + ":" + column + ": Too many tokens." );
			if ( c == '$' && next == '"' )
			{
				if ( _hole ) throw new Exception( line + ":" + column + ": Nested interpolation is not supported." );
				_index++;
				var value = Quoted( line + ":" + column + ": " );
				Interpolate( tokens, value, line, column );
				continue;
			}
			var kind = "symbol";
			var text = "";
			if ( c == '"' )
			{
				kind = "string";
				text = Quoted( line + ":" + column + ": " );
			}
			else if ( Letter( c ) )
			{
				kind = "word";
				while ( _index < _source.Length && (Letter( _source[_index] ) || Digit( _source[_index] )) ) _index++;
				if ( _index - start > 64 ) throw new Exception( line + ":" + column + ": Identifier exceeds 64 characters." );
			}
			else if ( Digit( c ) )
			{
				kind = "number";
				while ( _index < _source.Length && Digit( _source[_index] ) ) _index++;
				if ( _index + 1 < _source.Length && _source[_index] == '.' && Digit( _source[_index + 1] ) )
				{
					_index++;
					while ( _index < _source.Length && Digit( _source[_index] ) ) _index++;
				}
			}
			else if ( (c == '=' || c == '!' || c == '>' || c == '<' || c == '+') && next == '=' ) _index++;
			else if ( (c == '&' || c == '|' || c == '.') && next == c ) _index++;
			else if ( "{}()[]:;,?@.=<>!+-*/%".IndexOf( c ) < 0 ) throw new Exception( line + ":" + column + ": Unexpected character." );
			if ( kind != "string" ) text = _source.Substring( start, _index - start );
			if ( HasIdentity( text ) ) throw new Exception( line + ":" + column + ": Hardcoded Steam IDs are not permitted." );
			if ( kind == "number" && (!SuperuserArgumentParser.IsNumber( text ) || SuperuserArgumentParser.ReadNumber( text ) > SuperuserArgumentParser.MaximumMagnitude) )
				throw new Exception( line + ":" + column + ": Number outside the supported range." );
			tokens.Add( new SBToken( kind, text, line, column ) { Offset = start, DocumentOffset = !_hole } );
		}
	}

	// Preserve the original lowering for simple names. A computed hole is delimited by
	// tokens the source cannot spell, so it can never close the surrounding call or block.
	int Hole( List<SBToken> tokens, string value, int begin, int line, int column )
	{
		var end = begin;
		var quoted = false;
		while ( end < value.Length )
		{
			var c = value[end];
			if ( !quoted && c == '}' ) break;
			if ( c == '"' ) quoted = !quoted;
			if ( quoted && c == '\\' ) end++;
			end++;
		}
		var position = column + 2 + begin;
		if ( end >= value.Length ) throw new Exception( line + ":" + position + ": Expected '}' after interpolation expression. Write \\\" for quotes inside { ... }." );
		var lexer = new SBLexer( value.Substring( begin, end - begin ) );
		lexer._line = line;
		lexer._lineStart = 1 - position;
		lexer._hole = true;
		var inner = lexer.Scan();
		var count = inner.Count - 1;
		if ( count == 0 ) throw new Exception( line + ":" + position + ": An interpolation needs a value." );
		var simple = count <= 5 && count % 2 == 1;
		var width = 0;
		for ( int i = 0; i < count && simple; i++ )
		{
			simple = i % 2 == 0 ? inner[i].Kind == "word" : inner[i].Text == "." && inner[i].Kind == "symbol";
			width += inner[i].Text.Length;
		}
		simple = simple && width == end - begin;
		if ( !simple )
		{
			Extended = true;
			tokens.Add( new SBToken( "symbol", "$(", line, position ) );
		}
		for ( int i = 0; i < count; i++ ) tokens.Add( inner[i] );
		if ( !simple ) tokens.Add( new SBToken( "symbol", "$)", line, column + 2 + end ) );
		return end;
	}

	void Interpolate( List<SBToken> tokens, string value, int line, int column )
	{
		tokens.Add( new SBToken( "symbol", "(", line, column ) );
		var text = new StringBuilder();
		var start = 0;
		for ( var i = 0; i <= value.Length; i++ )
		{
			if ( i < value.Length )
			{
				var c = value[i];
				if ( c != '{' && c != '}' )
				{
					text.Append( c );
					continue;
				}
				if ( i + 1 < value.Length && value[i + 1] == c )
				{
					text.Append( c );
					i++;
					continue;
				}
				if ( c == '}' ) throw new Exception( line + ":" + (column + 2 + i) + ": Unmatched '}' in interpolated text." );
			}
			var literal = text.ToString();
			if ( HasIdentity( literal ) ) throw new Exception( line + ":" + column + ": Hardcoded Steam IDs are not permitted." );
			tokens.Add( new SBToken( "string", literal, line, column + start ) );
			if ( i == value.Length ) break;
			text = new StringBuilder();
			tokens.Add( new SBToken( "symbol", "+", line, column + 2 + i ) );
			i = Hole( tokens, value, i + 1, line, column );
			tokens.Add( new SBToken( "symbol", "+", line, column + 2 + i ) );
			start = i + 1;
		}
		tokens.Add( new SBToken( "symbol", ")", line, column + 2 + value.Length ) );
		if ( tokens.Count > 36864 ) throw new Exception( line + ":" + column + ": Too many tokens." );
	}

	string Quoted( string at )
	{
		var start = _index;
		StringBuilder decoded = null;
		while ( _index < _source.Length )
		{
			var c = _source[_index++];
			if ( c == '"' )
			{
				var value = decoded is null ? _source.Substring( start, _index - start - 1 ) : decoded.ToString();
				if ( value.Length > 2048 ) throw new Exception( at + "A string literal may contain at most 2048 characters." );
				return value;
			}
			if ( char.IsControl( c ) ) throw new Exception( at + "Escape newlines and tabs in strings." );
			if ( c == '\\' )
			{
				if ( _index == _source.Length ) break;
				if ( decoded is null )
				{
					decoded = new StringBuilder();
					decoded.Append( _source.Substring( start, _index - start - 1 ) );
				}
				c = _source[_index++];
				if ( c == 'n' ) c = '\n';
				else if ( c == 'r' ) c = '\r';
				else if ( c == 't' ) c = '\t';
				else if ( c != '"' && c != '\\' ) throw new Exception( at + "Unknown string escape." );
			}
			if ( decoded is not null ) decoded.Append( c );
		}
		throw new Exception( at + "Unclosed string literal." );
	}
}
