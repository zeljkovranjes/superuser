/// <summary>
/// A private orthographic camera. Screen coordinates are local UI units throughout, including pointer input.
/// Right and Up span the image; Towards points back at the eye. Plan is +X right, +Y up.
/// </summary>
public sealed class SBShapeView
{
	public Vector2 Size { get; set; }
	public Vector3 Centre { get; set; }
	public Vector3 Right { get; private set; } = new Vector3( 1f, 0f, 0f );
	public Vector3 Up { get; private set; } = new Vector3( 0f, 1f, 0f );
	public Vector3 Towards { get; private set; } = Vector3.Up;
	public float Units { get; private set; } = 1f;
	public bool Orbiting { get; private set; }
	public BBox Bounds { get; private set; }
	public SceneTrace StaticTrace { get; private set; }
	public bool Ready { get; private set; }
	float _yaw = 0.64f;
	float _pitch = 0.72f;
	float _reach;

	// Hammer worlds have MapInstance.Bounds. Scene maps can instead consist entirely of terrain and colliders.
	public void Load( Scene scene )
	{
		StaticTrace = scene.Trace.IgnoreDynamic().IgnoreKeyframed().WithoutTags( "player", "playercontroller", "playerclip", "trigger", "ragdoll", "noclip", "camera_entity", "skybox", "sky", "npc", "weapon" );
		Ready = false;
		foreach ( var map in scene.GetAllComponents<MapInstance>() ) Grow( map.Bounds );
		foreach ( var terrain in scene.GetAllComponents<Terrain>() )
		{
			var side = terrain.TerrainSize;
			var tile = new BBox( Vector3.Zero, new Vector3( side, side, terrain.TerrainHeight ) );
			Grow( tile.Transform( terrain.WorldTransform ) );
		}
		foreach ( var collider in scene.GetAllComponents<Collider>() )
		{
			if ( !collider.Static || collider.IsTrigger ) continue;
			var go = collider.GameObject;
			if ( go.Tags.Has( "player" ) || go.Root.Tags.Has( "player" ) || go.Tags.Has( "skybox" ) || go.Tags.Has( "playerclip" ) ) continue;
			if ( go.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors ) is not null ) continue;
			Grow( collider.GetWorldBounds() );
		}
		if ( !Ready ) return;
		_reach = Bounds.Size.Length + 128f;
	}

	void Grow( BBox box )
	{
		var length = box.Size.Length;
		if ( !float.IsFinite( length ) || length <= 1f ) return;
		Bounds = Ready ? new BBox( Vector3.Min( Bounds.Mins, box.Mins ), Vector3.Max( Bounds.Maxs, box.Maxs ) ) : box;
		Ready = true;
	}

	public void Orient( bool orbit, Vector2 turn )
	{
		Orbiting = orbit;
		_yaw -= turn.x * 0.009f;
		_pitch = Math.Clamp( _pitch + turn.y * 0.007f, 0.22f, 1.4f );
		var x = orbit ? MathF.Cos( _yaw ) : 1f;
		var y = orbit ? MathF.Sin( _yaw ) : 0f;
		var rise = orbit ? MathF.Sin( _pitch ) : 1f;
		var run = orbit ? MathF.Cos( _pitch ) : 0f;
		Right = new Vector3( x, y, 0f );
		Up = new Vector3( -y * rise, x * rise, run );
		Towards = new Vector3( y * run, -x * run, rise );
	}

	public Vector2 Span( Vector3 extent )
	{
		return new Vector2( MathF.Abs( Right.x ) * extent.x + MathF.Abs( Right.y ) * extent.y,
			MathF.Abs( Up.x ) * extent.x + MathF.Abs( Up.y ) * extent.y + Up.z * extent.z );
	}

	float FitUnits( Vector3 extent, float inset )
	{
		var span = Span( extent );
		return MathF.Max( 0.125f, MathF.Max( span.x / MathF.Max( 32f, Size.x - inset * 2f ), span.y / MathF.Max( 32f, Size.y - inset * 2f ) ) );
	}

	public void Frame( SBShapeDraft draft )
	{
		if ( draft is null || draft.Count == 0 )
		{
			Centre = Bounds.Center;
			Units = FitUnits( Bounds.Size, 20f );
			return;
		}
		var low = draft.Low;
		var high = draft.High;
		Centre = (low + high) * 0.5f;
		// Leave room for the floating controls and the vertex hit targets on both views.
		var inset = MathF.Min( 132f, MathF.Min( Size.x, Size.y ) * 0.25f );
		Units = FitUnits( Vector3.Max( high - low, new Vector3( 96f, 96f, 0f ) ), inset );
	}

	// Keep the target on the same horizontal plane as we navigate, so changing view retains the focus.
	Vector3 Offset( Vector2 pixels )
	{
		var offset = Right * pixels.x - Up * pixels.y;
		return offset - Towards * (offset.z / Towards.z);
	}

	public void Pan( Vector2 delta )
	{
		Centre = Centre - Offset( delta ) * Units;
	}

	public void Zoom( Vector2 cursor, float amount )
	{
		var previous = Units;
		var limit = MathF.Max( previous, FitUnits( Bounds.Size, 20f ) * 4f );
		Units = Math.Clamp( previous * MathF.Pow( 0.8f, Math.Clamp( amount, -4f, 4f ) ), 0.125f, limit );
		Centre = Centre + Offset( cursor - Size * 0.5f ) * (previous - Units);
	}

	public Vector2 Project( Vector3 world )
	{
		var delta = world - Centre;
		return Size * 0.5f + new Vector2( Vector3.Dot( delta, Right ), -Vector3.Dot( delta, Up ) ) / Units;
	}

	public Vector3 Origin( Vector2 point )
	{
		var delta = (point - Size * 0.5f) * Units;
		return Centre + Right * delta.x - Up * delta.y + Towards * (Vector3.Dot( Bounds.Center - Centre, Towards ) + _reach);
	}

	public Vector3 RaySpan => Towards * (-2f * _reach);

	public SceneTraceResult Pick( Vector2 point )
	{
		var from = Origin( point );
		return StaticTrace.Ray( from, from + RaySpan ).Run();
	}
}
