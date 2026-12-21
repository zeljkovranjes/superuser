/// <summary>Host-authorized, observer-only eye camera. No change to either player's body or movement mode.</summary>
public sealed class SBGameSpectate
{
	readonly List<ModelRenderer> _models = new List<ModelRenderer>();
	readonly List<ModelRenderer.ShadowRenderType> _previous = new List<ModelRenderer.ShadowRenderType>();
	readonly Dictionary<Connection, Connection> _watches = new Dictionary<Connection, Connection>();
	readonly List<Connection> _stopped = new List<Connection>();
	float _next;
	Player _target;
	SuperuserSpectateHud _hud;
	CameraComponent _camera;
	Vector3 _position;
	Rotation _rotation;
	bool _viewmodel;
	bool _firstperson;
	List<string> _controls;

	static Player Body( Connection player )
	{
		if ( player is null || !player.IsActive ) return null;
		var body = Player.FindForConnection( player );
		return body is not null && body.IsValid() && body.Controller is not null && body.Controller.IsValid() ? body : null;
	}

	public SuperuserCommandResult Change( SuperuserSandboxAdapter adapter, Connection viewer, Connection target )
	{
		if ( viewer is null ) return SuperuserCommandResult.Refused( "unsupported", "Spectate as a player, not the console." );
		if ( target is null )
		{
			if ( !_watches.Remove( viewer ) ) return SuperuserCommandResult.Refused( "nochange", "Not currently spectating." );
			adapter.ViewFor( viewer, null );
			return SuperuserCommandResult.Success( "Stopped spectating." );
		}
		var body = Body( target );
		if ( viewer == target || body is null || Body( viewer ) is null || adapter.IsSeated( viewer ) )
			return SuperuserCommandResult.Refused( "unsupported", "Both players must be spawned. Leave your seat before spectating." );
		_watches[viewer] = target;
		adapter.ViewFor( viewer, body.GameObject );
		return SuperuserCommandResult.Undoable( "Spectating " + target.DisplayName + ". Jump to stop.", "unspectate" );
	}

	public bool Watching( Connection viewer ) => viewer is not null && _watches.ContainsKey( viewer );

	public void Update( SuperuserSandboxAdapter adapter, SuperuserHostState state )
	{
		if ( _watches.Count == 0 || RealTime.Now < _next ) return;
		_next = RealTime.Now + 0.25f;
		_stopped.Clear();
		foreach ( var watch in _watches )
		{
			var actor = SuperuserHostState.PlayerId( watch.Key );
			var id = SuperuserHostState.PlayerId( watch.Value );
			if ( actor is not null && id is not null && Body( watch.Key ) is not null && Body( watch.Value ) is not null
				&& !adapter.IsSeated( watch.Key ) && state.Resolver.MayAct( actor, SuperuserPermissions.Spectate, id ).IsAllowed
				&& (!state.Vanish.IsVanished( id ) || state.Vanish.MayFind( state, actor )) ) continue;
			_stopped.Add( watch.Key );
		}
		foreach ( var viewer in _stopped )
		{
			_watches.Remove( viewer );
			if ( viewer.IsActive ) adapter.ViewFor( viewer, null );
		}
	}

	public void View( Scene scene, GameObject target )
	{
		Restore();
		if ( _hud is not null && _hud.IsValid() ) _hud.GameObject.Destroy();
		_hud = null;
		_target = target is not null && target.IsValid() ? target.Components.Get<Player>() : null;
		var owner = _target?.Network.Owner;
		if ( owner is null ) { _target = null; return; }
		var menu = scene.Get<SuperuserMenu>();
		if ( menu is not null && menu.IsOpen ) menu.Root.SetOpen( false );
		_hud = SuperuserSpectateHud.Create( scene, SuperuserHostState.PlayerId( owner ), owner.DisplayName );
		var hands = Player.FindLocalPlayer()?.Components.Get<PlayerCarry>();
		if ( hands is not null && hands.IsCarrying ) hands.Drop();
	}

	public void BeforeInput( Scene scene )
	{
		Restore();
		if ( _target is null ) return;
		var stop = Input.Pressed( "jump" ) || !_target.IsValid() || _target.GameObject.IsDestroyed;
		Input.AnalogLook = Angles.Zero;
		Input.AnalogMove = Vector3.Zero;
		Input.MouseWheel = Vector2.Zero;
		if ( _controls is null )
		{
			_controls = new List<string>();
			foreach ( var action in Input.ActionNames )
			{
				var key = action.ToLowerInvariant();
				if ( key != "chat" && key != "voice" && key != "score" ) _controls.Add( action );
			}
		}
		foreach ( var action in _controls ) Input.ReleaseAction( action );
		if ( !stop ) return;
		View( scene, null );
		Superuser.Run( Connection.Local, "unspectate" );
	}

	void HideBody()
	{
		foreach ( var model in _target.GameObject.Components.GetAll<ModelRenderer>( FindMode.EnabledInSelfAndDescendants ) )
		{
			if ( model.RenderType == ModelRenderer.ShadowRenderType.ShadowsOnly ) continue;
			_models.Add( model );
			_previous.Add( model.RenderType );
			model.RenderType = ModelRenderer.ShadowRenderType.ShadowsOnly;
		}
	}

	void Restore()
	{
		if ( _camera is null ) return;
		for ( int i = 0; i < _models.Count; i++ )
			if ( _models[i].IsValid() && _models[i].RenderType == ModelRenderer.ShadowRenderType.ShadowsOnly ) _models[i].RenderType = _previous[i];
		_models.Clear();
		_previous.Clear();
		if ( _camera.IsValid() )
		{
			_camera.WorldPosition = _position;
			_camera.WorldRotation = _rotation;
			if ( !_viewmodel ) _camera.RenderExcludeTags.Remove( "viewmodel" );
			if ( !_firstperson ) _camera.RenderExcludeTags.Remove( "firstperson" );
		}
		_camera = null;
	}

	public void Draw( Scene scene )
	{
		if ( _target is null || !_target.IsValid() || _camera is not null ) return;
		var camera = scene.Camera;
		if ( camera is null || !_target.Controller.IsValid() ) return;
		_camera = camera;
		_position = camera.WorldPosition;
		_rotation = camera.WorldRotation;
		_viewmodel = camera.RenderExcludeTags.Has( "viewmodel" );
		_firstperson = camera.RenderExcludeTags.Has( "firstperson" );
		HideBody();
		camera.RenderExcludeTags.Add( "viewmodel" );
		camera.RenderExcludeTags.Add( "firstperson" );
		var eye = _target.EyeTransform;
		camera.WorldPosition = eye.Position;
		camera.WorldRotation = eye.Rotation;
	}
}
