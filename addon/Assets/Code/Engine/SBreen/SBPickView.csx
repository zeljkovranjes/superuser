/// <summary>Input belongs to the local player and expires independently of the connection.</summary>
public sealed class SBPickView : GameObjectSystem, Component.ISceneStage
{
	SBHub _hub;
	Guid _key;
	float _until;
	int _count;
	float _height;
	List<Vector3> _vertices = new List<Vector3>();

	public SBPickView( Scene scene ) : base( scene ) { }

	public void Set( SBHub hub, Guid key, int count, float height, string points )
	{
		if ( count == 0 && _key != key ) return;
		if ( count == 0 ) { Clear(); return; }
		if ( _key != key ) _until = RealTime.Now + 120f;
		_key = key;
		_hub = hub;
		_height = height;
		_count = count;
		_vertices.Clear();
		var shape = SBGeometry.Decode( points );
		if ( shape is not null ) for ( int i = 0; i < shape.Count; i++ ) _vertices.Add( new Vector3( (float)shape.X( i ), (float)shape.Y( i ), (float)shape.Z( i ) ) );
	}

	public void Clear()
	{
		_hub = null;
		_vertices.Clear();
	}

	public void Start()
	{
		if ( _hub is null ) return;
		if ( !_hub.IsValid() || RealTime.Now >= _until ) { Clear(); return; }
		if ( Mouse.Visible ) return;
		var place = Input.Pressed( "attack1" );
		var undo = Input.Pressed( "attack2" );
		var cancel = Input.EscapePressed || Input.Keyboard.Pressed( "escape" );
		Input.Clear( "attack1" );
		Input.Clear( "attack2" );
		if ( !place && !undo && !cancel ) return;
		if ( cancel ) Input.EscapePressed = false;
		var action = cancel ? 0 : undo ? -1 : 1;
		if ( SuperuserHost.IsHostMachine() ) _hub.ClickPoint( Connection.Local, _key, action );
		else _hub.PickPoint( _key, action );
		if ( cancel ) Clear();
	}

	public void End() { }

	public void Draw()
	{
		if ( _hub is null || Scene.Camera is null || Mouse.Visible ) return;
		var camera = Scene.Camera;
		var host = SuperuserHost.Find( Scene );
		var body = host is null || host.Adapter is null ? null : host.Adapter.Body( Connection.Local );
		if ( body is null || !body.IsValid() ) return;
		var start = camera.WorldPosition;
		var hit = Scene.Trace.Ray( start, start + camera.WorldRotation.Forward * 65536f ).IgnoreGameObjectHierarchy( body ).WithoutTags( "trigger" ).Run();
		var aim = hit.EndPosition;
		var color = Color.Green;
		var n = _vertices.Count;
		var floor = n > 0 ? _vertices[0].z : aim.z;
		for ( int i = 0; i < n; i++ )
		{
			var a = _vertices[i];
			var b = i + 1 < n ? _vertices[i + 1] : aim;
			var ink = i == n - 1 ? Color.White : color;
			Scene.DebugOverlay.Line( a, b, ink, overlay: true );
			if ( _height > 0 && _count >= 3 )
			{
				Scene.DebugOverlay.Line( a.WithZ( floor ), a.WithZ( floor + _height ), color, overlay: true );
				Scene.DebugOverlay.Line( a.WithZ( floor + _height ), b.WithZ( floor + _height ), ink, overlay: true );
			}
		}
		if ( n > 1 ) Scene.DebugOverlay.Line( aim, _vertices[0], color, overlay: true );
		if ( hit.Hit && !hit.StartedSolid ) Scene.DebugOverlay.Sphere( new Sphere( aim, 3f ), color, overlay: true );
		Scene.DebugOverlay.ScreenText( new Vector2( Screen.Width * 0.5f - 160f, Screen.Height * 0.7f ), $"Point {n + 1}/{_count}   Left: place   Right: undo   Esc: cancel", 16f );
	}
}
