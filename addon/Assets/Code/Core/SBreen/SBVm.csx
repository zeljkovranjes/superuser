/// <summary>A fresh execution frame for one handler. No closures, function values, nested dispatch or retained host state.</summary>
public sealed class SBVm
{
	public const int MaximumSteps = 5000;
	public const int MaximumText = 4096;
	public const int MaximumItems = 32;
	public const int MaximumMemory = 65536;
	public const int MaximumHostCalls = 128;
	public const int MaximumStopCalls = 1536;
	public const int MaximumFrames = 8;
	// Breen stops at 128 open script calls with an error no catch can see. Stay well below it, host calls included.
	public const int MaximumStack = 76;

	const int Finished = 1;
	const int Broken = 2;
	const int Continued = 3;
	// Why the last block stopped early. Only meaningful right after Block returns true.
	int _flow;
	int _frames;
	// Open script calls below the current statement. Seed carries those of an outer module run.
	int _below;
	public int Seed;
	/// <summary>The last run stopped because its calls plus the seeded ones nest too deeply.</summary>
	public bool TooDeep { get; private set; }

	Dictionary<string, SBValue> _locals;
	// Hosts read named arguments; only calls with names need a private table.
	Dictionary<string, SBValue> _emptyNames;
	List<string> _declared;
	SBHost _host;
	SBToken _site;
	int _steps = MaximumSteps;
	int _memory = MaximumMemory;
	int _calls = MaximumHostCalls;

	SBValue _result;
	int _stepLimit = MaximumSteps, _byteLimit = MaximumMemory;
	public int Used => _stepLimit - _steps;

	// Interactive documents are client-only. All mounts still share the normal frame budget.
	public static SBVm Display( bool workbench, bool document )
	{
		var vm = new SBVm();
		if ( workbench || document )
		{
			vm._stepLimit = vm._steps = workbench ? 20000 : 10000;
			vm._byteLimit = vm._memory = workbench ? 393216 : 196608;
			vm._calls = workbench ? 1536 : 768;
		}
		return vm;
	}
	// Stop handlers keep the normal step and memory bounds, with enough data calls to flush all active players on shutdown.
	public static SBVm ForStop()
	{
		var vm = new SBVm();
		vm._stepLimit = vm._steps = 12000;
		vm._byteLimit = vm._memory = 262144;
		vm._calls = MaximumStopCalls;
		return vm;
	}
	public void Limit( int steps ) { if ( steps < _steps ) _steps = steps; }
	public int Allocated => _byteLimit - _memory;
	/// <summary>Where the last statement or expression stands, ready to go in front of an error.</summary>
	public string Where => _site is null ? "" : _site.At;

	public static void Run( SBHandler handler, Dictionary<string, SBValue> locals, SBHost host )
	{
		new SBVm().Execute( handler, locals, host );
	}

	public SBValue Execute( SBHandler handler, Dictionary<string, SBValue> locals, SBHost host )
	{
		// Multiple handlers for one timer share the execution counters, never their results or locals.
		_result = null;
		_host = host;
		_locals = locals;
		_site = handler.Site;
		_below = Seed;
		_frames = 0;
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

	void Work( int steps )
	{
		_steps -= steps;
		if ( _steps < 0 ) throw new Exception( "Instruction budget exceeded (" + _stepLimit + " steps)." );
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
		if ( value.Kind == "string" ) return;
		if ( value.Kind == "bool" && value.Text != "true" && value.Text != "false" ) throw new Exception( "Invalid boolean." );
		if ( value.Kind == "player" && !value.IsPlayer ) throw new Exception( "Invalid player handle." );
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

	// Break and continue leave their own block; a return unwinds the whole frame.
	bool Stop( int flow, int start )
	{
		if ( flow != Finished && _declared is not null ) Leave( start );
		_flow = flow;
		return true;
	}

	// Runs one pass of a loop body. True when the loop must end; the flow then says whether the frame ends with it.
	bool Pass( List<SBNode> body, int depth )
	{
		_below += 2;
		var stopped = Block( body, depth );
		_below -= 2;
		if ( stopped && _flow != Continued ) return true;
		_flow = 0;
		return false;
	}

	bool Count( SBNode node, int depth )
	{
		var first = SuperuserArgumentParser.ReadInteger( Whole( Evaluate( node.Children[0], 1 ) ) );
		var last = SuperuserArgumentParser.ReadInteger( Whole( Evaluate( node.Children[1], 1 ) ) );
		var ended = false;
		for ( var i = first; i < last && !ended; i++ )
		{
			Work( 2 );
			var index = new SBValue( "int", SuperuserArgumentParser.Whole( i ) );
			Spend( 16 + index.Text.Length * 2 );
			_locals[node.Name] = index;
			_below++;
			ended = Pass( node.Body, depth );
			_below--;
		}
		_locals.Remove( node.Name );
		return ended && _flow == Finished;
	}

	static string Whole( SBValue value )
	{
		if ( value.Kind != "int" ) throw new Exception( "A for range needs whole numbers." );
		return value.Text;
	}

	// A handler-local function: its own names, the shared budgets, no access to the caller's locals.
	SBValue CallLocal( SBNode node, int depth )
	{
		var parameters = node.Function.Args;
		var frame = new Dictionary<string, SBValue>();
		for ( var i = 0; i < parameters.Count; i++ ) frame[parameters[i].Name] = Evaluate( node.Children[i], depth + 1 );
		Spend( 64 + parameters.Count * 16 );
		if ( ++_frames > MaximumFrames ) throw new Exception( "Local functions can nest at most 8 deep." );
		var below = _below;
		_below += 2 * depth + 1;
		var locals = _locals;
		var declared = _declared;
		var result = _result;
		_locals = frame;
		_declared = null;
		_result = null;
		try
		{
			Block( node.Function.Body, 1 );
			_flow = 0;
			if ( _result is null ) throw new Exception( node.Name + " ended without returning a value." );
			return _result;
		}
		finally
		{
			_locals = locals;
			_declared = declared;
			_result = result;
			_below = below;
			_frames--;
		}
	}

	List<SBVmCursor> _cursors;

	void Push( List<SBNode> body, SBNode loop = null )
	{
		if ( _cursors.Count >= 12 ) throw new Exception( "Block depth exceeded." );
		var cursor = new SBVmCursor { Body = body, Loop = loop, Start = _declared?.Count ?? 0 };
		if ( loop is not null && loop.Op == "for" )
		{
			cursor.Next = SuperuserArgumentParser.ReadInteger( Whole( Evaluate( loop.Children[0], 1 ) ) );
			cursor.End = SuperuserArgumentParser.ReadInteger( Whole( Evaluate( loop.Children[1], 1 ) ) );
			cursor.Index = -1;
		}
		else if ( loop is not null ) cursor.Index = -1;
		_cursors.Add( cursor );
	}

	void Pop( SBVmCursor cursor )
	{
		Leave( cursor.Start );
		if ( cursor.Loop is not null && cursor.Loop.Op == "for" ) _locals.Remove( cursor.Loop.Name );
		_cursors.RemoveAt( _cursors.Count - 1 );
	}

	// Yield only between statements. Calls, local functions and their execution charges stay atomic.
	public bool DisplaySlice( SBHandler handler, Dictionary<string, SBValue> locals, SBHost host, long deadline )
	{
		if ( _cursors is null )
		{
			_host = host;
			_locals = locals;
			_site = handler.Site;
			_cursors = new List<SBVmCursor>();
			Bind( handler );
			Push( handler.Body );
		}
		var first = true;
		while ( _cursors.Count > 0 )
		{
			if ( !first && DateTime.UtcNow.Ticks >= deadline ) return false;
			first = false;
			_below = 3 * (_cursors.Count - 1);
			var cursor = _cursors[_cursors.Count - 1];
			if ( cursor.Index < 0 || cursor.Index == cursor.Body.Count )
			{
				Leave( cursor.Start );
				var loop = cursor.Loop;
				if ( loop is null ) { Pop( cursor ); continue; }
				if ( loop.Op == "for" )
				{
					if ( cursor.Next >= cursor.End ) { Pop( cursor ); continue; }
					Work( 2 );
					var index = new SBValue( "int", SuperuserArgumentParser.Whole( cursor.Next++ ) );
					Spend( 16 + index.Text.Length * 2 );
					_locals[loop.Name] = index;
				}
				else if ( !Truth( Evaluate( loop.Children[0], 1 ) ) ) { Pop( cursor ); continue; }
				cursor.Index = 0;
				continue;
			}
			var node = cursor.Body[cursor.Index++];
			_site = node.Site;
			Work( 1 );
			if ( node.Op == "return" )
			{
				if ( node.Children is not null ) Evaluate( node.Children[0], 1 );
				_cursors.Clear();
			}
			else if ( node.Op == "break" || node.Op == "continue" )
			{
				while ( cursor.Loop is null ) { Pop( cursor ); cursor = _cursors[_cursors.Count - 1]; }
				if ( node.Op == "break" ) Pop( cursor );
				else cursor.Index = -1;
			}
			else if ( node.Op == "if" )
			{
				var branch = Truth( Evaluate( node.Children[0], 1 ) ) ? node.Body : node.Otherwise;
				if ( branch is not null ) Push( branch );
			}
			else if ( node.Op == "while" || node.Op == "for" ) Push( node.Body, node );
			else Statement( node );
		}
		Leave( 0 );
		_cursors = null;
		return true;
	}

	void Statement( SBNode node )
	{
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
		else if ( node.Op != "fn" ) throw new Exception( "Invalid statement." );
	}

	bool Block( List<SBNode> body, int depth )
	{
		if ( depth > 12 ) throw new Exception( "Block depth exceeded." );
		var start = _declared is null ? 0 : _declared.Count;
		foreach ( var node in body )
		{
			_site = node.Site;
			Work( 1 );
			if ( node.Op == "return" )
			{
				if ( node.Children is not null ) _result = Evaluate( node.Children[0], 1 );
				return Stop( Finished, start );
			}
			// The checker bound every call to its function; the declaration itself does nothing.
			if ( node.Op == "fn" ) continue;
			if ( node.Op == "break" ) return Stop( Broken, start );
			if ( node.Op == "continue" ) return Stop( Continued, start );
			if ( node.Op == "if" )
			{
				var branch = Truth( Evaluate( node.Children[0], 1 ) ) ? node.Body : node.Otherwise;
				if ( branch is null ) continue;
				_below++;
				var stopped = Block( branch, depth + 1 );
				_below--;
				if ( stopped ) return Stop( _flow, start );
			}
			else if ( node.Op == "while" )
			{
				// Evaluating the test consumes at least one instruction, including an empty while (true) {}.
				var ended = false;
				while ( !ended && Truth( Evaluate( node.Children[0], 1 ) ) ) ended = Pass( node.Body, depth + 1 );
				if ( ended && _flow == Finished ) return true;
			}
			else if ( node.Op == "for" )
			{
				if ( Count( node, depth + 1 ) ) return true;
			}
			else Statement( node );
		}
		if ( _declared is not null ) Leave( start );
		return false;
	}

	SBValue Evaluate( SBNode node, int depth )
	{
		_site = node.Site;
		Work( 1 );
		if ( depth > 25 ) throw new Exception( "Expression depth exceeded." );
		if ( _below + 2 * depth > MaximumStack )
		{
			TooDeep = true;
			throw new Exception( "This code nests too deeply. Split the expression or use fewer blocks and functions inside each other." );
		}
		if ( node.Op == "literal" ) return node.Literal;
		if ( node.Op == "read" )
		{
			if ( !_locals.ContainsKey( node.Name ) ) throw new Exception( "Missing local: " + node.Name );
			return _locals[node.Name];
		}
		if ( node.Op == "host" ) return Invoke( node, depth );
		if ( node.Op == "local" ) return CallLocal( node, depth );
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

	// Count without splitting or decoding twice. A malformed draft stops at the same point cap as SBGeometry.
	int GeometryCost( string text, bool polygon )
	{
		var n = 1;
		foreach ( var c in text )
			if ( c == ';' && ++n == SBGeometry.MaxPoints ) break;
		Spend( 24 * n ); // decoded XYZ doubles
		Work( 3 * n );
		if ( polygon ) Work( n * (n - 1) / 2 ); // simple-polygon edge tests
		return n;
	}

	void PointOutputCost( int count )
	{
		// Intermediate point strings (at most 29 characters) and their array, before joining.
		Spend( 32 + count * (8 + 16 + 2 * 29) );
		Work( 3 * count );
	}

	void SpatialCost( string name, List<SBValue> args )
	{
		if ( name.StartsWith( "path3." ) )
		{
			var polygon = name == "path3.area" || name == "path3.perimeter" || name == "path3.winding" || name == "path3.convex" || name == "path3.centroid";
			var n = GeometryCost( args[0].Text, polygon );
			if ( polygon || name == "path3.ascent" || name == "path3.catmull_rom" ) return;
			if ( name == "path3.bezier" )
			{
				// De Casteljau copies every coordinate and interpolates a shrinking row per level.
				Spend( 24 * n );
				Work( 3 * n + 3 * n * (n - 1) / 2 );
				return;
			}
			if ( name == "path3.reverse" ) { PointOutputCost( n ); return; }
			Spend( 8 * n ); // cumulative arc lengths
			Work( n );
			if ( name == "path3.resample" )
			{
				var count = SuperuserArgumentParser.ReadInteger( args[1].Text );
				if ( count >= 2 && count <= SBGeometry.MaxPoints ) PointOutputCost( (int)count );
			}
			return;
		}
		if ( !name.StartsWith( "bounds." ) ) return;
		foreach ( var arg in args )
		{
			if ( arg.Kind != "string" ) continue;
			var prism = arg.Text.StartsWith( "prism:" );
			var n = GeometryCost( arg.Text, prism );
			if ( prism && name == "bounds.translate" )
			{
				PointOutputCost( n );
				// SBGeometry.Prism decodes and validates the translated footprint again.
				Spend( 24 * n );
				Work( 3 * n + n * (n - 1) / 2 );
			}
		}
		if ( name == "bounds.corners" ) PointOutputCost( 8 );
	}

	// Charge data-dependent work not represented by the byte length of the arguments.
	void HelperCost( string name, List<SBValue> args )
	{
		if ( name == "zonecalc.point_in_any" || name == "zonecalc.nearest_zone" )
		{
			foreach ( var shape in SBDatasets.Fields( args[0].Text ) ) GeometryCost( shape, shape.StartsWith( "prism:" ) );
		}
		else if ( name.StartsWith( "zonecalc." ) && args.Count > 0 && args[0].Text.StartsWith( "prism:" ) ) GeometryCost( args[0].Text, true );
		else if ( name.StartsWith( "trajectory.platform_" ) ) GeometryCost( args[0].Text, false );
		else if ( name.EndsWith( "_array" ) || name == "trajectory.arc_points" || name == "zonecalc.tile_box" ) PointOutputCost( SBGeometry.MaxPoints );
		else if ( name == "bracket.swiss_pairings" || name == "ballot.irv_winner" || name == "teams.best_swap" ) Work( 1024 );
		else if ( name == "color.ensure_contrast" || name == "palette.surface_pair" || name == "inventory.carry_max" ) Work( 50 );
	}

	SBValue Invoke( SBNode node, int depth )
	{
		if ( --_calls < 0 ) throw new Exception( "Host call budget exceeded." );
		var args = new List<SBValue>( node.Children is null ? 0 : node.Children.Count );
		Dictionary<string, SBValue> named = null;
		if ( node.Children is not null )
		{
			foreach ( var child in node.Children )
			{
				var value = Evaluate( child, depth + 1 );
				if ( value.Kind == "nil" && child.Type == "string" ) value = new SBValue( "string", "" );
				if ( value.Kind == "nil" ) throw new Exception( "This call needs a value for " + child.Name + "." );
				if ( child.Key == "" ) args.Add( value );
				else (named ??= new Dictionary<string, SBValue>()).Add( child.Key, value );
			}
		}
		_site = node.Site;
		// Charge the digest workspace and UTF-8 copy even when a loop reuses the same input local.
		if ( node.Name == "text.hash" ) Spend( 1200 + args[0].Text.Length * 3 );
		SBValue result;
		if ( node.Library == 0 )
		{
			named ??= _emptyNames ??= new Dictionary<string, SBValue>();
			_host.Stack = _below + 2 * depth;
			result = _host.Call( node.Name, args, named );
		}
		else
		{
			var units = 0;
			foreach ( var arg in args ) units += arg.Text.Length;
			var scratch = node.Library == 7 || node.Library == 2 || node.Library == 6 || node.Library == 9
				|| node.Library == 12 || node.Library == 13 || node.Library == 15 || node.Library == 16
				|| node.Library == 17 || node.Name.StartsWith( "palette." );
			Spend( (scratch ? 1024 : 128) + units * (scratch || node.Library == 1 ? 6 : 3) );
			Work( 2 + units / 16 );
			if ( node.Library == 3 ) SpatialCost( node.Name, args );
			if ( node.Library >= 9 ) HelperCost( node.Name, args );
			if ( node.Name == "ease.bezier" ) Work( 48 ); // fixed bisection limit
			switch ( node.Library )
			{
				case 1: result = SBWords.Call( node.Name, args ); break;
				case 2: result = SBDatasets.Call( node.Name, args ); break;
				case 3: result = SBSpatialKit.Call( node.Name, args ); break;
				case 4: result = SBGameMath.Call( node.Name, args ); break;
				case 5: result = SBCalendar.Call( node.Name, args ); break;
				case 6: result = SBAnalytics.Call( node.Name, args ); break;
				case 7: result = SBHtml.Call( node.Name, args ); break;
				case 8: result = SBNoise.Call( node.Name, args ); break;
				case 9: result = SBQueueKit.Call( node.Name, args ); break;
				case 10: result = SBPalette.Call( node.Name, args ); break;
				case 11: result = SBHudMath.Call( node.Name, args ); break;
				case 12: result = SBRoundKit.Call( node.Name, args ); break;
				case 13: result = SBRoleplay.Call( node.Name, args ); break;
				case 14: result = SBKinematics.Call( node.Name, args ); break;
				case 15: result = SBSchedule.Call( node.Name, args ); break;
				case 16: result = SBChatTools.Call( node.Name, args ); break;
				case 17: result = SBMapKit.Call( node.Name, args ); break;
				case 18: result = SBBuildKit.Call( node.Name, args ); break;
				default: throw new Exception( "Unknown standard library operation." );
			}
		}
		if ( node.Type == "void" ) return null;
		var expected = node.Type == "segments" ? "array" : node.Type == "enum" ? "string" : node.Type;
		if ( result is null || !SBChecker.Matches( expected, result.Kind ) ) throw new Exception( "Unexpected result from " + node.Name + "." );
		Charge( result );
		if ( result.Kind == "string" && (node.Library != 0 || node.Name == "text.replace") )
			CheckComposition( result.Text, args );
		return result;
	}

	// Check each identity separately: carrying one real player ID must not authorize constructing
	// a second one. Formatting, packing and decoding may copy an intact ID from any input.
	void RequireOrigin( string text, int start, int length, List<SBValue> args, SBValue left, SBValue right )
	{
		if ( length != text.Length ) Spend( 16 + length * 2 );
		var id = text.Substring( start, length );
		var count = args is null ? 2 : args.Count;
		for ( var i = 0; i < count; i++ )
		{
			var source = args is null ? (i == 0 ? left.Text : right.Text) : args[i].Text;
			if ( source.Length < length ) continue;
			Work( 1 + source.Length / 16 );
			if ( source.IndexOf( id, System.StringComparison.OrdinalIgnoreCase ) >= 0 ) return;
		}
		throw new Exception( "Constructed Steam IDs are not permitted." );
	}

	void CheckComposition( string text, List<SBValue> args, SBValue left = null, SBValue right = null )
	{
		if ( !SBLexer.HasIdentity( text ) ) return;
		var digits = 0;
		for ( var i = 0; i <= text.Length; i++ )
		{
			if ( i < text.Length && text[i] >= '0' && text[i] <= '9' ) { digits++; continue; }
			if ( digits >= 17 ) RequireOrigin( text, i - digits, digits, args, left, right );
			digits = 0;
		}
		if ( !text.Contains( ':' ) ) return;
		// Steam2 and Steam3 identities can be shorter than 17 characters.
		for ( var form = 0; form < 2; form++ )
		{
			var prefix = form == 0 ? "steam_" : "[u:1:";
			var end = 0;
			while ( end < text.Length )
			{
				var start = text.IndexOf( prefix, end, System.StringComparison.OrdinalIgnoreCase );
				if ( start < 0 ) break;
				end = start + prefix.Length;
				while ( end < text.Length && (text[end] == ':' || text[end] >= '0' && text[end] <= '9') ) end++;
				RequireOrigin( text, start, end - start, args, left, right );
			}
		}
	}

	static bool Truth( SBValue value ) => value.Kind == "bool" && value.Text == "true";
	static SBValue Bool( bool value ) => new SBValue( "bool", value ? "true" : "false" );

	static double Numeric( SBValue value )
	{
		if ( value.HasNumber ) return value.ParsedNumber;
		if ( !SBChecker.Number( value.Kind ) || !SuperuserArgumentParser.IsNumber( value.Text ) ) throw new Exception( "Expected a number." );
		var n = SuperuserArgumentParser.ReadNumber( value.Text );
		if ( !double.IsFinite( n ) || Math.Abs( n ) > SuperuserArgumentParser.MaximumMagnitude ) throw new Exception( "Number out of range." );
		value.ParsedNumber = n;
		value.HasNumber = true;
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
			CheckComposition( joined, null, left, right );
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
