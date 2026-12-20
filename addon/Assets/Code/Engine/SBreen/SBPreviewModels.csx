/// <summary>One private ScenePanel world. Load local models once, including negative results. No package or prefab loader.</summary>
public sealed class SBPreviewModels
{
	Scene _scene;
	Dictionary<string, Model> _assets = new Dictionary<string, Model>();
	Dictionary<string, SBPreviewModel> _models = new Dictionary<string, SBPreviewModel>();
	HashSet<string> _tokens = new HashSet<string>();
	HashSet<string> _reset = new HashSet<string>();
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

	void Dress( SBPreviewModel actor, string paths )
	{
		if ( paths.Length > 1024 ) paths = "";
		if ( paths != actor.Outfit || _layers + actor.Layers.Count > 128 )
		{
			actor.Undress();
			actor.Outfit = paths;
			if ( paths != "" )
			{
				var parts = paths.Split( ';' );
				for ( int i = 0; i < parts.Length && i < 16 && _layers + actor.Layers.Count < 128; i++ )
				{
					var mesh = Local( parts[i] );
					if ( mesh is null || mesh.BoneCount == 0 || mesh == actor.Mesh ) continue;
					var layer = new SceneModel( _scene.SceneWorld, mesh, actor.Object.Transform );
					layer.UseAnimGraph = false;
					actor.Layers.Add( layer );
				}
			}
		}
		_layers += actor.Layers.Count;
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
		if ( key.Length == 0 || key.Length > 96 || _count >= 64 ) return;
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
		if ( model is null || model.Mesh != mesh || avatar != (model.Rig is not null) || _reset.Contains( key ) )
		{
			if ( model is not null ) model.Release();
			model = new SBPreviewModel( _scene, mesh, pose, avatar );
			_models[key] = model;
		}
		else model.Object.Transform = pose;
		model.Used = true;
		model.Step = 0f;
		_count++;
		if ( avatar ) Dress( model, draw.Text( 5 ) );
	}

	// Resolve dependencies, not recording semantics. The script supplies every pose, animation parameter and time step.
	public void Present( List<SBPreviewDraw> draws )
	{
		_count = 0;
		_layers = 0;
		_reset.Clear();
		foreach ( var model in _models.Values ) model.Used = false;
		foreach ( var draw in draws ) if ( draw.Name == "preview.advance" && draw.Float( 1 ) < 0f ) _reset.Add( draw.Text( 0 ) );
		foreach ( var draw in draws ) if ( draw.Name == "preview.avatar" ) Place( draw, true );
		foreach ( var draw in draws )
		{
			if ( draw.Name != "preview.advance" && draw.Name != "preview.pose" && draw.Name != "preview.param" ) continue;
			var key = draw.Text( 0 );
			if ( !_models.ContainsKey( key ) ) continue;
			var model = _models[key];
			if ( !model.Used || model.Rig is null ) continue;
			if ( draw.Name == "preview.advance" ) model.Step = Math.Clamp( draw.Float( 1 ), 0f, 0.25f );
			else if ( Token( draw.Text( 1 ) ) && (draw.Name != "preview.pose" || draw.Text( 2 ).Contains( ',' ) || Token( draw.Text( 2 ) )) ) model.Parameter( draw );
		}
		foreach ( var model in _models.Values ) if ( model.Used && model.Rig is not null ) model.Update();
		foreach ( var draw in draws ) if ( draw.Name == "preview.model" ) Place( draw, false );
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
		_fallback = null;
		_scene = null;
	}
}
