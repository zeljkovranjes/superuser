/// <summary>Host-only standing hull placements, including sweeps between beam anchors. Never accept a client point.</summary>
public sealed class SBLeaseSpace
{
	public Vector3 Point;
	public Player Target;
	static BBox Hull( Player player )
	{
		var scale = player.GameObject.WorldScale;
		var r = player.Controller.BodyRadius * MathF.Max( MathF.Abs( scale.x ), MathF.Abs( scale.y ) );
		var h = player.Controller.BodyHeight * MathF.Abs( scale.z );
		return new BBox( new Vector3( -r, -r, 0f ), new Vector3( r, r, h ) );
	}

	public static bool Supported( Player player )
	{
		var scale = player.GameObject.WorldScale;
		var radius = player.Controller.BodyRadius * MathF.Max( MathF.Abs( scale.x ), MathF.Abs( scale.y ) );
		var height = player.Controller.BodyHeight * MathF.Abs( scale.z );
		return radius >= 1f && radius <= 256f && height >= 1f && height <= 1024f;
	}

	public static SBLeaseSpace Landing( Player player, Vector3 center, List<SBPlayerLease> seats )
	{
		if ( !Supported( player ) || !center.IsFinite || MathF.Abs( center.x ) > 262144f || MathF.Abs( center.y ) > 262144f || MathF.Abs( center.z ) > 262144f ) return null;
		var box = Hull( player );
		for ( var i = seats is null ? 0 : 1; i <= 24; i++ )
		{
			var point = center;
			if ( i > 0 ) point += Rotation.FromYaw( (i - 1) * 45f ).Forward * (96f * (1 + (i - 1) / 8));
			var floor = player.Scene.Trace.Box( box, point + Vector3.Up * 8f, point + Vector3.Down * 128f )
				.IgnoreGameObjectHierarchy( player.GameObject ).WithoutTags( "trigger" ).Run();
			if ( floor.StartedSolid || !floor.Hit || floor.Normal.z < 0.7f || !floor.EndPosition.IsFinite ) continue;
			if ( floor.GameObject is not null && floor.GameObject.Components.GetInAncestorsOrSelf<Player>() is not null ) continue;
			// A second /add can arrive before the first teleport has reached the physics scene.
			if ( seats is not null )
			{
				var taken = false;
				foreach ( var seat in seats )
					if ( seat.Group is not null && seat.Anchor.Distance( floor.EndPosition ) < 72f ) { taken = true; break; }
				if ( taken ) continue;
			}
			return new SBLeaseSpace { Point = floor.EndPosition + Vector3.Up };
		}
		return null;
	}

	public static SBLeaseSpace Aim( Player actor )
	{
		var eye = actor.EyeTransform;
		if ( !eye.Position.IsFinite || !eye.Rotation.IsFinite ) return null;
		var tr = actor.Scene.Trace.Ray( eye.Position, eye.Position + eye.Rotation.Forward * 4096f ).IgnoreGameObjectHierarchy( actor.GameObject ).Run();
		if ( !tr.Hit || tr.StartedSolid || tr.GameObject is null || !tr.EndPosition.IsFinite ) return null;
		var target = tr.GameObject.Components.GetInAncestorsOrSelf<Player>();
		return target is null ? null : new SBLeaseSpace { Target = target, Point = tr.EndPosition };
	}

	public static void Follow( SBPlayerLease lease, float dt )
	{
		var eye = lease.OwnerBody.EyeTransform;
		var next = eye.Position + eye.Rotation.Forward * lease.Distance + lease.Offset;
		if ( !next.IsFinite || dt <= 0f ) return;
		var start = lease.Anchor + Vector3.Up;
		var delta = next - lease.Anchor;
		var end = start + (delta.Length > 1400f * dt ? delta.Normal * (1400f * dt) : delta);
		var tr = lease.Body.Scene.Trace.Box( Hull( lease.Body ), start, end ).IgnoreGameObjectHierarchy( lease.Body.GameObject ).WithoutTags( "trigger" ).Run();
		if ( tr.StartedSolid || !tr.EndPosition.IsFinite ) { lease.Velocity = Vector3.Zero; return; }
		var point = tr.EndPosition + (tr.Hit ? tr.Normal : Vector3.Down);
		var velocity = (point - lease.Anchor) / dt;
		lease.Velocity = velocity.Length > 1000f ? velocity.Normal * 1000f : velocity;
		lease.Anchor = point;
	}
}
