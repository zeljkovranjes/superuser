/// <summary>One scene-local pass. Only the engine's installed registry, conventional files and tagged loaders
/// can supply a prefab path. A saved profile or prediction packet can narrow that set, never extend it.</summary>
public sealed class SBWeaponScan
{
	SBWeaponCatalog _catalog;
	Dictionary<string, Dictionary<string, string>> _wanted;
	HashSet<string> _games = new HashSet<string>();
	HashSet<string> _seen = new HashSet<string>();
	List<string> _paths = new List<string>();
	int _path;
	bool _registry;
	List<string> _folders;
	int _folder;
	List<string> _files;
	int _file;
	List<string> _weapons;
	int _weapon;
	Sandbox.Mounting.MountInfo[] _mounts;
	List<Sandbox.Mounting.ResourceLoader> _loaders;
	int _loader;
	int _mount;
	Task _preparing;
	public bool Full => _wanted is null;

	public SBWeaponScan( SBWeaponCatalog catalog, Dictionary<string, Dictionary<string, string>> wanted )
	{
		_catalog = catalog;
		if ( wanted is null ) return;
		var local = false;
		foreach ( var id in wanted.Keys )
		{
			// Ammo and custom enum choices can originate on a different installed weapon.
			foreach ( var key in wanted[id].Keys )
			{
				if ( key == "ammo.primaryammotype" || key == "secondary.ammotype" ) return;
				if ( !key.StartsWith( "custom." ) ) continue;
				var value = wanted[id][key];
				if ( value != "true" && value != "false" && !SuperuserArgumentParser.IsNumber( value ) ) return;
			}
			if ( !id.StartsWith( "mount://" ) )
			{
				if ( !id.StartsWith( "class:" ) ) local = true;
				continue;
			}
			var end = id.IndexOf( '/', 8 );
			if ( end > 8 ) _games.Add( id.Substring( 8, end - 8 ) );
		}
		_wanted = wanted;
		if ( !local )
		{
			_registry = true;
			_weapons = new List<string>();
		}
	}

	void Add( string id )
	{
		if ( _paths.Count >= SBStatWire.MaximumItems || !Full && !_wanted.ContainsKey( id ) || !_seen.Add( id ) ) return;
		if ( !_catalog.Known( id ) ) _paths.Add( id );
	}

	void Entity( ScriptedEntity entry )
	{
		if ( entry is null || entry.Prefab is null || string.IsNullOrEmpty( entry.Prefab.ResourcePath ) ) return;
		var id = entry.Prefab.ResourcePath.TrimStart( '/' ).ToLowerInvariant();
		_catalog.Required[id] = entry.RequiredMount ?? "";
		_catalog.Entities[id] = entry.ResourcePath ?? "";
		if ( !id.StartsWith( "mount://" ) ) Add( id );
	}

	// The public filter exposes script-only registrations and Workshop entities outside weapons/.
	// Returning false avoids building menu rows; never deserialize a prefab inside the callback.
	void Registry()
	{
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

	// Headless hosts without a UI can still resolve local .sent resources without a spawner or a download.
	// FindFile materializes its answer; don't recursively walk the mounted root in one frame.
	void LocalFiles( long until )
	{
		var prefix = _folders[_folder];
		if ( _files is null )
		{
			_files = FileSystem.Mounted.FindFile( prefix, "*.sent_c", prefix != "" ).Take( SBStatWire.MaximumItems ).ToList();
			_file = 0;
		}
		var end = Math.Min( _files.Count, _file + 32 );
		while ( _file < end && DateTime.UtcNow.Ticks < until )
		{
			var file = prefix + _files[_file++];
			if ( !file.EndsWith( ".sent_c" ) || file.Contains( ':' ) || file.Contains( ".." ) ) continue;
			var path = file.Substring( 0, file.Length - 2 );
			try
			{
				var entity = Json.FromNode<ScriptedEntity>( JsonValue.Create( path ) );
				if ( entity is null || !entity.IsMountAvailable || entity.IsRemote || entity.Developer && !ServerSettings.ShowDeveloperEntities ) continue;
				if ( entity.Category == "Weapon" || entity.Category is not null && entity.Category.StartsWith( "Weapon/" ) ) Entity( entity );
			}
			catch ( Exception e ) { Log.Warning( "Superuser: cannot resolve entity " + path + ": " + e.Message ); }
		}
		if ( _file < _files.Count ) return;
		_files = null;
		_folder++;
	}

	// Sandbox indexes a game on its first synchronous WithTag/GetByPath. Prepare on the engine worker
	// first, one enabled game at a time. A cancelled pass owns no continuation touching the scene.
	void Mount()
	{
		var info = _mounts[_mount];
		var game = Sandbox.Mounting.Directory.Get( info.Ident );
		if ( game is not null && game.IsMounted )
		{
			if ( !game.IsIndexed )
			{
				_preparing ??= game.PrepareAsync();
				if ( !_preparing.IsCompleted ) return;
			}
			if ( game.IsIndexed )
			{
				_loaders = MountedPrefabs.WithTag( MountedPrefabs.WeaponTag, info.Ident ).Take( SBStatWire.MaximumItems ).ToList();
				_loader = 0;
			}
		}
		_preparing = null;
		_mount++;
	}

	public bool Step()
	{
		if ( !_registry )
		{
			_registry = true;
			var files = false;
			try
			{
				Registry();
				if ( Networking.IsDedicatedServer )
					files = Full || _wanted.Keys.Any( id => id.EndsWith( ".prefab" ) && !id.StartsWith( "mount://" ) && !_seen.Contains( id ) );
			}
			catch ( Exception e )
			{
				Log.Warning( "Superuser: local weapon registry unavailable: " + e.Message );
				files = true;
			}
			if ( files )
			{
				_folders = new List<string> { "" };
				foreach ( var folder in FileSystem.Mounted.FindDirectory( "", "*", false ).Take( SBStatWire.MaximumItems ) ) _folders.Add( folder + "/" );
			}
			return false;
		}
		if ( _folders is not null && _folder < _folders.Count )
		{
			LocalFiles( DateTime.UtcNow.Ticks + 10000 );
			return false;
		}
		_weapons ??= FileSystem.Mounted.FindDirectory( "weapons", "*", false ).Take( SBStatWire.MaximumItems ).ToList();
		if ( _weapon < _weapons.Count )
		{
			var until = DateTime.UtcNow.Ticks + 10000;
			var end = Math.Min( _weapons.Count, _weapon + 64 );
			while ( _weapon < end && DateTime.UtcNow.Ticks < until )
			{
				var folder = _weapons[_weapon++].ToLowerInvariant();
				var path = "weapons/" + folder + "/" + folder + ".prefab";
				if ( !Full && !_wanted.ContainsKey( path ) || _seen.Contains( path ) ) continue;
				if ( FileSystem.Mounted.FileExists( path + "_c" ) || FileSystem.Mounted.FileExists( path ) ) Add( path );
			}
			return false;
		}
		if ( _path < _paths.Count )
		{
			// A Workshop .sent can reference a game's art from an ordinary local prefab path.
			var id = _paths[_path];
			if ( !id.StartsWith( "mount://" ) && _catalog.Required.ContainsKey( id ) && _catalog.Required[id] != "" )
			{
				var game = Sandbox.Mounting.Directory.Get( _catalog.Required[id] );
				if ( game is not null && game.IsMounted && !game.IsIndexed )
				{
					_preparing ??= game.PrepareAsync();
					if ( !_preparing.IsCompleted ) return false;
				}
				_preparing = null;
			}
			_path++;
			_catalog.Resource( id );
			return false;
		}
		if ( !Full && _games.Count == 0 || _paths.Count >= SBStatWire.MaximumItems ) return true;
		if ( _loaders is not null && _loader < _loaders.Count )
		{
			var end = Math.Min( _loaders.Count, _loader + 64 );
			while ( _loader < end ) Add( _loaders[_loader++].Path.ToLowerInvariant() );
			return false;
		}
		_mounts ??= Sandbox.Mounting.Directory.GetAll();
		while ( _mount < _mounts.Length )
		{
			var info = _mounts[_mount];
			if ( !info.Mounted || !Full && !_games.Contains( info.Ident ) ) { _mount++; continue; }
			Mount();
			return false;
		}
		return true;
	}
}
