/// <summary>Parse declarations first so settings, UI targets and command handlers can span files in any order.</summary>
public sealed class SBParser : SBReader
{
	SBResult _result;
	string _source;
	HashSet<string> _editorEvents;
	SBProgram _program = new SBProgram();
	List<SBNode> _views = new List<SBNode>();
	Dictionary<string, SBToken> _settings = new Dictionary<string, SBToken>();
	HashSet<string> _commands = new HashSet<string>();

	public SBParser( string source, SBResult result )
	{
		_source = source;
		Tokens = new SBLexer( source ).Scan();
		_result = result;
	}

	public static bool IsId( string id ) => SuperuserKey.IsValid( id ) && id.Length <= 48 && !id.Contains( "." );

	// The client receives only complete editor handlers, never the module's other code.
	// Recheck the same capability rules even for a malformed projection from a remote host.
	public List<SBHandler> EditorHandlers()
	{
		_program.Collection = new SBRecordSchema { Spatial = true };
		while ( Here.Kind != "eof" )
		{
			Need( "on" );
			Event();
			if ( !_program.Events[_program.Events.Count - 1].Name.StartsWith( "editor." ) ) throw new Exception( "Only editor events are allowed." );
		}
		new SBChecker( _program, null ).Validate( _views );
		return _program.Events;
	}

	public SBProgram Parse()
	{
		Module();
		Take( ";" );
		while ( Here.Kind != "eof" )
		{
			var begin = Index;
			try
			{
				if ( Take( "settings" ) ) Settings();
				else if ( Take( "when" ) ) Gate();
				else if ( Take( "command" ) ) Command();
				else if ( Take( "on" ) ) Event();
				else if ( Take( "picker" ) ) Picker();
				else if ( Code == "ui" || Code == "chat" ) View();
				else throw new Exception( Here.At + "Expected settings, command, on, picker callback or an approved UI declaration." );
				Take( ";" );
			}
			catch ( Exception error )
			{
				SBCompiler.Report( _result, "error", error.Message );
				if ( _result.Diagnostics.Count >= SBCompiler.MaximumDiagnostics ) return null;
				// Resume only at the next top-level declaration, never inside a damaged handler.
				Index = begin;
				var braces = 0;
				while ( Here.Kind != "eof" )
				{
					var code = Code;
					if ( Index > begin && braces == 0 && (code == "command" || code == "settings" || code == "when" || code == "on" || code == "picker" || code == "ui" || code == "chat") ) break;
					if ( code == "{" ) braces++;
					if ( code == "}" && braces > 0 ) braces--;
					Index++;
				}
			}
		}
		new SBChecker( _program, _result ).Validate( _views );
		if ( _program.Capabilities.Count > 256 ) throw new Exception( Tokens[1].At + "At most 256 capabilities fit a registry listing." );
		foreach ( var capability in _program.Capabilities )
			if ( capability.Length > 176 ) throw new Exception( Tokens[1].At + "Capability exceeds 176 characters. Use a shorter domain or identifier." );
		// A string can become a list in a later UI declaration. Validate its final kind once,
		// without first applying the shorter free-text limit to a comma-separated default.
		foreach ( var item in _program.Settings )
		{
			try { item.Default = item.Definition( _program.Id ).Default; }
			catch ( Exception error ) { SBCompiler.Report( _result, "error", _settings[item.Name].At + error.Message ); }
		}
		return _program;
	}

	void Module()
	{
		Need( "module" );
		var id = Read( "string" );
		if ( !SBCompiler.LegalId( id ) )
			throw new Exception( Tokens[1].At + "Use a non-reserved lowercase module id of up to 48 characters." );
		_program.Id = id;
		_program.Title = id;
		Need( "{" );
		var fields = new HashSet<string>();
		while ( !Take( "}" ) )
		{
			var site = Here;
			var key = Read( "word" );
			if ( !fields.Add( key ) ) throw new Exception( site.At + "Duplicate metadata: " + key );
			Need( ":" );
			switch ( key )
			{
				case "title": _program.Title = Label( 128, true ); break;
				case "author": _program.Author = Label( 128, false ); break;
				case "description": _program.Description = Label( 1024, false ); break;
				case "changelog": _program.Changelog = Label( 1024, false ); break;
				case "enabled": _program.Enabled = Boolean(); break;
				case "sidebar": _program.Sidebar = Boolean(); break;
				case "version":
					_program.Version = Read( "string" );
					var parts = _program.Version.Split( '.' );
					if ( parts.Length != 3 ) throw new Exception( site.At + "Expected version major.minor.patch." );
					foreach ( var part in parts )
						if ( part.Length > 6 || !SuperuserSteamId.IsDigits( part ) || (part.Length > 1 && part[0] == '0') )
							throw new Exception( site.At + "Version numbers must be 0–999999 without leading zeros." );
					break;
				case "permissions":
					Need( "[" );
					if ( Take( "]" ) ) break;
					do
					{
						var grant = Read( "string" );
						if ( grant != "ui.web_view" && grant != "http.read" || !_program.Grants.Add( grant ) )
							throw new Exception( site.At + "Unknown or duplicate manifest permission." );
					} while ( Take( "," ) );
					Need( "]" );
					break;
				case "required_addons": RequiredAddons(); break;
				case "requires":
					var requires = Read( "string" );
					var deps = new List<string>();
					if ( requires != "" )
					{
						foreach ( var raw in requires.Split( ',' ) )
						{
							var dependency = raw.Trim();
							if ( dependency.Contains( "@" ) )
							{
								SBHooks.Import( _program, dependency, false, site.At );
								dependency = dependency.Split( '@' )[0];
							}
							if ( !IsId( dependency ) || dependency == id || deps.Contains( dependency ) || deps.Count >= 32 )
								throw new Exception( site.At + "Invalid, repeated or excessive module requirement." );
							deps.Add( dependency );
						}
					}
					_program.Requires = string.Join( ",", deps );
					break;
				default: throw new Exception( site.At + "Unknown metadata field: " + key );
			}
			if ( !Take( "," ) ) Take( ";" );
		}
	}

	void RequiredAddons()
	{
		Need( "[" );
		if ( Take( "]" ) ) return;
		do
		{
			var site = Here;
			Need( "{" );
			string ident = null;
			string name = null;
			do
			{
				var field = Read( "word" );
				Need( ":" );
				if ( field == "ident" && ident is null ) ident = Read( "string" );
				else if ( field == "name" && name is null ) name = Label( 64, true );
				else throw new Exception( site.At + "Unknown or repeated addon field: " + field );
			}
			while ( Take( "," ) );
			Need( "}" );
			if ( !SBRequirements.IsIdent( ident ) || name is null )
				throw new Exception( site.At + "Declare an addon ident such as org.addon and a display name." );
			if ( _program.RequiredAddons.Count >= 16 || _program.RequiredAddons.ContainsKey( ident ) )
				throw new Exception( site.At + "Use at most 16 unique required addons." );
			_program.RequiredAddons.Add( ident, name );
			_program.Capabilities.Add( "addon:" + ident );
		}
		while ( Take( "," ) );
		Need( "]" );
	}

	string Choices()
	{
		Need( "(" );
		var choices = new List<string>();
		var seen = new HashSet<string>();
		while ( true )
		{
			var site = Here;
			var value = Read( "string" );
			if ( value == "" || value.Length > 64 || value.Contains( "," ) || !seen.Add( value.ToLowerInvariant() ) || choices.Count >= 64 )
				throw new Exception( site.At + "Use 1–64 unique enum options of up to 64 characters each." );
			foreach ( var c in value ) if ( char.IsWhiteSpace( c ) || char.IsControl( c ) ) throw new Exception( site.At + "Enum options must be single words." );
			choices.Add( value );
			if ( Take( ")" ) ) return string.Join( ",", choices );
			Need( "," );
		}
	}

	string DefaultValue( string type, string choices )
	{
		var site = Here;
		if ( type == "int" || type == "number" ) return Numeric( type == "int" );
		if ( type == "bool" ) return Boolean() ? "true" : "false";
		if ( type == "player" ) throw new Exception( site.At + "Players cannot be hardcoded as defaults." );
		var text = Read( "string" );
		if ( type == "enum" && (text.Contains( "," ) || !("," + choices + ",").Contains( "," + text + "," )) )
			throw new Exception( site.At + "Choose a declared enum value." );
		if ( type == "duration" && SuperuserDuration.Parse( text ) is null ) throw new Exception( site.At + "Expected a duration such as 1h or perm." );
		if ( type == "map" && string.IsNullOrWhiteSpace( text ) ) throw new Exception( site.At + "Missing map name." );
		return text;
	}

	void Settings()
	{
		Need( "{" );
		while ( !Take( "}" ) )
		{
			var site = Here;
			var name = Read( "word" );
			var key = _program.Id + "." + name;
			if ( !SuperuserKey.IsValid( key ) || _settings.ContainsKey( name ) || _settings.Count >= 64 ) throw new Exception( site.At + "Invalid or repeated key, or more than 64 settings." );
			_settings.Add( name, site );
			Need( ":" );
			var item = new SBSetting { Name = name, Label = name, Type = Read( "word" ) };
			var numeric = item.Type == "int" || item.Type == "number";
			if ( item.Type == "enum" ) item.Choices = Choices();
			else if ( numeric )
			{
				item.Min = -SuperuserArgumentParser.MaximumMagnitude;
				item.Max = SuperuserArgumentParser.MaximumMagnitude;
			}
			else if ( item.Type != "string" && item.Type != "bool" ) throw new Exception( site.At + "Unknown setting type: " + item.Type );
			Need( "=" );
			item.Default = DefaultValue( item.Type, item.Choices );
			var seen = new HashSet<string>();
			while ( Take( "@" ) )
			{
				var option = Read( "word" );
				if ( !seen.Add( option ) ) throw new Exception( Here.At + "Repeated setting annotation: " + option );
				Need( "(" );
				if ( option == "label" ) item.Label = Label( 128, true );
				else if ( option == "description" ) item.Description = Label( 512, false );
				else if ( option == "group" ) item.Group = Label( 64, true );
				else if ( option == "advanced" ) item.Advanced = Boolean();
				else if ( option == "document" && item.Type == "string" ) item.Document = Boolean();
				else if ( option == "inverted" && item.Type == "bool" ) item.Inverted = Boolean();
				else if ( option == "range" && numeric )
				{
					item.Min = SuperuserArgumentParser.ReadNumber( Numeric( item.Type == "int" ) );
					Need( "," );
					item.Max = SuperuserArgumentParser.ReadNumber( Numeric( item.Type == "int" ) );
				}
				else throw new Exception( Here.At + "Invalid setting annotation: " + option );
				Need( ")" );
			}
			_program.Settings.Add( item );
			if ( !Take( "," ) ) Take( ";" );
		}
	}

	void Gate()
	{
		Need( "settings" );
		Need( "." );
		var setting = Read( "word" );
		if ( Take( "&&" ) )
		{
			Need( "settings" );
			Need( "." );
			var other = Read( "word" );
			if ( other == setting ) throw new Exception( Here.At + "Repeated boolean gate." );
			setting += "&" + other;
		}
		Need( "{" );
		do
		{
			if ( Take( "command" ) )
			{
				Command();
				_program.Commands[_program.Commands.Count - 1].Gate = setting;
			}
			else
			{
				Need( "on" );
				Event();
				_program.Events[_program.Events.Count - 1].Gate = setting;
			}
			Take( ";" );
		}
		while ( !Take( "}" ) );
	}

	void Command()
	{
		var site = Here;
		var name = Read( "string" );
		if ( !IsId( name ) || !_commands.Add( name ) || _commands.Count > 32 ) throw new Exception( site.At + "Invalid command name, duplicate or more than 32 commands." );
		var handler = new SBHandler { Name = name, QualifiedName = _program.Id + "." + name, Site = site, Description = name };
		Need( "(" );
		var optional = false;
		while ( !Take( ")" ) )
		{
			var arg = new SBArg { Name = Read( "word" ) };
			if ( !SuperuserKey.IsValid( arg.Name ) || handler.Args.Count >= 16 ) throw new Exception( Here.At + "Use up to 16 lowercase argument names." );
			Need( ":" );
			arg.Type = Read( "word" );
			if ( arg.Type == "enum" ) arg.Choices = Choices();
			else if ( arg.Type != "int" && arg.Type != "number" && arg.Type != "string" && arg.Type != "bool" && arg.Type != "duration" && arg.Type != "map" && arg.Type != "player" )
				throw new Exception( Here.At + "Unknown command argument type: " + arg.Type );
			arg.Optional = Take( "?" );
			if ( Take( "=" ) )
			{
				arg.Optional = true;
				arg.HasDefault = true;
				arg.Default = DefaultValue( arg.Type, arg.Choices );
			}
			if ( optional && !arg.Optional ) throw new Exception( Here.At + "Required arguments must precede optional ones." );
			optional = arg.Optional;
			handler.Args.Add( arg );
			if ( Take( ")" ) ) break;
			Need( "," );
		}
		Need( "{" );
		var seen = new HashSet<string>();
		while ( Named )
		{
			var key = Read( "word" );
			if ( !seen.Add( key ) ) throw new Exception( Here.At + "Duplicate command field: " + key );
			Need( ":" );
			if ( key == "perm" ) handler.Perm = Read( "string" );
			else if ( key == "immunity" ) handler.Immunity = Boolean();
			else if ( key == "bulk" ) handler.Bulk = Boolean();
			else if ( key == "description" ) handler.Description = Label( 512, true );
			else throw new Exception( Here.At + "Unknown command field: " + key );
			if ( !Take( "," ) ) Take( ";" );
		}
		if ( handler.Perm == "" ) throw new Exception( site.At + "Declare a literal module permission with perm:." );
		handler.Body = Statements( 1 );
		_program.Commands.Add( handler );
	}

	void Event()
	{
		var start = Tokens[Index - 1].Offset;
		Need( "(" );
		var site = Here;
		var name = Read( "string" );
		var spec = SBCatalog.Find( name );
		if ( name.StartsWith( "hook:" ) )
		{
			SBHooks.Import( _program, name.Substring( 5 ), true, site.At );
			spec = new SBSpec( name, "value:string", "void", "event", "Versioned module hook." );
		}
		if ( spec is null || spec.Context != "event" ) throw new Exception( site.At + "Unknown event." );
		if ( _program.Events.Count >= 64 ) throw new Exception( site.At + "At most 64 event handlers are allowed." );
		var handler = new SBHandler { Site = site, Name = name };
		if ( Take( "," ) )
		{
			Need( "priority" );
			Need( ":" );
			var priority = SuperuserArgumentParser.ReadInteger( Numeric( true ) );
			if ( priority < -1000 || priority > 1000 ) throw new Exception( site.At + "Priority must be between -1000 and 1000." );
			handler.Priority = (int)priority;
		}
		Need( ")" );
		Need( "(" );
		var arity = spec.Types.Count;
		while ( !Take( ")" ) )
		{
			if ( handler.Args.Count >= arity ) throw new Exception( Here.At + "Too many arguments for " + name + "." );
			var arg = new SBArg { Name = Read( "word" ), Type = spec.Types[handler.Args.Count] };
			if ( Take( ":" ) ) Need( arg.Type );
			handler.Args.Add( arg );
			if ( Take( ")" ) ) break;
			Need( "," );
		}
		Need( "{" );
		handler.Body = Statements( 1 );
		if ( name.StartsWith( "editor." ) )
		{
			_editorEvents ??= new HashSet<string>();
			if ( !_editorEvents.Add( name ) ) throw new Exception( site.At + "Use one handler per editor event." );
			var length = Tokens[Index - 1].Offset + 1 - start;
			if ( _program.EditorSource.Length + length + 1 > SBViewWire.MaxText ) throw new Exception( site.At + "Editor handlers exceed the 8192-character display limit." );
			_program.EditorSource += _source.Substring( start, length ) + "\n";
		}
		if ( name.StartsWith( "preview." ) )
		{
			foreach ( var other in _program.Events )
				if ( other.Name == name ) throw new Exception( site.At + "Use one handler per preview event." );
			// Never send the original module, privileged handlers, settings or storage to a viewer.
			if ( _program.PreviewSource == "" )
				_program.PreviewSource = "module \"" + _program.Id + "\" {}\n";
			_program.PreviewSource += _source.Substring( start, Tokens[Index - 1].Offset + 1 - start ) + "\n";
		}
		_program.Events.Add( handler );
	}

	void Picker()
	{
		Need( "." );
		var site = Here;
		var role = Read( "word" );
		var types = SBPickerSpec.Parameters( role );
		if ( types == "" ) throw new Exception( site.At + "Unknown asset picker callback." );
		var name = Read( "string" );
		if ( !IsId( name ) || _program.Pickers.ContainsKey( name ) || _program.Pickers.Count >= 32 )
			throw new Exception( site.At + "Use up to 32 unique local picker callback names." );
		var handler = new SBHandler { Site = site, Name = name, Picker = role };
		Need( "(" );
		foreach ( var type in types.Split( ',' ) )
		{
			if ( handler.Args.Count != 0 ) Need( "," );
			handler.Args.Add( new SBArg { Name = Read( "word" ), Type = type } );
		}
		Need( ")" );
		Need( "{" );
		handler.Body = Statements( 1, true );
		if ( handler.Body.Count == 0 || handler.Body[handler.Body.Count - 1].Op != "return" )
			throw new Exception( site.At + "Finish each picker callback with a return value." );
		_program.Pickers.Add( name, handler );
	}

	void View()
	{
		var site = Here;
		var root = Read( "word" );
		Need( "." );
		var name = root + "." + Read( "word" );
		var spec = SBCatalog.Find( name );
		if ( spec is null || spec.Context != "view" ) throw new Exception( site.At + "Unknown UI declaration: " + name );
		if ( _views.Count >= SBViewWire.MaxNodes ) throw new Exception( site.At + "At most " + SBViewWire.MaxNodes + " UI declarations are allowed." );
		Need( "(" );
		var view = new SBNode( site, "view", name );
		Arguments( view, ")", 0, true, Math.Max( 32, spec.Keys.Count ) );
		_views.Add( view );
	}
}
