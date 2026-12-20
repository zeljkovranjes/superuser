/// <summary>A renderer only. No GameObject, animation event listeners, sounds, colliders or network identity.</summary>
public sealed class SBPreviewModel
{
	public Model Mesh;
	public SceneObject Object;
	public SceneModel Rig;
	public string Outfit;
	public List<SceneModel> Layers = new List<SceneModel>();
	public bool Used;
	public float Step;

	public SBPreviewModel( Scene scene, Model mesh, Transform pose, bool avatar )
	{
		Mesh = mesh;
		if ( mesh.BoneCount > 0 )
		{
			var skinned = new SceneModel( scene.SceneWorld, mesh, pose );
			Object = skinned;
			skinned.UseAnimGraph = avatar;
			if ( avatar ) Rig = skinned;
			else skinned.UpdateToBindPose();
		}
		else Object = new SceneObject( scene.SceneWorld, mesh, pose );
	}

	public void Parameter( SBPreviewDraw draw )
	{
		var name = draw.Text( 1 );
		if ( draw.Name == "preview.pose" )
		{
			var point = draw.Point( 2 );
			if ( point is not null ) Rig.SetAnimParameter( name, SBMotion.Vector( point ) );
			else if ( SuperuserKey.IsValid( draw.Text( 2 ) ) ) Rig.SetAnimParameter( name, draw.Text( 2 ) );
			return;
		}
		var value = Math.Clamp( draw.Float( 2 ), -100000f, 100000f );
		if ( name.StartsWith( "b_" ) || name == "hit" ) Rig.SetAnimParameter( name, value != 0f );
		else if ( name == "holdtype_handedness" ) Rig.SetAnimParameter( name, (int)value );
		else Rig.SetAnimParameter( name, value );
	}

	public void Update()
	{
		Rig.Update( Step );
		foreach ( var layer in Layers )
		{
			layer.Transform = Rig.Transform;
			layer.MergeBones( Rig );
		}
	}

	public void Undress()
	{
		foreach ( var layer in Layers ) if ( layer.IsValid() ) layer.Delete();
		Layers.Clear();
	}

	public void Release()
	{
		Undress();
		if ( Object.IsValid() ) Object.Delete();
	}
}
