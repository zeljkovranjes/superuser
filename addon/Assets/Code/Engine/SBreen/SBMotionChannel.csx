/// <summary>Per-instance, recipient-filtered camera samples and pose previews. Nothing is synchronized.</summary>
public sealed class SBMotionChannel : Component
{
	SBInstance _script;
	Dictionary<Guid, SBMotionPeer> _peers = new Dictionary<Guid, SBMotionPeer>();
	List<SBMotionPeer> _ready = new List<SBMotionPeer>();
	int _sent;
	public int Dropped { get; private set; }
	double _window;
	Connection _viewer;
	double _previewAt = -1;
	SkinnedModelRenderer _preview;
	double _expires;

	public static SBMotionChannel Open( SuperuserHost host, SBInstance script )
	{
		var go = host.Scene.CreateObject( true );
		go.Name = "Module view samples";
		go.Flags = go.Flags | GameObjectFlags.NotSaved;
		Superuser.Own( go );
		var link = go.Components.Create<SBMotionChannel>();
		link._script = script;
		go.NetworkSpawn( true, null );
		return link;
	}

	public string Poll( Connection player )
	{
		if ( player.IsHost || !player.IsActive || !Networking.IsHost || _script is null ) return "";
		var now = RealTime.NowDouble;
		if ( now >= _window ) { _window = now + 1.0; _sent = 0; }
		if ( _sent >= 64 ) return "";
		if ( !_peers.ContainsKey( player.Id ) )
		{
			if ( _peers.Count >= 256 ) return "";
			_peers[player.Id] = new SBMotionPeer( player );
		}
		var peer = _peers[player.Id];
		if ( now < peer.Next ) return "";
		var tag = peer.Begin( now );
		_sent++;
		using ( Rpc.FilterInclude( player ) ) Sample( tag );
		return tag.ToString( "N" );
	}

	static string Checksum( Guid tag, string point ) => SuperuserSha256.Hex( tag.ToString( "N" ) + "|" + point );

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void Sample( Guid tag )
	{
		if ( Networking.IsHost || Rpc.Caller is not null && !Rpc.Caller.IsHost || GameObject.Network.Owner is not null ) return;
		var camera = Scene.Camera;
		var point = camera is null ? "" : SBMotion.Encode( camera.WorldPosition );
		Report( tag, point, Checksum( tag, point ) );
	}

	[Rpc.Host( NetFlags.Reliable )]
	public void Report( Guid tag, string point, string checksum )
	{
		var caller = Rpc.Caller;
		if ( !Networking.IsHost || _script is null || _script.Failed || GameObject.Network.Owner is not null || caller is null || caller.IsHost || !_peers.ContainsKey( caller.Id ) ) return;
		var peer = _peers[caller.Id];
		var now = RealTime.NowDouble;
		if ( caller != peer.Player || SBMotion.Visible( _script, caller ) is null ) return;
		if ( !peer.Admit( now ) ) { if ( Dropped < int.MaxValue ) Dropped++; return; }
		if ( point is null || point.Length > 29 || point != "" && SBGeometry.Single( point ) is null || checksum is null || checksum.Length > 64 ) return;
		var intact = checksum == Checksum( tag, point );
		var matched = peer.Match( tag, intact, point, now );
		if ( !_script.ListensAfterRun( "views.reply" ) ) return;
		if ( _ready.Count >= 256 || peer.Waiting >= 4 ) { if ( Dropped < int.MaxValue ) Dropped++; return; }
		if ( peer.Waiting == 0 ) _ready.Add( peer );
		peer.Enqueue( tag, point, now, matched, intact );
	}

	// Round-robin across callers and never enter a VM directly from the network callback.
	public void Flush()
	{
		for ( int i = 0; i < 4 && _ready.Count > 0 && _script is not null; i++ )
		{
			var peer = _ready[0];
			_ready.RemoveAt( 0 );
			var id = SBMotion.Visible( _script, peer.Player );
			var reply = peer.Dequeue( id );
			if ( peer.Waiting > 0 ) _ready.Add( peer );
			if ( reply is not null ) _script.Event( "views.reply", reply );
		}
	}

	public SBMotionPeer Last( Connection player ) => player is not null && _peers.ContainsKey( player.Id ) ? _peers[player.Id] : null;

	public void Forget( Connection player )
	{
		if ( _viewer == player ) _viewer = null;
		if ( !_peers.ContainsKey( player.Id ) ) return;
		_ready.Remove( _peers[player.Id] );
		_peers.Remove( player.Id );
	}

	public bool Marker( Connection player, List<SBValue> args )
	{
		var now = RealTime.NowDouble;
		if ( now < _previewAt + 0.09 || !Networking.IsHost || player.IsHost || !player.IsActive ) return false;
		var point = SBGeometry.Single( args[1].Text );
		var opacity = SBMotion.Read( args[3] );
		if ( point is null || opacity < 0 || opacity > 1 ) return false;
		if ( _viewer != player ) Remove();
		_viewer = player;
		_previewAt = now;
		using ( Rpc.FilterInclude( player ) ) Preview( SBMotion.Vector( point ), (float)(SBMotion.Read( args[2] ) % 360), (float)opacity );
		return true;
	}

	public void Remove()
	{
		if ( _viewer is not null && _viewer.IsActive && Networking.IsHost )
		{
			using ( Rpc.FilterInclude( _viewer ) ) Preview( Vector3.Zero, 0f, -1f );
		}
		_viewer = null;
	}

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Reliable )]
	public void Preview( Vector3 position, float yaw, float opacity )
	{
		if ( Networking.IsHost || Rpc.Caller is not null && !Rpc.Caller.IsHost || GameObject.Network.Owner is not null ) return;
		if ( opacity < 0f ) { Hide(); return; }
		if ( !position.IsFinite || !float.IsFinite( yaw ) || !float.IsFinite( opacity ) || opacity > 1f ) return;
		if ( _preview is null || !_preview.IsValid() )
		{
			var go = Scene.CreateObject( true );
			go.Name = "Pose reference";
			go.NetworkMode = NetworkMode.Never;
			go.Flags = go.Flags | GameObjectFlags.NotSaved;
			_preview = go.Components.Create<SkinnedModelRenderer>();
			_preview.Model = Model.Load( "models/citizen/citizen.vmdl" );
			_preview.RenderType = ModelRenderer.ShadowRenderType.Off;
		}
		_preview.WorldPosition = position;
		_preview.WorldRotation = Rotation.FromYaw( yaw );
		_preview.Tint = Color.White.WithAlpha( opacity );
		_expires = RealTime.NowDouble + 1.0;
	}

	void Hide()
	{
		if ( _preview is not null && _preview.IsValid() ) _preview.GameObject.Destroy();
		_preview = null;
	}

	protected override void OnUpdate()
	{
		if ( _preview is not null && (Networking.IsHost || RealTime.NowDouble >= _expires) ) Hide();
		if ( Networking.IsHost && GameObject.Network.Owner is null && (_script is null || _script.Failed || !_script.State.Modules.Scripts.Active.Contains( _script )) ) GameObject.Destroy();
	}

	public void Close()
	{
		Remove();
		_script = null;
		_ready.Clear();
		_peers.Clear();
		GameObject.Destroy();
	}

	protected override void OnDestroy() => Hide();
}
