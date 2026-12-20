/// <summary>Keys are installed prefab paths (including mount://), or the registered class for a runtime-only weapon.
/// Discovery never uses a script-provided path. Prototypes are read, not instantiated or patched.</summary>
public sealed class SBWeaponCatalog
{
	public Dictionary<string, SBWeaponSchema> Entries = new Dictionary<string, SBWeaponSchema>();
	public Dictionary<string, string> Required = new Dictionary<string, string>();
	public Dictionary<string, string> Entities = new Dictionary<string, string>();
	Dictionary<BaseCombatWeapon, string> _runtime = new Dictionary<BaseCombatWeapon, string>();
	Dictionary<string, BaseCombatWeapon> _known = new Dictionary<string, BaseCombatWeapon>();
	List<SBStatItem> _items;
	float _next;
	bool _changed;
	SBWeaponDiscovery _discovery = new SBWeaponDiscovery();

	public static bool Path( string id )
	{
		if ( string.IsNullOrEmpty( id ) || id.Length > 512 || id.Contains( ".." ) || id.Contains( '\\' ) || SuperuserPrefixTemplate.HasControl( id ) ) return false;
		if ( id.StartsWith( "mount://" ) ) return MountedPrefabs.HasTag( id, MountedPrefabs.WeaponTag );
		return !id.Contains( ':' ) && !id.StartsWith( "/" ) && id.EndsWith( ".prefab" );
	}

	public static BaseCombatWeapon Load( string id )
	{
		if ( !Path( id ) ) return null;
		var prefab = GameObject.GetPrefab( id );
		return prefab is null || !prefab.IsValid() ? null : prefab.GetComponent<BaseCombatWeapon>( true );
	}

	public static string ClassName( JsonObject data ) => data is null || data["__type"] is null ? "" : data["__type"].GetValue<string>();

	public string Identify( BaseCombatWeapon gun )
	{
		if ( gun is null || !gun.IsValid() ) return "";
		var path = SBGameExports.Path( gun.GameObject );
		if ( path != "" ) return path;
		if ( _runtime.ContainsKey( gun ) ) return _runtime[gun];
		var type = ClassName( gun.Serialize() as JsonObject );
		var id = string.IsNullOrEmpty( type ) ? "" : "class:" + type.ToLowerInvariant();
		_runtime[gun] = id;
		return id;
	}

	void Register( string id, BaseCombatWeapon gun, bool live )
	{
		if ( gun is null || !gun.IsValid() || id == "" || id.Length > 512 ) return;
		if ( Entries.ContainsKey( id ) && (live || Entries[id].Template == gun) ) return;
		var data = gun.Serialize() as JsonObject;
		var schema = new SBWeaponSchema();
		schema.Build( gun, id, ClassName( data ), live );
		_discovery.Inspect( schema, gun, data );
		Entries[id] = schema;
		_changed = true;
	}

	void Resource( string source )
	{
		if ( string.IsNullOrEmpty( source ) ) return;
		var id = source.TrimStart( '/' ).ToLowerInvariant();
		if ( _known.ContainsKey( id ) && _known[id].IsValid() ) return;
		try
		{
			var gun = Load( id );
			if ( gun is null || !gun.IsValid() ) return;
			Register( id, gun, false );
			_known[id] = gun;
		}
		catch ( Exception e ) { Log.Warning( "Superuser: cannot inspect " + id + ": " + e.Message ); }
	}

	public void Active( BaseCombatWeapon gun )
	{
		if ( gun is null || !gun.IsValid() || gun.GameObject.IsDestroyed ) return;
		var id = Identify( gun );
		if ( id == "" || Entries.ContainsKey( id ) ) return;
		if ( !id.StartsWith( "class:" ) ) Resource( id );
		if ( !Entries.ContainsKey( id ) )
		{
			try { Register( id, gun, true ); }
			catch ( Exception e ) { Log.Warning( "Superuser: cannot inspect active weapon " + id + ": " + e.Message ); }
		}
	}

	void Entity( ScriptedEntity entry )
	{
		if ( entry is null || entry.Prefab is null || string.IsNullOrEmpty( entry.Prefab.ResourcePath ) ) return;
		var id = entry.Prefab.ResourcePath.TrimStart( '/' ).ToLowerInvariant();
		Resource( id );
		Required[id] = entry.RequiredMount ?? "";
		Entities[id] = entry.ResourcePath ?? "";
	}

	// A dedicated host need not have a UI. Resolve only local mounted .sent files through the game resource
	// converter; never use an entity spawner (it may mount a game or download a package).
	void MountedEntities()
	{
		foreach ( var file in FileSystem.Mounted.FindFile( "", "*.sent_c", true ) )
		{
			if ( file.Length <= 2 || !file.EndsWith( ".sent_c" ) || file.Contains( ':' ) || file.Contains( ".." ) ) continue;
			var path = file.Substring( 0, file.Length - 2 );
			try
			{
				var entity = Json.FromNode<ScriptedEntity>( JsonValue.Create( path ) );
				if ( entity is null || !entity.IsMountAvailable || entity.IsRemote || entity.Developer && !ServerSettings.ShowDeveloperEntities ) continue;
				if ( entity.Category == "Weapon" || entity.Category is not null && entity.Category.StartsWith( "Weapon/" ) ) Entity( entity );
			}
			catch ( Exception e ) { Log.Warning( "Superuser: cannot resolve entity " + path + ": " + e.Message ); }
		}
	}
	void Registry()
	{
		// The public game filter includes Workshop entities in arbitrary folders, without fetching remote packages.
		var source = new Sandbox.EntityListLocal();
		try
		{
			source.Category = "Weapon";
			System.Func<ScriptedEntity, bool> read = entry =>
			{
				Entity( entry );
				return false;
			};
			source.Where = read;
			source.LanguageChanged();
		}
		finally { source.Delete( true ); }
	}

	void Scan()
	{
		foreach ( var id in _known.Keys.ToList() )
		{
			if ( _known[id].IsValid() ) continue;
			_known.Remove( id );
			Entries.Remove( id );
			Entities.Remove( id );
			Required.Remove( id );
			_changed = true;
		}
		if ( Networking.IsDedicatedServer )
		{
			MountedEntities();
			// Also include loaded script-only NPC weapon registrations with no mounted .sent file.
			foreach ( var entry in NpcWeapons.LoadPickableWeapons() ) Resource( entry.PrefabPath );
		}
		else
		{
			try { Registry(); }
			catch ( Exception e ) { Log.Warning( "Superuser: local weapon registry unavailable: " + e.Message ); MountedEntities(); }
		}
		foreach ( var loader in MountedPrefabs.WithTag( MountedPrefabs.WeaponTag ) ) Resource( loader.Path );
		foreach ( var folder in FileSystem.Mounted.FindDirectory( "weapons", "*", false ) )
		{
			var path = "weapons/" + folder + "/" + folder + ".prefab";
			if ( FileSystem.Mounted.FileExists( path + "_c" ) || FileSystem.Mounted.FileExists( path ) ) Resource( path );
		}
	}

	public List<SBStatItem> Snapshot( Scene scene )
	{
		if ( _items is null || RealTime.Now >= _next )
		{
			_next = RealTime.Now + 15f;
			foreach ( var gun in _runtime.Keys.ToList() ) if ( !gun.IsValid() ) _runtime.Remove( gun );
			Scan();
			foreach ( var gun in scene.GetAllComponents<BaseCombatWeapon>() ) Active( gun );
			foreach ( var inventory in scene.GetAllComponents<BaseInventoryComponent>() )
				foreach ( var item in inventory.Items ) if ( item is BaseCombatWeapon gun ) Active( gun );
		}
		if ( _items is null || _changed )
		{
			_changed = false;
			_items = new List<SBStatItem>();
			foreach ( var schema in Entries.Values )
			{
				_discovery.Finish( schema );
				_items.Add( schema.Item );
			}
			_items.Sort( ( a, b ) => string.CompareOrdinal( a.Id, b.Id ) );
		}
		return _items;
	}
}
