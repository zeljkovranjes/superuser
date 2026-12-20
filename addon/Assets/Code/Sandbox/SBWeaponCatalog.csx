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
	SBWeaponScan _scan;
	List<BaseCombatWeapon> _active;
	int _weapon;
	Dictionary<string, Dictionary<string, string>> _prepared;
	bool _complete;
	float _next;
	float _prune;
	bool _started;
	bool _changed;
	SBWeaponDiscovery _discovery = new SBWeaponDiscovery();

	public static bool Path( string id )
	{
		if ( string.IsNullOrEmpty( id ) || id.Length > 512 || id.Contains( ".." ) || id.Contains( '\\' ) || SuperuserPrefixTemplate.HasControl( id ) ) return false;
		if ( id.StartsWith( "mount://" ) )
		{
			var end = id.IndexOf( '/', 8 );
			if ( end <= 8 ) return false;
			var game = Sandbox.Mounting.Directory.Get( id.Substring( 8, end - 8 ) );
			return game is not null && game.IsMounted && game.IsIndexed && MountedPrefabs.HasTag( id, MountedPrefabs.WeaponTag );
		}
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
		if ( _runtime.Count > 0 && RealTime.Now >= _prune )
		{
			_prune = RealTime.Now + 15f;
			foreach ( var previous in _runtime.Keys.ToList() ) if ( !previous.IsValid() ) _runtime.Remove( previous );
		}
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

	public bool Known( string id ) => _known.ContainsKey( id ) && _known[id].IsValid() && (!id.StartsWith( "mount://" ) || Path( id ));

	public void Resource( string id )
	{
		if ( Known( id ) ) return;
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

	// Catch weapons that predate the adapter (including disabled, holstered items). Thereafter pickup,
	// switch and spawn events supply new guns. Don't serialize an entire starting inventory in one tick.
	void Existing( Scene scene )
	{
		_started = true;
		_active = scene.GetAllComponents<BaseCombatWeapon>().Take( SBStatWire.MaximumItems ).ToList();
		_weapon = 0;
		foreach ( var inventory in scene.GetAllComponents<BaseInventoryComponent>().Take( SBStatWire.MaximumItems ) )
		{
			foreach ( var item in inventory.Items )
			{
				if ( _active.Count >= SBStatWire.MaximumItems ) return;
				if ( item is BaseCombatWeapon gun ) _active.Add( gun );
			}
		}
	}

	public void Observe( BaseCombatWeapon gun )
	{
		if ( gun is null || !gun.IsValid() ) return;
		var id = SBGameExports.Path( gun.GameObject );
		if ( id == "" ) { Active( gun ); return; }
		if ( Entries.ContainsKey( id ) ) return;
		_active ??= new List<BaseCombatWeapon>();
		_active.Add( gun );
	}

	// A null selection requests the complete editor catalog. Idle ticks only read Snapshot.
	public bool Discover( Scene scene, Dictionary<string, Dictionary<string, string>> selection, bool refresh )
	{
		if ( _scan is not null ) return false;
		if ( (_complete || selection is not null && selection == _prepared) && (!refresh || RealTime.Now < _next) ) return true;
		if ( selection is not null && Available( selection ) ) return true;
		foreach ( var id in _known.Keys.ToList() )
		{
			if ( Known( id ) ) continue;
			_known.Remove( id );
			Entries.Remove( id );
			Entities.Remove( id );
			Required.Remove( id );
			_changed = true;
		}
		Existing( scene );
		_scan = new SBWeaponScan( this, selection );
		_prepared = selection;
		return false;
	}

	// Prediction updates usually change a value on a weapon already in play. No search is necessary
	// unless a schema or shared choice really is missing locally.
	bool Available( Dictionary<string, Dictionary<string, string>> selection )
	{
		foreach ( var id in selection.Keys )
		{
			if ( !Entries.ContainsKey( id ) ) return false;
			var schema = Entries[id];
			if ( schema.Template is not null && !Known( id ) ) return false;
			foreach ( var key in selection[id].Keys )
				if ( !schema.Fields.ContainsKey( key ) || !schema.Fields[key].Info.Valid( selection[id][key] ) ) return false;
		}
		return true;
	}

	public void Step()
	{
		if ( _active is not null )
		{
			var end = Math.Min( _active.Count, _weapon + 32 );
			while ( _weapon < end )
			{
				var gun = _active[_weapon++];
				if ( gun is null || !gun.IsValid() || Entries.ContainsKey( SBGameExports.Path( gun.GameObject ) ) ) continue;
				Active( gun );
				return;
			}
			if ( _weapon < _active.Count ) return;
			_active = null;
			_weapon = 0;
		}
		if ( _scan is null || !_scan.Step() ) return;
		_complete = _scan.Full;
		_scan = null;
		_next = RealTime.Now + 15f;
	}

	public bool Busy => _scan is not null;

	public void Cancel()
	{
		_scan = null;
		_active = null;
		_weapon = 0;
		_prepared = null;
		_complete = false;
		_started = false;
	}

	public List<SBStatItem> Snapshot( Scene scene )
	{
		if ( !_started ) Existing( scene );
		// Keep one revision through a pass. Shared enum/ammo choices aren't complete until its last row.
		if ( _items is not null && Busy ) return _items;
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
