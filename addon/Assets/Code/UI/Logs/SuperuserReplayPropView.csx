/// <summary>A render-only object, visible just for the private replay camera's synchronous draw. No gameplay entity or collider.</summary>
public sealed class SuperuserReplayPropView
{
	Scene _scene;
	SuperuserReplayProps _props;
	SceneObject _object;
	string _path;
	public bool ModelRendered { get; private set; }

	public SuperuserReplayPropView( Scene scene, SuperuserReplayProps props )
	{
		_scene = scene;
		_props = props;
	}

	/// <summary>Use only files already available on the reviewer’s machine. Never install a package from evidence.</summary>
	public static Model LocalModel( string path )
	{
		if ( string.IsNullOrEmpty( path ) || !SuperuserReplayProps.Label( path, SuperuserReplayProps.MaxPath ) ) return null;
		var mount = path.StartsWith( "mount://" );
		var start = mount ? 8 : 0;
		if ( path.Length <= start || path[start] == '/' || path.Contains( '\\' ) || path.Contains( ".." )
			|| path.IndexOf( ':', start ) >= 0 || path.Contains( '?' ) || path.Contains( '#' ) ) return null;
		if ( !mount && !path.EndsWith( ".vmdl" ) && !path.EndsWith( ".vmdl_c" ) ) return null;
		if ( path.EndsWith( ".vmdl_c" ) ) path = path.Substring( 0, path.Length - 2 );
		if ( !FileSystem.Mounted.FileExists( path + "_c" ) && !FileSystem.Mounted.FileExists( path ) ) return null;
		var model = Model.Load( path );
		if ( model is null || !model.IsValid() || model.IsError || model.MeshCount == 0 ) return null;
		return SuperuserReplayProps.Valid( Vector3.Zero, Rotation.Identity, Vector3.One, model.Bounds, Vector3.Zero ) ? model : null;
	}

	public void Present()
	{
		if ( !_props.Visible )
		{
			ModelRendered = false;
			Hide();
			_path = null;
			return;
		}
		if ( _object is null || !_object.IsValid() || _path != _props.ModelPath )
		{
			Release();
			_path = _props.ModelPath;
			var model = LocalModel( _path );
			ModelRendered = model is not null;
			_object = new SceneObject( _scene.SceneWorld, model ?? Model.Cube, Placement() );
			if ( !ModelRendered ) _object.ColorTint = new Color( 1f, 0.64f, 0.24f );
		}
		else _object.Transform = Placement();
		_object.RenderingEnabled = true;
	}

	Transform Placement()
	{
		var pose = _props.Pose;
		if ( ModelRendered ) return pose;
		// A planar mesh can have a zero extent. Give only that axis one recording unit of thickness.
		var size = Vector3.Max( _props.Bounds.Size, Vector3.One * 0.0625f );
		var scale = pose.Scale * SuperuserReplayProps.Divide( size, Model.Cube.Bounds.Size );
		return new Transform( _props.Position, pose.Rotation, scale );
	}

	public void Hide()
	{
		if ( _object is not null && _object.IsValid() ) _object.RenderingEnabled = false;
	}

	public void Release()
	{
		if ( _object is not null && _object.IsValid() ) _object.Delete();
		_object = null;
		_path = null;
		ModelRendered = false;
	}
}
