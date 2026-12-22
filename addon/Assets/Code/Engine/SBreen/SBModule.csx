/// <summary>Bridge between an untrusted program and the regular Superuser registries. No type lookup by name.</summary>
public sealed class SBModule : SuperuserHostModule
{
	SuperuserHostState _state;
	SBProject _project;
	public const string MapHint = "Map package (org.map)";
	public SBInstance Instance;
	public SBModule( SuperuserHostState state, SBProject project )
	{
		_state = state;
		_project = project;
	}
	public override string Id() => _project.Id;
	public override string Title() => _project.Program is null ? Id() : _project.Program.Title;
	public override string Version() => _project.Program is null ? "" : _project.Program.Version;
	public override string Author() => _project.Program is null ? "" : _project.Program.Author;
	public override string Description() => _project.Program is null ? _project.Error : _project.Program.Description;
	public override string Requires() => _project.Program is null ? "" : _project.Program.Requires;
	public override bool EnabledByDefault() => _project.Program is not null && _project.Program.Enabled;
	public override string PackageIdent() => _project.Registry ? Id() + "@" + Version() : Id();
	public string ActivationProblem() => _project.Program is null ? _project.Error : SBAddons.LiveProblem( _project.Program );

	/// <summary>What a module can import under this ID: an installed module, or a running external addon; null for neither.</summary>
	public static SBProgram Provider( SuperuserHostState state, string id )
	{
		var projects = state.Modules.Scripts.Projects;
		return projects.ContainsKey( id ) ? projects[id].Program : state.Modules.Addons.Program( id );
	}

	public static void Validate( SuperuserHostState state, SBProgram program )
	{
		foreach ( var id in program.Imports.Keys )
		{
			var missing = SBHooks.Problem( program, id, Provider( state, id ) );
			if ( missing != "" ) throw new Exception( missing );
		}
		var problem = SBAddons.Problem( program, false );
		if ( problem != "" ) throw new Exception( problem );
		foreach ( var command in program.Commands )
		{
			var owner = state.Dispatcher.OwnerOf( command.QualifiedName );
			if ( owner != "" && owner != program.Id ) throw new Exception( "/" + command.QualifiedName + " is already registered by " + owner + "." );
			Descriptor( command );
		}
		foreach ( var setting in program.Settings ) setting.Definition( program.Id );
		foreach ( var permission in program.Permissions )
			if ( !permission.StartsWith( program.Id + "." ) && !state.IsPermission( permission ) ) throw new Exception( "Unknown external permission: " + permission );
	}

	static SuperuserCommandDescriptor Descriptor( SBHandler command )
	{
		// Protection mutates in the original dispatch. Delegated actions have their own host journal.
		var protection = command.PropAction != "";
		var policy = command.WritesStats || command.WritesStyle || command.SessionAction != "" || command.ObservationAction != ""
			|| protection && SBPropContract.Mutates( command.PropAction ) ? SuperuserExecutionPolicy.ChangesState : SuperuserExecutionPolicy.ReadOnly;
		var descriptor = new SuperuserCommandDescriptor( command.QualifiedName, command.Perm, string.IsNullOrEmpty( command.Description ) ? command.Name : command.Description, policy );
		descriptor.PrivateArguments = command.Bulk || command.SendsPrivate || command.ObservationAction == "evidence.review";
		foreach ( var arg in command.Args )
		{
			var name = arg.Name;
			SuperuserArgumentDescriptor item;
			switch ( arg.Type )
			{
				case "player":
					var target = protection ? (command.Immunity ? SuperuserTargetPolicy.PunitiveAnyPlayer : SuperuserTargetPolicy.AnyPlayer)
						: (command.Immunity ? SuperuserTargetPolicy.PunitiveOnlinePlayer : SuperuserTargetPolicy.OnlinePlayer);
					item = SuperuserArgumentDescriptor.Player( name, name, target );
					break;
				case "int": item = SuperuserArgumentDescriptor.Integer( name, name ); break;
				case "number": item = SuperuserArgumentDescriptor.Number( name, name ); break;
				case "bool": item = SuperuserArgumentDescriptor.Boolean( name, name ); break;
				case "duration": item = SuperuserArgumentDescriptor.Duration( name, name ); break;
				case "enum": item = SuperuserArgumentDescriptor.Choice( name, name, arg.Choices.Split( ',' ).ToList() ); break;
				case "map": item = SuperuserArgumentDescriptor.Text( name, MapHint ); break;
				default: item = SuperuserArgumentDescriptor.Text( name, name ); break;
			}
			descriptor.Argument( arg.Optional ? item.Optional() : item );
		}
		if ( command.Bulk ) descriptor.Argument( SuperuserArgumentDescriptor.Text( "confirm", "Enter the code if prompted. Leaving this blank runs immediately when instant bulk commands are enabled for your rank." ).Optional() );
		return descriptor;
	}

	public override void Start()
	{
		var p = _project.Program;
		if ( p is null ) throw new Exception( _project.Error );
		Validate( _state, p );
		DeclareSettings( p );
		Instance = new SBInstance( _state, p );
		Instance.Registry = _project.Registry;
		Instance.Starting = _state.Modules.Scripts.Startup is not null;
		Instance.Data?.Validate();
		Instance.Designs?.Validate();
		if ( Instance.Registry )
		{
			Instance.ReleaseHash = _project.Hash;
			Instance.ReleaseBuild = _project.ReleaseBuild;
		}
		if ( p.Collection is not null )
		{
			Instance.Records = new SBRecords( Instance );
			Instance.Contacts = new SBContacts( Instance );
		}
		var scripts = _state.Modules.Scripts;
		if ( p.Stats is not null )
		{
			foreach ( var active in scripts.Active )
				if ( !active.Failed && active.Program.Stats?.Catalog == p.Stats.Catalog )
					throw new Exception( "The stat catalog is already managed by " + active.Program.Id + "." );
			Instance.Stats = new SBStatService( Instance );
		}
		PrepareServices( p, scripts );
		Register( p );
		scripts.Active.Add( Instance );
		if ( !Instance.Starting ) Connect();
		else if ( p.Capabilities.Contains( "training.enabled" ) ) SBTrainingHost.Start( Instance );
		if ( Instance.Listens( "start" ) ) Instance.Event( "start", new List<SBValue>() );
		if ( Instance.Failed ) throw new Exception( Instance.Problem );
	}

	void DeclareSettings( SBProgram p )
	{
		foreach ( var setting in p.Settings ) _state.Settings.Registry.Declare( setting.Definition( p.Id ), _state.Data.Settings );
	}

	void PrepareServices( SBProgram p, SBRuntime scripts )
	{
		foreach ( var cap in p.Capabilities )
		{
			if ( SBRequirements.Feature( cap ) != "interactions" ) continue;
			var host = SuperuserHost.Find( Game.ActiveScene );
			if ( host is null || host.State != _state || host.Adapter is null ) throw new Exception( "A game host is required." );
			scripts.Interactions ??= host.Adapter.ScriptInteractions();
			if ( scripts.Interactions is null ) throw new Exception( "This game does not support player interactions." );
			break;
		}
		var usesProps = false;
		foreach ( var handler in p.Events ) if ( SBRuleBinding.Hook( handler.Name ) ) usesProps = true;
		foreach ( var command in p.Commands ) if ( command.PropAction != "" ) usesProps = true;
		if ( usesProps )
		{
			var host = SuperuserHost.Find( Game.ActiveScene );
			if ( host is null || host.State != _state || host.Adapter is null ) throw new Exception( "A game host is required." );
			if ( scripts.Protection is null ) scripts.Protection = host.Adapter.ScriptProtection();
			if ( scripts.Protection is null ) throw new Exception( "This game does not expose ownership events." );
			Instance.Binding = new SBRuleBinding( Instance );
		}
	}

	// A suspended instance still owns its data, timers and leases. Restore only its declarations;
	// replaying its start event would duplicate effects and could itself fail.
	public void Resume()
	{
		DeclareSettings( Instance.Program );
		Register( Instance.Program );
		_state.Modules.Scripts.Active.Add( Instance );
	}

	void Register( SBProgram p )
	{
		Instance.Declarations?.Clear();
		Instance.Event( "permissions", new List<SBValue>() );
		if ( Instance.Failed ) throw new Exception( Instance.Problem );
		if ( Instance.Binding is not null )
		{
			Instance.Binding.Declared.Clear();
			Instance.Event( "props.presets", new List<SBValue>() );
			Instance.Binding.Configure();
			if ( Instance.Failed ) throw new Exception( Instance.Problem );
		}
		foreach ( var key in p.Permissions )
			if ( key.StartsWith( p.Id + "." ) && (Instance.Binding is null || !Instance.Binding.Declared.Contains( key ))
				&& (Instance.Declarations is null || !Instance.Declarations.Contains( key )) )
				Superuser.Permission( key, key, p.Title, "", p.Title );
		if ( Instance.Binding is not null && Instance.Binding.Diagnostics != "" )
		{
			Superuser.MenuList( p.Id + ".owners", Instance.Binding.Diagnostics );
			Superuser.MenuList( p.Id + ".models", Instance.Binding.Diagnostics );
			Superuser.MenuList( p.Id + ".events", Instance.Binding.Diagnostics );
		}
		foreach ( var command in p.Commands )
		{
			var descriptor = Descriptor( command );
			descriptor.Disabled = !Instance.Enabled( command.Gate );
			Superuser.Command( descriptor );
		}
	}

	public void Connect()
	{
		var scripts = _state.Modules.Scripts;
		if ( Instance.Program.Capabilities.Contains( "training.enabled" ) ) SBTrainingHost.Connect( Instance );
		if ( Instance.Program.Capabilities.Contains( "events.grip.input" ) ) scripts.Interactions.Refresh( Instance );
		if ( Instance.Binding is not null ) scripts.Protection.Refresh( scripts.Active );
	}

	public override void Stop()
	{
		if ( Instance is not null ) _state.Modules.Scripts.Forget( Instance );
		Instance = null;
	}

	static SBValue Argument( SBArg arg )
	{
		var key = arg.Name;
		if ( !Superuser.HasArg( key ) ) return new SBValue( "nil", "" );
		var text = "";
		switch ( arg.Type )
		{
			case "player": text = Superuser.ArgPlayer( key ); break;
			case "int": text = Superuser.ArgInteger( key ).ToString(); break;
			case "number": text = SuperuserArgumentParser.Format( Superuser.ArgNumber( key ) ); break;
			case "bool": text = Superuser.ArgBoolean( key ) ? "true" : "false"; break;
			case "duration": text = Superuser.ArgSeconds( key ) == 0 ? "perm" : Superuser.ArgSeconds( key ) + "s"; break;
			default: text = Superuser.ArgText( key ); break;
		}
		return new SBValue( arg.Type, text );
	}

	public override void OnCommand( string command, Connection caller )
	{
		foreach ( var rule in _project.Program.Commands )
		{
			if ( rule.QualifiedName != command ) continue;
			var args = new List<SBValue>();
			foreach ( var arg in rule.Args ) args.Add( Argument( arg ) );
			Instance.Command( rule, caller, args );
			return;
		}
		Superuser.Refuse( "unsupported", "The module no longer provides this command." );
	}

	public override void PlayerEvent( string name, Connection player, GameObject subject, string tool, string asset, string point )
	{
		if ( player is null ) return;
		if ( Instance.Contacts is not null && Instance.Listens( "contact.attempt" ) && name != "join" && name != "leave" )
		{
			var action = name == "prop_spawn" && (tool == "entity.spawn" || tool == "npc.spawn") ? tool : name;
			var item = name == "tool" ? tool : asset;
			var position = point;
			Connection other = null;
			if ( subject is not null && subject.IsValid() && !subject.IsDestroyed && (name == "tool" || name == "carry" || name == "physgun") )
			{
				if ( position == "" )
				{
					var location = subject.WorldPosition;
					position = SBGeometry.Point( location.x, location.y, location.z );
				}
				other = SuperuserHost.Find( Game.ActiveScene )?.Adapter?.PlayerOf( subject );
				if ( name != "tool" )
				{
					var model = subject.Components.GetInAncestorsOrSelf<ModelRenderer>();
					item = other is not null ? "player" : model is null || model.Model is null ? "" : SBSpaceValues.Asset( model.Model.ResourcePath );
				}
			}
			if ( Instance.Contacts.Attempt( player, action, item, position, other ) )
			{
				_state.Cancel();
				return;
			}
		}
		if ( !Instance.Listens( name ) ) return;
		Instance.Subject = subject;
		Instance.EventTool = name == "prop_spawn" ? "" : tool;
		Instance.EventAsset = asset;
		Instance.EventPoint = point;
		try { Instance.Event( name, new List<SBValue> { new SBValue( "player", player.SteamId.ToString() ) } ); }
		finally
		{
			Instance.Subject = null;
			Instance.EventTool = "";
			Instance.EventAsset = "";
			Instance.EventPoint = "";
		}
	}
	public override string MenuPage( Connection caller, string list, string key, string search, int page ) =>
		Instance.Binding is null || Instance.Binding.Diagnostics == "" || Instance.Failed || !list.StartsWith( Id() + "." ) ? null :
			_state.Modules.Scripts.Protection.MenuPage( caller, list.Substring( Id().Length + 1 ), key, search, page );

	public override void OnRequest( Connection player ) => Instance.Motion?.Request( player );
	public override void OnMoved( Connection player ) => Instance.Motion?.Moved( player );

	public override void OnJoin( Connection player )
	{
		Instance.Motion?.Join( player );
		if ( Instance.Binding is not null && _state.Modules.Scripts.Protection.First == Instance ) _state.Modules.Scripts.Protection.Join( player );
		PlayerEvent( "join", player, null, "", "", "" );
	}
	public override void OnLeave( Connection player )
	{
		if ( Instance.Program.Capabilities.Contains( "events.grip.input" ) || Instance.Program.Capabilities.Contains( "session.start" ) )
			_state.Modules.Scripts.Interactions?.Leave( player );
		if ( Instance.Binding is not null && _state.Modules.Scripts.Protection.First == Instance ) _state.Modules.Scripts.Protection.Leave( player );
		PlayerEvent( "leave", player, null, "", "", "" );
		Instance.Motion?.Leave( player );
	}
	public override void OnCarry( Connection player, GameObject target ) => PlayerEvent( "carry", player, target, "", "", "" );
	public override void OnPhysgunGrab( Connection player, GameObject target ) => PlayerEvent( "physgun", player, target, "", "", "" );
	public override void OnSettingChanged( string key )
	{
		Instance.SettingsChanged( key );
		if ( Instance.Binding is not null && !Instance.Failed && (key == "" || key.StartsWith( Id() + "." )) )
		{
			Instance.Binding.Configure();
			try { _state.Modules.Scripts.Protection.Refresh( _state.Modules.Scripts.Active ); }
			catch ( Exception error ) { Instance.Fail( error.Message ); }
		}
		if ( Instance.Listens( "setting.changed" ) ) Instance.Event( "setting.changed", new List<SBValue> { new SBValue( "string", key ) } );
	}
	public override void OnDamage( GameObject victim, GameObject attacker )
	{
		if ( !Instance.Listens( "damage" ) || victim is null ) return;
		var to = victim.Network.Owner;
		var from = attacker is null ? null : attacker.Network.Owner;
		if ( to is null || from is null ) return;
		Instance.Subject = victim;
		try { Instance.Event( "damage", new List<SBValue> { new SBValue( "player", to.SteamId.ToString() ), new SBValue( "player", from.SteamId.ToString() ) } ); }
		finally { Instance.Subject = null; }
	}
}
