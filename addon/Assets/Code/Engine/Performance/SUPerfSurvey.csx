/// <summary>Private server-side selection. Only the random token crosses the network as an action argument.</summary>
public sealed class SUPerfTarget
{
	public string Kind;
	public string Key;
	/// <summary>Lasts while the row means the same thing: a connection, or a pile that keeps most of its objects.</summary>
	public string Stable;
	public string Cell;
	public string Raw;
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
			row["cell"] = JsonValue.Create( Cell );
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
	Dictionary<Guid, SUPerfTarget> _piles = new Dictionary<Guid, SUPerfTarget>();
	public Dictionary<string, SUPerfTarget> Cells = new Dictionary<string, SUPerfTarget>();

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
	HashSet<Guid> _hidden;
	List<Connection> _people;
	SUPerfSurvey _last;
	HashSet<string> _kept = new HashSet<string>();
	int _group;

	public SUPerfSurvey( SuperuserHost host, double now )
	{
		Started = now;
		_state = host.State;
		_grid.Minimum = host.State.Performance.ClusterSize;
		_grid.Speed = host.State.Performance.FastSpeed;
		var adapter = host.Adapter;
		Ownership = adapter is not null && adapter.ProfileSpawnRecords();
		_people = host.State.Players();
		_last = host.State.Performance.Survey;
		AllSpawns.Ticket = _last?.AllSpawns.Ticket;
		if ( host.Vanished != "" ) _hidden = new HashSet<Guid>();
	}

	// Snapshot each native collection once. Never hold a live enumerator across a scene mutation.
	public bool Advance( SuperuserHost host, double stop )
	{
		if ( _phase == 0 )
		{
			People( stop );
			if ( _index < _people.Count ) return false;
			_people = null;
		}
		else if ( _phase == 1 )
		{
			_objects ??= host.Scene.GetAllObjects( true ).Take( ScanLimit + 1 ).ToList();
			if ( _objects.Count > ScanLimit ) Limited = true;
			Objects( host.Adapter, stop );
			if ( _index < Math.Min( _objects.Count, ScanLimit ) ) return false;
			_objects = null;
			Models = Models.OrderByDescending( x => x.Total ).ToList();
		}
		else if ( _phase == 2 )
		{
			_bodies ??= host.Scene.PhysicsWorld.Bodies.Take( ScanLimit + 1 ).ToList();
			if ( _bodies.Count > ScanLimit ) Limited = true;
			Physics( stop );
			if ( _index < Math.Min( _bodies.Count, ScanLimit ) ) return false;
			_bodies = null;
			Players = Players.OrderByDescending( x => x.Total ).ToList();
			if ( _grid.Limited ) Limited = true;
		}
		else if ( _phase == 3 )
		{
			while ( !_grid.Merge() ) if ( RealTime.NowDouble >= stop ) return false;
		}
		else if ( _phase == 4 )
		{
			Piles( stop );
			if ( _group < _grid.Groups.Count ) return false;
			_grid = null;
			_last = null;
		}
		else
		{
			_parts ??= host.Scene.GetAllComponents<Component>().Take( ScanLimit * 2 + 1 ).ToList();
			if ( _parts.Count > ScanLimit * 2 ) Limited = true;
			Census( stop );
			if ( _index < Math.Min( _parts.Count, ScanLimit * 2 ) ) return false;
			_parts = null;
			Components = Components.OrderByDescending( x => x.Total ).ToList();
			Time = RealTime.NowDouble;
			return true;
		}
		_index = 0;
		_phase++;
		return false;
	}

	// The ticket lasts across scans for the same connection: the action always selects live objects anyway.
	void People( double stop )
	{
		while ( _index < _people.Count && RealTime.NowDouble < stop )
		{
			var person = _people[_index++];
			var id = SuperuserHostState.PlayerId( person );
			if ( id is null || _state.FindPlayer( id ) != person || _state.Vanish.IsVanished( id ) ) continue;
			var target = new SUPerfTarget { Player = person, Kind = "player", Stable = person.Id.ToString(), Raw = person.DisplayName, Key = id };
			var old = _last is not null && _last._players.ContainsKey( person.Id ) ? _last._players[person.Id] : null;
			target.Ticket = old?.Ticket;
			target.Name = old is not null && old.Raw == target.Raw ? old.Name : SBChatText.Clean( target.Raw, 48 );
			target.Subject( id );
			_players[person.Id] = target;
			Players.Add( target );
		}
	}

	void Objects( SuperuserGameAdapter adapter, double stop )
	{
		var end = Math.Min( _objects.Count, ScanLimit );
		while ( _index < end && (_index % 4 != 0 || RealTime.NowDouble < stop) )
		{
			var root = _objects[_index++];
			if ( !root.IsValid() || !root.IsRoot || !root.Active || root.IsDestroyed || root.IsStatic || root.Components.Get<MapInstance>() is not null ) continue;
			Entities++;
			if ( root.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants ) is not null || adapter is not null && adapter.ProfilePlayerObject( root ) )
			{
				_excluded.Add( root.Id );
				Hide( root, root.Network.Owner );
				continue;
			}
			var prop = adapter is null ? root.Components.Get<Prop>() is not null : adapter.ProfileProp( root );
			var npc = Ownership && adapter.ProfileNpc( root );
			if ( prop ) Props++;
			if ( npc ) Npcs++;
			var owner = adapter?.ProfileOwner( root );
			if ( !Ownership && owner is null ) owner = root.Network.Owner;
			if ( owner is not null && !_players.ContainsKey( owner.Id ) )
			{
				_excluded.Add( root.Id );
				Hide( root, owner );
				continue;
			}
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
				if ( _last is not null && _last._models.ContainsKey( path ) ) model.Ticket = _last._models[path].Ticket;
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

	// One extra body or controller in the component counts would give a vanished player away.
	void Hide( GameObject root, Connection owner )
	{
		if ( _hidden is not null && _state.Vanish.IsVanished( SuperuserHostState.PlayerId( owner ) ) ) _hidden.Add( root.Id );
	}

	// Pair overlap is exposed, not the contact manifold. Avoid treating a ragdoll's own bones as a pile.
	public static bool DeepOverlap( PhysicsBody first, PhysicsBody second )
	{
		if ( first.GameObject?.Root == second.GameObject?.Root ) return false;
		return first.ComputePenetration( second, out var direction, out var distance ) && distance > 2f;
	}

	void Physics( double stop )
	{
		var end = Math.Min( _bodies.Count, ScanLimit );
		while ( _index < end && (_index % 4 != 0 || RealTime.NowDouble < stop) )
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

	void Piles( double stop )
	{
		while ( _group < _grid.Groups.Count && RealTime.NowDouble < stop )
		{
			var cell = _grid.Groups[_group++];
			var at = cell.Center;
			var row = _cells[cell.Keys[0]];
			for ( int i = 1; i < cell.Keys.Count; i++ )
			{
				var other = _cells[cell.Keys[i]];
				foreach ( var id in other.Members.Keys ) row.Members[id] = other.Members[id];
				if ( other.Subjects is not null ) foreach ( var id in other.Subjects ) row.Subject( id );
			}
			row.Kind = "cluster";
			row.Cell = SUPerfGrid.Key( at ).ToString();
			row.Stable = Identity( row );
			row.Key = SBGeometry.Point( at.x, at.y, at.z );
			row.Name = $"{(int)at.x}, {(int)at.y}, {(int)at.z}";
			row.Position = at;
			row.Awake = cell.Count;
			row.Total = cell.Count;
			row.Fast = cell.Fast;
			row.Deep = cell.Deep;
			row.Tested = cell.Tested;
			foreach ( var person in Players ) if ( person.Key == cell.Owner ) row.Primary = person.Name;
			Cells[row.Cell] = row;
			Clusters.Add( row );
		}
	}

	// A selected row must never slide onto another pile that forms in the same place. Half of the old pile has to be in it.
	string Identity( SUPerfTarget row )
	{
		SUPerfTarget best = null;
		var votes = new Dictionary<SUPerfTarget, int>();
		foreach ( var id in row.Members.Keys )
		{
			_piles[id] = row;
			if ( _last is null || !_last._piles.ContainsKey( id ) ) continue;
			var old = _last._piles[id];
			votes[old] = votes.ContainsKey( old ) ? votes[old] + 1 : 1;
			if ( best is null || votes[old] > votes[best] ) best = old;
		}
		if ( best is not null && votes[best] * 2 >= best.Members.Count && _kept.Add( best.Stable ) ) return best.Stable;
		return "pile" + _state.Performance.PileNumber++;
	}

	void Census( double stop )
	{
		var counts = _counts;
		var end = Math.Min( _parts.Count, ScanLimit * 2 );
		while ( _index < end && (_index % 8 != 0 || RealTime.NowDouble < stop) )
		{
			var part = _parts[_index++];
			if ( !part.IsValid() || !part.Active ) continue;
			if ( _hidden is not null && _hidden.Count > 0 && _hidden.Contains( part.GameObject.Root.Id ) ) continue;
			if ( part is ModelPhysics ) Ragdolls++;
			if ( part is ParticleEffect ) Particles++;
			if ( part is DecalRenderer ) Decals++;
			var name = part.ToString();
			if ( part is Joint ) Joints++;
			if ( !counts.ContainsKey( name ) )
			{
				if ( Components.Count >= 512 ) { Limited = true; continue; }
				var row = new SUPerfTarget { Kind = "component", Name = SBChatText.Clean( name, 128 ) };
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
