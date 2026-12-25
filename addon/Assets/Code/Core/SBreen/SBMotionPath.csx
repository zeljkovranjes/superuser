/// <summary>Poses between two periodic samples: "start;ms,x,y,z,pitch,yaw;…". Decoded once per row and read many times during playback.</summary>
public sealed class SBMotionPath
{
	public const int Maximum = 16;
	/// <summary>Longer than this between two poses is missing data, not movement.</summary>
	public const double Gap = 0.5;
	public List<double> Times = new List<double>();
	public List<double[]> Poses = new List<double[]>();

	public static string Pose( double since, double time, double x, double y, double z, double pitch, double yaw )
	{
		return SuperuserArgumentParser.Whole( (long)Math.Round( (time - since) * 1000 ) ) + "," + Short( x ) + "," + Short( y ) + "," + Short( z ) + "," + Short( pitch ) + "," + Short( Math.IEEERemainder( yaw, 360 ) );
	}
	static string Short( double value ) => SuperuserArgumentParser.Format( Math.Round( value, 2 ) );

	public static SBMotionPath Read( string text )
	{
		var path = new SBMotionPath();
		if ( string.IsNullOrEmpty( text ) ) return path;
		var rows = text.Split( ';' );
		if ( rows.Length < 2 || rows.Length > Maximum + 1 || !SuperuserArgumentParser.IsNumber( rows[0] ) ) return path;
		var start = SuperuserArgumentParser.ReadNumber( rows[0] );
		for ( int i = 1; i < rows.Length; i++ )
		{
			var parts = rows[i].Split( ',' );
			if ( parts.Length != 6 ) continue;
			var pose = new double[5];
			var valid = SuperuserArgumentParser.IsNumber( parts[0] );
			for ( int j = 0; valid && j < 5; j++ )
			{
				valid = SuperuserArgumentParser.IsNumber( parts[j + 1] );
				if ( valid ) pose[j] = SuperuserArgumentParser.ReadNumber( parts[j + 1] );
			}
			var time = valid ? start + SuperuserArgumentParser.ReadNumber( parts[0] ) / 1000 : 0;
			if ( !valid || path.Times.Count > 0 && time <= path.Times[path.Times.Count - 1] ) continue;
			path.Times.Add( time );
			path.Poses.Add( pose );
		}
		return path;
	}

	/// <summary>The pose at a time from two neighbouring rows, or null outside them and across a gap.</summary>
	public static double[] At( SBMotionPath first, SBMotionPath second, double time )
	{
		double[] before = null, after = null;
		double from = 0, to = 0;
		for ( int n = 0; n < 2; n++ )
		{
			var path = n == 0 ? first : second;
			if ( path is null ) continue;
			for ( int i = 0; i < path.Times.Count; i++ )
			{
				if ( path.Times[i] <= time ) { before = path.Poses[i]; from = path.Times[i]; }
				else if ( after is null ) { after = path.Poses[i]; to = path.Times[i]; break; }
			}
			if ( after is not null ) break;
		}
		if ( before is null || after is null ) return before is not null && time - from <= Gap ? before : null;
		if ( to - from > Gap ) return null;
		var mix = (time - from) / (to - from);
		var pose = new double[5];
		for ( int i = 0; i < 3; i++ ) pose[i] = before[i] + (after[i] - before[i]) * mix;
		pose[3] = before[3] + (after[3] - before[3]) * mix;
		pose[4] = before[4] + Math.IEEERemainder( after[4] - before[4], 360 ) * mix;
		return pose;
	}
}
