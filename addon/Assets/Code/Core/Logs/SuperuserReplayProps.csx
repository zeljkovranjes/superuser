/// <summary>One physgun target at a time, including its flight after release. Object numbers are local to the clip.</summary>
public sealed class SuperuserReplayProps
{
	public const int Released = 0;
	public const int Beam = 1;
	public const int Gravity = 2;
	public const int Fixed = 3;
	public const int Removed = 4;
	public const int Capacity = 128;
	public const int MaxPath = 256;
	public const int MaxSource = 128;

	public float[] Times { get; private set; }
	public int[] Objects { get; private set; }
	public int[] States { get; private set; }
	Transform[] _poses;
	Vector3[] _points;
	BBox[] _bounds;
	string[] _paths;
	string[] _sources;

	public bool Visible { get; private set; }
	public bool Holding { get; private set; }
	public bool Frozen { get; private set; }
	public Vector3 Position { get; private set; }
	public Vector3 Point { get; private set; }
	public Transform Pose { get; private set; }
	public BBox Bounds { get; private set; }
	public string ModelPath { get; private set; } = "";
	public string Source { get; private set; } = "";

	SuperuserReplayProps( int count )
	{
		Times = new float[count];
		Objects = new int[count];
		States = new int[count];
		_poses = new Transform[count];
		_points = new Vector3[count];
		_bounds = new BBox[count];
		_paths = new string[count];
		_sources = new string[count];
	}

	public static SuperuserReplayProps Read( JsonObject clip )
	{
		if ( clip is null ) return null;
		if ( !clip.ContainsKey( "props" ) ) return new SuperuserReplayProps( 0 );
		if ( clip["props"] is not JsonArray rows || rows.Count > Capacity ) return null;
		var result = new SuperuserReplayProps( rows.Count );
		try
		{
			for ( int i = 0; i < rows.Count; i++ )
				if ( !result.ReadRow( rows[i] as JsonArray, i ) ) return null;
		}
		catch ( Exception )
		{
			// JsonValue.GetValue rejects null, non-integer and out-of-range fields.
			return null;
		}
		result.Seek( 0f );
		return result;
	}

	// Milliseconds, clip object, state; then world origin, quaternion, scale and local contact.
	// The first sample of each object also carries its local bounds and resource identifiers.
	bool ReadRow( JsonArray row, int i )
	{
		if ( row is null || row.Count < 3 ) return false;
		var time = row[0].GetValue<int>() / 1000f;
		var id = row[1].GetValue<int>();
		var state = row[2].GetValue<int>();
		if ( time < 0f || time > 10f || (i > 0 && time <= Times[i - 1]) ) return false;
		if ( id < 1 || id > Capacity || state < Released || state > Removed ) return false;
		Times[i] = time;
		Objects[i] = id;
		States[i] = state;
		var previous = i == 0 ? 0 : Objects[i - 1];
		if ( state == Removed ) return row.Count == 3 && id == previous && States[i - 1] != Removed;
		if ( id == previous + 1 )
		{
			if ( row.Count != 24 ) return false;
			_bounds[i] = new BBox( Vector( row, 16, 16f ), Vector( row, 19, 16f ) );
			_paths[i] = row[22].GetValue<string>();
			_sources[i] = row[23].GetValue<string>();
			if ( !Label( _paths[i], MaxPath ) || !Label( _sources[i], MaxSource ) ) return false;
		}
		else
		{
			if ( row.Count != 16 || id != previous || States[i - 1] == Removed ) return false;
			_bounds[i] = _bounds[i - 1];
			_paths[i] = _paths[i - 1];
			_sources[i] = _sources[i - 1];
		}
		var rotation = new Rotation( row[6].GetValue<int>() / 32767f, row[7].GetValue<int>() / 32767f,
			row[8].GetValue<int>() / 32767f, row[9].GetValue<int>() / 32767f );
		var pose = new Transform( Vector( row, 3, 16f ), rotation, Vector( row, 10, 1024f ) );
		_points[i] = Vector( row, 13, 16f );
		if ( !Valid( pose.Position, rotation, pose.Scale, _bounds[i], _points[i] ) ) return false;
		_poses[i] = new Transform( pose.Position, rotation.Normal, pose.Scale );
		return true;
	}

	static Vector3 Vector( JsonArray row, int i, float units ) => new Vector3( row[i].GetValue<int>() / units,
		row[i + 1].GetValue<int>() / units, row[i + 2].GetValue<int>() / units );

	public static bool Label( string value, int limit )
	{
		if ( value is null || value.Length > limit ) return false;
		for ( int i = 0; i < value.Length; i++ )
			if ( value[i] < ' ' || value[i] == '<' || value[i] == '>' ) return false;
		return true;
	}

	static bool Within( Vector3 v, float limit ) => MathF.Abs( v.x ) <= limit && MathF.Abs( v.y ) <= limit && MathF.Abs( v.z ) <= limit;

	public static bool Valid( Vector3 position, Rotation r, Vector3 scale, BBox bounds, Vector3 point )
	{
		var norm = r.x * r.x + r.y * r.y + r.z * r.z + r.w * r.w;
		var size = bounds.Size;
		return norm >= 0.999f && norm <= 1.001f && Within( position, 100000000f ) && Within( scale, 256f )
			&& MathF.Abs( scale.x ) >= 0.0009765625f && MathF.Abs( scale.y ) >= 0.0009765625f && MathF.Abs( scale.z ) >= 0.0009765625f
			&& Within( point, 65536f ) && Within( bounds.Mins, 65536f ) && Within( bounds.Maxs, 65536f )
			&& size.x >= 0f && size.y >= 0f && size.z >= 0f && size != Vector3.Zero;
	}

	public void Seek( float time )
	{
		var low = 0;
		var high = Times.Length;
		while ( low < high )
		{
			var mid = (low + high) / 2;
			if ( Times[mid] <= time ) low = mid + 1;
			else high = mid;
		}
		var i = low - 1;
		Visible = i >= 0 && States[i] != Removed;
		Holding = Visible && States[i] == Beam;
		Frozen = Visible && States[i] == Fixed;
		if ( !Visible )
		{
			Position = Vector3.Zero;
			Point = Vector3.Zero;
			ModelPath = "";
			Source = "";
			return;
		}
		Pose = _poses[i];
		// State and contact are discrete. Never morph into another object, interpolate a deletion or drift out of a freeze.
		if ( !Frozen && low < Times.Length && Objects[i] == Objects[low] && States[low] != Removed && time > Times[i] )
		{
			var t = (time - Times[i]) / (Times[low] - Times[i]);
			// Breen can't call the engine's in-parameter Transform.Lerp overload.
			var next = _poses[low];
			Pose = new Transform( Pose.Position + (next.Position - Pose.Position) * t,
				Rotation.Slerp( Pose.Rotation, next.Rotation, t, true ), Pose.Scale + (next.Scale - Pose.Scale) * t );
		}
		Bounds = _bounds[i];
		Position = WorldPoint( Pose, Bounds.Center );
		Point = WorldPoint( Pose, _points[i] );
		ModelPath = _paths[i];
		Source = _sources[i] == "" ? ModelPath : _sources[i];
	}

	// Transform's conversion methods take by-reference arguments, unavailable to Breen.
	public static Vector3 WorldPoint( Transform basis, Vector3 point )
		=> basis.Position + (basis.Scale * point) * basis.Rotation;

	public static Vector3 LocalPoint( Transform basis, Vector3 point )
		=> Divide( (point - basis.Position) * basis.Rotation.Inverse, basis.Scale );

	public static Vector3 Divide( Vector3 a, Vector3 b ) => new Vector3( a.x / b.x, a.y / b.y, a.z / b.z );
}
