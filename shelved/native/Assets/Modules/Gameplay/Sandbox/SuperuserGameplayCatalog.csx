/// <summary>One snapshot of the installed Sandbox content, keyed exactly as the gameplay hooks identify it.
/// No package downloads or mount indexing. The host resolves loadouts from its own snapshot, never a client's path.</summary>
public sealed class SuperuserGameplayCatalog
{
	const int MaximumItems = 2048;
	const int MaximumMounts = 64;
	const int MaximumPrefabs = 16384;
	Dictionary<string, string> _titles = new Dictionary<string, string>();
	Dictionary<string, string> _paths = new Dictionary<string, string>();
	public List<string> Keys { get; private set; } = new List<string>();

	public SuperuserGameplayCatalog( bool tools )
	{
		if ( tools ) Tools();
		else Weapons();
		Keys.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
	}

	/// <summary>Short ids for the Area Manager's exclusions, refreshed each time an editor opens.</summary>
	public static List<string> Names( bool tools ) => new SuperuserGameplayCatalog( tools ).Keys;

	public string Title( string name ) => _titles[name];
	public string PathFor( string name ) => _paths.ContainsKey( name ) ? _paths[name] : null;

	void Add( string id, string title, string path )
	{
		var name = SuperuserGameplayNames.Normal( id );
		if ( name == "" || name.Length > SuperuserSettingDefinition.MaximumItemLength || name.Contains( ',' ) || name.Contains( ';' ) ) return;
		if ( Keys.Count >= MaximumItems || _titles.ContainsKey( name ) ) return;
		Keys.Add( name );
		_titles[name] = string.IsNullOrWhiteSpace( title ) ? name.Replace( '_', ' ' ).ToTitleCase() : title;
		if ( !string.IsNullOrEmpty( path ) ) _paths[name] = path;
	}

	// Include newly installed modes even if the player has no toolgun or theirs predates the addon.
	void Tools()
	{
		var gun = Player.FindLocalWeapon<Toolgun>();
		if ( gun is not null )
		{
			foreach ( var mode in gun.GetComponents<ToolMode>( true ).Take( MaximumItems ) )
				Add( SuperuserGameplayHooks.ToolName( mode ), Sandbox.InventorySection.Localize( mode.Name ), null );
		}
		foreach ( var type in TypeLibrary.GetTypes<ToolMode>().Take( MaximumItems ) )
		{
			var key = type.ToString();
			if ( key == "ToolMode" || key == "BaseConstraintToolMode" || key == "BaseLengthConstraintTool" || key.Contains( '`' ) ) continue;
			Add( key, "", null );
		}
	}

	// Sandbox's own spawn menu knows addon prefabs outside weapons/<id>/<id>.prefab. Return false from
	// its filter to collect entries without laying out a second menu. Some starter items have no menu entry.
	void Weapons()
	{
		var source = new Sandbox.EntityListLocal();
		source.Category = "Weapon";
		System.Func<ScriptedEntity, bool> collect = entity =>
		{
			if ( Keys.Count < MaximumItems && entity.Prefab is not null )
			{
				var path = entity.Prefab.ResourcePath;
				Add( path, Sandbox.InventorySection.Localize( entity.Title ?? "" ), path );
			}
			return false;
		};
		source.Where = collect;
		try { source.LanguageChanged(); }
		finally { source.Delete( true ); }
		foreach ( var folder in FileSystem.Mounted.FindDirectory( "weapons", "*", false ).Take( MaximumItems ) )
		{
			var path = "weapons/" + folder + "/" + folder + ".prefab";
			if ( FileSystem.Mounted.FileExists( path + "_c" ) || FileSystem.Mounted.FileExists( path ) ) Add( path, "", path );
		}
		Mounted();
		foreach ( var weapon in Game.ActiveScene.GetAllComponents<BaseCombatWeapon>().Take( MaximumItems ) )
			Add( SuperuserGameplayHooks.WeaponName( weapon.GameObject ), "", weapon.GameObject.PrefabInstanceSource );
	}

	void Mounted()
	{
		var mounts = Sandbox.Mounting.Directory.GetAll();
		var remaining = MaximumPrefabs;
		for ( int i = 0; i < mounts.Length && i < MaximumMounts && remaining > 0; i++ )
		{
			var info = mounts[i];
			if ( !info.Mounted ) continue;
			var game = Sandbox.Mounting.Directory.Get( info.Ident );
			if ( game is null || !game.IsIndexed ) continue;
			foreach ( var loader in game.GetAll( Sandbox.Mounting.ResourceType.PrefabFile ).Take( remaining ) )
			{
				remaining--;
				if ( !loader.Flags.Contains( Sandbox.Mounting.ResourceFlags.DeveloperOnly ) && loader.Tags.Contains( "weapon" ) )
					Add( loader.Path, MountedPrefabs.Title( loader.Path ), loader.Path );
			}
		}
	}
}
