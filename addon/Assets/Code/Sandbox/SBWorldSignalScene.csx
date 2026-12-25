/// <summary>Short-lived per-module observations. Revalidate identity, scene and privacy on every use, including retained keys.</summary>
public sealed class SBWorldSignalScene
{
	const int Capacity = 2048;
	const int Page = 512;
	SBWorldSignalSandbox _view;
	Dictionary<string, GameObject> _seen = new Dictionary<string, GameObject>();
	Dictionary<Guid, string> _keys = new Dictionary<Guid, string>();
	List<Guid> _order = new List<Guid>();
	int _next;
	List<GameObject> _results = new List<GameObject>();
	List<GameObject> _near;
	SBLooseWatch _loose;
	bool _scanned;
	HashSet<Guid> _visited = new HashSet<Guid>();
	List<Component> _visuals = new List<Component>();
	GameObject _visualRoot;
	float _nextBounds;
	bool _bounded;
	Vector3 _mins;
	Vector3 _maxs;

	public SBWorldSignalScene( SBWorldSignalSandbox view ) { _view = view; }

	public bool Visible( GameObject go )
	{
		if ( go is null || !go.IsValid() || go.IsDestroyed || go.Scene != _view.Host.Scene ) return false;
		if ( (go.Flags & GameObjectFlags.Hidden) != (GameObjectFlags)0 || (go.Root.Flags & GameObjectFlags.Hidden) != (GameObjectFlags)0 ) return false;
		if ( _view.Script.State.Vanish.Count == 0 ) return true;
		return !_view.Hidden( _view.Adapter.PlayerOf( go ) ) && !_view.Hidden( _view.Adapter.ScriptOwner( go ) ) && !_view.Hidden( go.Network.Owner )
			&& (!go.Network.Active || !_view.Hidden( Connection.Find( go.Network.CreatorId ) ));
	}

	public string Observe( GameObject go )
	{
		if ( !Visible( go ) ) return "";
		var id = go.Id;
		if ( _keys.ContainsKey( id ) )
		{
			var known = _keys[id];
			if ( _seen[known] == go ) return known;
			_seen.Remove( known );
		}
		else if ( _order.Count < Capacity ) _order.Add( id );
		else
		{
			var expired = _order[_next];
			_seen.Remove( _keys[expired] );
			_keys.Remove( expired );
			_order[_next] = id;
			_next = (_next + 1) % Capacity;
		}
		var key = Guid.NewGuid().ToString();
		_keys[id] = key;
		_seen[key] = go;
		return key;
	}

	public GameObject Resolve( string key )
	{
		if ( !_seen.ContainsKey( key ) ) return null;
		var go = _seen[key];
		return Visible( go ) ? go : null;
	}

	public static string Angle( Rotation rotation )
	{
		var angles = rotation.Angles();
		return SBWorldSignalSandbox.Point( new Vector3( angles.pitch, angles.yaw, angles.roll ) );
	}

	public SBValue Call( string name, List<SBValue> args )
	{
		if ( name == "scene.read" )
		{
			var field = args[1].Text;
			if ( field == "gravity" || field == "isNoclipping" || field == "noclipAllowed" || field == "noclipScale" || field == "protection" || field == "noclipWalk" || field == "noclipRun" )
			{
				var body = Resolve( args[0].Text );
				return SBDataValue.Text( body is null ? "" : PhysicsField( body.Components.Get<Player>(), field ) );
			}
		}
		switch ( name )
		{
			case "observe.scan":
				_loose ??= new SBLooseWatch( _view );
				_scanned = true;
				return SBDataValue.Int( _loose.Collect( SBMotion.Read( args[0] ), SBWorldSignalSandbox.Index( args[1] ) ) );
			case "observe.near": return SBDataValue.Int( Nearby( args[0].Text, SBMotion.Read( args[1] ) ) );
			case "observe.at":
				var slot = SBWorldSignalSandbox.Index( args[0] );
				if ( _scanned ) return SBDataValue.Text( slot < 0 || slot >= _loose.Keys.Count ? "" : _loose.Keys[slot] );
				return SBDataValue.Text( _near is null || slot < 0 || slot >= _near.Count ? "" : Observe( _near[slot] ) );
			case "scene.body": return SBDataValue.Text( Observe( _view.Pawn( args[0] )?.GameObject ) );
			case "scene.hit":
				var hit = _view.Script.Motion?.LastHit;
				var key = Observe( hit );
				if ( key != "" && _view.WatchGrips ) _view.Hub?.Watch( hit );
				return SBDataValue.Text( key );
			case "scene.subject": return SBDataValue.Text( Observe( _view.Script.Subject ) );
			case "scene.created":
				var made = _view.Hub?.Created;
				var created = SBWorldSignalSandbox.Index( args[0] );
				return SBDataValue.Text( made is null || created < 0 || created >= Page || created >= made.Count ? "" : Observe( made[created] ) );
			case "scene.at":
				var index = SBWorldSignalSandbox.Index( args[0] );
				return SBDataValue.Text( index < 0 || index >= _results.Count ? "" : Observe( _results[index] ) );
			case "scene.list": return SBDataValue.Int( Search( args ) );
			case "scene.pvp": return SBDataValue.Bool( ServerSettings.AllowPvp );
			case "scene.bounds": return SBDataValue.Text( Bounds( args[0].Text ) );
			case "scene.maySelect":
				var actor = _view.Who( args[0] );
				var target = Resolve( args[1].Text );
				return SBDataValue.Bool( actor is not null && target is not null && _view.Scan() && Selectable( target.Root, actor ) );
		}
		var go = Resolve( args[0].Text );
		if ( name == "scene.visualCount" ) return SBDataValue.Int( Visuals( go ) );
		if ( go is null ) return SBDataValue.Text( "" );
		if ( name == "observe.entity" ) return SBDataValue.Text( Entity( go, args[1].Text ) );
		if ( name == "scene.read" ) return SBDataValue.Text( Read( go, args[1].Text ) );
		if ( name == "scene.model" ) return SBDataValue.Text( SBWorldSignalCombat.Model( _view, go, null, args[1].Text ) );
		if ( name == "scene.visual" ) return SBDataValue.Text( VisualField( Visual( go, SBWorldSignalSandbox.Index( args[1] ) ), args[2].Text ) );
		if ( name == "scene.closest" )
		{
			var point = SBGeometry.Single( args[1].Text );
			var body = Body( go );
			return SBDataValue.Text( body is null || !body.Active || point is null ? "" : SBWorldSignalSandbox.Point( body.FindClosestPoint( Vector( point ) ) ) );
		}
		throw new Exception( "Unknown scene query." );
	}

	public static Vector3 Vector( SBGeometry point ) => new Vector3( (float)point.X( 0 ), (float)point.Y( 0 ), (float)point.Z( 0 ) );

	public static bool Selectable( GameObject root, Connection player )
	{
		var ask = new IToolgunEvent.SelectEvent { User = player };
		root.RunEvent<IToolgunEvent>( x => x.OnToolgunSelect( ask ) );
		return !ask.Cancelled;
	}

	Rigidbody Body( GameObject go )
	{
		var body = go.Components.GetInAncestorsOrSelf<Rigidbody>() ?? go.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndDescendants );
		return body is not null && body.IsValid() && Visible( body.GameObject ) ? body : null;
	}

	string Read( GameObject go, string field )
	{
		switch ( field )
		{
			case "root": return Observe( go.Root );
			case "parent": return go.IsRoot ? "" : Observe( go.Parent );
			case "name": return SBWorldSignalSandbox.Label( go.Name );
			case "path": return SBWorldSignalSandbox.Asset( SBGameExports.Path( go ) );
			case "owner": return _view.Id( _view.Adapter.ScriptOwner( go ) );
			case "creator": return go.Network.Active ? _view.Id( Connection.Find( go.Network.CreatorId ) ) : "";
			case "simulator": return _view.Id( go.Network.Owner );
			case "player": return _view.Id( SBGameContacts.PlayerOwner( go ) );
			case "position": return SBWorldSignalSandbox.Point( go.WorldPosition );
			case "rotation": return Angle( go.WorldRotation );
			case "scale": return SBWorldSignalSandbox.Point( go.WorldScale );
			case "finite": return SBWorldSignalSandbox.Bool( go.WorldScale.IsFinite && go.WorldPosition.IsFinite );
			case "mins": return SBWorldSignalSandbox.Point( go.GetBounds().Mins );
			case "maxs": return SBWorldSignalSandbox.Point( go.GetBounds().Maxs );
			case "prefab": return SBWorldSignalSandbox.Bool( go.IsPrefabInstance );
			case "world": return SBWorldSignalSandbox.Bool( go.Root.Tags.Has( "world" ) );
			case "map": return SBWorldSignalSandbox.Bool( MapFixture( go ) );
			case "jail": return SBWorldSignalSandbox.Bool( go.Root.Tags.Has( "superuser_jail" ) );
			case "noclip": return SBWorldSignalSandbox.Bool( go.Tags.Has( "noclip" ) );
			case "flung": return SBWorldSignalSandbox.Bool( go.Root.Tags.Has( "superuser_flung" ) );
			case "driven": return SBWorldSignalSandbox.Bool( go.Root.Components.Get<DrivenProp>() is not null );
			case "camera":
				var camera = go.Components.Get<CameraEntity>();
				return camera is null || !camera.Active ? "" : SBWorldSignalSandbox.Point( camera.ViewTransform.Position );
			case "thrown":
				var velocity = DamageBlame.GetThrownVelocity( go.Root );
				return velocity.HasValue ? SBWorldSignalSandbox.Point( velocity.Value ) : "";
		}
		var body = Body( go );
		if ( body is null ) return "";
		switch ( field )
		{
			case "body": return Observe( body.GameObject );
			case "active": return SBWorldSignalSandbox.Bool( body.Active );
			case "velocity": return SBWorldSignalSandbox.Point( body.Velocity );
			case "motion": return SBWorldSignalSandbox.Bool( body.MotionEnabled );
			case "mass": return SBWorldSignalSandbox.Number( body.Mass );
		}
		return "";
	}

	string Entity( GameObject go, string field )
	{
		switch ( field )
		{
			case "name": case "owner": case "player": case "position": case "rotation": case "scale":
			case "velocity": case "mins": case "maxs": case "thrown": return Read( go, field );
			case "prop": return SBWorldSignalSandbox.Bool( go.Components.Get<Prop>() is not null );
			case "scaleRaw": return SBObservation.Scale( go.WorldScale );
			case "modelScaleRaw": return SBWorldSignalCombat.Model( _view, go, null, "scaleRaw" );
			case "model": return SBWorldSignalCombat.Model( _view, go, null, "path" );
			case "modelPosition": return SBWorldSignalCombat.Model( _view, go, null, "position" );
			case "modelRotation": return SBWorldSignalCombat.Model( _view, go, null, "rotation" );
			case "modelScale": return SBWorldSignalCombat.Model( _view, go, null, "scale" );
			case "visual": return SBWorldSignalCombat.Visual( _view, go, _loose?.Find( go ) );
		}
		return "";
	}

	int Nearby( string point, double radius )
	{
		_scanned = false;
		_near?.Clear();
		if ( radius <= 0 || radius > 2048 || !_view.Scan() ) return 0;
		var center = SBGeometry.Single( point );
		if ( center is null ) return 0;
		_near ??= new List<GameObject>();
		var seen = 0;
		foreach ( var item in _view.Host.Scene.FindInPhysics( new Sphere( Vector( center ), (float)radius ) ) )
		{
			if ( ++seen > 512 || _near.Count >= 32 ) break;
			if ( !Visible( item ) ) continue;
			var prop = item.Components.GetInAncestorsOrSelf<Prop>();
			if ( prop is null || !Visible( prop.GameObject ) || _near.Contains( prop.GameObject ) || SBGameContacts.PlayerOwner( prop.GameObject ) is not null ) continue;
			var body = prop.Components.Get<Rigidbody>();
			if ( body is not null && body.Active && body.MotionEnabled && !prop.IsStatic ) _near.Add( prop.GameObject );
		}
		return _near.Count;
	}

	public int Inventory( PlayerInventory inventory )
	{
		_results.Clear();
		if ( inventory is null || !_view.Scan() ) return 0;
		var seen = 0;
		foreach ( var item in inventory.Items )
		{
			if ( ++seen > 64 ) break;
			if ( item is BaseCombatWeapon gun && gun.IsValid() && Visible( gun.GameObject ) && !_view.Hidden( gun.Network.Owner ) ) _results.Add( gun.GameObject );
		}
		return _results.Count;
	}

	int _skip;
	void Add( GameObject go )
	{
		if ( _results.Count >= Page || !Visible( go ) || !_visited.Add( go.Id ) ) return;
		if ( _skip > 0 ) _skip--;
		else _results.Add( go );
	}

	int Search( List<SBValue> args )
	{
		_results.Clear();
		_visited.Clear();
		_skip = args.Count > 3 ? SBWorldSignalSandbox.Index( args[3] ) : 0;
		if ( _skip < 0 || !_view.Scan() ) return 0;
		var kind = args[0].Text;
		var scene = _view.Host.Scene;
		var seen = 0;
		if ( kind == "cameras" )
		{
			foreach ( var camera in scene.GetAllComponents<CameraEntity>() )
			{
				if ( ++seen > Page ) break;
				if ( camera.Active ) Add( camera.GameObject );
			}
		}
		else if ( kind == "pushes" )
		{
			foreach ( var push in scene.GetAllComponents<TriggerPush>() )
			{
				if ( ++seen > Page ) break;
				Add( push.GameObject );
			}
		}
		else if ( kind == "network" )
		{
			foreach ( var root in scene.Children )
			{
				if ( ++seen > 8192 || _results.Count >= Page ) break;
				if ( root.Network.Active && root.Network.CreatorId != Guid.Empty ) Add( root );
			}
		}
		else if ( kind == "nearby" && args.Count > 2 )
		{
			var point = SBGeometry.Single( args[1].Text );
			var radius = SuperuserArgumentParser.ReadNumber( args[2].Text );
			if ( point is null || radius <= 0 || radius > 2048 ) return 0;
			foreach ( var go in scene.FindInPhysics( new Sphere( Vector( point ), (float)radius ) ) )
			{
				if ( ++seen > 1024 || _results.Count >= Page ) break;
				Add( go );
			}
		}
		else if ( args.Count > 1 )
		{
			var start = Resolve( args[1].Text );
			if ( start is null ) return 0;
			if ( kind == "connected" ) Connected( start.Root );
			if ( kind == "links" )
			{
				if ( start != start.Root ) Add( start.Root );
				foreach ( var joint in start.Components.GetAll<Joint>( FindMode.EverythingInSelfAndDescendants ) )
				{
					if ( ++seen > Page ) break;
					if ( joint.Body is not null && joint.Body.IsValid() ) Add( joint.Body.Root );
				}
				foreach ( var filter in start.Components.GetAll<PhysicsFilter>( FindMode.EverythingInSelfAndDescendants ) )
				{
					if ( ++seen > Page ) break;
					if ( filter.Body is not null && filter.Body.IsValid() ) Add( filter.Body.Root );
				}
			}
			if ( kind == "tree" || kind == "bodies" )
			{
				foreach ( var go in start.GetAllObjects( true ) )
				{
					if ( ++seen > 4096 || _results.Count >= Page ) break;
					if ( kind == "tree" || go.Components.Get<Rigidbody>( FindMode.EverythingInSelf ) is not null ) Add( go );
				}
			}
		}
		return _results.Count;
	}

	void Connected( GameObject root )
	{
		var skip = _skip;
		_skip = 0;
		Add( root );
		var bodies = 0;
		var joints = 0;
		for ( int i = 0; i < _results.Count && bodies < 128 && joints < 256; i++ )
		{
			foreach ( var body in _results[i].Components.GetAll<Rigidbody>( FindMode.EverythingInSelfAndDescendants ) )
			{
				if ( ++bodies > 128 || joints >= 256 ) break;
				foreach ( var joint in body.Joints )
				{
					if ( ++joints > 256 ) break;
					if ( joint.Object1 is not null && joint.Object1.IsValid() ) Add( joint.Object1.Root );
					if ( joint.Object2 is not null && joint.Object2.IsValid() ) Add( joint.Object2.Root );
				}
			}
		}
		if ( skip > 0 ) _results.RemoveRange( 0, Math.Min( skip, _results.Count ) );
	}

	static string Kind( Component component )
	{
		if ( component is HighlightOutline ) return "outline";
		if ( component is Light || component is AmbientLight || component is EnvmapProbe || component is IndirectLightVolume ) return "lights";
		if ( component is SkyBox2D ) return "sky";
		if ( component is VolumetricFogVolume || component is GradientFog || component is CubemapFog ) return "fog";
		if ( component is PostProcessVolume || component is BasePostProcess || component is PostProcess ) return "postprocess";
		return component is CameraComponent ? "cameras" : "";
	}

	int Visuals( GameObject root )
	{
		_visualRoot = root;
		_visuals.Clear();
		if ( root is null || !_view.Scan() ) return 0;
		var seen = 0;
		foreach ( var component in root.Components.GetAll<Component>( FindMode.EverythingInSelfAndDescendants ) )
		{
			if ( ++seen > Page ) break;
			if ( Kind( component ) != "" && Visible( component.GameObject ) ) _visuals.Add( component );
		}
		return _visuals.Count;
	}

	public Component Visual( GameObject root, int index )
	{
		if ( root != _visualRoot || index < 0 || index >= _visuals.Count ) return null;
		var component = _visuals[index];
		return component.IsValid() && Visible( component.GameObject ) && component.GameObject.Root == root.Root ? component : null;
	}

	string VisualField( Component component, string field )
	{
		if ( component is null ) return "";
		if ( field == "kind" ) return Kind( component );
		if ( field == "object" ) return Observe( component.GameObject );
		if ( field == "active" ) return SBWorldSignalSandbox.Bool( component.Active );
		if ( field == "prefab" ) return SBWorldSignalSandbox.Bool( component.GameObject.IsPrefabInstance );
		if ( field != "class" ) return "";
		var text = component.ToString() ?? "";
		var cut = Math.Max( text.LastIndexOf( '.' ), text.LastIndexOf( '+' ) );
		return SBWorldSignalSandbox.Label( text.Substring( cut + 1 ) );
	}

	string PhysicsField( Player pawn, string field )
	{
		if ( pawn is null ) return "";
		if ( field == "gravity" ) return SBWorldSignalSandbox.Point( pawn.Scene.PhysicsWorld.Gravity );
		if ( field == "isNoclipping" ) return SBWorldSignalSandbox.Bool( pawn.IsNoclipping );
		if ( field == "noclipAllowed" ) return SBWorldSignalSandbox.Bool( SBGameNoclip.Allowed( _view.Script.State, pawn.Network.Owner ) );
		if ( field == "noclipScale" ) return SBWorldSignalSandbox.Number( NoclipMoveMode.SpeedScale );
		if ( field == "protection" )
		{
			var net = SuperuserPropProtectionNet.Find( pawn.Scene );
			return net is null || !net.IsRunning ? SBPropPolicy.PropKillOff : net.State.Settings.PropKillMode;
		}
		var mode = pawn.Components.Get<NoclipMoveMode>( true );
		if ( mode is null ) return "";
		if ( field == "noclipWalk" ) return SBWorldSignalSandbox.Number( mode.WalkSpeed );
		if ( field == "noclipRun" ) return SBWorldSignalSandbox.Number( mode.RunSpeed );
		return "";
	}

	// A map root can contain both static collision and unrelated props on sibling branches.
	public static bool MapFixture( GameObject go )
	{
		var root = go.Root;
		if ( root.Tags.Has( "world" ) || go.Tags.Has( "world" ) || root.Components.Get<MapInstance>( FindMode.EverythingInSelf ) is not null
			|| go.Components.Get<MapObjectComponent>( FindMode.EverythingInSelfAndAncestors ) is not null ) return true;
		// A freshly created weld adds Ownable children even to an unowned, static floor.
		var up = FindMode.EverythingInSelfAndAncestors;
		return go.Components.Get<Ownable>( up ) is null && go.Components.Get<Rigidbody>( up ) is null
			&& go.Components.Get<Player>( up ) is null && go.Components.Get<Prop>( up ) is null && !root.Tags.Has( "removable" );
	}

	public static bool MapSolid( GameObject go )
	{
		if ( go is null ) return true;
		if ( !go.IsValid() || go.IsDestroyed ) return false;
		var root = go.Root;
		if ( go.Tags.Has( "camera_entity" ) || go.Tags.Has( "noclip" ) || go.Tags.Has( "superuser_jail" )
			|| root.Tags.Has( "camera_entity" ) || root.Tags.Has( "noclip" ) || root.Tags.Has( "superuser_jail" ) ) return false;
		var map = root.Components.Get<MapInstance>() is not null;
		if ( !map && root.Tags.Has( "world" ) ) return true;
		var branch = map ? go : root;
		var mode = map ? FindMode.EverythingInSelfAndAncestors : FindMode.EverythingInSelfAndDescendants;
		return branch.Components.Get<Rigidbody>( mode ) is null && branch.Components.Get<Prop>( mode ) is null
			&& branch.Components.Get<Ownable>( mode ) is null && branch.Components.Get<Player>( mode ) is null;
	}

	void Include( BBox bounds )
	{
		if ( !bounds.Mins.IsFinite || !bounds.Maxs.IsFinite ) return;
		_mins = _bounded ? Vector3.Min( _mins, bounds.Mins ) : bounds.Mins;
		_maxs = _bounded ? Vector3.Max( _maxs, bounds.Maxs ) : bounds.Maxs;
		_bounded = true;
	}

	string Bounds( string field )
	{
		if ( RealTime.Now >= _nextBounds )
		{
			var scene = _view.Host.Scene;
			_bounded = false;
			var n = 0;
			foreach ( var map in scene.GetAllComponents<MapInstance>() )
			{
				if ( ++n > 64 ) break;
				if ( map.Bounds.Size.Length > 0f ) Include( map.Bounds );
			}
			var loading = n > 0 && !_bounded;
			n = 0;
			foreach ( var tile in scene.GetAllComponents<Terrain>() )
			{
				if ( ++n > 64 ) break;
				if ( tile.TerrainSize <= 0 || !MapSolid( tile.GameObject ) ) continue;
				var box = new BBox( Vector3.Zero, new Vector3( tile.TerrainSize, tile.TerrainSize, tile.TerrainHeight ) );
				Include( box.Transform( tile.WorldTransform ) );
			}
			n = 0;
			foreach ( var collider in scene.GetAllComponents<Collider>() )
			{
				if ( ++n > 8192 ) break;
				if ( collider.Static && MapSolid( collider.GameObject ) ) Include( collider.GetWorldBounds() );
			}
			_nextBounds = RealTime.Now + (loading || !_bounded ? 3f : 60f);
		}
		if ( !_bounded || (field != "mins" && field != "maxs") ) return "";
		return SBWorldSignalSandbox.Point( field == "mins" ? _mins : _maxs );
	}
}
