/// <summary>Right-handed frame: +X forward, +Y left, +Z up. Apply roll about X, pitch about Y, then yaw about Z.</summary>
public sealed class SBSpatialFrame
{
	readonly SBSpatialVector _forward;
	readonly SBSpatialVector _left;
	readonly SBSpatialVector _up;

	SBSpatialFrame( SBSpatialVector angles )
	{
		var pitch = SBSpatialKit.Radians( angles.X );
		var yaw = SBSpatialKit.Radians( angles.Y );
		var roll = SBSpatialKit.Radians( angles.Z );
		var cp = Math.Cos( pitch );
		var sp = Math.Sin( pitch );
		var cy = Math.Cos( yaw );
		var sy = Math.Sin( yaw );
		var cr = Math.Cos( roll );
		var sr = Math.Sin( roll );
		_forward = new SBSpatialVector( cp * cy, cp * sy, -sp );
		_left = new SBSpatialVector( sr * sp * cy - cr * sy, sr * sp * sy + cr * cy, sr * cp );
		_up = new SBSpatialVector( cr * sp * cy + sr * sy, cr * sp * sy - sr * cy, cr * cp );
	}

	SBSpatialVector Rotate( SBSpatialVector v ) => _forward.Scale( v.X ).Along( _left, v.Y ).Along( _up, v.Z );
	SBSpatialVector Unrotate( SBSpatialVector v ) => new SBSpatialVector( v.Dot( _forward ), v.Dot( _left ), v.Dot( _up ) );

	static double Wrap( double degrees )
	{
		var n = degrees % 360.0;
		return n >= 180 ? n - 360 : n < -180 ? n + 360 : n;
	}

	static SBValue Orientation( SBSpatialVector forward, SBSpatialVector left, SBSpatialVector up )
	{
		var horizontal = forward.Horizontal;
		var pitch = SBSpatialKit.Degrees( Math.Atan2( -forward.Z, horizontal ) );
		// At a vertical pole yaw and roll are not individually determined. Preserve the left axis and set roll to zero.
		var yaw = horizontal < 1e-12 ? Math.Atan2( -left.X, left.Y ) : Math.Atan2( forward.Y, forward.X );
		var roll = horizontal < 1e-12 ? 0.0 : Math.Atan2( left.Z, up.Z );
		return SBDataValue.Text( SBGeometry.Point( pitch, SBSpatialKit.Degrees( yaw ), SBSpatialKit.Degrees( roll ) ) );
	}

	public static SBValue Call( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "angles.wrap": return SBSpatialKit.Number( Wrap( SBSpatialKit.Read( args[0] ) ) );
			case "angles.delta":
			case "angles.lerp":
			case "angles.approach":
				var from = Wrap( SBSpatialKit.Read( args[0] ) );
				var delta = Wrap( Wrap( SBSpatialKit.Read( args[1] ) ) - from );
				if ( name == "angles.delta" ) return SBSpatialKit.Number( delta );
				if ( name == "angles.lerp" ) return SBSpatialKit.Number( Wrap( from + delta * Math.Clamp( SBSpatialKit.Read( args[2] ), 0.0, 1.0 ) ) );
				var step = SBSpatialKit.Nonnegative( args[2] );
				return SBSpatialKit.Number( Wrap( from + Math.Clamp( delta, -step, step ) ) );
			case "angles.look_at":
				var direction = SBSpatialVector.Read( args[1] ).Sub( SBSpatialVector.Read( args[0] ) );
				if ( direction.Squared == 0 ) return SBDataValue.Text( "" );
				var pitch = SBSpatialKit.Degrees( Math.Atan2( -direction.Z, direction.Horizontal ) );
				var yaw = direction.Horizontal == 0 ? 0.0 : SBSpatialKit.Degrees( Math.Atan2( direction.Y, direction.X ) );
				return SBDataValue.Text( SBGeometry.Point( pitch, yaw, 0 ) );
		}

		var frame = new SBSpatialFrame( SBSpatialVector.Read( args[0] ) );
		switch ( name )
		{
			case "angles.forward": return frame._forward.Value();
			case "angles.left": return frame._left.Value();
			case "angles.up": return frame._up.Value();
			case "angles.in_cone":
				var offset = SBSpatialVector.Read( args[2] ).Sub( SBSpatialVector.Read( args[1] ) );
				var half = SBSpatialKit.Nonnegative( args[3] );
				if ( half > 180 ) throw new Exception( "Cone half-angle cannot exceed 180 degrees." );
				var angle = SBSpatialKit.Degrees( Math.Atan2( frame._forward.Cross( offset ).Length, frame._forward.Dot( offset ) ) );
				return SBDataValue.Bool( offset.Squared > 0 && angle <= half + 1e-12 );
			case "angles.compose":
			case "angles.relative":
				var other = new SBSpatialFrame( SBSpatialVector.Read( args[1] ) );
				if ( name == "angles.compose" ) return Orientation( frame.Rotate( other._forward ), frame.Rotate( other._left ), frame.Rotate( other._up ) );
				return Orientation( frame.Unrotate( other._forward ), frame.Unrotate( other._left ), frame.Unrotate( other._up ) );
			case "transform.rotate": return frame.Rotate( SBSpatialVector.Read( args[1] ) ).Value();
			case "transform.unrotate": return frame.Unrotate( SBSpatialVector.Read( args[1] ) ).Value();
			case "transform.to_world": return frame.Rotate( SBSpatialVector.Read( args[2] ) ).Add( SBSpatialVector.Read( args[1] ) ).Value();
			case "transform.to_local": return frame.Unrotate( SBSpatialVector.Read( args[2] ).Sub( SBSpatialVector.Read( args[1] ) ) ).Value();
		}
		throw new Exception( "Unknown spatial frame operation." );
	}
}
