/// <summary>Private server-side selection. Only the random token crosses the network as an action argument.</summary>
public sealed class SUPerfTarget
{
	public string Token = Guid.NewGuid().ToString();
	public string Kind;
	public string Key;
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
	public Dictionary<Guid, Guid> Members = new Dictionary<Guid, Guid>();

	public JsonObject Row( bool ownership, int awake, bool actions )
	{
		var row = new JsonObject();
		row["name"] = JsonValue.Create( Name );
		if ( actions ) row["token"] = JsonValue.Create( Token );
		if ( Kind == "player" )
		{
			if ( actions ) row["id"] = JsonValue.Create( Key );
			row["props"] = ownership ? JsonValue.Create( Props ) : null;
			row["npcs"] = ownership ? JsonValue.Create( Npcs ) : null;
			row["ragdolls"] = ownership ? JsonValue.Create( Ragdolls ) : null;
			row["estimatedAwakeSharePct"] = ownership && awake > 0 ? JsonValue.Create( Math.Round( Awake * 100.0 / awake, 1 ) ) : null;
		}
		if ( Kind == "cluster" )
		{
			row["position"] = JsonValue.Create( Key );
			row["fast"] = JsonValue.Create( Fast );
			row["deepPairs"] = Tested == 0 ? null : JsonValue.Create( Deep );
			row["testedPairs"] = JsonValue.Create( Tested );
			row["primary"] = Primary == "" ? null : JsonValue.Create( Primary );
		}
		if ( Kind == "model" ) row["players"] = Owners is null ? null : JsonValue.Create( string.Join( ", ", Owners ) );
		if ( actions ) row["safe"] = JsonValue.Create( Members.Count > 0 );
		row["total"] = Kind == "player" && !ownership ? null : JsonValue.Create( Total );
		row["awake"] = Kind == "player" && !ownership ? null : JsonValue.Create( Awake );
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
		return string.IsNullOrEmpty( path ) ? root.PrefabInstanceSource ?? "" : path;
	}

	public SUPerfSurvey( SuperuserHost host, double now )
	{
		Time = now;
		var adapter = host.Adapter;
		Ownership = adapter is not null && adapter.ProfileSpawnRecords();
		foreach ( var person in host.State.Players() )
		{
			var id = SuperuserHostState.PlayerId( person );
			if ( id is null || host.State.Vanish.IsVanished( id ) ) continue;
			var target = new SUPerfTarget { Player = person, Kind = "player", Name = SBChatText.Clean( person.DisplayName, 48 ), Key = id };
			_players[person.Id] = target;
			Players.Add( target );
		}
		// Bound both work and wall time: large builds must not turn a regular census into a recurring hitch.
		var seen = 0;
		var stop = RealTime.NowDouble + 0.004;
		foreach ( var root in host.Scene.GetAllObjects( true ) )
		{
			if ( ++seen > ScanLimit || seen % 64 == 0 && RealTime.NowDouble >= stop ) { Limited = true; break; }
			if ( !root.IsValid() || !root.IsRoot || !root.Active || root.IsDestroyed || root.IsStatic || root.Components.Get<MapInstance>() is not null ) continue;
			Entities++;
			var prop = adapter is null ? root.Components.Get<Prop>() is not null : adapter.ProfileProp( root );
			var npc = Ownership && adapter.ProfileNpc( root );
			if ( prop ) Props++;
			if ( npc ) Npcs++;
			var owner = Ownership ? adapter.ProfileOwner( root ) : null;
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
			_rootModels[root.Id] = group;
			if ( person is null ) continue;
			group.Members[root.Id] = owner.Id;
			group.Owners ??= new HashSet<string>();
			if ( group.Owners.Count < 6 ) group.Owners.Add( person.Name );
		}
		Physics( host.Scene );
		Census( host.Scene );
		Models.Sort( ( a, b ) => b.Total - a.Total );
		Players.Sort( ( a, b ) => b.Total - a.Total );
	}

	// Pair overlap is exposed, not the contact manifold. Avoid treating a ragdoll's own bones as a pile.
	public static bool DeepOverlap( PhysicsBody first, PhysicsBody second )
	{
		if ( first.GameObject?.Root == second.GameObject?.Root ) return false;
		return first.ComputePenetration( second, out var direction, out var distance ) && distance > 2f;
	}

	void Physics( Scene scene )
	{
		var grid = new SUPerfGrid();
		var previous = new Dictionary<Vector3, PhysicsBody>();
		var probes = 0;
		var seen = 0;
		var stop = RealTime.NowDouble + 0.003;
		foreach ( var body in scene.PhysicsWorld.Bodies )
		{
			if ( ++seen > ScanLimit || seen % 64 == 0 && RealTime.NowDouble >= stop ) { Limited = true; break; }
			if ( !body.IsValid() || !body.Enabled || !body.MotionEnabled ) continue;
			Bodies++;
			if ( body.Sleeping ) continue;
			Awake++;
			var root = body.GameObject?.Root;
			var id = root is null ? Guid.Empty : root.Id;
			if ( _rootModels.ContainsKey( id ) ) _rootModels[id].Awake++;
			var person = _rootOwners.ContainsKey( id ) ? _rootOwners[id] : null;
			if ( person is not null ) person.Awake++;
			var position = body.Position;
			grid.Include( position, body.Velocity.Length, person?.Key );
			var key = SUPerfGrid.Key( position );
			if ( probes < 128 )
			{
				if ( previous.ContainsKey( key ) )
				{
					grid.Probe( key, DeepOverlap( previous[key], body ) );
					probes++;
				}
				previous[key] = body;
			}
			else Limited = true;
			if ( person is null ) continue;
			if ( !_cells.ContainsKey( key ) ) _cells[key] = new SUPerfTarget();
			_cells[key].Members[id] = person.Player.Id;
		}
		if ( grid.Limited ) Limited = true;
		foreach ( var cell in grid.Hot() )
		{
			var at = cell.Center;
			var key = SUPerfGrid.Key( at );
			var row = _cells.ContainsKey( key ) ? _cells[key] : new SUPerfTarget();
			row.Kind = "cluster";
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

	void Census( Scene scene )
	{
		var counts = new Dictionary<string, SUPerfTarget>();
		var seen = 0;
		var stop = RealTime.NowDouble + 0.004;
		foreach ( var part in scene.GetAllComponents<Component>() )
		{
			if ( ++seen > ScanLimit * 2 || seen % 128 == 0 && RealTime.NowDouble >= stop ) { Limited = true; break; }
			if ( !part.IsValid() || !part.Active ) continue;
			if ( part is ModelPhysics ) Ragdolls++;
			if ( part is ParticleEffect ) Particles++;
			if ( part is DecalRenderer ) Decals++;
			var name = part.ToString();
			if ( part is Joint ) Joints++;
			if ( !counts.ContainsKey( name ) )
			{
				if ( Components.Count >= 512 || name.Length > 128 ) { Limited = true; continue; }
				var row = new SUPerfTarget { Kind = "component", Name = name };
				counts[name] = row;
				Components.Add( row );
			}
			counts[name].Total++;
		}
		Components.Sort( ( a, b ) => b.Total - a.Total );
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
			if ( lease is not null ) lease.Targets[entry.Token] = entry;
			array.Add( entry.Row( Ownership, Awake, lease is not null ) );
		}
		return array;
	}
}
