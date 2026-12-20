/// <summary>A single incarnation, never just a reused network or account id.</summary>
public sealed class SBContactSubject
{
	public Connection Actor;
	public GameObject Root;
	public SBContactRow Row;
	public float Entered;
	public float Updated;
	public float Refresh;
	public int Seen;
	public int Revision;
	public bool Sampled;
	public BBox Bounds;
	public Transform Previous;
	public string Family;
	public float MessageAt;
	public float BannerAt;
	public float OutlineAt;
	public float SoundAt;
	public float SignalAt;
	public float ExitSignalAt;
	public float MoveAt;
	public float FreezeAt;
	public float FreeAt;
	public float AuditAt;
	Dictionary<string, float> _left;

	public float Elapsed( string id, float now ) => _left is not null && _left.ContainsKey( id ) ? Math.Max( 0f, now - _left[id] ) : 1000000f;

	public void Leave( float now, bool departed )
	{
		if ( departed && Actor is not null )
		{
			_left ??= new Dictionary<string, float>();
			if ( _left.Count >= 256 && !_left.ContainsKey( Row.Id ) ) _left.Clear();
			_left[Row.Id] = now;
		}
		Row = null;
	}

	public static BBox Hull( GameObject pawn )
	{
		var controller = pawn.Components.Get<PlayerController>( FindMode.EnabledInSelfAndDescendants );
		if ( controller is null ) return pawn.GetBounds();
		var scale = pawn.WorldScale;
		var radius = controller.BodyRadius * MathF.Max( MathF.Abs( scale.x ), MathF.Abs( scale.y ) );
		var height = controller.CurrentHeight * MathF.Abs( scale.z );
		var position = pawn.WorldPosition;
		return new BBox( position - new Vector3( radius, radius, 0f ), position + new Vector3( radius, radius, height ) );
	}

	// A detached gameplay root only. Never remove a containing vehicle with a passenger,
	// a map-owned body, a separately networked attachment or the host with its own callbacks.
	public static string Classify( GameObject root, SBContactGame game )
	{
		if ( root is null || !root.IsValid() || root.IsDestroyed || !root.Active || !root.IsRoot || root.IsStatic
			|| root.Tags.Has( "world" ) || root.Tags.Has( "player" ) || (root.Flags & (GameObjectFlags.Hidden | GameObjectFlags.DontDestroyOnLoad)) != (GameObjectFlags)0 ) return "";
		var all = FindMode.EverythingInSelfAndDescendants;
		if ( root.Components.Get<MapInstance>( all ) is not null || root.Components.Get<MapObjectComponent>( all ) is not null
			|| root.Components.Get<SBHub>( all ) is not null
			|| root.Components.Get<SuperuserHost>( all ) is not null || root.Components.Get<SuperuserGameAdapter>( all ) is not null
			|| root.Components.Get<SpawnPoint>( all ) is not null || root.Components.Get<PlayerController>( all ) is not null ) return "";
		var family = game.Family( root );
		if ( family == "skip" ) return "";
		if ( root.Tags.Has( "npc" ) || root.Components.Get<NavMeshAgent>( all ) is not null ) return "npc";
		if ( family != "" ) return family;
		var prop = root.Components.Get<Prop>( all );
		if ( prop is not null ) return prop.IsStatic && !root.Tags.Has( "removable" ) ? "" : "prop";
		if ( root.Components.Get<Rigidbody>( all ) is not null || root.Components.Get<ModelPhysics>( all ) is not null )
			return root.Components.Get<ModelRenderer>( all ) is not null || root.Tags.Has( "prop" ) ? "prop" : "entity";
		return root.Tags.Has( "removable" ) || root.Network.Active && root.Components.Get<Collider>( all ) is not null ? "entity" : "";
	}

	public bool Mutable( SBContactGame game, SuperuserGameAdapter adapter )
	{
		if ( Classify( Root, game ) != Family ) return false;
		if ( Root.Children.Count == 0 ) return true;
		var owner = adapter.ScriptOwner( Root );
		foreach ( var child in Root.GetAllObjects( false ) )
		{
			if ( child == Root ) continue;
			if ( child.IsNetworkRoot || child.Tags.Has( "world" ) || child.Tags.Has( "player" ) ) return false;
			var claim = adapter.ScriptOwner( child );
			if ( claim is not null && claim != owner ) return false;
		}
		return true;
	}

	public string Model()
	{
		var prop = Root.Components.Get<Prop>( FindMode.EnabledInSelfAndDescendants );
		if ( prop is not null && prop.Model is not null ) return SBSpaceValues.Asset( prop.Model.ResourcePath );
		var renderer = Root.Components.Get<ModelRenderer>( FindMode.EnabledInSelfAndDescendants );
		return renderer is null || renderer.Model is null ? "" : SBSpaceValues.Asset( renderer.Model.ResourcePath );
	}

	// A newly created object has no safe history. Translate the entire hull through the closest
	// supporting plane of the volume instead of moving its pivot a fixed number of units.
	static Vector3 Outside( SBContactVolume volume, BBox box )
	{
		var x = (float)volume.Left - box.Maxs.x - 1f;
		var right = (float)volume.Right - box.Mins.x + 1f;
		var y = (float)volume.Bottom - box.Maxs.y - 1f;
		var top = (float)volume.Top - box.Mins.y + 1f;
		if ( MathF.Abs( right ) < MathF.Abs( x ) ) x = right;
		if ( MathF.Abs( top ) < MathF.Abs( y ) ) y = top;
		return MathF.Abs( x ) <= MathF.Abs( y ) ? new Vector3( x, 0f, 0f ) : new Vector3( 0f, y, 0f );
	}

	public void Revert( SBContactGame game, SBContactVolume volume, BBox current )
	{
		game.Release( Root );
		if ( Root.Network.Active && Root.IsProxy ) Root.Network.DropOwnership();
		if ( Sampled && !volume.Touches( Bounds ) ) Root.WorldTransform = Previous;
		else Root.WorldPosition += Outside( volume, current );
		Root.Transform.ClearInterpolation();
		foreach ( var body in Root.Components.GetAll<Rigidbody>( FindMode.EnabledInSelfAndDescendants ) )
		{
			body.Velocity = Vector3.Zero;
			body.AngularVelocity = Vector3.Zero;
		}
		if ( Root.Network.Active ) Root.Network.Refresh();
		Sampled = false;
	}
}
