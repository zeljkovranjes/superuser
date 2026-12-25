/// <summary>Pitch, yaw and roll through quaternions, so a tumbling body turns the short way instead of wobbling. Yaw turns around Z, pitch around Y, roll around X.</summary>
public static class SBTurn
{
	static double[] Quaternion( SBGeometry angles )
	{
		var half = Math.PI / 360;
		var sp = Math.Sin( angles.X( 0 ) * half );
		var cp = Math.Cos( angles.X( 0 ) * half );
		var sy = Math.Sin( angles.Y( 0 ) * half );
		var cy = Math.Cos( angles.Y( 0 ) * half );
		var sr = Math.Sin( angles.Z( 0 ) * half );
		var cr = Math.Cos( angles.Z( 0 ) * half );
		return new double[] { cy * cp * sr - sy * sp * cr, cy * sp * cr + sy * cp * sr, sy * cp * cr - cy * sp * sr, cy * cp * cr + sy * sp * sr };
	}

	public static string Mix( SBGeometry from, SBGeometry to, double mix )
	{
		if ( from is null || to is null ) return "";
		var a = Quaternion( from );
		var b = Quaternion( to );
		var dot = a[0] * b[0] + a[1] * b[1] + a[2] * b[2] + a[3] * b[3];
		var sign = dot < 0 ? -1.0 : 1.0;
		dot = Math.Min( 1, Math.Abs( dot ) );
		mix = Math.Clamp( mix, 0, 1 );
		var angle = Math.Acos( dot );
		var sine = Math.Sin( angle );
		var u = sine < 0.0001 ? 1 - mix : Math.Sin( (1 - mix) * angle ) / sine;
		var v = (sine < 0.0001 ? mix : Math.Sin( mix * angle ) / sine) * sign;
		var x = a[0] * u + b[0] * v;
		var y = a[1] * u + b[1] * v;
		var z = a[2] * u + b[2] * v;
		var w = a[3] * u + b[3] * v;
		var degrees = 180 / Math.PI;
		var up = Math.Clamp( 2 * (w * y - z * x), -1, 1 );
		// Straight up or down, yaw and roll turn around the same axis. Give all of it to yaw.
		if ( Math.Abs( up ) > 0.99999 ) return Point( up * 90, -2 * Math.Sign( up ) * Math.Atan2( x, w ) * degrees, 0 );
		return Point( Math.Asin( up ) * degrees, Math.Atan2( 2 * (w * z + x * y), 1 - 2 * (y * y + z * z) ) * degrees, Math.Atan2( 2 * (w * x + y * z), 1 - 2 * (x * x + y * y) ) * degrees );
	}

	static string Point( double pitch, double yaw, double roll ) => SBGeometry.Point( Math.Round( pitch, 3 ), Math.Round( Math.IEEERemainder( yaw, 360 ), 3 ), Math.Round( roll, 3 ) );
}
