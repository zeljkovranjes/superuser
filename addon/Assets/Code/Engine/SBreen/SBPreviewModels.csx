/// <summary>One private ScenePanel world. Load local models once, including negative results. No package or prefab loader.</summary>
public sealed class SBPreviewModels
{
	Scene _scene;
	Dictionary<string, Model> _assets = new Dictionary<string, Model>();
	Dictionary<string, SBPreviewModel> _models = new Dictionary<string, SBPreviewModel>();
	HashSet<string> _tokens = new HashSet<string>();
	Dictionary<string, Sandbox.Animation.Graph> _graphs = new Dictionary<string, Sandbox.Animation.Graph>();
	Dictionary<string, SBPoseState> _states = new Dictionary<string, SBPoseState>();
	string _usual;
	List<string> _expired = new List<string>();
	int _count, _layers;
	Model _fallback;

	public SBPreviewModels( Scene scene )
	{
		_scene = scene;
		_fallback = Local( "models/citizen/citizen.vmdl" ) ?? Local( "models/citizen_human/human.vmdl" );
	}

	Model Local( string raw )
	{
		if ( string.IsNullOrEmpty( raw ) || raw.Length > 256 ) return null;
		if ( _assets.ContainsKey( raw ) ) return _assets[raw];
		if ( _assets.Count >= 256 ) return null;
		var path = SBPreviewDraw.LocalPath( raw );
		Model mesh = null;
		if ( path != "" && (FileSystem.Mounted.FileExists( path + "_c" ) || FileSystem.Mounted.FileExists( path )) )
		{
			var loaded = Model.Load( path );
			if ( loaded is not null && loaded.IsValid() && !loaded.IsError && loaded.MeshCount > 0 && loaded.MeshCount <= 256 && loaded.BoneCount <= 512
				&& loaded.Bounds.Mins.IsFinite && loaded.Bounds.Maxs.IsFinite && loaded.Bounds.Size.Length <= 65536f ) mesh = loaded;
		}
		_assets[raw] = mesh;
		return mesh;
	}

	// The body itself comes first when the recording says how it looked. A plain list holds garments only.
	void Dress( SBPreviewModel actor, string outfit )
	{
		if ( outfit.Length > SBVm.MaximumText ) outfit = "";
		if ( outfit != actor.Outfit || _layers + actor.Layers.Count > 192 )
		{
			actor.Undress();
			actor.Outfit = outfit;
			var body = false;
			foreach ( var part in SBOutfitPart.Read( outfit ) )
			{
				if ( _layers + actor.Layers.Count >= 192 ) break;
				var mesh = Local( part.Path );
				if ( mesh is null || mesh.BoneCount == 0 ) continue;
				if ( mesh == actor.Mesh )
				{
					if ( !body ) SBPreviewModel.Paint( actor.Rig, part );
					body = true;
					continue;
				}
				var layer = new SceneModel( _scene.SceneWorld, mesh, actor.Object.Transform );
				layer.UseAnimGraph = false;
				SBPreviewModel.Paint( layer, part );
				actor.Layers.Add( layer );
			}
		}
		_layers += actor.Layers.Count;
	}

	// Recordings name their graph. Older ones don't: use the one players have now, else the model's own.
	string Usual()
	{
		if ( _usual is not null ) return _usual;
		_usual = "";
		foreach ( var body in Game.ActiveScene.GetAllComponents<PlayerController>() )
		{
			var graph = body.Renderer is null || !body.Renderer.IsValid() ? null : body.Renderer.Animation.Graph;
			if ( graph is null ) continue;
			_usual = graph.ResourcePath;
			_graphs[_usual] = graph;
			break;
		}
		return _usual;
	}

	Sandbox.Animation.Graph Graph( string path )
	{
		if ( path == "" || path.Length > 256 || path.Contains( ".." ) || path.Contains( ':' ) || path.StartsWith( "/" ) || !path.EndsWith( ".ag" ) ) return null;
		if ( _graphs.ContainsKey( path ) ) return _graphs[path];
		if ( _graphs.Count >= 16 ) return null;
		var graph = FileSystem.Mounted.FileExists( path + "_c" ) || FileSystem.Mounted.FileExists( path ) ? Sandbox.Animation.Graph.Load( path ) : null;
		if ( graph is not null && (!graph.IsValid || graph.IsError) ) graph = null;
		return _graphs[path] = graph;
	}

	SBPoseState State( string text )
	{
		if ( _states.ContainsKey( text ) ) return _states[text];
		if ( _states.Count >= 512 ) _states.Clear();
		return _states[text] = SBPoseState.Read( text );
	}

	void Animate( SBPreviewModel model, SBPreviewDraw draw )
	{
		var from = State( draw.Text( 1 ) );
		var to = draw.Text( 2 ) == "" ? from : State( draw.Text( 2 ) );
		model.Apply( from, to, Math.Clamp( draw.Number( 3 ), 0, 1 ) );
	}

	bool Token( string value )
	{
		if ( _tokens.Contains( value ) ) return true;
		return _tokens.Count < 256 && SuperuserKey.IsValid( value ) && _tokens.Add( value );
	}

	public static Vector3 Scale( SBPreviewDraw draw, int index )
	{
		if ( index >= draw.Args.Count ) return Vector3.One;
		var axes = draw.Scale( index );
		return axes is null ? Vector3.Zero : new Vector3( (float)axes[0], (float)axes[1], (float)axes[2] );
	}

	void Place( SBPreviewDraw draw, bool avatar )
	{
		var key = draw.Text( 0 );
		if ( key.Length == 0 || key.Length > 96 || _count >= 192 ) return;
		var position = draw.Point( 2 );
		var angles = draw.Point( 3 );
		var scale = Scale( draw, 4 );
		if ( position is null || angles is null || scale == Vector3.Zero ) return;
		var rotation = new Angles( (float)angles.X( 0 ), (float)angles.Y( 0 ), (float)angles.Z( 0 ) ).ToRotation();
		var pose = new Transform( SBMotion.Vector( position ), rotation, scale );
		if ( !avatar && draw.Text( 5 ) != "" )
		{
			var parent = draw.Text( 5 );
			if ( !_models.ContainsKey( parent ) ) return;
			var actor = _models[parent];
			var bone = draw.Text( 6 );
			if ( !actor.Used || actor.Rig is null || bone.Length == 0 || bone.Length > 64 || actor.Mesh.Bones.GetBone( bone ) is null ) return;
			var anchor = actor.Rig.GetBoneWorldTransform( bone );
			pose = new Transform( anchor.Position + (pose.Position * anchor.Scale) * anchor.Rotation, anchor.Rotation * pose.Rotation, anchor.Scale * scale );
		}
		var mesh = Local( draw.Text( 1 ) );
		if ( avatar && (mesh is null || mesh.BoneCount == 0) ) mesh = _fallback;
		if ( mesh is null ) return;
		var model = _models.ContainsKey( key ) ? _models[key] : null;
		if ( model is not null && model.Used ) return;
		if ( model is null || model.Mesh != mesh || avatar != (model.Rig is not null) )
		{
			if ( model is not null ) model.Release();
			model = new SBPreviewModel( _scene, mesh, pose, avatar );
			_models[key] = model;
		}
		else model.Object.Transform = pose;
		model.Used = true;
		model.Step = 0f;
		_count++;
		if ( !avatar ) return;
		var path = draw.Text( 6 );
		var graph = Graph( path );
		if ( graph is null ) { path = Usual(); graph = path == "" ? null : _graphs[path]; }
		model.Animate( graph, path );
		Dress( model, draw.Text( 5 ) );
	}

	// Resolve dependencies, not recording semantics. The script supplies every pose, animation parameter and time step.
	public void Present( List<SBPreviewDraw> draws )
	{
		_count = 0;
		_layers = 0;
		foreach ( var model in _models.Values ) model.Used = false;
		foreach ( var draw in draws ) if ( draw.Name == "preview.avatar" ) Place( draw, true );
		foreach ( var draw in draws )
		{
			if ( draw.Name != "preview.advance" && draw.Name != "preview.pose" && draw.Name != "preview.param" && draw.Name != "preview.animate" ) continue;
			var key = draw.Text( 0 );
			if ( !_models.ContainsKey( key ) ) continue;
			var model = _models[key];
			if ( !model.Used || model.Rig is null ) continue;
			if ( draw.Name == "preview.advance" )
			{
				if ( draw.Float( 1 ) < 0f ) model.Jump();
				else model.Step = Math.Clamp( draw.Float( 1 ), 0f, 0.25f );
			}
			else if ( draw.Name == "preview.animate" ) Animate( model, draw );
			else if ( Token( draw.Text( 1 ) ) && (draw.Name != "preview.pose" || draw.Text( 2 ).Contains( ',' ) || Token( draw.Text( 2 ) )) ) model.Parameter( draw );
		}
		foreach ( var model in _models.Values ) if ( model.Used && model.Rig is not null ) model.Update();
		foreach ( var draw in draws ) if ( draw.Name == "preview.model" ) Place( draw, false );
		foreach ( var draw in draws ) if ( draw.Name == "preview.paint" && _models.ContainsKey( draw.Text( 0 ) ) ) _models[draw.Text( 0 )].Tint( draw.Text( 1 ), draw.Text( 2 ) );
		_expired.Clear();
		foreach ( var pair in _models )
		{
			if ( pair.Value.Used ) continue;
			pair.Value.Release();
			_expired.Add( pair.Key );
		}
		foreach ( var key in _expired ) _models.Remove( key );
	}

	public void Release()
	{
		foreach ( var model in _models.Values ) model.Release();
		_models.Clear();
		_assets.Clear();
		_graphs.Clear();
		_states.Clear();
		_fallback = null;
		_scene = null;
	}
}
