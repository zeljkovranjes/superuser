/// <summary>Recover the enclosing handler, lexical names and innermost unfinished call at a caret.</summary>
public sealed class SBStudioScope
{
	public string Event = "";
	public string Picker;
	public bool Command;
	public bool Function;
	public bool InLoop => _loopDepth > 0 && _depth >= _loopDepth;
	public bool CanDefine => _depth == 1 && !Function && Functions.Count < 8;
	public bool Handler => Command || Picker is not null || Event != "";
	public bool Client => SBGuiCatalog.ClientEvent( Event );
	public bool Settings => !Client && !Function && Picker is null && !Event.StartsWith( "preview." ) && !Event.StartsWith( "editor." );
	public bool Admin;
	public bool Expression;
	public string Grammar = "";
	public string TargetKind = "";
	public Dictionary<string, string> Locals = new Dictionary<string, string>();
	public List<string> Functions = new List<string>();
	public HashSet<string> Supplied = new HashSet<string>();
	public SBSpec Call;
	public string Name = "";
	public string Key = "";
	public string First = "";
	public string Second = "";
	public bool Named;
	public int Slot;
	public string Signature = "";
	SBStudioSource _file;
	SBStudioSource _outer;
	List<int> _levels = new List<int>();
	List<string> _names = new List<string>();
	int _depth;
	int _loopDepth;
	List<int> _declarations = new List<int>();
	int _body;
	int _cursor;

	string At( int i ) => _file.At( i );

	public SBStudioScope( SBStudioSource file, int cursor, string hole = null )
	{
		_file = file;
		_cursor = cursor;
		var header = -1;
		foreach ( int i in file.Headers )
		{
			if ( i > cursor ) break;
			header = i;
		}
		if ( header >= 0 ) ReadHandler( header, cursor );
		if ( hole is not null )
		{
			_outer = file;
			_file = new SBStudioSource( hole );
			_body = 0;
			_cursor = _file.Tokens.Count - 1;
			Expression = true;
			ReadCall( _cursor );
			return;
		}
		if ( !Handler ) Admin = AdminView( cursor );
		ReadCall( cursor );
		Grammar = Position( cursor );
	}

	string Position( int cursor )
	{
		var t = At( cursor );
		if ( Handler )
		{
			if ( At( cursor - 1 ) == "for" && t != "=" && t != "(" ) return "range";
			Expression = t == "if" || t == "while" || t == "in" || t == "return" && (Function || Picker is not null)
				|| t.Length == 1 && "(,:=<>!+-*/%[&|".Contains( t ) || t == "." && At( cursor - 1 ) == ".";
			if ( t != ":" ) return "";
		}
		else if ( t == "data" ) return "scope";
		else if ( t == "}" || t == "" || Call is not null ) return "";
		var nested = 0;
		for ( int i = cursor; i >= 0 && cursor - i < 1024; i-- )
		{
			var word = At( i );
			if ( word == ")" || word == "]" || word == "}" ) nested++;
			if ( word != "(" && word != "[" && word != "{" ) continue;
			if ( nested > 0 )
			{
				if ( --nested == 0 && i < cursor && t == ":" && At( cursor - 1 ) == ")" && At( i - 2 ) == "fn" ) return "primitive";
				continue;
			}
			var parent = At( i - 2 );
			if ( word == "(" && t == ":" && parent == "command" ) return "argument";
			if ( word == "(" && t == ":" && parent == "fn" ) return "primitive";
			if ( word != "{" || Handler ) break;
			if ( parent == "module" )
			{
				if ( t == ":" ) return At( cursor - 1 ) == "enabled" || At( cursor - 1 ) == "sidebar" ? "bool" : "value";
				for ( int j = i + 1; j < _file.Tokens.Count && j - i < 1024 && At( j ) != "}"; j++ )
					if ( At( j ) == ":" ) Supplied.Add( At( j - 1 ) );
				return "metadata";
			}
			var setting = At( i - 1 ) == "settings";
			if ( !setting && parent != "data" && parent != "table" ) break;
			if ( t == ":" ) return setting ? "setting" : "primitive";
			if ( t == "=" ) return At( cursor - 1 ) == "bool" ? "bool" : "value";
			if ( !setting ) return parent;
			for ( int j = cursor; j > i; j-- ) if ( At( j ) == ":" ) return "settings:" + At( j + 1 );
			return "value";
		}
		return "";
	}

	public List<string> EnumValues()
	{
		var values = new List<string>();
		for ( int i = _cursor - 2; i >= 0 && At( i ) != "(" && _cursor - i < 256; i-- )
			if ( At( i ).StartsWith( "\"" ) ) values.Insert( 0, _file.Literal( i ) );
		return values;
	}

	bool AdminView( int cursor )
	{
		var level = 0;
		for ( int j = _file.Views.Count - 1; j >= 0; j-- )
		{
			var i = _file.Views[j];
			if ( i > cursor ) continue;
			var name = "ui." + At( i + 2 );
			if ( name == "ui.end" ) level++;
			else if ( SBViewWire.Container( name ) )
			{
				if ( level-- == 0 ) return true;
				if ( name == "ui.page" || SBViewWire.Extension( name ) ) return false;
			}
		}
		return false;
	}

	void Local( string name, string type, int depth )
	{
		if ( name == "" || Locals.Count >= 64 || Locals.ContainsKey( name ) ) return;
		Locals[name] = type;
		_levels.Add( depth );
		_names.Add( name );
	}

	void Leave()
	{
		while ( _names.Count > 0 && _levels[_names.Count - 1] >= _depth )
		{
			var i = _names.Count - 1;
			Locals.Remove( _names[i] );
			_names.RemoveAt( i );
			_levels.RemoveAt( i );
		}
		if ( _depth == 2 ) Function = false;
		if ( _depth == _loopDepth ) _loopDepth = 0;
		_depth--;
	}

	void Parameters( int start, int end, List<string> types, int depth )
	{
		var slot = 0;
		var nested = 0;
		for ( int i = start; i < end; i++ )
		{
			var word = At( i );
			if ( word == "(" ) nested++;
			if ( word == ")" && --nested < 0 ) break;
			if ( nested != 0 || i != start && At( i - 1 ) != "," ) continue;
			var type = At( i + 1 ) == ":" ? At( i + 2 ) : types is not null && slot < types.Count ? types[slot] : "local";
			Local( word, type, depth );
			slot++;
		}
	}

	void ReadHandler( int header, int cursor )
	{
		var body = header + 1;
		while ( body <= cursor && At( body ) != "{" ) body++;
		if ( body > cursor ) return;
		_body = body;
		Command = At( header ) == "command";
		List<string> types = null;
		if ( Command ) Local( "caller", "player", 1 );
		else if ( At( header ) == "picker" )
		{
			Picker = At( header + 2 );
			types = SBPickerSpec.Parameters( Picker ).Split( ',' ).ToList();
		}
		else
		{
			Event = _file.Literal( header + 2 );
			var listener = SBCatalog.Find( Event );
			if ( listener is not null ) types = listener.Types;
		}
		var args = header + 2;
		while ( args < body && At( args ) != "(" ) args++;
		Parameters( args + 1, body, types, 1 );
		Body( body, cursor );
	}

	void Body( int body, int cursor )
	{
		for ( int i = body; i <= cursor; i++ )
		{
			var word = At( i );
			if ( word == "{" ) _depth++;
			else if ( word == "}" )
			{
				Leave();
				if ( _depth == 0 )
				{
					Command = false;
					Event = "";
					Picker = null;
					Functions.Clear();
					break;
				}
			}
			else if ( word == "let" && i < cursor ) Local( At( i + 1 ), Inferred( i + 3 ), _depth );
			else if ( word == "while" || word == "for" && i < cursor && At( i + 2 ) == "in" )
			{
				if ( _loopDepth == 0 ) _loopDepth = _depth + 1;
				if ( word == "for" ) Local( At( i + 1 ), "int", _depth + 1 );
			}
			else if ( word == "fn" && i < cursor && At( i + 2 ) == "(" )
			{
				Function = true;
				if ( Functions.Count < 8 )
				{
					Functions.Add( At( i + 1 ) );
					_declarations.Add( i );
				}
				Parameters( i + 3, cursor, null, _depth + 1 );
			}
		}
		if ( Function )
		{
			for ( int i = 0; i < _names.Count; i++ ) if ( _levels[i] == 1 ) Locals.Remove( _names[i] );
			if ( Functions.Count > 0 ) Functions.RemoveAt( Functions.Count - 1 );
		}
	}

	string Inferred( int i )
	{
		var word = At( i );
		if ( At( i + 1 ) == "." )
		{
			var spec = SBCatalog.Find( word + "." + At( i + 2 ) );
			if ( spec is not null ) return spec.Result;
		}
		if ( Locals.ContainsKey( word ) ) return Locals[word];
		if ( word == "true" || word == "false" ) return "bool";
		return word.StartsWith( "\"" ) ? "string" : "local";
	}

	SBSpec LocalSignature( int declaration )
	{
		var file = _outer ?? _file;
		var parameters = new List<string>();
		var i = declaration + 3;
		while ( file.At( i ) != ")" && parameters.Count < 16 )
		{
			if ( file.At( i + 1 ) != ":" || !SBParser.IsId( file.At( i ).ToLowerInvariant() ) || !SBGuiSurface.In( file.At( i + 2 ), "int string number bool" ) ) return null;
			parameters.Add( file.At( i ) + ":" + file.At( i + 2 ) );
			i += 3;
			if ( file.At( i ) == "," ) i++;
		}
		if ( file.At( i ) != ")" || file.At( i + 1 ) != ":" ) return null;
		return new SBSpec( Name, string.Join( " ", parameters ), file.At( i + 2 ), "pure", "Local function." );
	}

	void ReadCall( int cursor )
	{
		var nested = 0;
		for ( int i = cursor; i >= _body; i-- )
		{
			var t = At( i );
			if ( t == ")" || t == "]" || t == "}" ) nested++;
			else if ( t == "(" || t == "[" || t == "{" )
			{
				if ( nested > 0 ) { nested--; continue; }
				if ( t != "(" ) return;
				Name = At( i - 2 ) == "." ? At( i - 3 ) + "." + At( i - 1 ) : At( i - 1 );
				if ( At( i - 2 ) == "." && Locals.ContainsKey( At( i - 3 ) ) && Locals[At( i - 3 )] == "msg" ) Name = "msg." + At( i - 1 );
				Call = SBCatalog.Find( Name );
				if ( Call is not null ) Call = SBChecker.Overload( Call, Event );
				else if ( Functions.Contains( Name ) ) Call = LocalSignature( _declarations[Functions.IndexOf( Name )] );
				First = _file.Literal( i + 1 );
				Arguments( i, cursor );
				return;
			}
			else if ( nested == 0 && t == ";" ) return;
		}
	}

	void Arguments( int open, int cursor )
	{
		var nested = 0;
		var arg = 0;
		for ( int i = open + 1; i < _file.Tokens.Count; i++ )
		{
			var t = At( i );
			if ( t == "(" || t == "[" || t == "{" ) nested++;
			else if ( t == ")" || t == "]" || t == "}" ) { if ( --nested < 0 ) break; }
			else if ( nested == 0 && t == ";" ) break;
			else if ( nested == 0 && t == ":" )
			{
				Supplied.Add( At( i - 1 ) );
				if ( At( i - 1 ) == "kind" ) TargetKind = _file.Literal( i + 1 );
				if ( i <= cursor ) { Key = At( i - 1 ); Named = true; }
			}
			else if ( nested == 0 && t == "," && i <= cursor )
			{
				if ( Key == "" && Call is not null && arg < Call.Positional ) Supplied.Add( Call.Keys[arg] );
				arg++;
				if ( arg == 1 ) Second = _file.Literal( i + 1 );
				Key = "";
				Named = false;
			}
		}
		Slot = arg;
		if ( Call is null ) return;
		if ( Named ) Slot = Call.Keys.IndexOf( Key );
		else if ( Slot < Call.Positional ) Key = Call.Keys[Slot];
		var parameters = new List<string>();
		for ( int i = 0; i < Call.Keys.Count; i++ )
		{
			var text = Call.Keys[i] + (Call.Required[i] ? ":" : "?:") + Call.Types[i];
			parameters.Add( i == Slot ? "【" + text + "】" : text );
		}
		Signature = Call.Name + "(" + string.Join( ", ", parameters ) + ")";
	}
}
