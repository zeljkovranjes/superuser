/// <summary>
/// The map around a recording, in the preview's private scene. Drawn parts only: no map scripts, triggers, sounds or
/// collisions, and nothing is ever sent over the network.
/// </summary>
public sealed class SBPreviewScenery : SBPreviewWorld
{
	const int MaximumObjects = 8192;
	const double Slice = 0.004;
	static readonly HashSet<string> Drawn = new HashSet<string>
	{
		"Sandbox.ModelRenderer", "Sandbox.AggregateRenderer", "Sandbox.MeshComponent", "Sandbox.Terrain", "Sandbox.SkyBox2D",
		"Sandbox.DirectionalLight", "Sandbox.PointLight", "Sandbox.SpotLight", "Sandbox.AmbientLight", "Sandbox.EnvmapProbe",
		"Sandbox.GradientFog", "Sandbox.CubemapFog", "Sandbox.Decal", "Sandbox.TextRenderer"
	};
	Scene _scene;
	GameObject _stage;
	List<GameObject> _defaults;
	string _wanted;
	List<JsonObject> _nodes = new List<JsonObject>();
	List<GameObject> _parents = new List<GameObject>();
	int _made;
	MapInstance _world;
	List<string> _worlds;
	Vector3 _size;
	double _until;
	bool _lookup;
	string _local;
	string _outline;

	/// <summary>live, file, loading, survey, none, or empty before anything was asked for.</summary>
	public string State { get; private set; } = "";

	/// <param name="defaults">Lights to turn off once the map brings its own.</param>
	public SBPreviewScenery( Scene scene, List<GameObject> defaults )
	{
		_scene = scene;
		_defaults = defaults;
	}

	/// <summary>Null hides it. An empty key means the current map, whatever it is.</summary>
	public void Show( string key, string outline, SBArchiveSnapshot data )
	{
		if ( key is null )
		{
			if ( _stage.IsValid() ) _stage.Enabled = false;
			return;
		}
		if ( _wanted != key )
		{
			Clear();
			_wanted = key;
			Begin( key, data );
		}
		else if ( _stage.IsValid() && !_stage.Enabled ) _stage.Enabled = true;
		Step();
		if ( State == "none" && !string.IsNullOrEmpty( outline ) && _outline != outline )
		{
			_outline = outline;
			if ( SBSurvey.Read( data.Stream( outline ) ) is SBSurvey survey ) Outline( survey );
		}
		data.Scenery = State;
	}

	void Begin( string key, SBArchiveSnapshot data )
	{
		_stage = _scene.CreateObject( true );
		// Inherited by everything below it, so no part of a map can be spawned for other players.
		_stage.Flags = _stage.Flags | GameObjectFlags.NotNetworked | GameObjectFlags.NotSaved;
		_stage.NetworkMode = NetworkMode.Never;
		_local ??= SuperuserReplayMap.Fingerprint( Game.ActiveScene );
		if ( key == "" || key == data.Place || key == _local ) { State = "live"; Live(); return; }
		State = "loading";
		if ( Open( data.Entry.Map ) ) return;
		// A published map names its file. Only a file that is already here can be opened: a player can't add a map to a server.
		if ( data.Entry.Map.Contains( '.' ) && !data.Entry.Map.Contains( '/' ) ) Find( data.Entry.Map );
		else State = "none";
	}

	async Task Find( string ident )
	{
		var stage = _stage;
		_lookup = true;
		var package = await Package.FetchAsync( ident, true );
		// Closed, or showing another map by now.
		if ( stage != _stage || !stage.IsValid() ) return;
		_lookup = false;
		if ( package is null || !Open( (package.PrimaryAsset ?? "").Replace( ".vmap", ".vpk" ) ) ) State = "none";
	}

	static bool Exists( string path ) => FileSystem.Mounted.FileExists( path );

	bool Open( string path )
	{
		if ( string.IsNullOrEmpty( path ) || !path.Contains( '/' ) || path.Contains( ".." ) ) return false;
		var dot = path.LastIndexOf( '.' );
		if ( dot < 0 ) return false;
		var name = path.Substring( 0, dot );
		if ( path.EndsWith( ".scene" ) && (Exists( path + "_c" ) || Exists( path )) )
		{
			var file = SceneFile.Load( path );
			if ( file is null || file.IsError || file.GameObjects is null ) return false;
			foreach ( var node in file.GameObjects ) Add( node, _stage );
			return _nodes.Count > 0;
		}
		if ( !Exists( name + ".vpk" ) ) return false;
		World( name + ".vpk" );
		return true;
	}

	void Add( JsonObject node, GameObject parent )
	{
		if ( node is null ) return;
		_nodes.Add( node );
		_parents.Add( parent );
	}

	void World( string path )
	{
		var go = _scene.CreateObject( false );
		go.Parent = _stage;
		_world = go.Components.Create<MapInstance>();
		_world.EnableCollision = false;
		_world.UseMapFromLaunch = false;
		_world.MapName = path;
		_until = RealTime.NowDouble + 30;
		go.Enabled = true;
	}

	// A few milliseconds a frame: a large map must not freeze the viewer's game while it opens.
	void Step()
	{
		if ( _lookup ) return;
		var stop = RealTime.NowDouble + Slice;
		while ( _nodes.Count > 0 && RealTime.NowDouble < stop )
		{
			var last = _nodes.Count - 1;
			var node = _nodes[last];
			var parent = _parents[last];
			_nodes.RemoveAt( last );
			_parents.RemoveAt( last );
			if ( _made++ < MaximumObjects ) Build( node, parent );
		}
		if ( _world is not null )
		{
			if ( _world.IsValid() && _world.IsLoaded )
			{
				// Only one of the candidates is the live map: its size tells which.
				if ( _worlds is not null && (_world.Bounds.Size - _size).Length > 1f ) { NextWorld(); return; }
				Inert( _world.GameObject );
				_world = null;
				_worlds = null;
			}
			else if ( !_world.IsValid() || RealTime.NowDouble > _until ) { if ( _worlds is not null ) NextWorld(); else { _world = null; if ( State == "loading" ) State = "none"; } }
			return;
		}
		if ( _nodes.Count > 0 || State != "loading" ) return;
		State = "file";
		// Two suns would wash the map out.
		if ( _stage.Components.Get<DirectionalLight>( FindMode.EnabledInSelfAndDescendants ) is not null ) _defaults[1].Enabled = false;
	}

	void NextWorld()
	{
		if ( _world.IsValid() ) _world.GameObject.Destroy();
		_world = null;
		if ( _worlds.Count == 0 ) { _worlds = null; return; }
		var path = _worlds[0];
		_worlds.RemoveAt( 0 );
		World( path );
	}

	// The map component also creates the map's own objects. Keep what is drawn and drop the rest before it runs a frame.
	static bool Shown( Component item ) => item is ModelRenderer || item is AggregateRenderer || item is MeshComponent || item is SkyBox2D || item is Light
		|| item is EnvmapProbe || item is GradientFog || item is CubemapFog || item is Decal || item is TextRenderer || item is Terrain;

	static void Inert( GameObject root )
	{
		foreach ( var item in root.Components.GetAll<Component>( FindMode.EverythingInDescendants ).ToList() )
			if ( item.IsValid() && !Shown( item ) ) item.Destroy();
	}

	static void Copy( JsonObject from, JsonObject to, string name )
	{
		if ( from[name] is not null ) to[name] = from[name].DeepClone();
	}

	void Build( JsonObject node, GameObject parent )
	{
		var kept = new JsonArray();
		if ( node["Components"] is JsonArray components )
			foreach ( var item in components )
			{
				if ( item is not JsonObject component ) continue;
				var type = component["__type"]?.ToString() ?? "";
				if ( Drawn.Contains( type ) )
				{
					var copy = component.DeepClone() as JsonObject;
					copy.Remove( "__guid" );
					kept.Add( copy );
				}
				// A prop makes its own renderer when the game runs. Draw its model without the prop.
				else if ( type == "Sandbox.Prop" && component["Model"] is not null )
				{
					var model = new JsonObject();
					model["__type"] = JsonValue.Create( "Sandbox.ModelRenderer" );
					model["__enabled"] = JsonValue.Create( true );
					Copy( component, model, "Model" );
					Copy( component, model, "Tint" );
					Copy( component, model, "BodyGroups" );
					Copy( component, model, "MaterialGroup" );
					kept.Add( model );
				}
			}
		var plain = new JsonObject();
		foreach ( var name in new string[] { "__version", "Name", "Position", "Rotation", "Scale", "Enabled" } ) Copy( node, plain, name );
		plain["NetworkMode"] = JsonValue.Create( 0 );
		plain["Components"] = kept;
		plain["Children"] = new JsonArray();
		var go = _scene.CreateObject( false );
		go.Parent = parent;
		try { go.Deserialize( plain ); }
		catch ( Exception ) { go.Destroy(); return; }
		if ( node["Children"] is JsonArray children ) foreach ( var child in children ) Add( child as JsonObject, go );
	}

	// Static parts of the map being played. Players, props and anything a player made are left out.
	static bool Fixed( Component item )
	{
		if ( !item.Active || item.Components.GetInAncestorsOrSelf<Rigidbody>() is not null || item.Components.GetInAncestorsOrSelf<PlayerController>() is not null ) return false;
		var root = item.GameObject.Root;
		if ( root.Tags.Has( "world" ) || item.GameObject.Tags.Has( "world" ) ) return true;
		return !root.Network.Active && !item.GameObject.Network.Active;
	}

	GameObject Place( Component source )
	{
		var go = _scene.CreateObject( false );
		go.Parent = _stage;
		go.WorldTransform = source.WorldTransform;
		return go;
	}

	void Live()
	{
		var live = Game.ActiveScene;
		var count = 0;
		foreach ( var sky in live.GetAllComponents<SkyBox2D>() )
		{
			if ( !sky.Active || sky.SkyMaterial is null ) continue;
			var go = Place( sky );
			var dome = go.Components.Create<SkyBox2D>();
			dome.SkyMaterial = sky.SkyMaterial;
			dome.Tint = sky.Tint;
			go.Enabled = true;
			break;
		}
		foreach ( var sun in live.GetAllComponents<DirectionalLight>() )
		{
			if ( !Fixed( sun ) ) continue;
			var go = Place( sun );
			var light = go.Components.Create<DirectionalLight>();
			light.LightColor = sun.LightColor;
			light.SkyColor = sun.SkyColor;
			go.Enabled = true;
			_defaults[1].Enabled = false;
			break;
		}
		// Baked worlds keep their pieces in aggregates. Their meshes are shared with the live map, not copied.
		foreach ( var batch in live.GetAllComponents<AggregateRenderer>() )
		{
			if ( ++count > MaximumObjects || !batch.Active || batch.Model is null || batch.Model.IsError || batch.Fragments is null || batch.Fragments.Count == 0 ) continue;
			var go = Place( batch );
			var copy = go.Components.Create<AggregateRenderer>();
			copy.Model = batch.Model;
			copy.Fragments = batch.Fragments;
			copy.Tint = batch.Tint;
			go.Enabled = true;
		}
		foreach ( var ground in live.GetAllComponents<Terrain>() )
		{
			if ( !ground.Active || ground.Storage is null ) continue;
			var go = Place( ground );
			var copy = go.Components.Create<Terrain>();
			copy.EnableCollision = false;
			copy.Storage = ground.Storage;
			copy.MaterialOverride = ground.MaterialOverride;
			copy.TerrainSize = ground.TerrainSize;
			copy.TerrainHeight = ground.TerrainHeight;
			go.Enabled = true;
		}
		foreach ( var model in live.GetAllComponents<ModelRenderer>() )
		{
			if ( ++count > MaximumObjects || model is SkinnedModelRenderer || model.Model is null || model.Model.IsError || !Fixed( model ) ) continue;
			var go = Place( model );
			var copy = go.Components.Create<ModelRenderer>();
			copy.Model = model.Model;
			copy.Tint = model.Tint;
			copy.BodyGroups = model.BodyGroups;
			copy.MaterialGroup = model.MaterialGroup;
			copy.MaterialOverride = model.MaterialOverride;
			go.Enabled = true;
		}
		// The world of a compiled map isn't made of objects. Find its file again by its size.
		foreach ( var map in live.GetAllComponents<MapInstance>() )
		{
			if ( !map.IsLoaded || map.Bounds.Size.Length < 1f ) continue;
			_size = map.Bounds.Size;
			_worlds = new List<string>();
			var seen = 0;
			foreach ( var found in FileSystem.Mounted.FindFile( "maps", "*.vpk", true ) )
			{
				if ( ++seen > 512 || _worlds.Count >= 16 ) break;
				if ( found.StartsWith( "editor/" ) || found.StartsWith( "dev/" ) || found.EndsWith( "_bakeresourcecache.vpk" ) ) continue;
				var path = "maps/" + found;
				if ( map.MapName is not null && map.MapName.Replace( ".vmap", ".vpk" ).EndsWith( found ) ) _worlds.Insert( 0, path );
				else _worlds.Add( path );
			}
			if ( _worlds.Count > 0 ) NextWorld();
			else _worlds = null;
			break;
		}
	}

	/// <summary>The live map is only copied to look at, so ask the real one what is in the way.</summary>
	public override double Reach( SBGeometry from, SBGeometry to )
	{
		if ( State != "live" || !Game.ActiveScene.IsValid() ) return 1;
		return Game.ActiveScene.Trace.Sphere( 6f, SBMotion.Vector( from ), SBMotion.Vector( to ) ).IgnoreDynamic()
			.WithoutTags( "player", "playercontroller", "trigger", "playerclip", "ragdoll" ).Run().Fraction;
	}

	void Outline( SBSurvey survey )
	{
		foreach ( var model in SBSurveyMesh.Create( survey ) )
		{
			if ( model is null ) continue;
			var go = _scene.CreateObject( false );
			go.Parent = _stage;
			go.Components.Create<ModelRenderer>().Model = model;
			go.Enabled = true;
		}
		State = "survey";
	}

	public void Clear()
	{
		_outline = null;
		_nodes.Clear();
		_parents.Clear();
		_made = 0;
		_world = null;
		_worlds = null;
		_lookup = false;
		_wanted = null;
		State = "";
		if ( _stage.IsValid() ) _stage.Destroy();
		_stage = null;
		_defaults[1].Enabled = true;
	}
}
