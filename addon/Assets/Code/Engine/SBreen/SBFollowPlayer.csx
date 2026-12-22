/// <summary>One client-side sample per pawn, shared across every module and layer.</summary>
public sealed class SBFollowPlayer
{
	public Connection Player;
	public string Id;
	public GameObject Body;
	public PlayerController Controller;
	public Func<bool> Alive;
	public Vector3 Origin, Feet, Head, Left;
	float _size = 1f;
	public bool Self, First, Aimed, Changed;
	public bool Active, Connected, Hidden;
	bool _aimDue;

	public bool Current( SBFollowRoster roster )
	{
		Hidden = roster.Hidden.Contains( Id ) || roster.Host.Vanish.IsVanished( Id ) || roster.Host.Vanish.IsOnlineVanished( Player );
		if ( Hidden ) return false;
		Connected = (Player.IsActive || Player.IsHost) && Connection.Find( Player.Id ) == Player;
		return Connected && Body.IsValid() && Body.Active
			&& !Body.IsDestroyed && Body.Scene == roster.Host.Scene && Body.Network.Owner == Player && (Body.Flags & GameObjectFlags.Hidden) == (GameObjectFlags)0
			&& (Controller is null || Controller.IsValid() && Controller.Active && Controller.Network.Owner == Player) && (Alive is null || Alive());
	}

	public void Sample( SBFollowRoster roster )
	{
		var origin = Body.WorldPosition;
		Vector3 feet, head, left;
		if ( Controller is not null )
		{
			var eye = Controller.EyeTransform;
			left = eye.Rotation.Left;
			feet = origin;
			head = eye.Position;
		}
		else
		{
			left = Body.WorldRotation.Left;
			var bounds = Body.GetBounds();
			feet = bounds.Center.WithZ( bounds.Mins.z );
			head = bounds.Center.WithZ( bounds.Maxs.z );
		}
		left = left.WithZ( 0f ).Normal;
		var size = MathF.Abs( Body.WorldScale.y );
		Changed = roster.Changed || Origin != origin || Head != head || Feet != feet || Left != left || size != _size;
		if ( !Changed ) return;
		Origin = origin;
		_size = size;
		Feet = feet;
		Head = head;
		Left = left;
		First = Self && (Head - roster.From).LengthSquared < 144f;
		_aimDue = true;
	}

	public void Aim( Vector3 from, Vector3 forward )
	{
		if ( !_aimDue ) return;
		_aimDue = false;
		// Distance from the reticle ray to the body segment. Hidden staff never occlude this test.
		var axis = Head - Feet;
		var basePoint = Feet - from;
		var lateral = axis - forward * Vector3.Dot( axis, forward );
		var t = lateral.LengthSquared < 0.001f ? 0f : Math.Clamp( -Vector3.Dot( basePoint, lateral ) / lateral.LengthSquared, 0f, 1f );
		var closest = basePoint + axis * t;
		var depth = Vector3.Dot( closest, forward );
		var aimed = depth > 0f && (closest - forward * depth).LengthSquared <= 16f * 16f;
		if ( aimed != Aimed ) Changed = true;
		Aimed = aimed;
	}

	public Vector3 Point( SBFollowOptions options )
	{
		var point = Head;
		if ( options.Point == "origin" ) point = Origin;
		else if ( options.Point == "feet" ) point = Feet;
		else if ( options.Point != "head" ) point = Feet + (Head - Feet) * 0.72f;
		if ( options.X == 0f && options.Y == 0f && options.Point != "left" && options.Point != "right" )
			return options.Z == 0f ? point : point + Vector3.Up * options.Z;
		options.Offset( Left.x, Left.y, _size, out var x, out var y );
		return point + new Vector3( x, y, options.Z );
	}
}
