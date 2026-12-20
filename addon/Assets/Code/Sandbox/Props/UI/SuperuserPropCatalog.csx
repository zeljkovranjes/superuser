/// <summary>One local picker snapshot. Keys are spawner Data or the tool type, never the displayed name.</summary>
public sealed class SuperuserPropCatalog
{
	const int MaximumItems = 16384;
	const int MaximumLists = 256;
	const int MaximumListEntries = 4096;
	const int MaximumMounts = 64;
	const int MaximumTools = 512;
	const int MaximumSceneItems = 512;
	const int MaximumKeyLength = 256;
	const int PerFrame = 192;
	const long SliceTicks = 10000;

	public List<SuperuserPropAsset> Items { get; private set; } = new List<SuperuserPropAsset>();
	public bool Ready { get; private set; }

	string _kind;
	HashSet<string> _keys = new HashSet<string>();
	List<SpawnlistResource> _lists;
	int _list;
	int _entry;
	List<string> _paths;
	List<string> _folders;
	int _folder;
	string _prefix;
	List<ScriptedEntity> _entities;
	List<ToolMode> _tools;
	List<string> _types;
	bool _weaponPorts;
	List<GameObject> _devices;
	List<ManualLink> _links;
	List<BaseCombatWeapon> _weapons;
	List<Prop> _props;
	Sandbox.Mounting.MountInfo[] _mounts;
	int _mount;
	List<Sandbox.Mounting.ResourceLoader> _loaders;
	int _next;

	/// <summary>Defer discovery until a field requests suggestions or the browser becomes visible.</summary>
	public SuperuserPropCatalog( string kind )
	{
		_kind = kind;
	}

	/// <summary>Advance one visible frame. Each source is listed once, then consumed in bounded slices.</summary>
	public void Update()
	{
		if ( Ready ) return;
		var until = DateTime.UtcNow.Ticks + SliceTicks;
		if ( Items.Count >= MaximumItems ) Finish();
		else if ( _kind == "tools" || _kind == "exempt" ) Tools( until );
		else if ( _kind == "inputs" ) Inputs( until );
		else if ( _mounts is not null ) Mounts( until );
		else if ( _kind == "weapons" && _folders is not null ) Weapons( until );
		else if ( _kind == "weapons" ) Entities( until );
		else if ( _lists is null ) _lists = SpawnlistResource.GetAvailable().Take( MaximumLists ).ToList();
		else if ( _list < _lists.Count ) Spawnlists( until );
		else if ( _kind == "entities" || _kind == "prefabs" ) Entities( until );
		else if ( _props is null || _entry < _props.Count ) SceneModels( until );
		else Models( until );
	}

	void Finish()
	{
		Ready = true;
		_keys = null;
		_lists = null;
		_paths = null;
		_folders = null;
		_entities = null;
		_tools = null;
		_types = null;
		_devices = null;
		_links = null;
		_weapons = null;
		_props = null;
		_mounts = null;
		_loaders = null;
	}

	// Prefer the spawn menu's authored titles and headings to names derived from the mounted files.
	void Spawnlists( long until )
	{
		for ( int i = 0; i < PerFrame && _list < _lists.Count; i++ )
		{
			SpawnlistResource list = _lists[_list];
			if ( list.Items is null || _entry >= list.Items.Count || _entry >= MaximumListEntries )
			{
				_list++;
				_entry = 0;
				continue;
			}
			var entry = list.Items[_entry++];
			if ( entry is null ) continue;
			if ( entry.Kind == SpawnlistItemKind.Item )
			{
				var ident = entry.GetIdent();
				if ( string.IsNullOrEmpty( ident ) ) continue;
				var colon = ident.IndexOf( ':' );
				if ( colon <= 0 ) continue;
				var type = ident.Substring( 0, colon );
				if ( _kind == "models" ? type != "prop" && type != "mount" : type != "prefab" && type != "mountprefab" && type != "entity" && type != "sent" ) continue;
				var key = ident.Substring( colon + 1 );
				if ( _kind == "prefabs" && (type == "sent" || key.EndsWith( ".sent" )) ) continue;
				if ( Accept( key ) ) Add( key, entry.Title, list.Icon );
			}
			if ( DateTime.UtcNow.Ticks >= until ) break;
		}
	}

	// Props placed by addons may live outside models/. Inspect their existing resources, never load a model.
	void SceneModels( long until )
	{
		if ( _props is null )
		{
			_props = Game.ActiveScene.GetAllComponents<Prop>().Take( MaximumSceneItems ).ToList();
			_entry = 0;
		}
		var end = Math.Min( _props.Count, _entry + PerFrame );
		while ( _entry < end )
		{
			var prop = _props[_entry++];
			if ( !prop.IsValid() || prop.Model is null ) continue;
			var path = prop.Model.ResourcePath;
			if ( Accept( path ) ) Add( path, "", "inventory_2" );
			if ( DateTime.UtcNow.Ticks >= until ) break;
		}
	}

	// FindFile materializes its entire answer before returning. Never walk the mounted root in one frame.
	void Models( long until )
	{
		if ( _folders is null )
		{
			_folders = FileSystem.Mounted.FindDirectory( "models", "*", false ).Take( MaximumItems ).ToList();
			_prefix = "models/";
			_paths = FileSystem.Mounted.FindFile( "models", "*.vmdl_c", false ).Take( MaximumItems ).ToList();
			return;
		}
		if ( _next >= _paths.Count )
		{
			if ( _folder >= _folders.Count )
			{
				_mounts = Sandbox.Mounting.Directory.GetAll();
				return;
			}
			var folder = _folders[_folder++];
			_prefix = "models/" + folder + "/";
			var subtree = folder.Contains( '/' );
			if ( !subtree )
			{
				foreach ( var child in FileSystem.Mounted.FindDirectory( _prefix, "*", false ) )
				{
					if ( _folders.Count >= MaximumItems ) break;
					_folders.Add( folder + "/" + child );
				}
			}
			_paths = FileSystem.Mounted.FindFile( _prefix, "*.vmdl_c", subtree ).Take( MaximumItems - Items.Count ).ToList();
			_next = 0;
			return;
		}
		var end = Math.Min( _paths.Count, _next + PerFrame );
		while ( _next < end )
		{
			var path = _prefix + _paths[_next++];
			path = path.Substring( 0, path.Length - 2 );
			if ( Accept( path ) ) Add( path, "", "inventory_2" );
			if ( DateTime.UtcNow.Ticks >= until ) break;
		}
	}

	// Sandbox owns the registry, including Workshop entities outside entities/. Collect via its public
	// filter, returning false to avoid rendering or sorting a second spawn menu.
	void Entities( long until )
	{
		if ( _entities is null )
		{
			_entities = new List<ScriptedEntity>();
			var source = new Sandbox.EntityListLocal();
			if ( _kind == "weapons" ) source.Category = "Weapon";
			System.Func<ScriptedEntity, bool> collect = entity =>
			{
				if ( _entities.Count < MaximumItems ) _entities.Add( entity );
				return false;
			};
			source.Where = collect;
			try { source.LanguageChanged(); }
			finally { source.Delete( true ); }
			return;
		}
		var end = Math.Min( _entities.Count, _next + PerFrame );
		while ( _next < end )
		{
			var entity = _entities[_next++];
			// An entity spawn compares the .sent; weapon use compares GameObject.PrefabInstanceSource.
			var path = _kind == "weapons" || _kind == "prefabs" ? entity.Prefab?.ResourcePath : entity.ResourcePath;
			if ( Accept( path ) ) Add( path, entity.Title, "category" );
			if ( DateTime.UtcNow.Ticks >= until ) break;
		}
		if ( _next < _entities.Count ) return;
		if ( _kind == "weapons" )
		{
			_folders = FileSystem.Mounted.FindDirectory( "weapons", "*", false ).Take( MaximumSceneItems ).ToList();
			_next = 0;
		}
		else _mounts = Sandbox.Mounting.Directory.GetAll();
	}


	// Starter weapons may have no spawn menu row. Only offer conventional paths if the prefab exists;
	// also capture nonstandard paths already in play without instantiating the weapon.
	void Weapons( long until )
	{
		if ( _folder < _folders.Count )
		{
			var stop = Math.Min( _folders.Count, _folder + PerFrame );
			while ( _folder < stop )
			{
				var name = _folders[_folder++];
				var path = "weapons/" + name + "/" + name + ".prefab";
				if ( (FileSystem.Mounted.FileExists( path + "_c" ) || FileSystem.Mounted.FileExists( path )) && Accept( path ) )
					Add( path, "", "category" );
				if ( DateTime.UtcNow.Ticks >= until ) break;
			}
			return;
		}
		if ( _weapons is null ) _weapons = Game.ActiveScene.GetAllComponents<BaseCombatWeapon>().Take( MaximumSceneItems ).ToList();
		var end = Math.Min( _weapons.Count, _next + PerFrame );
		while ( _next < end )
		{
			var weapon = _weapons[_next++];
			if ( !weapon.IsValid() ) continue;
			var path = weapon.GameObject.PrefabInstanceSource;
			if ( Accept( path ) ) Add( path, "", "category" );
			if ( DateTime.UtcNow.Ticks >= until ) break;
		}
		if ( _next >= _weapons.Count ) _mounts = Sandbox.Mounting.Directory.GetAll();
	}

	// A mounted game may still be waiting for its first use. Never start indexing it or build its prefabs here.
	void Mounts( long until )
	{
		if ( _loaders is null )
		{
			while ( _mount < _mounts.Length && _mount < MaximumMounts )
			{
				var info = _mounts[_mount++];
				if ( !info.Mounted ) continue;
				var game = Sandbox.Mounting.Directory.Get( info.Ident );
				if ( game is null || !game.IsIndexed ) continue;
				var type = _kind == "models" ? Sandbox.Mounting.ResourceType.Model : Sandbox.Mounting.ResourceType.PrefabFile;
				_loaders = game.GetAll( type ).Take( MaximumItems ).ToList();
				_next = 0;
				return;
			}
			Finish();
			return;
		}
		var end = Math.Min( _loaders.Count, _next + PerFrame );
		while ( _next < end )
		{
			Sandbox.Mounting.ResourceLoader loader = _loaders[_next++];
			if ( loader.Flags.Contains( Sandbox.Mounting.ResourceFlags.DeveloperOnly ) ) continue;
			if ( _kind == "weapons" && !loader.Tags.Contains( "weapon" ) ) continue;
			var path = loader.Path;
			if ( !Accept( path ) ) continue;
			var title = _kind == "models" ? "" : MountedPrefabs.Title( path );
			Add( path, title, _kind == "models" ? "inventory_2" : "category" );
			if ( DateTime.UtcNow.Ticks >= until ) return;
		}
		if ( _next >= _loaders.Count ) _loaders = null;
	}

	// Sandbox creates every concrete mode on the toolgun, including inactive modes from installed addons.
	// The live modes supply localized titles and hints; TypeDescription only exposes ToString to scripts.
	void Tools( long until )
	{
		if ( _tools is null && _paths is null )
		{
			var gun = Player.FindLocalWeapon<Toolgun>();
			if ( gun is not null ) _tools = gun.GetComponents<ToolMode>( true ).Take( MaximumTools ).ToList();
			if ( _tools is null || _tools.Count == 0 ) ListToolTypes();
			return;
		}
		var count = _paths is null ? _tools.Count : _paths.Count;
		var end = Math.Min( count, _next + PerFrame );
		while ( _next < end )
		{
			if ( _paths is not null )
			{
				string key = _paths[_next++];
				var name = key.EndsWith( "Tool" ) ? key.Substring( 0, key.Length - 4 ) : key;
				if ( Accept( key ) ) Add( key, name.ToTitleCase(), "build" );
			}
			else
			{
				ToolMode tool = _tools[_next++];
				if ( !tool.IsValid() || tool.TypeDescription is null ) continue;
				var key = tool.TypeDescription.ToString();
				if ( key != "WirePlacementTool" && Accept( key ) ) Add( key, tool.Name, "build" );
			}
			if ( DateTime.UtcNow.Ticks >= until ) return;
		}
		if ( _next < count ) return;
		if ( _paths is null ) ListToolTypes();
		else Finish();
	}

	// Merge registered modes even if this player's gun predates an addon. TypeDescription metadata isn't
	// script-visible, so omit Sandbox's abstract bases, generic definitions and Wirebox's placement base.
	void ListToolTypes()
	{
		_next = 0;
		_paths = new List<string>();
		foreach ( var type in TypeLibrary.GetTypes<ToolMode>().Take( MaximumTools ) )
		{
			var key = type.ToString();
			if ( key == "ToolMode" || key == "BaseConstraintToolMode" || key == "BaseLengthConstraintTool" || key == "WirePlacementTool" || key.Contains( '`' ) ) continue;
			_paths.Add( key );
		}
	}

	// Combine registered declarations (usable before anything is spawned) with real custom links and
	// configuration-dependent Wirebox ports, e.g. the numbered inputs on an installed radio or relay.
	void Inputs( long until )
	{
		if ( _types is null )
		{
			_types = new List<string>();
			foreach ( var type in TypeLibrary.GetTypes<Component>().Take( 4096 ) ) _types.Add( type.ToString() );
			return;
		}
		if ( _next < _types.Count )
		{
			var end = Math.Min( _types.Count, _next + PerFrame );
			while ( _next < end )
			{
				var name = _types[_next++];
				if ( _weaponPorts )
				{
					if ( name == "IronSightsWeapon" || name.Contains( '`' ) ) continue;
					Input( name, "ShootInput" );
					Input( name, "SecondaryInput" );
				}
				else
				{
					var ports = SuperuserPropInputs.Declared( name );
					if ( ports != "" )
						foreach ( var port in ports.Split( ',' ) ) Input( name, port );
				}
				if ( DateTime.UtcNow.Ticks >= until ) break;
			}
			return;
		}
		if ( !_weaponPorts )
		{
			_types.Clear();
			foreach ( var type in TypeLibrary.GetTypes<BaseSandboxWeapon>().Take( MaximumSceneItems ) ) _types.Add( type.ToString() );
			_weaponPorts = true;
			_next = 0;
			return;
		}
		if ( _links is null ) _links = Game.ActiveScene.GetAllComponents<ManualLink>().Take( MaximumSceneItems ).ToList();
		if ( _entry < _links.Count )
		{
			var end = Math.Min( _links.Count, _entry + PerFrame );
			while ( _entry < end )
			{
				var link = _links[_entry++];
				if ( link.IsValid() && link.SignalTarget.IsValid() ) Input( link.SignalTarget.ToString(), link.SignalInputId );
				if ( DateTime.UtcNow.Ticks >= until ) break;
			}
			return;
		}
		if ( _devices is null ) _devices = Game.ActiveScene.FindAllWithTag( "wire" ).Take( MaximumSceneItems ).ToList();
		var stop = Math.Min( _devices.Count, _folder + 8 );
		while ( _folder < stop )
		{
			var go = _devices[_folder++];
			if ( !go.IsValid() ) continue;
			foreach ( Component node in go.Components.GetAll().Take( 32 ) )
			{
				if ( !node.IsValid() || node.ToString() != "WireNode" ) continue;
				var device = TypeLibrary.GetPropertyValue( node, "Device" ) as Component;
				if ( !device.IsValid() ) continue;
				var name = device.ToString();
				if ( name == "WireSandboxAdapter" ) continue;
				var ports = TypeLibrary.GetPropertyValue( node, "Inputs" ) as IReadOnlyList<object>;
				if ( ports is null ) continue;
				for ( int i = 0; i < ports.Count && i < 96; i++ )
					Input( name, TypeLibrary.GetPropertyValue( ports[i], "Name" ) as string );
			}
			if ( DateTime.UtcNow.Ticks >= until ) break;
		}
		if ( _folder == _devices.Count ) Finish();
	}

	void Input( string device, string port )
	{
		if ( string.IsNullOrWhiteSpace( port ) ) return;
		var key = device + "." + port;
		if ( !Accept( key ) ) return;
		var title = device.EndsWith( "Entity" ) ? device.Substring( 0, device.Length - 6 ) : device;
		Add( key, title.ToTitleCase() + " / " + port, "cable" );
	}

	bool Accept( string key )
	{
		if ( Items.Count >= MaximumItems || string.IsNullOrWhiteSpace( key ) || key.Length > MaximumKeyLength ) return false;
		if ( key.Contains( ',' ) || key.Contains( ';' ) || key.Contains( '\n' ) || key.Contains( '\r' ) || key.Contains( '*' ) ) return false;
		return _keys.Add( key.ToLowerInvariant() );
	}

	void Add( string key, string title, string icon )
	{
		title = Sandbox.InventorySection.Localize( title );
		if ( string.IsNullOrWhiteSpace( title ) )
		{
			var name = key.Substring( key.LastIndexOf( '/' ) + 1 );
			var extension = name.IndexOf( '.' );
			if ( extension > 0 && key.Contains( '/' ) ) name = name.Substring( 0, extension );
			title = name.Replace( '_', ' ' ).Replace( '-', ' ' ).ToTitleCase();
		}
		var asset = new SuperuserPropAsset( key, title );
		if ( !key.StartsWith( "mount://" ) && (key.EndsWith( ".vmdl" ) || key.EndsWith( ".sent" ) || key.EndsWith( ".prefab" )) )
			asset.Thumb = "thumb:" + key;
		asset.Icon = string.IsNullOrEmpty( icon ) ? "category" : icon;
		Items.Add( asset );
	}

}
