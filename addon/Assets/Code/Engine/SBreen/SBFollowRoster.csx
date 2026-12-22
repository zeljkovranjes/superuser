public sealed class SBFollowRoster
{
	public SuperuserHost Host;
	public CameraComponent Camera;
	public Vector3 From, Forward;
	public Rotation Facing;
	public float Width, Height, Pixels;
	public bool Spectating, Changed;
	public SceneTrace Trace;
	public HashSet<string> Hidden = new HashSet<string>();
	public List<SBFollowPlayer> Players = new List<SBFollowPlayer>();
	public int Version;
	Dictionary<Guid, SBFollowPlayer> _connected = new Dictionary<Guid, SBFollowPlayer>();
	string _hidden = "";
	float _fov;
	double _refresh;
	int _frame = -1, _sample = -1;
	bool _ready, _early;

	public void Clear()
	{
		foreach ( var actor in Players ) actor.Active = false;
		Players.Clear();
		_connected.Clear();
		Version++;
		Host = null;
		Camera = null;
		_refresh = 0;
		_ready = false;
		_frame = _sample = -1;
	}

	void Gather( double now )
	{
		_refresh = now + 0.5;
		var limit = Math.Min( SuperuserArgumentParser.MaximumOnlinePlayers, Players.Count + 8 );
		var adapter = Host.Adapter;
		if ( adapter.IsValid() )
		{
			var all = Connection.All;
			for ( int i = 0; i < all.Count && i < SuperuserArgumentParser.MaximumOnlinePlayers; i++ )
			{
				var player = all[i];
				if ( player.IsDedicatedServer || _connected.ContainsKey( player.Id ) || Host.Vanish.IsOnlineVanished( player ) ) continue;
				var id = SBFollowOptions.Subject( SuperuserHostState.PlayerId( player ), player.Id );
				if ( Hidden.Contains( id ) || Host.Vanish.IsVanished( id ) ) continue;
				var body = adapter.Body( player );
				if ( !body.IsValid() || !body.Active ) continue;
				Add( player, id, body, body.Components.Get<PlayerController>( FindMode.EverythingInSelfAndDescendants ), adapter.ScriptAlive( body ) );
				if ( Players.Count >= limit ) { _refresh = now; break; }
			}
			return;
		}
		var count = 0;
		foreach ( var controller in Host.Scene.GetAllComponents<PlayerController>() )
		{
			if ( ++count > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			var player = controller.Network.Owner;
			if ( !controller.Active || player is null || _connected.ContainsKey( player.Id ) ) continue;
			var id = SBFollowOptions.Subject( SuperuserHostState.PlayerId( player ), player.Id );
			Add( player, id, controller.GameObject, controller, null );
			if ( Players.Count >= limit ) { _refresh = now; break; }
		}
	}

	void Add( Connection player, string id, GameObject body, PlayerController controller, Func<bool> alive )
	{
		var actor = new SBFollowPlayer { Player = player, Id = id, Body = body, Controller = controller, Alive = alive, Self = player == Connection.Local };
		if ( !actor.Current( this ) ) return;
		actor.Active = true;
		_connected.Add( player.Id, actor );
		Players.Add( actor );
		Version++;
	}

	public bool Prepare( SBFollowScheduler scheduler, SBHub hub, double now, bool input )
	{
		if ( scheduler.Frame == _frame )
		{
			// A death, despawn or replicated hide can arrive between dispatch and pre-render.
			if ( _early && !input )
			{
				if ( !Host.IsValid() ) { Clear(); return false; }
				_early = false;
				Prune();
			}
			return true;
		}
		_early = input;
		_frame = scheduler.Frame;
		var scene = hub.Scene;
		if ( !Host.IsValid() )
		{
			Host = SuperuserHost.Find( scene );
			Trace = scene.Trace.WithoutTags( "trigger", "player" );
		}
		if ( !Host.IsValid() ) { Clear(); return false; }
		Prune();
		if ( now >= _refresh && Players.Count < SuperuserArgumentParser.MaximumOnlinePlayers ) Gather( now );
		return true;
	}

	void Prune()
	{
		// The replicated list can change before the host maps it to connection ids.
		if ( Host.Vanished != _hidden )
		{
			_hidden = Host.Vanished;
			Hidden = SuperuserVanishList.Read( _hidden );
		}
		for ( int i = Players.Count - 1; i >= 0; i-- )
		{
			var actor = Players[i];
			if ( !actor.Current( this ) )
			{
				actor.Active = false;
				_connected.Remove( actor.Player.Id );
				Players.RemoveAt( i );
				Version++;
			}
		}
	}

	public bool Sample( SBFollowScheduler scheduler, Sandbox.UI.Panel root )
	{
		if ( _sample == _frame ) return _ready;
		_sample = _frame;
		if ( !Host.IsValid() || !Host.Scene.Camera.IsValid() || !root.IsValid() || root.IsDeleting ) { _ready = false; return false; }
		var scene = Host.Scene;
		var camera = scene.Camera;
		var from = camera.WorldPosition;
		var facing = camera.WorldRotation;
		var spectating = scene.Get<SuperuserSpectateHud>().IsValid();
		var observed = false;
		// The adapter can run later in this same pre-render stage.
		if ( spectating ) foreach ( var actor in Players )
		{
			if ( actor.Controller is not null && SuperuserSpectateHud.Watching( actor.Id ) )
			{
				var eye = actor.Controller.EyeTransform;
				from = eye.Position;
				facing = eye.Rotation;
				observed = true;
			}
		}
		var pixels = root.ScaleFromScreen;
		var width = Screen.Width * pixels;
		var height = Screen.Height * pixels;
		Changed = !_ready || Camera != camera || From != from || Facing != facing || Spectating != spectating || _fov != camera.FieldOfView
			|| Pixels != pixels || Width != width || Height != height;
		_ready = !spectating || observed;
		if ( !_ready ) return false;
		Camera = camera;
		From = from;
		Facing = facing;
		Forward = facing.Forward;
		Spectating = spectating;
		_fov = camera.FieldOfView;
		Pixels = pixels;
		Width = width;
		Height = height;
		foreach ( var actor in Players ) actor.Sample( this );
		var start = DateTime.UtcNow.Ticks;
		for ( int i = _frame % 3; i < Players.Count; i += 3 ) Players[i].Aim( From, Forward );
		scheduler.SightTicks += DateTime.UtcNow.Ticks - start;
		return true;
	}

	public Vector2 ScreenPoint( Vector3 point )
	{
		if ( Spectating ) point = Camera.WorldPosition + ((point - From) * Facing.Inverse) * Camera.WorldRotation;
		return Camera.PointToScreenPixels( point ) * Pixels;
	}
}
