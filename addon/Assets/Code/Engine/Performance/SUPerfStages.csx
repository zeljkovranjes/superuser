/// <summary>Bracket the engine's stage, not OnFixedUpdate. Includes other hooks within these priorities.</summary>
public sealed class SUPerfStages
{
	IDisposable _before;
	IDisposable _after;
	IDisposable _open;
	IDisposable _close;
	SUPerfServer _server;
	Scene _target;
	// A script reload keeps the engine's hooks but not the handlers they call.
	System.Action _canary;
	double _scriptsAt;
	public double PhysicsTotal => _physics;
	double _physicsAt;
	double _sceneAt;
	double _physics;
	double _scene;
	int _steps;
	int _frames;
	public double StepMs => _steps == 0 ? -1 : _physics / _steps;
	public double PhysicsMs => _frames == 0 ? -1 : _physics / _frames;
	public double SceneMs => _frames == 0 ? -1 : _scene / _frames;

	public void Attach( Scene scene, SUPerfServer server )
	{
		_server = server;
		_target = scene;
		_canary = () => { };
		System.Action before = BeforePhysics;
		System.Action after = AfterPhysics;
		System.Action start = BeforeUpdate;
		System.Action finish = AfterUpdate;
		_before = scene.AddHook( GameObjectSystem.Stage.PhysicsStep, -100000, before, "Superuser physics start", "" );
		_after = scene.AddHook( GameObjectSystem.Stage.PhysicsStep, 100000, after, "Superuser physics end", "" );
		_open = scene.AddHook( GameObjectSystem.Stage.StartUpdate, -100000, start, "Superuser scene start", "" );
		_close = scene.AddHook( GameObjectSystem.Stage.FinishUpdate, 100000, finish, "Superuser scene end", "" );
	}

	/// <summary>Call before the frame's first hook. Replaces hooks which a script reload left behind.</summary>
	public void Refresh()
	{
		if ( _target is null || SuperuserUiSystem.CurrentCallback( _canary ) ) return;
		var scene = _target;
		Release();
		Attach( scene, _server );
	}

	public void Release()
	{
		_before?.Dispose();
		_after?.Dispose();
		_open?.Dispose();
		_close?.Dispose();
		_target = null;
	}
	void BeforePhysics()
	{
		_scriptsAt = _server.ScriptMs;
		_physicsAt = RealTime.NowDouble;
	}
	void AfterPhysics()
	{
		_physics += Math.Max( 0, (RealTime.NowDouble - _physicsAt) * 1000 - (_server.ScriptMs - _scriptsAt) );
		_steps++;
	}
	void BeforeUpdate() => _sceneAt = RealTime.NowDouble;
	void AfterUpdate()
	{
		if ( _sceneAt == 0 ) return;
		_scene += (RealTime.NowDouble - _sceneAt) * 1000;
		_frames++;
	}
	public void Clear()
	{
		_physics = 0;
		_steps = 0;
		_scene = 0;
		_frames = 0;
	}
}
