/// <summary>Linear scan. Only ASCII identifiers are syntax; quoted punctuation is never a token of that kind.</summary>
public sealed class SBLexer
{
	string _source;
	int _index;
	int _line = 1;
	int _lineStart;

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

	public List<SBToken> Scan()
	{
		var tokens = new List<SBToken>();
		while ( _index < _source.Length )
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
			else if ( (c == '=' || c == '!' || c == '>' || c == '<') && next == '=' ) _index++;
			else if ( (c == '&' || c == '|') && next == c ) _index++;
			else if ( "{}()[]:;,?@.=<>!+-*/%".IndexOf( c ) < 0 ) throw new Exception( line + ":" + column + ": Unexpected character." );
			if ( kind != "string" ) text = _source.Substring( start, _index - start );
			if ( HasIdentity( text ) ) throw new Exception( line + ":" + column + ": Hardcoded Steam IDs are not permitted." );
			if ( kind == "number" && (!SuperuserArgumentParser.IsNumber( text ) || SuperuserArgumentParser.ReadNumber( text ) > SuperuserArgumentParser.MaximumMagnitude) )
				throw new Exception( line + ":" + column + ": Number outside the supported range." );
			tokens.Add( new SBToken( kind, text, line, column ) { Offset = start } );
		}
		tokens.Add( new SBToken( "eof", "", _line, _index - _lineStart + 1 ) );
		return tokens;
	}

	// Lower interpolation to concatenation before parsing. Only a lexical name or a dotted member
	// path can appear in braces. There is no second parse of an expression or script string.
	static void Interpolate( List<SBToken> tokens, string value, int line, int column )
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
			i++;
			var segments = 0;
			while ( true )
			{
				var position = column + 2 + i;
				if ( i == value.Length || !Letter( value[i] ) || ++segments > 3 )
					throw new Exception( line + ":" + position + ": Use a variable or member path in interpolation." );
				var begin = i++;
				while ( i < value.Length && (Letter( value[i] ) || Digit( value[i] )) ) i++;
				var word = value.Substring( begin, i - begin );
				if ( word.Length > 64 || HasIdentity( word ) ) throw new Exception( line + ":" + position + ": Invalid interpolation identifier." );
				tokens.Add( new SBToken( "word", word, line, position ) );
				if ( i == value.Length || value[i] != '.' ) break;
				tokens.Add( new SBToken( "symbol", ".", line, column + 2 + i ) );
				i++;
			}
			if ( i == value.Length || value[i] != '}' ) throw new Exception( line + ":" + (column + 2 + i) + ": Expected '}' after member path." );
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
