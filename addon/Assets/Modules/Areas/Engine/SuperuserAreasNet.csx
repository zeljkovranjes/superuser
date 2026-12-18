/// <summary>
/// The areas on the network: one object the host spawns while the Area Manager runs, or while the Gameplay module runs
/// (then only prop-free areas apply, so prop-free zones keep working with the Area Manager off). The host keeps the
/// areas (<see cref="Areas"/>); a staff member drawing an area gets their draft through <see cref="AreaView"/> (only
/// them) and sends their builder keys with <see cref="AreaAction"/>. A player kept out of an area is moved back on
/// their own machine (<see cref="MoveBack"/>), a welcome title shows there (<see cref="Welcome"/>), and players in a
/// no-noclip area are listed in <see cref="NoNoclip"/> for their machines to hold.
/// </summary>
public sealed class SuperuserAreasNet : Component
{
	/// <summary>Steam IDs of players in an area that keeps them out of noclip, comma separated.</summary>
	[Sync( SyncFlags.FromHost )] public string NoNoclip { get; set; } = "";
	/// <summary>Steam IDs of players holding a weapon that an area's weapons rule forbids using there, comma separated.</summary>
	[Sync( SyncFlags.FromHost )] public string NoFire { get; set; } = "";

	public SuperuserAreas Areas { get; private set; } = new SuperuserAreas();
	public SuperuserAreasEditor Editor { get; private set; } = new SuperuserAreasEditor();
	/// <summary>Who keeps the areas running on the host: the Area Manager, the Gameplay module, or both.</summary>
	public bool FromAreas { get; private set; }
	public bool FromGameplay { get; private set; }
	bool _attached;
	SuperuserAreaGame _localGame;
	bool _localFound;
	string _noclipText = "";
	bool _noclipLocal;
	string _fireText = "";
	bool _fireLocal;

	protected override void OnUpdate()
	{
		if ( GameObject.IsDestroyed || !SuperuserHost.IsHostMachine() ) return;
		if ( Networking.IsActive && !GameObject.Network.Active ) GameObject.NetworkSpawn( true, null );
		// Cheap while no area does anything: a map check every two seconds
		if ( Areas.Idle() || !Superuser.IsReady() ) return;
		if ( !_attached )
		{
			_attached = true;
			Areas.Find();
			if ( Areas.GameSupport is not null ) Areas.GameSupport.Attach( GameObject );
		}
		Areas.Tick( Scene, this );
	}

	protected override void OnPreRender()
	{
		Editor.Draw( Scene );
	}

	/// <summary>Every machine, at the start of each tick (before the player's controller reads input): builder keys, noclip.</summary>
	public void Hold()
	{
		Editor.Capture( this );
		if ( NoNoclip != _noclipText )
		{
			_noclipText = NoNoclip ?? "";
			var local = Connection.Local is null ? "" : Connection.Local.SteamId.ToString();
			_noclipLocal = local != "" && _noclipText != "" && ("," + _noclipText + ",").Contains( "," + local + "," );
		}
		if ( !_localFound )
		{
			_localFound = true;
			_localGame = SuperuserAreasExtensions.FindGame();
		}
		if ( NoFire != _fireText )
		{
			_fireText = NoFire ?? "";
			var local = Connection.Local is null ? "" : Connection.Local.SteamId.ToString();
			_fireLocal = local != "" && _fireText != "" && ("," + _fireText + ",").Contains( "," + local + "," );
		}
		if ( _localGame is null ) return;
		_localGame.HoldNoclip( _noclipLocal );
		_localGame.HoldFire( _fireLocal );
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void AreaView( string json )
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		Editor.Show( json );
	}

	[Rpc.Host]
	public void AreaAction( string action, Vector3 point )
	{
		if ( !SuperuserHost.IsHostMachine() || !Superuser.IsReady() ) return;
		Areas.Builder.InputAction( Rpc.Caller ?? Connection.Local, action, point );
	}

	/// <summary>A refused hold: only the holder can release the game's synced grip.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void LetGo( GameObject target )
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		if ( target is null || !target.IsValid() ) return;
		var game = _localGame ?? SuperuserAreasExtensions.FindGame();
		if ( game is not null ) game.Release( target );
	}

	List<Vector3> _velocities = new List<Vector3>();
	float _blastAt;

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void BlastGuard( bool begin )
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		var host = SuperuserHost.Find( Scene );
		var adapter = host is null ? null : host.Adapter;
		var body = adapter is null || Connection.Local is null ? null : adapter.Body( Connection.Local );
		if ( body is null || !body.IsValid() ) return;
		var physics = body.Components.Get<Rigidbody>();
		if ( physics is null ) return;
		if ( RealTime.Now - _blastAt > 0.5f ) _velocities.Clear();
		_blastAt = RealTime.Now;
		if ( begin )
		{
			if ( _velocities.Count < 64 ) _velocities.Add( physics.Velocity );
			return;
		}
		if ( _velocities.Count == 0 ) return;
		physics.Velocity = _velocities[_velocities.Count - 1];
		_velocities.RemoveAt( _velocities.Count - 1 );
	}

	/// <summary>Puts this machine's own player back where they last stood outside (only the player it is sent to receives it).</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void MoveBack( Vector3 position )
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		var host = SuperuserHost.Find( Scene );
		var adapter = host is null ? null : host.Adapter;
		var body = adapter is null || Connection.Local is null ? null : adapter.Body( Connection.Local );
		if ( body is null || !body.IsValid() ) return;
		body.WorldPosition = position;
		body.Transform.ClearInterpolation();
		var physics = body.Components.Get<Rigidbody>( FindMode.EnabledInSelfAndDescendants );
		if ( physics is not null ) physics.Velocity = Vector3.Zero;
	}

	/// <summary>An area's welcome title on this machine's screen.</summary>
	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void Welcome( string title, string subtitle )
	{
		if ( Rpc.Caller is not null && !Rpc.Caller.IsHost ) return;
		if ( title is null || title.Length > SuperuserAreaVolume.MaxTitle || (subtitle ?? "").Length > SuperuserAreaVolume.MaxSubtitle ) return;
		SuperuserAreasTitle.Show( Scene, title, subtitle ?? "" );
	}

	public void SendMove( Connection to, Vector3 position )
	{
		if ( to is null ) return;
		using ( Rpc.FilterInclude( to ) ) MoveBack( position );
		Superuser.Moved( to );
	}

	public void SendWelcome( Connection to, string title, string subtitle )
	{
		if ( to is null ) return;
		using ( Rpc.FilterInclude( to ) ) Welcome( title, subtitle );
	}

	protected override void OnDestroy()
	{
		Editor.Show( "" );
		if ( _localGame is not null ) _localGame.HoldNoclip( false );
		if ( _localGame is not null ) _localGame.HoldFire( false );
	}

	public void Leave( Connection player )
	{
		Areas.Builder.Left( player );
		Areas.Presence.Left( player );
	}

	public static SuperuserAreasNet Find( Scene scene )
	{
		if ( scene is null ) return null;
		foreach ( var net in scene.GetAllComponents<SuperuserAreasNet>() )
			if ( !net.GameObject.IsDestroyed ) return net;
		return null;
	}

	/// <summary>
	/// The host, in a module's Start: makes the object (once), unowned so it outlives a host change. The Area Manager
	/// (<paramref name="manager"/> true) turns every rule on; the Gameplay module alone keeps prop-free areas working.
	/// </summary>
	public static void Ensure( Scene scene, bool manager )
	{
		var net = Find( scene );
		if ( net is not null && net.GameObject.NetworkMode == NetworkMode.Never )
		{
			// Made by an older version (host only): the builder needs an object every machine has
			net.GameObject.Destroy();
			net = null;
		}
		if ( net is null ) net = Create( scene );
		if ( manager ) net.FromAreas = true;
		else net.FromGameplay = true;
		net.Areas.Full = net.FromAreas;
		net.Areas.Changed( scene );
	}

	static SuperuserAreasNet Create( Scene scene )
	{
		var holder = scene.CreateObject( true );
		holder.Name = "Superuser areas";
		holder.Flags = holder.Flags | GameObjectFlags.NotSaved;
		// Superuser's own: Sandbox's map cleanup leaves it
		Superuser.Own( holder );
		var net = holder.Components.Create<SuperuserAreasNet>();
		if ( Networking.IsActive ) holder.NetworkSpawn( true, null );
		return net;
	}

	/// <summary>The host, in a module's Stop: the object goes when neither the Area Manager nor Gameplay needs it.</summary>
	public static void Release( Scene scene, bool manager )
	{
		var net = Find( scene );
		if ( net is null ) return;
		if ( manager ) net.FromAreas = false;
		else net.FromGameplay = false;
		net.Areas.Full = net.FromAreas;
		if ( net.FromAreas || net.FromGameplay )
		{
			net.Areas.Presence.Rest( net );
			return;
		}
		net.Areas.Builder.CloseAll();
		net.GameObject.Destroy();
	}
}
