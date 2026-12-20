/// <summary>A fresh execution frame for one handler. No closures, function values, nested dispatch or retained host state.</summary>
public sealed class SBVm
{
	public const int MaximumSteps = 5000;
	public const int MaximumText = 4096;
	public const int MaximumItems = 32;
	public const int MaximumMemory = 65536;
	public const int MaximumHostCalls = 128;

	Dictionary<string, SBValue> _locals;
	List<string> _declared;
	SBHost _host;
	SBToken _site;
	int _steps = MaximumSteps;
	int _memory = MaximumMemory;
	int _calls = MaximumHostCalls;

	SBValue _result;
	public int Used => MaximumSteps - _steps;
	public int Allocated => MaximumMemory - _memory;

	public static void Run( SBHandler handler, Dictionary<string, SBValue> locals, SBHost host )
	{
		new SBVm().Execute( handler, locals, host );
	}

	public SBValue Execute( SBHandler handler, Dictionary<string, SBValue> locals, SBHost host )
	{
		_host = host;
		_locals = locals;
		_site = handler.Site;
		try
		{
			Bind( handler );
			Block( handler.Body, 1 );
			return _result;
		}
		catch ( Exception error )
		{
			throw new Exception( _site.At + error.Message );
		}
		finally
		{
			Leave( 0 );
		}
	}

	public static SBValue LiteralRecord( SBNode node ) => new SBVm().Evaluate( node, 1 );

	void Bind( SBHandler handler )
	{
		if ( _locals.Count > 64 ) throw new Exception( "Too many input values." );
		foreach ( var arg in handler.Args )
		{
			var value = _locals.ContainsKey( arg.Name ) ? _locals[arg.Name] : null;
			if ( value is null || value.Kind == "nil" )
			{
				if ( !arg.Optional ) throw new Exception( "Missing argument: " + arg.Name );
				value = arg.Default == "" ? new SBValue( "nil", "" ) : new SBValue( arg.Type, arg.Default );
				_locals[arg.Name] = value;
				if ( value.Kind == "nil" ) continue;
			}
			if ( !SBChecker.Matches( arg.Type, value.Kind ) ) throw new Exception( "Wrong argument type: " + arg.Name );
			Charge( value );
			if ( arg.Type == "enum" && (value.Text.Contains( "," ) || !("," + arg.Choices + ",").Contains( "," + value.Text + "," )) ) throw new Exception( "Unknown enum value." );
			if ( arg.Type == "duration" && SuperuserDuration.Parse( value.Text ) is null ) throw new Exception( "Invalid duration." );
		}
		if ( handler.Perm != "" && _locals.ContainsKey( "caller" ) )
		{
			var caller = _locals["caller"];
			if ( caller.Kind != "player" ) throw new Exception( "A player caller is required." );
			Charge( caller );
		}
	}

	void Step( SBToken site )
	{
		_site = site;
		if ( --_steps < 0 ) throw new Exception( "Instruction budget exceeded (5000 steps)." );
	}

	void Spend( int size )
	{
		_memory -= size;
		if ( _memory < 0 ) throw new Exception( "Execution memory budget exceeded." );
	}

	// The budget is cumulative, including short-lived values and host payloads. Never traverse a host graph recursively.
	void Charge( SBValue value )
	{
		if ( value.Text.Length > MaximumText ) throw new Exception( "Value exceeds 4096 characters." );
		Spend( 16 + value.Text.Length * 2 );
		if ( value.Kind == "bool" && value.Text != "true" && value.Text != "false" ) throw new Exception( "Invalid boolean." );
		if ( value.Kind == "player" && !SuperuserSteamId.IsValid( value.Text ) ) throw new Exception( "Invalid player handle." );
		if ( SBChecker.Number( value.Kind ) )
		{
			if ( value.Kind == "int" && !SuperuserArgumentParser.IsInteger( value.Text ) ) throw new Exception( "Invalid integer." );
			Numeric( value );
		}
		if ( value.Kind == "array" )
		{
			if ( value.Items is null || value.Items.Count > MaximumItems ) throw new Exception( "Too many segments." );
			foreach ( var item in value.Items )
			{
				if ( item.Kind != "segment" ) throw new Exception( "Invalid segment." );
				Spend( 16 + item.Text.Length * 2 );
				Fields( item );
			}
		}
		else if ( value.Kind == "sources" )
		{
			if ( value.Items is null || value.Items.Count > MaximumItems ) throw new Exception( "Invalid source page." );
			foreach ( var item in value.Items ) Fields( item );
		}
		else if ( value.Kind == "segment" || value.Kind == "source" || value.Kind == "appearance" ) Fields( value );
	}

	void Fields( SBValue value )
	{
		if ( value.Fields is null ) return;
		if ( value.Fields.Count > MaximumItems ) throw new Exception( "Too many segment fields." );
		foreach ( var field in value.Fields.Values ) Spend( 16 + field.Text.Length * 2 );
	}

	void Leave( int count )
	{
		if ( _declared is null ) return;
		while ( _declared.Count > count )
		{
			_locals.Remove( _declared[_declared.Count - 1] );
			_declared.RemoveAt( _declared.Count - 1 );
		}
	}

	bool Block( List<SBNode> body, int depth )
	{
		if ( depth > 12 ) throw new Exception( "Block depth exceeded." );
		var start = _declared is null ? 0 : _declared.Count;
		foreach ( var node in body )
		{
			Step( node.Site );
			if ( node.Op == "return" )
			{
				if ( node.Children is not null ) _result = Evaluate( node.Children[0], 1 );
				return true;
			}
			if ( node.Op == "host" ) Invoke( node, 1 );
			else if ( node.Op == "let" || node.Op == "set" )
			{
				var value = Evaluate( node.Children[0], 1 );
				if ( node.Op == "let" )
				{
					_declared ??= new List<string>();
					_declared.Add( node.Name );
				}
				_locals[node.Name] = value;
			}
			else if ( node.Op == "if" )
			{
				var branch = Truth( Evaluate( node.Children[0], 1 ) ) ? node.Body : node.Otherwise;
				if ( branch is not null && Block( branch, depth + 1 ) ) return true;
			}
			else if ( node.Op == "while" )
			{
				// Evaluating the test consumes at least one instruction, including an empty while (true) {}.
				while ( Truth( Evaluate( node.Children[0], 1 ) ) )
					if ( Block( node.Body, depth + 1 ) ) return true;
			}
			else throw new Exception( "Invalid statement." );
		}
		if ( _declared is not null ) Leave( start );
		return false;
	}

	SBValue Evaluate( SBNode node, int depth )
	{
		Step( node.Site );
		if ( depth > 25 ) throw new Exception( "Expression depth exceeded." );
		if ( node.Op == "literal" ) return node.Literal;
		if ( node.Op == "read" )
		{
			if ( !_locals.ContainsKey( node.Name ) ) throw new Exception( "Missing local: " + node.Name );
			return _locals[node.Name];
		}
		if ( node.Op == "host" ) return Invoke( node, depth );
		if ( node.Op == "field" ) return SBPickerItem.Field( Evaluate( node.Children[0], depth + 1 ), node.Name );
		if ( node.Op == "record" )
		{
			Spend( 32 + node.Children.Count * 32 );
			var record = new SBValue( node.Type, "" );
			record.Fields = new Dictionary<string, SBValue>();
			foreach ( var child in node.Children ) record.Fields.Add( child.Key, Evaluate( child, depth + 1 ) );
			return record;
		}
		if ( node.Op == "array" )
		{
			Spend( 32 );
			var array = new SBValue( node.Type == "items" || node.Type == "set" ? node.Type : "array", "" );
			array.Items = new List<SBValue>();
			foreach ( var item in node.Children )
			{
				var value = Evaluate( item, depth + 1 );
				var flatten = value.Kind == "array" || value.Kind == "items";
				var n = flatten ? value.Items.Count : 1;
				if ( n > MaximumItems - array.Items.Count ) throw new Exception( "An array cannot exceed 32 items." );
				Spend( n * 8 );
				if ( flatten ) array.Items.AddRange( value.Items );
				else array.Items.Add( value );
			}
			return array;
		}
		var left = Evaluate( node.Children[0], depth + 1 );
		_site = node.Site;
		if ( node.Op == "unary" ) return node.Name == "!" ? Bool( !Truth( left ) ) : Number( -Numeric( left ), node.Type );
		if ( node.Op != "binary" ) throw new Exception( "Invalid expression." );
		if ( node.Name == "&&" && !Truth( left ) ) return Bool( false );
		if ( node.Name == "||" && Truth( left ) ) return Bool( true );
		var right = Evaluate( node.Children[1], depth + 1 );
		_site = node.Site;
		return Binary( node, left, right );
	}

	SBValue Invoke( SBNode node, int depth )
	{
		if ( --_calls < 0 ) throw new Exception( "Host call budget exceeded." );
		var args = new List<SBValue>();
		var named = new Dictionary<string, SBValue>();
		if ( node.Children is not null )
		{
			foreach ( var child in node.Children )
			{
				var value = Evaluate( child, depth + 1 );
				if ( value.Kind == "nil" && child.Type == "string" ) value = new SBValue( "string", "" );
				if ( value.Kind == "nil" ) throw new Exception( "This call needs a value for " + child.Name + "." );
				if ( child.Key == "" ) args.Add( value );
				else named.Add( child.Key, value );
			}
		}
		_site = node.Site;
		// Charge the digest workspace and UTF-8 copy even when a loop reuses the same input local.
		if ( node.Name == "text.hash" ) Spend( 1200 + args[0].Text.Length * 3 );
		var result = _host.Call( node.Name, args, named );
		if ( node.Type == "void" ) return null;
		var expected = node.Type == "segments" ? "array" : node.Type == "enum" ? "string" : node.Type;
		if ( result is null || !SBChecker.Matches( expected, result.Kind ) ) throw new Exception( "Unexpected result from " + node.Name + "." );
		Charge( result );
		return result;
	}

	static bool Truth( SBValue value ) => value.Kind == "bool" && value.Text == "true";
	static SBValue Bool( bool value ) => new SBValue( "bool", value ? "true" : "false" );

	static double Numeric( SBValue value )
	{
		if ( !SBChecker.Number( value.Kind ) || !SuperuserArgumentParser.IsNumber( value.Text ) ) throw new Exception( "Expected a number." );
		var n = SuperuserArgumentParser.ReadNumber( value.Text );
		if ( Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Number out of range." );
		return n;
	}

	SBValue Number( double value, string kind )
	{
		if ( !double.IsFinite( value ) || Math.Abs( value ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Arithmetic result out of range." );
		var text = SuperuserArgumentParser.Format( value );
		Spend( 16 + text.Length * 2 );
		return new SBValue( kind, text );
	}

	SBValue Binary( SBNode node, SBValue left, SBValue right )
	{
		var op = node.Name;
		if ( op == "&&" || op == "||" ) return Bool( Truth( right ) );
		if ( op == "==" || op == "!=" )
		{
			var equal = SBChecker.Number( left.Kind ) && SBChecker.Number( right.Kind ) ? Numeric( left ) == Numeric( right ) : left.Text == right.Text;
			return Bool( op == "==" ? equal : !equal );
		}
		if ( op == "+" && node.Type == "string" )
		{
			var size = left.Text.Length + right.Text.Length;
			if ( size > MaximumText ) throw new Exception( "A string cannot exceed 4096 characters." );
			Spend( 16 + size * 2 );
			var joined = left.Text + right.Text;
			// An id supplied by a player handle may be embedded in a KV key. Don't allow
			// a script to manufacture an identity by stitching together smaller values.
			if ( size >= 17 && SBLexer.HasIdentity( joined ) && !SBLexer.HasIdentity( left.Text ) && !SBLexer.HasIdentity( right.Text ) )
				throw new Exception( "Constructed Steam IDs are not permitted." );
			return new SBValue( "string", joined );
		}
		var a = Numeric( left );
		var b = Numeric( right );
		if ( (op == "/" || op == "%") && b == 0 ) throw new Exception( "Division by zero." );
		switch ( op )
		{
			case "<": return Bool( a < b );
			case "<=": return Bool( a <= b );
			case ">": return Bool( a > b );
			case ">=": return Bool( a >= b );
			case "+": return Number( a + b, node.Type );
			case "-": return Number( a - b, node.Type );
			case "*": return Number( a * b, node.Type );
			case "/": return Number( a / b, node.Type );
			case "%": return Number( a % b, node.Type );
		}
		throw new Exception( "Invalid operator." );
	}
}
