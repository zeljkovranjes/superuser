/// <summary>Owns a private camera and the lights of a scene without a map.</summary>
public sealed class SBPreviewCanvas : Sandbox.UI.ScenePanel
{
	static readonly string[] Movement = new string[] { "w", "a", "s", "d", "q", "e", "space", "shift" };
	CameraComponent _camera;
	SBPreviewModels _models;
	SBPreviewScenery _scenery;
	bool _dragging;
	Vector2 _last;
	float _wheel;

	public void Initialize()
	{
		AcceptsFocus = true;
		var scene = RenderScene;
		if ( scene is null || scene == Game.ActiveScene ) throw new Exception( "No private render scene available." );
		_camera = scene.CreateObject( true ).Components.Create<CameraComponent>();
		_camera.BackgroundColor = new Color( 0.065f, 0.09f, 0.12f );
		_camera.ZNear = 1f;
		_camera.ZFar = 65536f;
		var ambient = scene.CreateObject( true );
		ambient.Components.Create<AmbientLight>().Color = Color.White * 0.75f;
		var sun = scene.CreateObject( true );
		var light = sun.Components.Create<DirectionalLight>();
		light.Shadows = false;
		light.LightColor = Color.White * 1.25f;
		light.WorldRotation = new Angles( 50f, 135f, 0f ).ToRotation();
		_models = new SBPreviewModels( scene );
		_scenery = new SBPreviewScenery( scene, new List<GameObject> { ambient, sun } );
	}

	public void Sample( SBPreviewRun run )
	{
		run.Keys.Clear();
		run.World = _scenery;
		if ( HasFocus )
		{
			foreach ( var key in Movement ) if ( Input.Keyboard.Down( key ) ) run.Keys.Add( key );
		}
		else _dragging = false;
		if ( !HasActive ) _dragging = false;
		var drag = _dragging ? (MousePosition - _last) * ScaleFromScreen : Vector2.Zero;
		_last = MousePosition;
		run.DragX = drag.x;
		run.DragY = drag.y;
		run.Wheel = _wheel;
		_wheel = 0f;
	}

	public override void OnMouseWheel( Vector2 value ) => _wheel += value.y;

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		e.StopPropagation();
		Focus();
		if ( e.MouseButton != MouseButtons.Left ) return;
		_dragging = true;
		_last = MousePosition;
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		e.StopPropagation();
		if ( e.MouseButton == MouseButtons.Left ) _dragging = false;
	}

	public void Present( List<SBPreviewDraw> draws, SBPreviewInk ink, SBArchiveSnapshot data )
	{
		string scenery = null;
		var outline = "";
		foreach ( var draw in draws )
		{
			if ( draw.Name == "preview.scenery" ) scenery = draw.Text( 0 );
			if ( draw.Name == "preview.survey" ) outline = draw.Text( 0 );
			if ( draw.Name != "preview.camera" ) continue;
			var point = draw.Point( 0 );
			if ( point is null ) continue;
			_camera.WorldPosition = SBMotion.Vector( point );
			_camera.WorldRotation = new Angles( draw.Float( 1 ) % 360f, draw.Float( 2 ) % 360f, 0f ).ToRotation();
			_camera.FieldOfView = Math.Clamp( draw.Float( 3 ), 10f, 150f );
		}
		_scenery.Show( scenery, outline, data );
		_models.Present( draws );
		ink.Present( _camera, draws );
	}

	public override void OnDeleted()
	{
		_scenery?.Clear();
		if ( _models is not null ) _models.Release();
		_models = null;
		base.OnDeleted();
	}
}
