/// <summary>Resolve lexical names and statically authorize every host access, including dead branches.</summary>
public sealed class SBChecker
{
	public SBProgram Program;
	SBResult _result;
	Dictionary<string, SBSetting> _settings = new Dictionary<string, SBSetting>();
	List<SBNode> _matches;
	Dictionary<string, string> _types = new Dictionary<string, string>();
	Dictionary<string, string> _constants = new Dictionary<string, string>();
	List<string> _variables = new List<string>();
	HashSet<string> _permissions = new HashSet<string>();
	string _event;
	string _candidate;
	SBHandler _command;
	string _picker;
	bool _policy;
	bool _otherAction;
	bool _inLoop;
	int _folded;
	SBNode _function;
	Dictionary<string, SBNode> _functions;

	public SBChecker( SBProgram program, SBResult result )
	{
		Program = program;
		_result = result;
	}

	public void Capability( string name )
	{
		if ( name.StartsWith( "appearance." ) || name.StartsWith( "events.appearance." ) ) Program.NeedsAppearance = true;
		if ( !Program.Capabilities.Contains( name ) ) Program.Capabilities.Add( name );
	}

	public void Permission( SBToken site, string name )
	{
		if ( !SuperuserKey.IsValid( name ) || !name.Contains( "." ) ) throw new Exception( site.At + "Expected a qualified permission key." );
		if ( !_permissions.Add( name ) ) return;
		if ( _permissions.Count > 96 ) throw new Exception( site.At + "At most 96 permission keys are allowed." );
		Program.Permissions.Add( name );
	}

	public string Setting( SBToken site, string name )
	{
		if ( !_settings.ContainsKey( name ) ) throw new Exception( site.At + "Unknown setting: " + name + SBCompiler.Similar( name, _settings.Keys ) );
		Capability( "settings.read" );
		return _settings[name].Type;
	}

	public void Validate( List<SBNode> views )
	{
		foreach ( var key in Program.Permissions ) _permissions.Add( key );
		if ( Program.Settings.Count > 0 ) Capability( "settings.register" );
		foreach ( var setting in Program.Settings ) _settings.Add( "settings." + setting.Name, setting );
		if ( Program.Commands.Count > 0 ) Capability( "commands.register" );
		foreach ( var handler in Program.Commands ) Handler( handler, true );
		if ( Program.Capabilities.Contains( "commands.bulk" ) && Program.Capabilities.Contains( "bans.create" ) )
			throw new Exception( "1:1: A bulk module cannot call bans.ban, even in a separate command." );
		foreach ( var handler in Program.Events ) Handler( handler, false );
		foreach ( var handler in Program.Pickers.Values ) Handler( handler, false );
		_picker = null;
		var ui = new SBViewChecker( this );
		List<SBNode> menus = null;
		foreach ( var node in views )
		{
			try
			{
				if ( node.Name.StartsWith( "gui." ) )
				{
					if ( ui.InContainer ) throw new Exception( node.Site.At + "Close the admin view with ui.end() before declaring GUI surfaces." );
					Program.Gui.Add( this, node );
				}
				else if ( node.Name.StartsWith( "menu." ) || node.Name == "bind.key" )
				{
					menus ??= new List<SBNode>();
					menus.Add( node );
				}
				else ui.Add( node );
			}
			catch ( Exception error ) { SBCompiler.Report( _result, "error", error.Message ); }
		}
		ui.Finish();
		Program.Gui.Validate( Program );
		if ( menus is not null ) foreach ( var node in menus ) SBMenuCatalog.Check( this, node );
		foreach ( var pin in Program.Imports.Values ) if ( pin.EndsWith( "+" ) ) Program.RequireBuild( SBProgram.Platform );
		foreach ( var style in Program.Gui.Styles.Values )
			if ( style.ContainsKey( "line-height" ) || style.ContainsKey( "text-stroke" ) ) Program.RequireBuild( SBSurfaceCatalog.Build );
		Promises();
		// List bindings are declarations and can follow their consumers, even in a different file.
		if ( _matches is null ) return;
		foreach ( var key in _matches )
		{
			var setting = _settings["settings." + key.Name];
			if ( setting.ListUI == "" && setting.Catalog == "" )
				SBCompiler.Report( _result, "error", key.Site.At + "Bind this setting to a rule list or asset picker before using rule.matches." );
		}
	}

	void Promise( string key ) => SBProgram.Include( Program.Promises, key );

	void Promises()
	{
		foreach ( var id in Program.Imports.Keys ) if ( !Program.Needs.ContainsKey( id ) ) Program.Needs[id] = new List<string>();
		if ( Program.Requires != "" ) foreach ( var id in Program.Requires.Split( ',' ) )
			if ( !Program.Needs.ContainsKey( id ) ) Program.Needs[id] = new List<string>();
		foreach ( var reference in Program.SlotImports ) Program.Need( reference, "slot" );
		foreach ( var reference in Program.LabelImports ) Program.Need( reference, "label" );
		foreach ( var handler in Program.Events )
			if ( handler.Name.StartsWith( "hook:" ) ) Program.Need( handler.Name.Substring( 5 ), "emit" );
		foreach ( var key in Program.Exports ) Promise( "exports:" + key );
		foreach ( var key in Program.Labels ) Promise( "label:" + key );
		foreach ( var key in Program.Slots ) Promise( "slot:" + key );
		var collection = Program.Collection;
		if ( collection is null ) return;
		var prefix = "records:" + collection.Id + ":";
		Promise( prefix + collection.Scope + ":" + (collection.Spatial ? "true" : "false") );
		foreach ( var variant in collection.Variants )
			foreach ( var field in variant.Fields ) Promise( prefix + variant.Id + ":" + field.Id + ":" + field.Kind );
	}

	// Studio uses the same authorization predicate on an unfinished handler.
	public void Context( string eventName, bool command, string picker )
	{
		_event = eventName;
		_picker = picker;
		_command = command ? new SBHandler() : null;
		_policy = eventName.StartsWith( "props." ) || eventName.StartsWith( "wire." ) || eventName.StartsWith( "world." ) || eventName == "permissions";
	}

	void Handler( SBHandler handler, bool command )
	{
		_types.Clear();
		_constants.Clear();
		_variables.Clear();
		_functions = null;
		Context( command || handler.Picker is not null ? "" : handler.Name, false, handler.Picker );
		if ( command ) _command = handler;
		_candidate = _event == "appearance.applying" && handler.Args.Count > 0 ? handler.Args[0].Name : "";
		_otherAction = false;
		_inLoop = false;
		try
		{
			if ( _event.StartsWith( "appearance." ) && Program.RequiredAddons.Count == 0 )
				throw new Exception( handler.Site.At + "Declare the appearance provider in required_addons." );
			if ( handler.Gate != "" )
			{
				foreach ( var key in handler.Gate.Split( '&' ) )
					if ( _policy || SBGuiCatalog.ClientEvent( _event ) || _event.StartsWith( "editor." ) || _event.StartsWith( "preview." ) || _event.StartsWith( "contact." ) || Setting( handler.Site, "settings." + key ) != "bool" )
						throw new Exception( handler.Site.At + "Use when with a boolean setting and ordinary server handlers." );
			}
			if ( command )
			{
				if ( !handler.Perm.StartsWith( Program.Id + "." ) ) throw new Exception( handler.Site.At + "Use a command permission starting with '" + Program.Id + ".'." );
				Permission( handler.Site, handler.Perm );
				_types.Add( "caller", "player" );
				if ( handler.Bulk )
				{
					if ( !handler.Immunity ) throw new Exception( handler.Site.At + "Bulk commands require immunity: true." );
					foreach ( var arg in handler.Args )
						if ( arg.Optional || arg.Name == "confirm" ) throw new Exception( handler.Site.At + "Use required arguments only. Core reserves confirm for the bulk review code." );
					Capability( "commands.bulk" );
				}
			}
			else Capability( _picker is null ? "events." + handler.Name : "picker." + _picker );
			foreach ( var arg in handler.Args ) Define( handler.Site, arg.Name, arg.Type );
			Block( handler.Body );
			if ( handler.Bulk && handler.BulkAction == "" ) throw new Exception( handler.Site.At + "Select one supported player action for this bulk command." );
		}
		catch ( Exception error ) { SBCompiler.Report( _result, "error", error.Message ); }
	}

	void Define( SBToken site, string name, string type )
	{
		if ( _types.ContainsKey( name ) || name == "true" || name == "false" || name == "let" || name == "return" || name == "if" || name == "else" || name == "while"
			|| name == "settings" || name == "engine" || name == "chat" || name == "ui" || name == "kv" || name == "event" || name == "players" || name == "props"
			|| name == "maps" || name == "bans" || name == "timers" || name == "hasPerm" || name == "print" || (name == "msg" && type != "msg") )
			throw new Exception( site.At + "Reserved or repeated variable: " + name );
		if ( _types.Count >= 64 ) throw new Exception( site.At + "At most 64 local variables are allowed." );
		_types.Add( name, type );
	}

	void Function( SBNode node )
	{
		_functions ??= new Dictionary<string, SBNode>();
		if ( _functions.Count >= 8 || _functions.ContainsKey( node.Name ) || SBCatalog.Find( node.Name ) is not null )
			throw new Exception( node.Site.At + "Use up to eight unique local function names, not builtins." );
		Define( node.Site, node.Name, node.Type );
		_types.Remove( node.Name );
		// Separate lexical scope, shared compilation budget. Publish only after checking
		// the body: every call edge points strictly backwards and recursion is impossible.
		var scope = new SBChecker( Program, _result );
		scope._event = _event;
		scope._functions = _functions;
		scope._function = node;
		scope._folded = _folded;
		foreach ( var arg in node.Function.Args ) scope.Define( node.Site, arg.Name, arg.Type );
		scope.Block( node.Function.Body );
		_folded = scope._folded;
		_functions.Add( node.Name, node );
	}

	string LocalCall( SBNode node, SBNode declaration )
	{
		var args = declaration.Function.Args;
		if ( args.Count != node.Children.Count ) throw new Exception( node.Site.At + node.Name + " expects " + args.Count + " arguments." );
		for ( int i = 0; i < args.Count; i++ )
		{
			SBNode value = node.Children[i];
			if ( value.Key != "" || !Matches( args[i].Type, Infer( value ) ) )
				throw new Exception( value.Site.At + node.Name + " expects positional " + args[i].Name + ":" + args[i].Type + "." );
		}
		node.Op = "local";
		node.Function = declaration.Function;
		return declaration.Type;
	}

	void Branch( SBNode node, string type )
	{
		var outerLoop = _inLoop;
		if ( node.Op == "for" )
		{
			if ( type != "int" || Infer( node.Children[1] ) != "int" ) throw new Exception( node.Site.At + "A for range needs two integer bounds. Division returns a number; use an integer counter or text.integer(text.string(math.floor(n/2)))." );
			Define( node.Site, node.Name, "int" );
			_inLoop = true;
		}
		else
		{
			if ( type != "bool" ) throw new Exception( node.Site.At + "Conditions must be boolean." );
			if ( node.Op == "while" ) _inLoop = true;
		}
		Block( node.Body );
		if ( node.Otherwise is not null ) Block( node.Otherwise );
		if ( node.Op == "for" ) _types.Remove( node.Name );
		_inLoop = outerLoop;
	}

	void Block( List<SBNode> body )
	{
		var start = _variables.Count;
		var returned = false;
		var live = 0;
		for ( int i = 0; i < body.Count; i++ )
		{
			SBNode node = body[i];
			if ( node.Op == "fn" ) { Function( node ); continue; }
			if ( live != i ) body[live] = node;
			live++;
			if ( node.Op == "break" || node.Op == "continue" )
			{
				if ( !_inLoop ) throw new Exception( node.Site.At + node.Op + " requires an enclosing for or while loop." );
				continue;
			}
			if ( returned && _result is not null ) SBCompiler.Report( _result, "warning", node.Site.At + "This statement is unreachable after return." );
			if ( node.Op == "return" )
			{
				if ( _function is not null )
				{
					if ( !Matches( _function.Type, Infer( node.Children[0] ) ) )
						throw new Exception( node.Site.At + _function.Name + " must return " + _function.Type + "." );
				}
				else if ( _picker is not null )
				{
					var expected = _picker == "getItems" ? "items" : _picker == "filterItem" ? "bool" : _picker == "validateManualId" ? "validation" : "item";
					if ( Infer( node.Children[0] ) != expected ) throw new Exception( node.Site.At + _picker + " must return " + expected + "." );
				}
				returned = true;
				continue;
			}
			if ( node.Op == "call" )
			{
				Infer( node );
				if ( node.Op == "local" ) throw new Exception( node.Site.At + "The result of " + node.Name + " is not used. Store it with let or use it in an expression." );
				continue;
			}
			var type = Infer( node.Children[0] );
			if ( node.Op == "let" )
			{
				if ( type == "void" || type == "msg" ) throw new Exception( node.Site.At + "This expression cannot be stored." );
				Define( node.Site, node.Name, type );
				_variables.Add( node.Name );
				var value = Constant( node.Children[0] );
				if ( value is not null ) _constants[node.Name] = value;
			}
			else if ( node.Op == "set" )
			{
				if ( !_variables.Contains( node.Name ) ) throw new Exception( node.Site.At + "Assign only to a local declared with let." );
				if ( !Matches( _types[node.Name], type ) ) throw new Exception( node.Site.At + "Assignment changes the type of " + node.Name + "." );
				_constants.Remove( node.Name );
			}
			else Branch( node, type );
		}
		if ( live < body.Count ) body.RemoveRange( live, body.Count - live );
		while ( _variables.Count > start )
		{
			_constants.Remove( _variables[_variables.Count - 1] );
			_types.Remove( _variables[_variables.Count - 1] );
			_variables.RemoveAt( _variables.Count - 1 );
		}
	}

	public static bool Number( string type ) => type == "int" || type == "number";
	public static bool Text( string type ) => type == "string" || type == "enum" || type == "map" || type == "duration";
	static bool Scalar( string type ) => Number( type ) || Text( type ) || type == "bool";

	public static bool Matches( string expected, string type )
	{
		if ( expected == type ) return true;
		if ( expected == "number" ) return type == "int";
		if ( expected == "scalar" ) return Scalar( type );
		if ( expected == "string" ) return Text( type );
		if ( expected == "recipients" ) return type == "player" || type == "players";
		if ( expected == "message" ) return type == "segments" || type == "string";
		return false;
	}

	string Infer( SBNode node )
	{
		if ( node.Op == "literal" )
		{
			node.Literal = new SBValue( node.Type, node.Name );
			return node.Type;
		}
		if ( node.Op == "read" ) node.Type = Member( node );
		else if ( node.Op == "call" ) node.Type = Call( node );
		else if ( node.Op == "array" ) node.Type = ArrayType( node );
		else if ( node.Op == "record" )
		{
			if ( _picker is null ) throw new Exception( node.Site.At + "Records belong in picker declarations or callbacks." );
			var shape = "item";
			foreach ( var field in node.Children ) if ( field.Key == "ok" ) shape = "validation";
			Record( node, shape, false );
		}
		else if ( node.Op == "unary" )
		{
			var type = Infer( node.Children[0] );
			if ( node.Name == "!" ? type != "bool" : !Number( type ) ) throw new Exception( node.Site.At + "Wrong operand type for " + node.Name );
			node.Type = type;
		}
		else node.Type = Binary( node );
		return node.Type;
	}

	string ArrayType( SBNode node )
	{
		if ( _picker is not null )
		{
			foreach ( var child in node.Children )
			{
				var type = Infer( child );
				if ( type != "item" && type != "items" ) throw new Exception( child.Site.At + "Use picker items in this array." );
			}
			return "items";
		}
		var element = "";
		foreach ( var child in node.Children )
		{
			var type = Infer( child );
			if ( type == "segments" ) type = "segment";
			if ( type != "player" && type != "segment" && !Scalar( type ) ) throw new Exception( child.Site.At + "Nested collections are not allowed." );
			if ( element != "" && type != element ) throw new Exception( child.Site.At + "All array items must have the same type." );
			element = type;
		}
		if ( element == "player" ) return "players";
		if ( element == "segment" ) return "segments";
		return "array";
	}

	// Literal sources and computed records share a closed shape; only callbacks may compute field values.
	public void Record( SBNode node, string shape, bool literal )
	{
		if ( node.Op != "record" ) throw new Exception( node.Site.At + "Expected a " + shape + " record." );
		node.Type = shape;
		var id = false;
		var label = false;
		var ok = false;
		if ( shape == "meta" && node.Children.Count > 8 ) throw new Exception( node.Site.At + "Use up to eight metadata fields." );
		foreach ( var child in node.Children )
		{
			var key = child.Key;
			if ( key == "id" ) id = true;
			if ( key == "label" ) label = true;
			if ( key == "ok" ) ok = true;
			if ( shape == "item" && key == "meta" ) Record( child, "meta", literal );
			else if ( shape == "item" && key == "tags" )
			{
				if ( child.Op != "array" || child.Children.Count > 8 ) throw new Exception( child.Site.At + "Use an array of up to eight tags." );
				child.Type = "set";
				foreach ( var tag in child.Children ) Field( tag, "string", literal );
			}
			else
			{
				var type = shape == "meta" ? "string" : shape == "validation" ? (key == "ok" ? "bool" : key == "error" ? "string" : "")
					: shape == "tab" ? (key == "id" || key == "label" ? "string" : "") : SBPickerItem.Type( key );
				if ( type == "" || type == "set" ) throw new Exception( child.Site.At + "Unknown " + shape + " field: " + key );
				Field( child, type, literal );
			}
		}
		if ( shape == "validation" && !ok || (shape == "tab" || shape == "item") && (!id || !label) )
			throw new Exception( node.Site.At + (shape == "validation" ? "Missing ok." : "Supply both id and label.") );
	}

	void Field( SBNode node, string type, bool literal )
	{
		if ( literal && node.Op != "literal" || Infer( node ) != type )
			throw new Exception( node.Site.At + "Expected " + (literal ? "literal " : "") + type + "." );
	}

	string Member( SBNode node )
	{
		if ( node.Name.StartsWith( "settings." ) )
		{
			if ( _function is not null || SBGuiCatalog.ClientEvent( _event ) ) throw new Exception( node.Site.At + "GUI and local functions cannot read server settings." );
			if ( _event.StartsWith( "editor." ) ) throw new Exception( node.Site.At + "Editor callbacks cannot read server settings." );
			if ( _event.StartsWith( "preview." ) ) throw new Exception( node.Site.At + "Preview callbacks cannot read server settings." );
			if ( _picker is not null ) throw new Exception( node.Site.At + "Picker callbacks cannot read other settings." );
			node.Op = "host";
			return Setting( node.Site, node.Name );
		}
		var parts = node.Name.Split( '.' );
		var root = parts[0];
		if ( !_types.ContainsKey( root ) ) throw new Exception( node.Site.At + "Undeclared variable: " + root + SBCompiler.Similar( root, _types.Keys ) );
		var type = _types[root];
		if ( parts.Length == 1 ) return type;
		if ( SBGuiCatalog.ClientEvent( _event ) ) throw new Exception( node.Site.At + "Use local.name, local.rank or local.id in GUI handlers." );
		var field = parts[parts.Length - 1];
		if ( type == "appearance" || type == "source" )
		{
			var result = SBAppearanceInfo.FieldType( type, field );
			if ( parts.Length != 2 || result == "" ) throw new Exception( node.Site.At + "Unknown " + type + " field." );
			node.Op = "field";
			node.Name = field;
			node.Add( new SBNode( node.Site, "read", root ) { Type = type } );
			return result;
		}
		if ( type == "item" || type == "context" )
		{
			var result = type == "context" ? (field == "key" ? "string" : field == "selected" ? "set" : "") : SBPickerItem.Type( field );
			if ( type == "item" && parts.Length == 3 && parts[1] == "meta" ) result = "string";
			else if ( parts.Length != 2 || result == "" ) throw new Exception( node.Site.At + "Unknown picker field." );
			node.Op = "field";
			node.Name = node.Name.Substring( root.Length + 1 );
			node.Add( new SBNode( node.Site, "read", root ) { Type = type } );
			return result;
		}
		if ( type == "msg" && parts.Length == 2 )
		{
			if ( field != "sender" && field != "text" && field != "channel" && field != "segments" ) throw new Exception( node.Site.At + "Unknown chat message field." );
			node.Op = "host";
			node.Name = "msg." + field;
			Capability( "chat.read" );
			return field == "sender" ? "player" : field == "segments" ? "segments" : "string";
		}
		if ( field != "id" && field != "name" && field != "rank" ) throw new Exception( node.Site.At + "Unknown player field: " + field );
		if ( type == "msg" && parts.Length == 3 && parts[1] == "sender" )
		{
			Capability( "chat.read" );
			node.Add( new SBNode( node.Site, "host", "msg.sender" ) { Type = "player" } );
		}
		else if ( type == "player" && parts.Length == 2 ) node.Add( new SBNode( node.Site, "read", root ) { Type = "player" } );
		else throw new Exception( node.Site.At + "A player is required for this member." );
		node.Op = "host";
		node.Name = "player." + field;
		Capability( "players.read" );
		return "string";
	}

	// Track literal aliases for the identity guard only. Never substitute a variable for a required
	// literal (notably hasPerm), or fold a loop's initial value into subsequent iterations.
	string Constant( SBNode node )
	{
		if ( node.Op == "literal" ) return node.Name;
		if ( node.Op == "read" && _constants.ContainsKey( node.Name ) ) return _constants[node.Name];
		return node.Constant;
	}

	string Binary( SBNode node )
	{
		var left = node.Children[0];
		var right = node.Children[1];
		var a = Infer( left );
		var b = Infer( right );
		var op = node.Name;
		if ( op == "&&" || op == "||" )
		{
			if ( a == "bool" && b == "bool" ) return "bool";
		}
		else if ( op == "==" || op == "!=" )
		{
			if ( (Number( a ) && Number( b )) || (Text( a ) && Text( b )) || (a == b && (a == "bool" || a == "player")) ) return "bool";
		}
		else if ( Number( a ) && Number( b ) )
		{
			if ( op == "<" || op == "<=" || op == ">" || op == ">=" ) return "bool";
			return op != "/" && a == "int" && b == "int" ? "int" : "number";
		}
		else if ( op == "+" && Scalar( a ) && Scalar( b ) && (Text( a ) || Text( b )) )
		{
			var first = Constant( left );
			var second = Constant( right );
			if ( first is not null && second is not null )
			{
				var n = first.Length + second.Length;
				_folded += n;
				if ( n > SBVm.MaximumText || _folded > SBVm.MaximumMemory ) throw new Exception( node.Site.At + "Constant string budget exceeded." );
				var value = first + second;
				if ( SBLexer.HasIdentity( value ) ) throw new Exception( node.Site.At + "Hardcoded Steam IDs are not permitted." );
				if ( left.Op == "literal" && right.Op == "literal" )
				{
					node.Name = value;
					node.Op = "literal";
					node.Literal = new SBValue( "string", value );
					node.Children = null;
				}
				else node.Constant = value;
			}
			return "string";
		}
		throw new Exception( node.Site.At + "Invalid operands for " + op + ": " + a + " and " + b );
	}

	// Stored data a live view may read. Runtimes before live views have these calls, but refuse them in ui.query.
	static bool QueryRead( string name ) => name == "server.now" || name == "data.get" || name == "data.server"
		|| name == "db.get" || name == "db.has" || name == "db.count" || name == "db.id" || name == "db.find" || name == "db.next" || name == "db.top";

	public static bool Functional( SBSpec spec ) => spec.Context == "pure" || spec.Name.StartsWith( "math." ) || spec.Name.StartsWith( "text." );

	public bool Allowed( SBSpec spec )
	{
		var context = spec.Context;
		if ( _function is not null && !Functional( spec ) ) return false;
		if ( _event == "permissions" ) return spec.Name == "permission.declare";
		if ( SBGuiCatalog.ClientEvent( _event ) ) return SBGuiCatalog.Allows( spec.Name, _event );
		if ( context == "exports" ) return _event == "exports.request" || _event == "exports.requestFor";
		if ( context == "gui.both" ) context = "any";
		if ( context == "pure" ) return true;
		if ( context == "page" ) return _event == "join" || _command is not null;
		if ( context == "http" ) return _event == "start" || _command is not null;
		if ( spec.Name == "pages.trusted" && _event == "ui.query" ) return true;
		if ( _event.StartsWith( "preview." ) ) return SBPreviewCatalog.Allows( spec.Name )
			&& (context != "preview.stream" && context != "preview.frame" || _event == context);
		if ( _event == "ui.query" )
		{
			var name = spec.Name;
			return context == "ui.query" || name == "archive.id" || name == "archive.size" || SBArchiveCatalog.Metadata( name ) || name.StartsWith( "math." ) || name.StartsWith( "text." ) || name.StartsWith( "ranks." )
				|| name.StartsWith( "people." ) || name == "ledger.get" || name == "ledger.count" || name == "ledger.key" || name == "kv.get"
				|| name == "buffer.at" || name == "buffer.time" || name == "buffer.count" || name == "metrics.ping" || name == "metrics.packetLoss" || name == "metrics.tickRate" || name == "server.clock"
				|| QueryRead( name ) || name == "peers.host" || name == "appearance.get" || name == "appearance.sources" || name == "appearance.at" || name == "appearance.count";
		}
		if ( _event == "stop" )
		{
			var name = spec.Name;
			return name.StartsWith( "data." ) || name.StartsWith( "db." ) || name.StartsWith( "kv." )
				|| name.StartsWith( "buffer." ) || name.StartsWith( "math." ) || name.StartsWith( "text." )
				|| name == "server.now" || name == "server.clock";
		}
		if ( context == "combat.batch" ) return _event == "combat.batch";
		if ( context == "combat.summary" ) return _event == "combat.summary";
		if ( _event == "label.resolve" ) return context == _event || spec.Name == "styles.get" || spec.Name == "people.sessions" || spec.Name.StartsWith( "ranks." )
			|| spec.Name.StartsWith( "math." ) || spec.Name.StartsWith( "text." );
		if ( _event == "appearance.applying" ) return context == _event || spec.Name == "people.hasPerm" || spec.Name == "logs.record"
			|| spec.Name == "kv.get" || spec.Name == "ledger.get" || spec.Name == "ledger.count" || spec.Name == "ledger.key"
			|| spec.Name == "server.now" || spec.Name.StartsWith( "math." ) || spec.Name.StartsWith( "text." );
		if ( _event == "grip.input" ) return context == "grip.input" || spec.Name == "people.hasPerm" || spec.Name == "hooks.emit"
			|| spec.Name.StartsWith( "math." ) || spec.Name.StartsWith( "text." );
		if ( _event.StartsWith( "editor." ) ) return context == "editor" || context == _event
			|| context == "editor.input" && (_event == "editor.open" || _event == "editor.shortcut")
			|| context == "editor.change" && _event != "editor.render"
			|| spec.Name.StartsWith( "math." ) || spec.Name.StartsWith( "text." );
		if ( _picker is not null ) return context == "picker" || spec.Name.StartsWith( "math." ) || spec.Name.StartsWith( "text." )
			|| _picker == "getItems" && (spec.Name == "people.count" || spec.Name == "people.at");
		if ( SBCatalog.Activity( _event ) ) return context == "activity" || spec.Name.StartsWith( "math." ) || spec.Name.StartsWith( "text." );
		if ( _event.StartsWith( "contact." ) ) return context == "contact" || context == _event || spec.Name == "game.jailed"
			|| spec.Name.StartsWith( "math." ) || spec.Name.StartsWith( "text." ) || (context == "any" && spec.Name.StartsWith( "records." ));
		// Physics and wire callbacks can run many times per tick. Only pure helpers and the
		// handler's own policy effects are available, not timers, logs, storage or messaging.
		if ( context == "any" ) return !_policy || spec.Name.StartsWith( "math." ) || spec.Name.StartsWith( "text." );
		if ( context == "command" ) return _command is not null;
		if ( context == "motion.tick" || context == "motion.sample" ) return _event == context;
		if ( context == "chat" ) return _event == "chat.send";
		if ( context == "cancel" ) return SBCatalog.Cancellable( _event );
		if ( context == "rule" ) return _policy && _event != "props.configure" && _event != "props.presets";
		if ( context == "rate" ) return _event == "props.batch" || _event == "props.tool";
		return _policy && context == _event;
	}

	static string Literal( SBNode node, string label )
	{
		if ( node.Site.Kind != "string" || node.Op != "literal" ) throw new Exception( node.Site.At + "A literal " + label + " is required." );
		return node.Name;
	}

	void PolicyCall( SBNode node )
	{
		var name = node.Name;
		var args = node.Children;
		if ( name == "rule.matches" || name == "presets.set" )
		{
			var key = args[name == "rule.matches" ? 0 : 1];
			var local = "settings." + Literal( key, "local setting key" );
			if ( !_settings.ContainsKey( local ) ) throw new Exception( key.Site.At + "Unknown setting: " + key.Name );
			if ( name == "presets.set" ) return;
			var mode = Literal( args[2], "match mode" );
			if ( mode != "tool" && mode != "exempt" && mode != "path" && mode != "prefab" && mode != "exact" )
				throw new Exception( args[2].Site.At + "Use tool, exempt, path, prefab or exact." );
			_matches ??= new List<SBNode>();
			_matches.Add( key );
			Capability( "settings.read" );
		}
		else if ( name == "permission.declare" || name == "ownership.diagnostics" )
		{
			if ( _inLoop ) throw new Exception( node.Site.At + "Declare permissions and diagnostics outside loops." );
			var key = Literal( args[0], "permission" );
			if ( !key.StartsWith( Program.Id + "." ) ) throw new Exception( args[0].Site.At + "Use this module's permission namespace." );
			Permission( args[0].Site, key );
			if ( name == "ownership.diagnostics" )
			{
				if ( Program.DiagnosticsPermission != "" ) throw new Exception( node.Site.At + "Use one diagnostics permission per module." );
				Program.DiagnosticsPermission = key;
				return;
			}
			var rank = Literal( args[3], "default rank" );
			if ( rank != "" && rank != "player" && rank != "moderator" && rank != "admin" )
				throw new Exception( args[3].Site.At + "Use player, moderator, admin or an empty default rank." );
			Program.PermissionRanks ??= new Dictionary<string, string>();
			if ( Program.PermissionRanks.ContainsKey( key ) ) throw new Exception( args[0].Site.At + "Repeated permission declaration: " + key );
			Program.PermissionRanks.Add( key, rank );
		}
		else if ( _event == "props.configure" )
		{
			var selector = args[name == "ownership.expire" ? 1 : 0];
			if ( selector.Op != "literal" ) return;
			var value = selector.Name;
			if ( name == "ownership.guard" && value != "physgun" && value != "tool" && value != "use" && value != "damage"
				|| name == "ownership.share" && value != "all" && value != "physgun" && value != "tool" && value != "use"
				|| name == "ownership.expire" && value != "unlock" && value != "remove"
				|| name == "physics.ghost" && value != "spawn" && value != "held" && value != "thrown"
				|| name == "physics.limit" && value != "awake" && value != "speed"
				|| name == "physics.watch" && value != "impact" && value != "transfer" && value != "overlap" )
				throw new Exception( selector.Site.At + "Unknown option for " + name + ": " + value );
		}
	}

	void CommandCall( SBNode node, SBSpec spec )
	{
		var name = spec.Name;
		if ( name == "command.reject" || name == "people.mayAct" || name == "session.includes" || name == "styles.mayAssign" ) return;
		if ( name == "evidence.count" || name == "evidence.find" || name == "evidence.field" || name == "presets.current" || name == "combat.catalog" ) return;
		SBProgram.Include( _command.ReviewOperations, name );
		if ( name == "chat.private" )
		{
			var target = node.Children[0];
			var direct = false;
			foreach ( var arg in _command.Args )
				if ( target.Op == "read" && target.Name == arg.Name && arg.Type == "player" && !arg.Optional && !arg.HasDefault ) direct = true;
			if ( !direct || _inLoop || _command.SendsPrivate ) throw new Exception( node.Site.At + "Send one private message to a required player argument outside loops." );
			_command.SendsPrivate = true;
		}
		if ( _command.ObservationAction != "" ) throw new Exception( node.Site.At + "Do not combine journaled actions with other command effects." );
		if ( SBCatalog.JournalOperation( name ) || name == "archive.open" )
		{
			if ( _inLoop || _otherAction || _command.WritesStyle || _command.WritesStats || _command.PropAction != "" || _command.SessionAction != "" )
				throw new Exception( node.Site.At + "Use one journaled action outside loops, without other command effects." );
			if ( SBCatalog.TargetOperation( name ) )
			{
				var input = node.Children[0];
				var direct = false;
				foreach ( var arg in _command.Args )
					if ( input.Op == "read" && input.Name == arg.Name && arg.Type == "player" && !arg.Optional && !arg.HasDefault ) direct = true;
				if ( !_command.Immunity || !direct ) throw new Exception( node.Site.At + "Use immunity: true and pass a required player argument directly." );
			}
			_command.ObservationAction = name;
			return;
		}
		if ( name.StartsWith( "stats." ) && name != "stats.expose" && name != "stats.publish" )
		{
			if ( spec.Result != "void" )
			{
				if ( Literal( node.Children[0], "catalog" ) != "weapons" ) throw new Exception( node.Site.At + "Unknown stat catalog." );
				return;
			}
			if ( _inLoop || _otherAction || _command.WritesStyle || _command.PropAction != "" || _command.SessionAction != "" )
				throw new Exception( node.Site.At + "Stage a stat change outside loops, without other command effects." );
			_command.WritesStats = true;
			return;
		}
		if ( _command.WritesStats ) throw new Exception( node.Site.At + "Do not combine stat changes with other command effects." );
		if ( _command.WritesStyle || name == "styles.set" && (_inLoop || _otherAction || _command.PropAction != "" || _command.SessionAction != "") )
			throw new Exception( node.Site.At + "Use one style write outside loops, without other command effects." );
		if ( name == "styles.set" ) { _command.WritesStyle = true; return; }
		if ( name == "session.hud" )
		{
			if ( _inLoop || _command.SessionAction != "session.start" ) throw new Exception( node.Site.At + "Use session.hud after session.start, outside loops." );
			return;
		}
		if ( _command.SessionAction != "" ) throw new Exception( node.Site.At + "Only one group mutation per command." );
		if ( name.StartsWith( "session." ) )
		{
			if ( _inLoop || _otherAction || _command.PropAction != "" ) throw new Exception( node.Site.At + "Use one group mutation outside loops, without other command effects." );
			if ( name != "session.end" )
			{
				var target = node.Children[0];
				if ( !_command.Immunity || _command.Args.Count != 1 || _command.Args[0].Optional || target.Op != "read" || _command.Args[0].Name != target.Name )
					throw new Exception( node.Site.At + "Use immunity: true and one required player argument passed directly." );
			}
			else if ( _command.Args.Count != 0 ) throw new Exception( node.Site.At + "A session.end command takes no arguments." );
			_command.SessionAction = name;
			return;
		}
		var ownership = name.StartsWith( "ownership." );
		if ( _command.PropAction != "" || (ownership && (_otherAction || _inLoop)) )
			throw new Exception( node.Site.At + "Use a single ownership action outside loops, without other command effects." );
		if ( !ownership )
		{
			_otherAction = true;
			return;
		}
		if ( (name == "ownership.remove" || name == "ownership.freeze") && !_command.Immunity )
			throw new Exception( node.Site.At + name + " requires immunity: true." );

		// Bind the exact arguments that passed the dispatcher's checks, never a replacement
		// player, computed confirmation, defaulted category or hidden access upgrade.
		var args = _command.Args;
		var grant = name == "ownership.grant";
		if ( grant && args.Count == 1 )
		{
			if ( Literal( node.Children[1], "access" ) != "all" ) throw new Exception( node.Site.At + "Use all or an explicit access argument." );
		}
		else if ( args.Count != spec.Types.Count ) throw new Exception( node.Site.At + "Declare exactly the arguments for " + name + "." );
		for ( var i = 0; i < args.Count; i++ )
		{
			var arg = args[i];
			var input = node.Children[i];
			if ( input.Op != "read" || input.Name != arg.Name || arg.HasDefault || (arg.Optional && !(name == "ownership.removeCategory" && i == 2))
				|| (arg.Type != spec.Types[i] && !(grant && i == 1 && arg.Type == "enum")) )
				throw new Exception( input.Site.At + "Pass each command argument directly, in order, without defaults." );
		}
		_command.PropAction = name;
	}

	string Storage( SBNode node, SBSpec spec )
	{
		var name = spec.Name;
		var args = node.Children;
		var schema = Program.Data;
		if ( name == "sync.set" || name == "sync.setFor" )
		{
			var key = args[args.Count - 2];
			var literal = Constant( key );
			if ( literal is not null && (schema.Player.ContainsKey( literal ) || schema.Server.ContainsKey( literal )) )
				throw new Exception( key.Site.At + "Transient keys must not shadow declared data fields." );
			return spec.Result;
		}
		string scope;
		int index;
		if ( name.StartsWith( "db." ) )
		{
			scope = Literal( args[0], "table name" );
			if ( !schema.Tables.ContainsKey( scope ) ) throw new Exception( args[0].Site.At + "Unknown table: " + scope + SBCompiler.Similar( scope, schema.Tables.Keys ) );
			index = spec.Keys.IndexOf( "column" );
			if ( index < 0 ) return spec.Result;
		}
		else
		{
			scope = name.EndsWith( ".server" ) || name.EndsWith( "Server" ) ? "server" : "player";
			index = spec.Keys.IndexOf( "field" );
		}
		var keyNode = args[index];
		var keyName = Literal( keyNode, spec.Keys[index] + " name" );
		var field = schema.Field( scope, keyName );
		if ( field is null )
		{
			var fields = scope == "player" ? schema.Player : scope == "server" ? schema.Server : schema.Tables[scope];
			throw new Exception( keyNode.Site.At + "Unknown " + scope + " field: " + keyName + SBCompiler.Similar( keyName, fields.Keys ) );
		}
		if ( name.StartsWith( "sync." ) && !schema.Visible( scope, keyName ) )
			throw new Exception( keyNode.Site.At + "Only @sync fields can be read by the client." );
		if ( name.StartsWith( "data.add" ) && !Number( field.Kind ) )
			throw new Exception( keyNode.Site.At + "Addition requires a numeric field." );
		if ( args.Count > index + 1 && spec.Types[index + 1] == "any" )
		{
			var value = args[index + 1];
			if ( !Matches( field.Kind, value.Type ) ) throw new Exception( value.Site.At + keyName + " expects " + field.Kind + "." );
			if ( value.Op == "literal" && value.Name.Length > SBDataField.MaximumText ) throw new Exception( value.Site.At + "Data values hold at most 512 characters." );
		}
		return spec.Result == "any" ? field.Kind : spec.Result;
	}

	public static SBSpec Overload( SBSpec spec, string eventName )
	{
		if ( spec.Context != "gui.both" || !SBGuiCatalog.ClientEvent( eventName ) ) return spec;
		return new SBSpec( spec.Name, "surface:string", "void", "gui", "Show or hide this module's surface locally." ) { Since = spec.Since };
	}

	string Call( SBNode node )
	{
		var name = node.Name;
		var dot = name.IndexOf( '.' );
		if ( dot > 0 && _event == "chat.send" )
		{
			var receiver = name.Substring( 0, dot );
			if ( _types.ContainsKey( receiver ) && _types[receiver] == "msg" ) name = "msg" + name.Substring( dot );
			else if ( receiver == "msg" ) throw new Exception( node.Site.At + "Use the chat message argument as receiver." );
		}
		if ( _functions is not null && _functions.ContainsKey( name ) ) return LocalCall( node, _functions[name] );
		if ( _function is not null && name == _function.Name ) throw new Exception( node.Site.At + "Local functions cannot recurse." );
		var spec = SBCatalog.Find( name );
		if ( spec is null ) throw new Exception( node.Site.At + "Call not available in this context: " + name + SBCompiler.Suggest( name, "call" ) );
		if ( !Allowed( spec ) ) throw new Exception( node.Site.At + "Call not available in this context: " + name + (_function is null ? "" : ". Local functions must be pure; pass in host values as arguments.") );
		Program.RequireBuild( spec.Since );
		if ( _event == "ui.query" && QueryRead( name ) ) Program.RequireBuild( SBProgram.LiveViews );
		spec = Overload( spec, _event );
		var position = 0;
		var supplied = 0;
		foreach ( var child in node.Children )
		{
			var index = child.Key == "" ? position++ : spec.Keys.IndexOf( child.Key );
			if ( index < 0 || index >= spec.Keys.Count || (index < spec.Positional) != (child.Key == "") || (supplied & (1 << index)) != 0 )
				throw new Exception( child.Site.At + "Invalid or repeated argument to " + name + "." );
			supplied |= 1 << index;
			var type = Infer( child );
			var expected = spec.Types[index];
			if ( expected == "any" ) expected = "scalar";
			if ( expected == "duration" && type == "string" && child.Op == "literal" && SuperuserDuration.Parse( child.Name ) is not null ) continue;
			if ( !Matches( expected, type ) ) throw new Exception( child.Site.At + name + " requires " + expected + " for " + spec.Keys[index] + "." );
		}
		for ( var i = 0; i < spec.Keys.Count; i++ )
			if ( spec.Required[i] && (supplied & (1 << i)) == 0 ) throw new Exception( node.Site.At + "Missing " + spec.Keys[i] + " for " + name + "." );
		node.Library = spec.Library;
		if ( spec.Context == "combat.batch" || spec.Context == "combat.summary" )
		{
			var field = node.Children[1];
			var known = field.Op != "literal";
			if ( !known ) foreach ( var option in SBStudioChoices.Options( name, "field" ).Split( ' ' ) ) if ( option == field.Name ) known = true;
			if ( !known ) throw new Exception( field.Site.At + name + " has no field " + field.Name + "." );
		}
		if ( name == "gui.image" ) Capability( "domain:" + Program.Gui.Image( node.Children[0] ) );
		if ( name == "gui.push" || name == "gui.pushAll" ) Program.Gui.TrackPush( node );
		if ( name == "game.property" ) SBMenuCatalog.Property( this, node );
		if ( name == "stats.expose" ) SBPublicStore.Check( this, node );
		if ( name == "gui.schema" || name == "gui.preset" || name == "gui.gate" || name == "gui.template" )
		{
			if ( _event != "gui.open" ) throw new Exception( node.Site.At + "Declare " + name + " in gui.open." );
			if ( name == "gui.gate" ) Program.Gui.Gate( node );
			else if ( name == "gui.template" ) Program.Gui.Template( node );
			else (Program.Gui.Designs ??= new SBDesignSchema { Module = Program.Id, Version = Program.Version }).Declare( node );
		}
		if ( name == "gui.edit" && _event != "gui.click" && _event != "gui.change" && _event != "gui.drag" && _event != "gui.submit" )
			throw new Exception( node.Site.At + "Only edit a document in response to a workbench gesture." );
		if ( _command is not null && _command.Bulk ) SBBulkPolicy.Check( _command, spec, node.Site );
		if ( spec.Context == "http" || name == "ui.web_view" || name == "pages.website" )
		{
			var grant = spec.Context == "http" ? "http.read" : "ui.web_view";
			if ( !Program.Grants.Contains( grant ) ) throw new Exception( node.Site.At + "Missing manifest permission: " + grant );
			var url = node.Children[0];
			var domain = url.Op == "literal" ? SBWebPolicy.DocumentHost( url.Name ) : "";
			if ( domain != "" ) Capability( "domain:" + domain );
			else if ( spec.Context != "http" && url.Op == "host" && url.Name.StartsWith( "settings." ) ) Capability( "domain:configured" );
			else throw new Exception( url.Site.At + "Use a literal public HTTPS URL of at most 512 bytes without a query or fragment, or a direct page URL setting." );
			Capability( grant );
		}
		if ( name.StartsWith( "appearance." ) && Program.RequiredAddons.Count == 0 )
			throw new Exception( node.Site.At + "Declare the appearance provider in required_addons." );
		if ( name == "appearance.limit" && (node.Children[0].Op != "read" || node.Children[0].Name != _candidate) )
			throw new Exception( node.Site.At + "Pass the current appearance event's player directly." );
		if ( spec.Context == "grip.input" )
		{
			if ( _inLoop ) throw new Exception( node.Site.At + "Use grip actions outside loops." );
			if ( name == "grip.hold" || name == "grip.pin" )
			{
				var key = Literal( node.Children[0], "permission" );
				if ( !key.StartsWith( Program.Id + "." ) ) throw new Exception( node.Site.At + "Use a local grip permission." );
				Permission( node.Site, key );
			}
			if ( name == "grip.pull" )
			{
				var local = Literal( node.Children[0], "local command" );
				var found = false;
				foreach ( var command in Program.Commands ) if ( command.Name == local && command.SessionAction == "session.start" ) found = true;
				if ( !found ) throw new Exception( node.Site.At + "Select a local session.start command." );
			}
		}
		if ( name == "logs.open" ) _command.OpensLogs = true;
		if ( spec.Context == "command" && _command is not null ) CommandCall( node, spec );
		else if ( _policy && spec.Context != "any" ) PolicyCall( node );
		if ( name == "hasPerm" || name == "people.hasPerm" || name == "people.mayAct" || name == "evidence.alert" || name == "evidence.problem" )
		{
			var key = node.Children[name == "people.hasPerm" || name == "people.mayAct" ? 1 : 0];
			if ( key.Site.Kind != "string" || key.Op != "literal" ) throw new Exception( key.Site.At + "A literal permission is required." );
			if ( !key.Name.StartsWith( Program.Id + "." ) ) throw new Exception( key.Site.At + "Use this module's permission namespace." );
			Permission( key.Site, key.Name );
		}
		if ( name.StartsWith( "addons." ) || name == "game.require" )
		{
			var arg = node.Children[0];
			if ( arg.Site.Kind != "string" || arg.Op != "literal" ) throw new Exception( arg.Site.At + "A literal dependency is required." );
			var pin = arg.Name;
			if ( name == "game.require" )
			{
				if ( !SuperuserKey.IsValid( pin ) || Program.Game != "" && Program.Game != pin ) throw new Exception( arg.Site.At + "Use one game ID." );
				Program.Game = pin;
				Capability( "game:" + pin );
			}
			else if ( name == "addons.is_installed" )
			{
				if ( !SBRequirements.IsIdent( pin ) ) throw new Exception( arg.Site.At + "Use a literal addon ident such as org.addon." );
			}
			else
			{
				if ( !SBRequirements.IsPin( pin ) ) throw new Exception( arg.Site.At + "Choose a versioned export from addons. in Studio." );
				var required = name == "addons.matches" || name == "addons.require";
				Program.Addons[pin] = required || Program.Addons.ContainsKey( pin ) && Program.Addons[pin];
				if ( Program.Addons.Count > 16 ) throw new Exception( arg.Site.At + "Use at most 16 addon exports." );
				if ( required ) Program.Capabilities.Remove( "optional:" + pin );
				Capability( (Program.Addons[pin] ? "requires:" : "optional:") + pin );
			}
		}
		var import = name == "hooks.read" || name == "hooks.send" || name == "exports.call" || name == "exports.callFor" || name == "exports.has";
		if ( import || name == "hooks.emit" || name == "hooks.player" || name == "label.show" || name == "exports.answer" )
		{
			var key = node.Children[0];
			if ( key.Op != "literal" || key.Site.Kind != "string" ) throw new Exception( key.Site.At + "Use a literal hook name." );
			if ( name == "hooks.player" ) SBHooks.ImportLabel( Program, key.Name, key.Site.At );
			else if ( import )
			{
				SBHooks.Import( Program, key.Name, true, key.Site.At );
				var kind = name == "hooks.read" ? "emit" : name == "exports.call" ? "answer" : name == "exports.callFor" ? "answerFor" : "exports";
				Program.Need( key.Name, kind );
			}
			else if ( !Program.Exports.Contains( key.Name ) )
			{
				if ( key.Name.Length > 48 || !SuperuserKey.IsValid( key.Name ) || Program.Exports.Count >= 16 ) throw new Exception( key.Site.At + "Use up to 16 named hooks, 48 characters each." );
				Program.Exports.Add( key.Name );
				Capability( "exports:" + key.Name );
			}
			if ( name == "label.show" && !Program.Labels.Contains( key.Name ) ) Program.Labels.Add( key.Name );
			if ( name == "hooks.emit" ) Promise( "emit:" + key.Name );
			if ( name == "exports.answer" ) Promise( (_event == "exports.requestFor" ? "answerFor:" : "answer:") + key.Name );
		}
		if ( name == "logs.open" )
		{
			var input = node.Children[0];
			var direct = false;
			foreach ( var arg in _command.Args )
				if ( input.Op == "read" && input.Name == arg.Name && arg.Type == "player" && !arg.Optional && !arg.HasDefault ) direct = true;
			if ( !direct || _inLoop ) throw new Exception( input.Site.At + "Open logs for a required player argument directly, outside loops." );
		}
		if ( name == "logs.record" )
		{
			var key = node.Children[0];
			if ( key.Op != "literal" || key.Site.Kind != "string" || key.Name.Length > 32 || !SBParser.IsId( key.Name ) )
				throw new Exception( key.Site.At + "Use a literal event key of up to 32 lowercase letters, digits, underscores or hyphens, starting with a letter." );
		}
		if ( name == "print" ) Capability( "console.print" );
		else if ( name == "hasPerm" ) Capability( "permissions.read" );
		else if ( name.StartsWith( "kv." ) ) Capability( "storage.kv" );
		else if ( name == "bans.ban" ) Capability( "bans.create" );
		else if ( name.StartsWith( "tag." ) ) Capability( "tag:" + name.Substring( 4 ) );
		else if ( spec.Context != "pure" ) Capability( name );
		node.Op = "host";
		node.Name = name;
		if ( name.StartsWith( "data." ) || name.StartsWith( "db." ) || name.StartsWith( "sync." ) ) return Storage( node, spec );
		return spec.Result;
	}
}
