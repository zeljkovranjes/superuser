/// <summary>A tolerant, non-executing index of one draft file. Never used by the compiler or VM.</summary>
public sealed class SBStudioSource
{
	public string Text;
	public string Module = "";
	public List<string> Tokens = new List<string>();
	public List<int> Starts = new List<int>();
	public Dictionary<string, Dictionary<string, string>> Names = new Dictionary<string, Dictionary<string, string>>();
	public List<int> Headers = new List<int>();
	public List<int> Views = new List<int>();
	public List<int> Comments = new List<int>();
	public Dictionary<string, string> Assets = new Dictionary<string, string>();
	public Dictionary<string, string> FirstTypes = new Dictionary<string, string>();
	public Dictionary<string, int> Arities = new Dictionary<string, int>();
	public bool Closed;

	public string At( int i ) => i < 0 || i >= Tokens.Count ? "" : Tokens[i];
	public string Literal( int i )
	{
		var token = At( i );
		if ( token.Length < 2 || token[0] != '"' || token[token.Length - 1] != '"' ) return "";
		return token.Substring( 1, token.Length - 2 );
	}

	public static int Measure( string old, string text, int bytes )
	{
		var common = Math.Min( old.Length, text.Length );
		var start = SuperuserCodeHistory.CommonPrefix( old, text, common );
		var suffix = SuperuserCodeHistory.CommonSuffix( old, text, common - start );
		// Measure complete scalar values even when a replacement shares one surrogate.
		if ( start > 0 && char.IsHighSurrogate( old[start - 1] ) ) start--;
		if ( suffix > 0 && char.IsLowSurrogate( old[old.Length - suffix] ) ) suffix--;
		return bytes - SBCompiler.Bytes( old.Substring( start, old.Length - start - suffix ) )
			+ SBCompiler.Bytes( text.Substring( start, text.Length - start - suffix ) );
	}

	// Only block comments and escaped newlines can carry a token across a line boundary.
	// Scan those candidate lines with the same lexer, so delimiters in quoted text don't count.
	static int Resume( string text, int from )
	{
		var start = 0;
		while ( start < from )
		{
			var block = text.IndexOf( "/*", start, from - start, System.StringComparison.Ordinal );
			var escape = text.IndexOf( "\\\n", start, from - start, System.StringComparison.Ordinal );
			var at = block < 0 ? escape : escape < 0 ? block : Math.Min( block, escape );
			if ( at < 0 ) break;
			var i = Math.Max( start, SuperuserCodeText.LineStart( text, at ) );
			while ( i <= at )
			{
				var end = TokenEnd( text, i, text.Length );
				if ( end > from ) return i;
				i = end;
			}
			start = i;
		}
		return from;
	}

	public static int[] HighlightWindow( string text, int from, int length )
	{
		var paint = new int[length];
		var end = from + length;
		for ( int i = Resume( text, from ); i < end; )
		{
			var next = Math.Min( end, TokenEnd( text, i, end ) );
			var c = text[i];
			var kind = 0;
			if ( c == '"' ) kind = 4;
			else if ( c == '/' && next > i + 1 ) kind = 5;
			else if ( c >= '0' && c <= '9' ) kind = 3;
			else if ( SuperuserCodeText.IsWordCharacter( c ) )
			{
				var word = text.Substring( i, next - i );
				if ( word == "module" || word == "command" || word == "settings" || word == "on" || word == "let" || word == "true" || word == "false" || word == "fn" || word == "data" || word == "table" ) kind = 1;
				else if ( word == "while" || word == "return" || word == "if" || word == "else" || word == "for" || word == "in" || word == "break" || word == "continue" ) kind = 2;
				else if ( next < text.Length && text[next] == '(' ) kind = 6;
				else if ( next < text.Length && text[next] == '.' ) kind = 7;
				else kind = 8;
			}
			if ( kind != 0 ) for ( int p = Math.Max( from, i ); p < next; p++ ) paint[p - from] = kind;
			i = next;
		}
		return paint;
	}

	public static int TokenEnd( string text, int i, int end )
	{
		var c = text[i];
		if ( c == '/' && i + 1 < end && text[i + 1] == '/' ) return SuperuserCodeText.LineEnd( text, i );
		if ( c == '/' && i + 1 < end && text[i + 1] == '*' )
		{
			var close = text.IndexOf( "*/", i + 2, System.StringComparison.Ordinal );
			return close < 0 ? end + 1 : close + 2;
		}
		if ( c == '"' )
		{
			for ( int p = i + 1; p < end; p++ )
			{
				if ( text[p] == '"' ) return p + 1;
				if ( text[p] == '\n' ) return p;
				if ( text[p] == '\\' ) p++;
			}
			return end + 1;
		}
		if ( !SuperuserCodeText.IsWordCharacter( c ) ) return i + 1;
		var next = i + 1;
		while ( next < end && SuperuserCodeText.IsWordCharacter( text[next] ) ) next++;
		return next;
	}

	public SBStudioSource( string text, int start = 0, int end = -1, bool split = false )
	{
		if ( end < 0 ) end = text.Length;
		var braces = 0;
		var views = 0;
		for ( int i = start; i < end; )
		{
			var c = text[i];
			if ( c <= ' ' ) { i++; continue; }
			var next = TokenEnd( text, i, end );
			if ( c == '/' && next > i + 1 )
			{
				Comments.Add( i - start );
				Comments.Add( (text[i + 1] == '/' ? next + 1 : next) - start );
			}
			else
			{
				Starts.Add( i - start );
				Tokens.Add( text.Substring( i, Math.Min( next, end ) - i ) );
				if ( c == '{' ) braces++;
				if ( c == '}' ) braces--;
				if ( c == '(' && braces == 0 && At( Tokens.Count - 4 ) == "ui" && At( Tokens.Count - 3 ) == "." )
				{
					var name = "ui." + At( Tokens.Count - 2 );
					if ( name == "ui.end" ) views--;
					else if ( SBViewWire.Container( name ) ) views++;
				}
				// Keep statements, multiline comments and open admin containers together.
				// A malformed edit that crosses this boundary requires a new partition.
				if ( c == '}' && braces == 0 && views == 0 && (next == end || split && next - start >= 2048) )
				{
					Closed = true;
					end = next;
					break;
				}
			}
			i = next;
		}
		Text = start == 0 && end == text.Length ? text : text.Substring( start, end - start );
		Index();
	}

	public int Before( int caret )
	{
		var lo = 0;
		var hi = Starts.Count;
		while ( lo < hi )
		{
			var mid = (lo + hi) / 2;
			if ( Starts[mid] < caret ) lo = mid + 1;
			else hi = mid;
		}
		return lo - 1;
	}

	public bool InComment( int caret )
	{
		for ( int i = 0; i < Comments.Count && Comments[i] < caret; i += 2 )
			if ( caret < Comments[i + 1] ) return true;
		return false;
	}

	void Name( string group, string key, string type )
	{
		if ( key == "" || key.Length > 176 || key.Contains( '"' ) || key.Contains( '\\' ) ) return;
		if ( !Names.ContainsKey( group ) ) Names[group] = new Dictionary<string, string>();
		if ( Names[group].Count < 1024 ) Names[group][key] = type;
	}

	void Index()
	{
		var scope = "";
		for ( int i = 0; i < Tokens.Count; i++ )
		{
			var token = Tokens[i];
			if ( token == "module" && Literal( i + 1 ) != "" ) Module = Literal( i + 1 );
			if ( token == "command" && Literal( i + 1 ) != "" )
			{
				Name( "command", Literal( i + 1 ), "Local command" );
				Command( i + 3, Literal( i + 1 ) );
				Headers.Add( i );
			}
			else if ( token == "on" && At( i + 1 ) == "(" ) Headers.Add( i );
			else if ( token == "picker" && At( i + 1 ) == "." && Literal( i + 3 ) != "" )
			{
				Headers.Add( i );
				Name( "local." + At( i + 2 ), Literal( i + 3 ), "Custom picker" );
			}
			else if ( token == "settings" && At( i + 1 ) == "{" ) scope = "settings";
			else if ( token == "data" && At( i + 2 ) == "{" ) scope = At( i + 1 );
			else if ( token == "table" && Literal( i + 1 ) != "" )
			{
				Name( "table", Literal( i + 1 ), "Module table" );
				scope = "column:" + Literal( i + 1 );
			}
			else if ( token == "}" ) scope = "";
			else if ( token == ":" && scope != "" ) Field( scope, i );
			else if ( token == "perm" && At( i + 1 ) == ":" ) Name( "permission", Literal( i + 2 ), "Permission" );
			else if ( token == "declare" && At( i - 2 ) == "permission" ) Name( "permission", Literal( i + 2 ), "Declared permission" );
			else if ( token == "group" && At( i - 1 ) == "@" ) Name( "local.settingsGroup", Literal( i + 2 ), "Settings group" );
			else if ( token == "(" && At( i - 2 ) == "." )
			{
				if ( At( i - 3 ) == "ui" ) Views.Add( i - 3 );
				Arguments( i, At( i - 3 ) + "." + At( i - 1 ) );
			}
		}
	}

	void Command( int start, string command )
	{
		var arg = 1;
		FirstTypes[command] = "";
		for ( int i = start; i < Tokens.Count && i < start + 256; i++ )
		{
			if ( At( i ) == "{" || At( i ) == ")" ) break;
			if ( At( i ) != ":" ) continue;
			var key = At( i - 1 );
			var type = At( i + 1 );
			if ( arg == 1 ) FirstTypes[command] = type;
			Name( "local.bind", key, command + " · " + type );
			if ( type == "enum" )
			{
				i += 3;
				while ( i < Tokens.Count && i < start + 256 && At( i ) != ")" && At( i ) != "{" )
				{
					Name( "enum:" + command + ":" + arg, Literal( i ), command + " · " + key );
					i++;
				}
			}
			arg++;
		}
		Arities[command] = arg - 1;
	}

	// Index user-defined IDs even in incomplete calls. Don't learn misspelled references
	// to declared surfaces, commands or permissions as additional definitions.
	void Arguments( int open, string name )
	{
		var spec = SBCatalog.Find( name );
		if ( spec is null ) return;
		var depth = 0;
		var index = 0;
		var setting = "";
		var catalog = "";
		for ( int i = open + 1; i < Tokens.Count && i < open + 256; i++ )
		{
			var t = Tokens[i];
			if ( t == "(" || t == "[" ) depth++;
			else if ( t == ")" || t == "]" ) { if ( --depth < 0 ) break; }
			else if ( t == ";" || t == "{" || t == "}" ) break;
			else if ( depth == 0 && t == "," ) index++;
			else if ( depth == 0 && t.StartsWith( "\"" ) )
			{
				var slot = At( i - 1 ) == ":" ? spec.Keys.IndexOf( At( i - 2 ) ) : index;
				if ( slot < 0 || slot >= spec.Choices.Count ) continue;
				var group = spec.Choices[slot];
				if ( name == "ui.assetList" || name == "ui.asset_picker" )
				{
					if ( group == "game.settings" ) setting = Literal( i );
					if ( spec.Keys[slot] == "catalog" || spec.Keys[slot] == "assetSource" ) catalog = Literal( i );
				}
				if ( group.StartsWith( "local." ) || group == "surface" && name == "gui.surface" || group == "style" && name == "gui.style"
					|| group == "key" && name == "bind.key" || group == "variant" && name == "ui.variant" || group == "game.channels" && name == "chat.channel" )
					Name( group, Literal( i ), name + " · " + spec.Keys[slot] );
			}
		}
		if ( setting != "" && SBGuiSurface.In( catalog, "inputs models weapons tools entities prefabs" ) )
			Assets[setting] = catalog == "inputs" ? "game.actions" : catalog == "prefabs" ? "game.entities" : "game." + catalog;
	}

	void Field( string scope, int i )
	{
		var name = At( i - 1 );
		var type = At( i + 1 );
		Name( scope, name, type );
		if ( scope != "player" && scope != "server" ) return;
		var marker = At( i + 3 ) == "-" ? i + 5 : i + 4;
		if ( At( marker ) != "@" || At( marker + 1 ) != "sync" ) return;
		var audience = Literal( marker + 3 );
		if ( audience != "" && audience != "none" ) Name( "sync:" + scope, name, type );
	}
}
