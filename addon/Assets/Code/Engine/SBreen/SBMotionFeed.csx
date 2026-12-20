/// <summary>One non-networked clock and pose sampler shared by subscribers on this host.</summary>
public sealed class SBMotionFeed : Component
{
	const int Capacity = 512;
	SuperuserHost _host;
	SuperuserGameAdapter _adapter;
	SBWorldSignalGame _game;
	int _users;
	int _poses;
	double[] _frames = new double[Capacity];
	double[] _steps = new double[Capacity];
	int _framesSeen;
	int _stepsSeen;
	double _next;
	Dictionary<Guid, SBMotionTrack> _tracks = new Dictionary<Guid, SBMotionTrack>();
	Dictionary<Guid, PlayerController> _pawns;
	double _scanAt;

	// An adapter can deliberately hide an unspawned or dead pawn. Never second-guess
	// games declaring that contract. Other games can supply standard controllers.
	public static GameObject Body( SuperuserHost host, Connection player )
	{
		var adapter = host.Adapter;
		var body = adapter?.Body( player );
		var scripts = host.State.Modules.Scripts;
		if ( body is not null || scripts.Inventory is not null && scripts.Inventory.Features.Contains( "bodies" ) ) return body;
		var feed = scripts.MotionFeed;
		if ( feed is null || !feed.IsValid() || feed._pawns is null || !feed._pawns.ContainsKey( player.Id ) ) return null;
		var controller = feed._pawns[player.Id];
		return controller is not null && controller.IsValid() && controller.Active && controller.Network.Owner == player ? controller.GameObject : null;
	}

	void Controllers( double now )
	{
		if ( now < _scanAt ) return;
		_scanAt = now + 0.25;
		_pawns?.Clear();
		var inventory = _host.State.Modules.Scripts.Inventory;
		if ( inventory is not null && inventory.Features.Contains( "bodies" ) ) return;
		_pawns ??= new Dictionary<Guid, PlayerController>();
		var seen = 0;
		foreach ( var controller in _host.Scene.GetAllComponents<PlayerController>() )
		{
			if ( ++seen > 512 ) { _pawns.Clear(); return; }
			if ( !controller.Active ) continue;
			var owner = controller.Network.Owner;
			if ( owner is null ) continue;
			// Multiple candidates: don't treat an NPC or dummy as the player's pawn.
			_pawns[owner.Id] = _pawns.ContainsKey( owner.Id ) ? null : controller;
		}
	}

	public static SBMotionFeed Acquire( SuperuserHost host, bool poses )
	{
		var runtime = host.State.Modules.Scripts;
		var feed = runtime.MotionFeed;
		if ( feed is null || !feed.IsValid() || feed.GameObject.IsDestroyed )
		{
			var go = host.Scene.CreateObject( true );
			go.Name = "Motion samples";
			go.NetworkMode = NetworkMode.Never;
			go.Flags = go.Flags | GameObjectFlags.NotSaved;
			Superuser.Own( go );
			feed = go.Components.Create<SBMotionFeed>();
			feed._host = host;
			runtime.MotionFeed = feed;
		}
		feed._users++;
		if ( poses ) feed._poses++;
		return feed;
	}

	public void Release( bool poses )
	{
		if ( poses && --_poses == 0 ) _tracks.Clear();
		if ( --_users > 0 ) return;
		if ( _host is not null && _host.IsValid() && _host.State is not null && _host.State.Modules.Scripts.MotionFeed == this ) _host.State.Modules.Scripts.MotionFeed = null;
		GameObject.Destroy();
	}

	public double Stamp( bool step, long back )
	{
		var count = step ? _stepsSeen : _framesSeen;
		if ( back < 0 || back >= count || back >= Capacity ) return -1;
		var i = (count - 1 - (int)back) % Capacity;
		return step ? _steps[i] : _frames[i];
	}

	protected override void OnFixedUpdate()
	{
		var now = RealTime.NowDouble;
		if ( Stamp( true, 0 ) == now ) return;
		_steps[_stepsSeen++ % Capacity] = now;
	}

	protected override void OnUpdate()
	{
		if ( _host is null || !_host.IsValid() || _host.State is null || _host.State.Modules.Scripts.MotionFeed != this || !SuperuserHost.IsHostMachine() )
		{
			GameObject.Destroy();
			return;
		}
		var now = RealTime.NowDouble;
		_frames[_framesSeen++ % Capacity] = now;
		if ( _poses == 0 || now < _next ) return;
		Controllers( now );
		_next = now + 0.01;
		var seen = 0;
		foreach ( var owner in Connection.All )
		{
			if ( ++seen > SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			var id = SuperuserHostState.PlayerId( owner );
			if ( id is null || _host.State.FindPlayer( id ) != owner || _host.State.Vanish.IsVanished( id ) )
			{
				_tracks.Remove( owner.Id );
				continue;
			}
			var body = Body( _host, owner );
			var controller = body is null || !body.IsValid() || body.IsDestroyed ? null : SBMotion.Controller( body, owner );
			if ( controller is null )
			{
				_tracks.Remove( owner.Id );
				continue;
			}
			if ( !_tracks.ContainsKey( owner.Id ) )
			{
				if ( _tracks.Count >= 256 ) continue;
				_tracks[owner.Id] = new SBMotionTrack();
			}
			_tracks[owner.Id].Append( body.Id, controller, now, Field( body, "noclip" ) == "true" );
		}
	}

	public string Field( GameObject body, string field )
	{
		if ( _adapter != _host.Adapter )
		{
			_adapter = _host.Adapter;
			_game = _adapter?.ScriptWorld();
		}
		return _game?.MotionField( body, field ) ?? "";
	}

	public SBMotionTrack Track( Connection player, GameObject body )
	{
		if ( player is null || body is null || !_tracks.ContainsKey( player.Id ) ) return null;
		var track = _tracks[player.Id];
		return track.Body == body.Id ? track : null;
	}

	public void Forget( Guid id )
	{
		_tracks.Remove( id );
		_pawns?.Remove( id );
	}
}
