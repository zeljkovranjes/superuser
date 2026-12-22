/// <summary>Private server-side selection. Only the random token crosses the network as an action argument.</summary>
public sealed class SUPerfTarget
{
	public string Kind;
	public string Key;
	public string Stable;
	public string Ticket;
	public List<Vector3> Locations;
	public string Name;
	public Vector3 Position;
	public Connection Player;
	public SBInstance Module;
	public SBProject Project;
	public int Total;
	public int Props;
	public int Awake;
	public int Fast;
	public int Deep;
	public int Tested;
	public int Ragdolls;
	public int Npcs;
	public string Primary = "";
	public HashSet<string> Owners;
	public HashSet<string> Subjects;
	public void Subject( string id )
	{
		Subjects ??= new HashSet<string>();
		Subjects.Add( id );
	}
	public bool Hidden( SuperuserHostState state )
	{
		if ( Subjects is not null ) foreach ( var id in Subjects ) if ( state.Vanish.IsVanished( id ) ) return true;
		return false;
	}
	public Dictionary<Guid, Guid> Members = new Dictionary<Guid, Guid>();

	public JsonObject Row( bool ownership, int awake, string token )
	{
		var actions = token is not null;
		var row = new JsonObject();
		row["name"] = JsonValue.Create( Name );
		if ( actions )
		{
			row["token"] = JsonValue.Create( token );
			if ( Stable is not null ) row["stable"] = JsonValue.Create( Stable );
		}
		if ( Kind == "player" )
		{
			if ( actions ) row["id"] = JsonValue.Create( Key );
			row["props"] = JsonValue.Create( Props );
			row["npcs"] = ownership ? JsonValue.Create( Npcs ) : null;
			row["ragdolls"] = JsonValue.Create( Ragdolls );
			row["estimatedAwakeSharePct"] = awake > 0 ? JsonValue.Create( Math.Round( Awake * 100.0 / awake, 1 ) ) : null;
		}
		if ( Kind == "cluster" )
		{
			row["position"] = JsonValue.Create( Key );
			row["cell"] = JsonValue.Create( Stable );
			row["fast"] = JsonValue.Create( Fast );
			row["deepPairs"] = Tested == 0 ? null : JsonValue.Create( Deep );
			row["testedPairs"] = JsonValue.Create( Tested );
			row["primary"] = Primary == "" ? null : JsonValue.Create( Primary );
		}
		if ( Kind == "model" ) row["players"] = Owners is null ? null : JsonValue.Create( string.Join( ", ", Owners ) );
		if ( actions ) row["safe"] = JsonValue.Create( ownership && Members.Count > 0 );
		row["total"] = JsonValue.Create( Total );
		row["awake"] = JsonValue.Create( Awake );
		return row;
	}
}

public sealed class SUPerfSurvey
{
	public const int ScanLimit = 4096;
	public bool Limited;
	public bool Ownership;
	public int Bodies;
	public int Awake;
	public int Entities;
	public int Joints;
	public int Ragdolls;
	public int Particles;
	public int Decals;
	public int Props;
	public int Npcs;
	public double Time;
	public List<SUPerfTarget> Players = new List<SUPerfTarget>();
	public List<SUPerfTarget> Models = new List<SUPerfTarget>();
	public List<SUPerfTarget> Clusters = new List<SUPerfTarget>();
	public List<SUPerfTarget> Components = new List<SUPerfTarget>();
	public SUPerfTarget AllSpawns = new SUPerfTarget { Kind = "global", Key = "all" };
	Dictionary<Guid, SUPerfTarget> _players = new Dictionary<Guid, SUPerfTarget>();
	Dictionary<string, SUPerfTarget> _models = new Dictionary<string, SUPerfTarget>();
	Dictionary<Guid, SUPerfTarget> _rootModels = new Dictionary<Guid, SUPerfTarget>();
	Dictionary<Guid, SUPerfTarget> _rootOwners = new Dictionary<Guid, SUPerfTarget>();
	Dictionary<Vector3, SUPerfTarget> _cells = new Dictionary<Vector3, SUPerfTarget>();

	public static string ModelKey( GameObject root )
	{
		var model = root.Components.Get<Prop>()?.Model ?? root.Components.Get<ModelRenderer>()?.Model;
		var path = model?.ResourcePath;
		if ( !string.IsNullOrEmpty( path ) ) return path;
		var prefab = root.PrefabInstanceSource;
		return prefab;
	}

	List<GameObject> _objects;
	List<PhysicsBody> _bodies;
	List<Component> _parts;
	int _index;
	SUPerfGrid _grid = new SUPerfGrid();
	Dictionary<Vector3, PhysicsBody> _previous = new Dictionary<Vector3, PhysicsBody>();
	Dictionary<string, SUPerfTarget> _counts = new Dictionary<string, SUPerfTarget>();
	int _probes;
	int _phase;
	public double Started;
	SuperuserHostState _state;
	HashSet<Guid> _excluded = new HashSet<Guid>();

	public SUPerfSurvey( SuperuserHost host, double now )
	{
		Started = now;
		_state = host.State;
		_grid.Minimum = host.State.Performance.ClusterSize;
		_grid.Speed = host.State.Performance.FastSpeed;
		var adapter = host.Adapter;
		Ownership = adapter is not null && adapter.ProfileSpawnRecords();
		foreach ( var person in host.State.Players() )
		{
			var id = SuperuserHostState.PlayerId( person );
			if ( id is null || host.State.Vanish.IsVanished( id ) ) continue;
			var target = new SUPerfTarget { Player = person, Kind = "player", Stable = person.Id.ToString(), Name = SBChatText.Clean( person.DisplayName, 48 ), Key = id };
			target.Subject( id );
			_players[person.Id] = target;
			Players.Add( target );
		}
	}

	// Snapshot each native collection once. Never hold a live enumerator across a scene mutation.
	public bool Advance( SuperuserHost host )
	{
		var stop = RealTime.NowDouble + 0.0007;
		if ( _phase == 0 )
		{
			_objects ??= host.Scene.GetAllObjects( true ).Take( ScanLimit + 1 ).ToList();
			if ( _objects.Count > ScanLimit ) Limited = true;
			Objects( host.Adapter, stop );
			if ( _index < Math.Min( _objects.Count, ScanLimit ) ) return false;
			_objects = null;
		}
		else if ( _phase == 1 )
		{
			_bodies ??= host.Scene.PhysicsWorld.Bodies.Take( ScanLimit + 1 ).ToList();
			if ( _bodies.Count > ScanLimit ) Limited = true;
			Physics( stop );
			if ( _index < Math.Min( _bodies.Count, ScanLimit ) ) return false;
			_bodies = null;
			FinishPhysics();
			Models.Sort( ( a, b ) => b.Total - a.Total );
			Players.Sort( ( a, b ) => b.Total - a.Total );
		}
		else
		{
			_parts ??= host.Scene.GetAllComponents<Component>().Take( ScanLimit * 2 + 1 ).ToList();
			if ( _parts.Count > ScanLimit * 2 ) Limited = true;
			Census( stop );
			if ( _index < Math.Min( _parts.Count, ScanLimit * 2 ) ) return false;
			_parts = null;
			Components.Sort( ( a, b ) => b.Total - a.Total );
			Time = RealTime.NowDouble;
			return true;
		}
		_index = 0;
		_phase++;
		return false;
	}

	void Objects( SuperuserGameAdapter adapter, double stop )
	{
		var end = Math.Min( _index + 96, Math.Min( _objects.Count, ScanLimit ) );
		while ( _index < end && (_index % 8 != 0 || RealTime.NowDouble < stop) )
		{
			var root = _objects[_index++];
			if ( !root.IsValid() || !root.IsRoot || !root.Active || root.IsDestroyed || root.IsStatic || root.Components.Get<MapInstance>() is not null ) continue;
			Entities++;
			if ( root.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants ) is not null || adapter is not null && adapter.ProfilePlayerObject( root ) )
			{
				_excluded.Add( root.Id );
				continue;
			}
			var prop = adapter is null ? root.Components.Get<Prop>() is not null : adapter.ProfileProp( root );
			var npc = Ownership && adapter.ProfileNpc( root );
			if ( prop ) Props++;
			if ( npc ) Npcs++;
			var owner = adapter?.ProfileOwner( root );
			if ( !Ownership && owner is null ) owner = root.Network.Owner;
			if ( owner is not null && !_players.ContainsKey( owner.Id ) ) { _excluded.Add( root.Id ); continue; }
			SUPerfTarget person = null;
			if ( owner is not null && _players.ContainsKey( owner.Id ) )
			{
				person = _players[owner.Id];
				person.Total++;
				if ( prop ) person.Props++;
				if ( npc ) person.Npcs++;
				if ( root.Components.Get<ModelPhysics>() is not null ) person.Ragdolls++;
				person.Members[root.Id] = owner.Id;
				AllSpawns.Members[root.Id] = owner.Id;
				_rootOwners[root.Id] = person;
			}
			var path = ModelKey( root );
			if ( string.IsNullOrWhiteSpace( path ) || path.Length > 256 ) continue;
			if ( !_models.ContainsKey( path ) )
			{
				if ( Models.Count >= 256 ) { Limited = true; continue; }
				var model = new SUPerfTarget { Kind = "model", Name = path, Key = path };
				_models[path] = model;
				Models.Add( model );
			}
			var group = _models[path];
			group.Total++;
			group.Locations ??= new List<Vector3>();
			if ( group.Locations.Count < 64 ) group.Locations.Add( root.WorldPosition );
			_rootModels[root.Id] = group;
			if ( person is null ) continue;
			group.Subject( person.Key );
			group.Members[root.Id] = owner.Id;
			group.Owners ??= new HashSet<string>();
			if ( group.Owners.Count < 6 ) group.Owners.Add( person.Name );
		}

	}

	// Pair overlap is exposed, not the contact manifold. Avoid treating a ragdoll's own bones as a pile.
	public static bool DeepOverlap( PhysicsBody first, PhysicsBody second )
	{
		if ( first.GameObject?.Root == second.GameObject?.Root ) return false;
		return first.ComputePenetration( second, out var direction, out var distance ) && distance > 2f;
	}

	void Physics( double stop )
	{
		var end = Math.Min( _index + 128, Math.Min( _bodies.Count, ScanLimit ) );
		while ( _index < end && (_index % 8 != 0 || RealTime.NowDouble < stop) )
		{
			var body = _bodies[_index++];
			if ( !body.IsValid() || !body.Enabled || !body.MotionEnabled ) continue;
			Bodies++;
			if ( body.Sleeping ) continue;
			Awake++;
			var root = body.GameObject?.Root;
			var id = root is null ? Guid.Empty : root.Id;
			if ( _excluded.Contains( id ) ) continue;
			if ( _rootModels.ContainsKey( id ) ) _rootModels[id].Awake++;
			var person = _rootOwners.ContainsKey( id ) ? _rootOwners[id] : null;
			if ( person is not null ) person.Awake++;
			var position = body.Position;
			_grid.Include( position, body.Velocity.Length, person?.Key );
			var key = SUPerfGrid.Key( position );
			// Pair tests are sampled independently; reaching 128 never truncates the body census.
			if ( _probes < 128 )
			{
				if ( _previous.ContainsKey( key ) && _previous[key].IsValid() )
				{
					_grid.Probe( key, DeepOverlap( _previous[key], body ) );
					_probes++;
				}
				_previous[key] = body;
			}
			if ( !_cells.ContainsKey( key ) ) _cells[key] = new SUPerfTarget();
			if ( person is not null ) _cells[key].Subject( person.Key );
			if ( root is not null ) _cells[key].Members[id] = person is null ? Guid.Empty : person.Player.Id;
		}
	}

	void FinishPhysics()
	{
		if ( _grid.Limited ) Limited = true;
		foreach ( var cell in _grid.Hot() )
		{
			var at = cell.Center;
			var key = SUPerfGrid.Key( at );
			var row = _cells[cell.Keys[0]];
			for ( int i = 1; i < cell.Keys.Count; i++ )
			{
				var other = _cells[cell.Keys[i]];
				foreach ( var id in other.Members.Keys ) row.Members[id] = other.Members[id];
				if ( other.Subjects is not null ) foreach ( var id in other.Subjects ) row.Subject( id );
			}
			row.Kind = "cluster";
			row.Stable = key.ToString();
			row.Key = SBGeometry.Point( at.x, at.y, at.z );
			row.Name = $"{(int)at.x}, {(int)at.y}, {(int)at.z}";
			row.Position = at;
			row.Awake = cell.Count;
			row.Total = cell.Count;
			row.Fast = cell.Fast;
			row.Deep = cell.Deep;
			row.Tested = cell.Tested;
			foreach ( var person in Players ) if ( person.Key == cell.Owner ) row.Primary = person.Name;
			Clusters.Add( row );
		}
	}

	void Census( double stop )
	{
		var counts = _counts;
		var end = Math.Min( _index + 224, Math.Min( _parts.Count, ScanLimit * 2 ) );
		while ( _index < end && (_index % 16 != 0 || RealTime.NowDouble < stop) )
		{
			var part = _parts[_index++];
			if ( !part.IsValid() || !part.Active ) continue;
			if ( part is ModelPhysics ) Ragdolls++;
			if ( part is ParticleEffect ) Particles++;
			if ( part is DecalRenderer ) Decals++;
			var name = SBChatText.Clean( part.ToString(), 128 );
			if ( part is Joint ) Joints++;
			if ( !counts.ContainsKey( name ) )
			{
				if ( Components.Count >= 512 ) { Limited = true; continue; }
				var row = new SUPerfTarget { Kind = "component", Name = name };
				counts[name] = row;
				Components.Add( row );
			}
			counts[name].Total++;
		}

	}

	public JsonArray Rows( List<SUPerfTarget> entries, int limit, SUPerfLease lease )
	{
		var array = new JsonArray();
		foreach ( var entry in entries )
		{
			if ( array.Count == limit ) break;
			if ( entry.Kind == "component" )
			{
				var row = new JsonObject();
				row["name"] = JsonValue.Create( entry.Name );
				row["instances"] = JsonValue.Create( entry.Total );
				row["avgMs"] = null;
				row["peakMs"] = null;
				row["budgetPct"] = null;
				array.Add( row );
				continue;
			}
			if ( entry.Hidden( _state ) || entry.Kind == "player" && !entry.Player.IsActive ) continue;
			var item = entry.Row( Ownership, Awake, lease?.Offer( entry ) );
			if ( lease is null && entry.Subjects is not null )
			{
				var subjects = new JsonArray();
				foreach ( var id in entry.Subjects ) subjects.Add( JsonValue.Create( id ) );
				item["subjects"] = subjects;
			}
			array.Add( item );
		}
		return array;
	}
}
