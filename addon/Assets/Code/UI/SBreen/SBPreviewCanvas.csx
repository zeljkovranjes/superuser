/// <summary>Owns a private camera. Scenery reuses static map meshes only, never gameplay objects or components.</summary>
public sealed class SBPreviewCanvas : Sandbox.UI.ScenePanel
{
	static readonly string[] Movement = new string[] { "w", "a", "s", "d", "q", "e", "space", "shift" };
	CameraComponent _camera;
	SBPreviewModels _models;
	List<SceneObject> _scenery;
	GameObject _stage;
	string _mapKey;
	bool _showScenery;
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
		scene.CreateObject( true ).Components.Create<AmbientLight>().Color = Color.White * 0.75f;
		var light = scene.CreateObject( true ).Components.Create<DirectionalLight>();
		light.Shadows = false;
		light.LightColor = Color.White * 1.25f;
		light.WorldRotation = new Angles( 50f, 135f, 0f ).ToRotation();
		_models = new SBPreviewModels( scene );
	}

	public void Sample( SBPreviewRun run )
	{
		run.Keys.Clear();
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

	void Scenery( string expected )
	{
		if ( expected is not null && _mapKey is null ) _mapKey = SuperuserReplayMap.Fingerprint( Game.ActiveScene );
		var show = expected is not null && (expected == "" || expected == _mapKey);
		if ( show == _showScenery ) return;
		_showScenery = show;
		if ( _scenery is not null )
		{
			foreach ( var item in _scenery ) if ( item.IsValid() ) item.RenderingEnabled = show;
			_stage.Enabled = show;
			return;
		}
		// One bounded pass per canvas. Reuse resident mesh buffers and leave culling to the renderer.
		_scenery = new List<SceneObject>();
		_stage = RenderScene.CreateObject( true );
		var scanned = 0;
		var fragments = 0;
		var batches = 0;
		foreach ( var map in Game.ActiveScene.GetAllComponents<MapInstance>() )
		{
			foreach ( var sky in map.GameObject.GetComponentsInChildren<SkyBox2D>() )
			{
				if ( !sky.Active || sky.SkyMaterial is null ) continue;
				var dome = new SceneSkyBox( RenderScene.SceneWorld, sky.SkyMaterial );
				dome.SkyTint = sky.Tint;
				_scenery.Add( dome );
				break;
			}
			// Baked brushwork uses aggregate fragments, not the individual ModelRenderers.
			// Reuse their mesh and transforms in a render-only object, never clone the map.
			foreach ( var batch in map.GameObject.GetComponentsInChildren<AggregateRenderer>() )
			{
				if ( ++scanned > 4096 || batches >= 512 ) return;
				if ( !batch.Active || batch.Model is null || batch.Model.IsError || batch.Fragments is null || batch.Fragments.Count == 0 ) continue;
				if ( fragments + batch.Fragments.Count > 16384 ) continue;
				fragments += batch.Fragments.Count;
				var part = RenderScene.CreateObject( false );
				part.Parent = _stage;
				part.WorldTransform = batch.WorldTransform;
				var renderer = part.Components.Create<AggregateRenderer>();
				renderer.Model = batch.Model;
				renderer.Fragments = batch.Fragments;
				renderer.Tint = batch.Tint;
				part.Enabled = true;
				batches++;
			}
			foreach ( var model in map.GameObject.GetComponentsInChildren<ModelRenderer>() )
			{
				if ( ++scanned > 4096 || _scenery.Count + batches >= 512 ) return;
				if ( !model.Active || model is SkinnedModelRenderer || model.Model is null || model.Model.IsError ) continue;
				var name = model.Model.Name ?? "";
				if ( !model.GameObject.Tags.Has( "world" ) && !(name.StartsWith( "maps/" ) && name.Contains( "/compiled/" )) ) continue;
				var item = new SceneObject( RenderScene.SceneWorld, model.Model, model.WorldTransform );
				item.ColorTint = model.Tint;
				_scenery.Add( item );
			}
		}
	}

	public void Present( List<SBPreviewDraw> draws, SBPreviewInk ink )
	{
		string scenery = null;
		foreach ( var draw in draws )
		{
			if ( draw.Name == "preview.scenery" ) scenery = draw.Text( 0 );
			if ( draw.Name != "preview.camera" ) continue;
			var point = draw.Point( 0 );
			if ( point is null ) continue;
			_camera.WorldPosition = SBMotion.Vector( point );
			_camera.WorldRotation = new Angles( draw.Float( 1 ) % 360f, draw.Float( 2 ) % 360f, 0f ).ToRotation();
			_camera.FieldOfView = Math.Clamp( draw.Float( 3 ), 10f, 150f );
		}
		Scenery( scenery );
		_models.Present( draws );
		ink.Present( _camera, draws );
	}

	public override void OnDeleted()
	{
		if ( _scenery is not null )
		{
			foreach ( var item in _scenery ) if ( item.IsValid() ) item.Delete();
			_scenery.Clear();
			if ( _stage.IsValid() ) _stage.Destroy();
		}
		if ( _models is not null ) _models.Release();
		_models = null;
		base.OnDeleted();
	}
}
