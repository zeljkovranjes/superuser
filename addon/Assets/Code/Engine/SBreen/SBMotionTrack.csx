/// <summary>Fixed-size history for one spawn. Never interpolate through a missing or nonfinite angle.</summary>
public sealed class SBMotionTrack
{
	const int Capacity = 512;
	double[] _times = new double[Capacity];
	Vector3[] _feet = new Vector3[Capacity];
	float[] _pitch = new float[Capacity];
	float[] _yaw = new float[Capacity];
	bool[] _ground = new bool[Capacity];
	int _next;
	public int Count { get; private set; }
	public Guid Body { get; private set; }

	public string Key { get; private set; }
	public long Changes { get; private set; }
	public double NoclipAt { get; private set; }
	public double MovedAt { get; set; }

	public void Append( Guid body, PlayerController controller, double now, bool noclip )
	{
		if ( Body != body )
		{
			Body = body;
			Key = Guid.NewGuid().ToString( "N" );
			Changes = 0;
			NoclipAt = -1;
			MovedAt = -1;
			Count = 0;
			_next = 0;
		}
		if ( noclip ) NoclipAt = now;
		var feet = controller.WorldPosition;
		if ( !feet.IsFinite )
		{
			// An invalid position is a gap, not a zero or a line between two valid poses.
			Count = 0;
			_next = 0;
			return;
		}
		if ( Count > 0 && _feet[Index( 0 )] != feet ) Changes++;
		_times[_next] = now;
		_feet[_next] = feet;
		_pitch[_next] = controller.EyeAngles.pitch;
		_yaw[_next] = controller.EyeAngles.yaw;
		_ground[_next] = controller.IsOnGround;
		_next = (_next + 1) % Capacity;
		if ( Count < Capacity ) Count++;
	}

	int Index( int back ) => (_next + Capacity - 1 - back) % Capacity;
	public double TimeAt( long back ) => back < 0 || back >= Count ? -1 : _times[Index( (int)back )];
	bool Finite( int i ) => float.IsFinite( _pitch[i] ) && float.IsFinite( _yaw[i] );

	// VM numbers round trip as decimal strings. Treat rounding at an endpoint as the same sample.
	const double Epsilon = 0.000000001;
	int Before( double time )
	{
		var low = 0;
		var high = Count;
		while ( low < high )
		{
			var mid = (low + high) / 2;
			if ( _times[Index( mid )] > time + Epsilon ) low = mid + 1;
			else high = mid;
		}
		return low;
	}

	public SBValue Sample( string name, double time )
	{
		var back = Before( time );
		if ( back >= Count || time > TimeAt( 0 ) + Epsilon ) return SBMotion.Missing( name );
		var a = Index( back );
		if ( name == "motion.grounded" ) return SBDataValue.Bool( _ground[a] );
		var b = back == 0 || time <= _times[a] + Epsilon ? a : Index( back - 1 );
		var f = b == a ? 0.0 : (time - _times[a]) / (_times[b] - _times[a]);
		if ( name == "motion.position" ) return SBMotion.Point( _feet[a] + (_feet[b] - _feet[a]) * (float)f );
		var finite = Finite( a ) && Finite( b );
		if ( name == "motion.finite" ) return SBDataValue.Bool( finite );
		if ( !finite ) return SBDataValue.Number( 0 );
		if ( name == "motion.pitch" ) return SBDataValue.Number( _pitch[a] + ((double)_pitch[b] - _pitch[a]) * f );
		var turn = ((double)_yaw[b] - _yaw[a]) % 360.0;
		if ( turn > 180 ) turn -= 360;
		if ( turn < -180 ) turn += 360;
		return SBDataValue.Number( _yaw[a] + turn * f );
	}

	/// <summary>Everything seen after a time, oldest first. Too many poses are thinned evenly, never cut off at the end.</summary>
	public string Path( double since )
	{
		var last = Before( since ) - 1;
		if ( last < 0 ) return "";
		var step = (last + SBMotionPath.Maximum) / SBMotionPath.Maximum;
		var text = new StringBuilder( SuperuserArgumentParser.Format( since ) );
		for ( int back = last - last % step; back >= 0; back -= step )
		{
			var i = Index( back );
			if ( !Finite( i ) ) continue;
			text.Append( ";" ).Append( SBMotionPath.Pose( since, _times[i], _feet[i].x, _feet[i].y, _feet[i].z, _pitch[i], _yaw[i] ) );
		}
		return text.ToString();
	}

	public double Distance( List<SBValue> args, bool contact )
	{
		var point = SBGeometry.Single( args[1].Text );
		var from = SBMotion.Read( args[2] );
		var to = SBMotion.Read( args[3] );
		var radius = SBMotion.Read( args[4] );
		var height = SBMotion.Read( args[5] );
		if ( point is null || radius < 0 || height < 0 || from > to ) return -1;
		var p = SBMotion.Vector( point );
		var best = double.MaxValue;
		for ( int back = Before( to ); back < Count; back++ )
		{
			var i = Index( back );
			if ( _times[i] + Epsilon < from ) break;
			var v = p - _feet[i];
			var horizontal = Math.Max( 0.0, Math.Sqrt( (double)v.x * v.x + (double)v.y * v.y ) - radius );
			var vertical = Math.Max( -(double)v.z, (double)v.z - height );
			if ( horizontal == 0 && vertical <= 0 ) return contact ? _times[i] : 0;
			if ( !contact ) best = Math.Min( best, horizontal * horizontal + (vertical > 0 ? vertical * vertical : 0.0) );
		}
		return best == double.MaxValue ? -1 : Math.Sqrt( best );
	}
}
