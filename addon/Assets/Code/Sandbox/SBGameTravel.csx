/// <summary>Resolve a destination on the host. Never move a seat, teleport into a solid, or use empty sky as a floor.</summary>
public static class SBGameTravel
{
	public static SuperuserCommandResult Move( SuperuserSandboxAdapter adapter, Connection owner, Player body, Player near, string verb, string value, SBGameHold previous, string module )
	{
		var scale = body.GameObject.WorldScale;
		var radius = body.Controller.BodyRadius * MathF.Max( MathF.Abs( scale.x ), MathF.Abs( scale.y ) );
		var height = body.Controller.BodyHeight * MathF.Abs( scale.z );
		if ( !(radius >= 1f && radius <= 256f && height >= 1f && height <= 1024f) )
			return SuperuserCommandResult.Refused( "invalid", "The player has an unsupported body size." );
		var hull = new BBox( new Vector3( -radius, -radius, 0f ), new Vector3( radius, radius, height ) );
		var centre = body.WorldPosition;
		var yaw = 0f;
		var first = 0;
		var last = 0;
		string overlap = null;
		if ( near is not null )
		{
			centre = near.WorldPosition;
			yaw = near.Controller.EyeAngles.yaw;
			first = 1;
			last = 8;
		}
		else if ( verb == "return" ) centre = previous.Anchor;
		else if ( verb == "teleport" || verb == "contact" )
		{
			var xyz = value.Split( ',' );
			if ( verb == "teleport" && xyz.Length == 4 ) overlap = xyz[3];
			if ( (xyz.Length != 3 && overlap is null) || !SuperuserArgumentParser.IsNumber( xyz[0] ) || !SuperuserArgumentParser.IsNumber( xyz[1] ) || !SuperuserArgumentParser.IsNumber( xyz[2] ) )
				return SuperuserCommandResult.Refused( "invalid", "Expected three coordinates." );
			centre = new Vector3( (float)SuperuserArgumentParser.ReadNumber( xyz[0] ), (float)SuperuserArgumentParser.ReadNumber( xyz[1] ), (float)SuperuserArgumentParser.ReadNumber( xyz[2] ) );
		}
		else if ( verb == "unstuck" )
		{
			var test = adapter.Scene.Trace.Box( hull, centre + Vector3.Up, centre + Vector3.Up * 2f )
				.IgnoreGameObjectHierarchy( body.GameObject ).WithoutTags( "trigger" ).Run();
			if ( !test.StartedSolid && !test.Hit ) return SuperuserCommandResult.Refused( "nochange", "That player is not stuck." );
			last = 16;
		}
		else return SuperuserCommandResult.Refused( "unsupported", "Unknown motion." );

		if ( !centre.IsFinite || MathF.Abs( centre.x ) > 262144f || MathF.Abs( centre.y ) > 262144f || MathF.Abs( centre.z ) > 262144f )
			return SuperuserCommandResult.Refused( "invalid", "Destination outside the supported world." );
		for ( int i = first; i <= last; i++ )
		{
			var point = centre;
			if ( i > 0 ) point += Rotation.FromYaw( yaw + (i - 1) * 45f ).Forward * (i <= 8 ? 64f : 128f);
			if ( !point.IsFinite ) break;
			var drop = verb == "contact" ? 1024f : 64f;
			var trace = adapter.Scene.Trace.Box( hull, point + Vector3.Up * 8f, point + Vector3.Down * drop )
				.IgnoreGameObjectHierarchy( body.GameObject ).WithoutTags( "trigger" );
			if ( overlap is not null ) trace = trace.WithoutTags( "player", "playercontroller" );
			var floor = trace.Run();
			if ( floor.StartedSolid || !floor.Hit || floor.Normal.z < 0.7f || !floor.EndPosition.IsFinite ) continue;
			if ( floor.GameObject is not null && floor.GameObject.Components.GetInAncestorsOrSelf<Player>() is not null ) continue;
			var spot = floor.EndPosition + Vector3.Up;
			if ( overlap is not null )
			{
				// Install pairs at the destination before the owning client receives the move.
				var result = adapter.ScriptCollision( module, body.GameObject, overlap, spot );
				if ( result.Outcome != "success" ) return result;
			}
			if ( verb == "contact" )
			{
				body.WorldPosition = spot;
				body.Transform.ClearInterpolation();
			}
			adapter.SendMotion( owner, body.GameObject.Id, "move", spot, 0f );
			Superuser.Moved( owner );
			return SuperuserCommandResult.Success( $"Moved {owner.DisplayName}." );
		}
		return SuperuserCommandResult.Refused( "conflict", "No clear landing spot." );
	}
}
