/// <summary>Physics is simulated on more than one peer. Ignore only nearby pairs, never the map or every object of a tag.</summary>
public sealed class SBContactCollision
{
	public GameObject Body;
	public string Module;
	public int Mask;
	public float Until;
	float _next;
	Dictionary<Guid, GameObject> _filters = new Dictionary<Guid, GameObject>();
	HashSet<Guid> _seen = new HashSet<Guid>();
	List<Guid> _stale = new List<Guid>();

	public void Set( int mask )
	{
		if ( Mask != mask ) _next = 0f;
		Mask = mask;
		Until = RealTime.Now + 3f;
	}

	public bool Refresh( Vector3? destination = null )
	{
		if ( Mask == 0 || RealTime.Now >= Until || Body is null || !Body.IsValid() || Body.IsDestroyed || !Body.IsRoot ) return false;
		if ( Module is null && Body.Components.Get<Player>() is null ) return false;
		if ( RealTime.Now < _next ) return true;
		_next = RealTime.Now + 0.1f;
		_seen.Clear();
		var count = 0;
		foreach ( var other in Body.Scene.FindInPhysics( new Sphere( destination ?? Body.WorldPosition, 384f ) ) )
		{
			if ( ++count > 1024 || _seen.Count >= 128 ) break;
			if ( other is null || !other.IsValid() || other.IsDestroyed || other.Root == Body ) continue;
			var rigid = other.Components.GetInAncestorsOrSelf<Rigidbody>();
			if ( rigid is null || !rigid.IsValid() || !rigid.Active ) continue;
			var target = rigid.GameObject;
			if ( _seen.Contains( target.Id ) || (Mask & Family( target.Root )) == 0 ) continue;
			_seen.Add( target.Id );
			if ( _filters.ContainsKey( target.Id ) && _filters[target.Id].IsValid() && !_filters[target.Id].IsDestroyed ) continue;
			var pair = Body.Scene.CreateObject( false );
			pair.Name = "Contact collision pair";
			pair.Flags = pair.Flags | GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked | GameObjectFlags.Hidden;
			pair.NetworkMode = NetworkMode.Never;
			pair.Parent = Body;
			var filter = pair.Components.Create<PhysicsFilter>();
			filter.Body = target;
			pair.Enabled = true;
			_filters[target.Id] = pair;
		}
		foreach ( var id in _filters.Keys ) if ( !_seen.Contains( id ) ) _stale.Add( id );
		foreach ( var id in _stale )
		{
			var pair = _filters[id];
			if ( pair.IsValid() && !pair.IsDestroyed ) pair.Destroy();
			_filters.Remove( id );
		}
		_stale.Clear();
		return true;
	}

	static int Family( GameObject root )
	{
		if ( root.Tags.Has( "world" ) || root.Components.Get<MapInstance>() is not null || root.Components.Get<SuperuserHost>() is not null ) return 0;
		if ( root.Components.Get<Player>() is not null ) return 1;
		if ( root.Components.Get<FourWheelVehicle>() is not null || root.Components.Get<DrivenProp>() is not null || root.Components.Get<BaseChair>() is not null ) return 4;
		if ( root.Components.Get<BuilderProp>() is not null ) return 2;
		var prop = root.Components.Get<Prop>();
		return prop is not null && !prop.IsStatic ? 2 : 0;
	}

	public void Clear()
	{
		foreach ( var pair in _filters.Values ) if ( pair.IsValid() && !pair.IsDestroyed ) pair.Destroy();
		_filters.Clear();
	}
}
