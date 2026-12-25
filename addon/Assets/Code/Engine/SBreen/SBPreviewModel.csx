/// <summary>A renderer only. No GameObject, animation event listeners, sounds, colliders or network identity.</summary>
public sealed class SBPreviewModel
{
	const float Settle = 0.1f;
	const int SettleSteps = 8;
	public Model Mesh;
	public SceneObject Object;
	public SceneModel Rig;
	public string Outfit;
	public string Graph;
	public List<SceneModel> Layers = new List<SceneModel>();
	bool _settle = true;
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

	/// <summary>A jump in time has no movement to animate through. Run the graph briefly in place instead of showing its first frame.</summary>
	public void Jump() => _settle = true;

	public void Animate( Sandbox.Animation.Graph graph, string path )
	{
		if ( Graph == path ) return;
		Graph = path;
		if ( graph is null ) return;
		Rig.Animation.Graph = graph;
		_settle = true;
	}

	bool Modern => Rig.Animation.Graph is not null;

	/// <summary>Every value of the recorded state, and zero for the ones it leaves out.</summary>
	public void Apply( SBPoseState from, SBPoseState to, double mix )
	{
		if ( !Modern ) return;
		var values = Rig.Animation.Parameters;
		foreach ( var item in Rig.Animation.Graph.Parameters )
		{
			var name = item.Name;
			if ( SBPoseState.IsPulse( name ) ) continue;
			if ( item.Options.Any() )
			{
				var words = mix < 0.5 ? from.Words : to.Words;
				if ( words.ContainsKey( name ) ) values.TrySet( name, words[name] );
				continue;
			}
			if ( name.StartsWith( "b_" ) ) values.TrySet( name, from.Blend( to, name, mix ) != 0 );
			else values.TrySet( name, (float)from.Blend( to, name, mix ) );
		}
	}

	public void Parameter( SBPreviewDraw draw )
	{
		var name = draw.Text( 1 );
		if ( draw.Name == "preview.pose" )
		{
			var point = draw.Point( 2 );
			if ( point is not null ) Look( name, SBMotion.Vector( point ) );
			else if ( SuperuserKey.IsValid( draw.Text( 2 ) ) )
			{
				if ( Modern ) Rig.Animation.Parameters.TrySet( name, draw.Text( 2 ) );
				else Rig.SetAnimParameter( name, draw.Text( 2 ) );
			}
			return;
		}
		var value = Math.Clamp( draw.Float( 2 ), -100000f, 100000f );
		var flag = name.StartsWith( "b_" ) || name == "hit";
		if ( Modern )
		{
			if ( name == "b_climbing" ) name = "b_climb";
			if ( flag ) Rig.Animation.Parameters.TrySet( name, value != 0f );
			else Rig.Animation.Parameters.TrySet( name, value );
			return;
		}
		if ( flag ) Rig.SetAnimParameter( name, value != 0f );
		else if ( name == "holdtype_handedness" ) Rig.SetAnimParameter( name, (int)value );
		else Rig.SetAnimParameter( name, value );
	}

	// A script gives directions in the world; a graph wants them relative to the body.
	void Look( string name, Vector3 value )
	{
		if ( name != "aim_head" && name != "aim_body" && name != "aim_eyes" )
		{
			if ( Modern ) Rig.Animation.Parameters.TrySet( name, value );
			else Rig.SetAnimParameter( name, value );
			return;
		}
		if ( value.Length < 0.001f ) return;
		var local = Rig.Transform.Rotation.Inverse * Rotation.LookAt( value );
		if ( !Modern ) { Rig.SetAnimParameter( name, local.Forward ); return; }
		var angles = local.Angles();
		var values = Rig.Animation.Parameters;
		values.TrySet( name, local.Forward );
		values.TrySet( name + "_pitch", angles.pitch );
		values.TrySet( name + "_yaw", angles.yaw );
		values.TrySet( name + "_weight", 1f );
	}

	public void Update()
	{
		if ( _settle )
		{
			_settle = false;
			for ( int i = 0; i < SettleSteps; i++ ) Rig.Update( Settle );
		}
		Rig.Update( Step );
		foreach ( var layer in Layers )
		{
			layer.Transform = Rig.Transform;
			layer.MergeBones( Rig );
		}
	}

	public static void Paint( SceneModel model, SBOutfitPart part )
	{
		if ( part.Groups != "" && ulong.TryParse( part.Groups, out var groups ) ) model.MeshGroupMask = groups;
		if ( part.Skin != "" ) model.SetMaterialGroup( part.Skin );
		if ( part.Tint != "" ) model.ColorTint = Color.Parse( part.Tint ) ?? Color.White;
	}

	public void Tint( string color, string skin )
	{
		if ( Rig is not null || color + "|" + skin == Outfit ) return;
		Outfit = color + "|" + skin;
		Object.ColorTint = SuperuserPrefixColor.ParseHex( color ) >= 0 ? Color.Parse( color ) ?? Color.White : Color.White;
		if ( SBPoseState.IsName( skin ) ) Object.SetMaterialGroup( skin );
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
