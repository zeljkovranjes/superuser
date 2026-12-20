/// <summary>Host samples on the player's frame clock. Keep complete values in every slot so wrapping never loses an object's geometry.</summary>
public sealed class CAnticheatPropBuffer
{
	const int Capacity = SuperuserReplayProps.Capacity;
	const int ByteLimit = 25600;
	double[] _times = new double[Capacity];
	int[] _ids = new int[Capacity];
	int[] _states = new int[Capacity];
	// Passing Transform through Breen boxes 64 bytes each time. Keep its intrinsic parts instead.
	Vector3[] _positions = new Vector3[Capacity];
	Rotation[] _rotations = new Rotation[Capacity];
	Vector3[] _scales = new Vector3[Capacity];
	Vector3[] _points = new Vector3[Capacity];
	BBox[] _bounds = new BBox[Capacity];
	string[] _paths = new string[Capacity];
	string[] _sources = new string[Capacity];
	int _count;
	int _next;

	public int ModelId { get; private set; }
	string _path;
	string _source;
	BBox _box;

	// Set once per change, keeping the hot call below Breen's argument-spill threshold.
	public void Describe( int id, string modelPath, string source, BBox bounds )
	{
		ModelId = id;
		_path = modelPath;
		_source = source;
		_box = bounds;
	}

	public void Sample( double now, Vector3 position, Rotation rotation, Vector3 scale, Vector3 localPoint, int state )
	{
		if ( ModelId <= 0 || state < 0 || state >= SuperuserReplayProps.Removed || !SuperuserReplayProps.Valid( position, rotation, scale, _box, localPoint ) )
		{
			Remove( now );
			return;
		}
		var i = Slot( now );
		_ids[i] = ModelId;
		_states[i] = state;
		_positions[i] = position;
		_rotations[i] = rotation;
		_scales[i] = scale;
		_points[i] = localPoint;
		_bounds[i] = _box;
		_paths[i] = _path;
		_sources[i] = _source;
	}

	public void Remove( double now )
	{
		if ( _count == 0 || _states[(_next + Capacity - 1) % Capacity] == SuperuserReplayProps.Removed ) return;
		var i = Slot( now );
		_states[i] = SuperuserReplayProps.Removed;
		_paths[i] = null;
		_sources[i] = null;
	}

	int Slot( double now )
	{
		var last = (_next + Capacity - 1) % Capacity;
		var replace = _count > 0 && now - _times[last] <= 0.001;
		var i = replace ? last : _next;
		_times[i] = now;
		if ( !replace )
		{
			_next = (_next + 1) % Capacity;
			if ( _count < Capacity ) _count++;
		}
		return i;
	}

	public void Write( JsonObject clip, double zero, double now )
	{
		if ( _count == 0 ) return;
		var start = (_next + Capacity - _count) % Capacity;
		var count = _count;
		while ( count > 0 && (_times[start] < zero || _states[start] == SuperuserReplayProps.Removed) )
		{
			start = (start + 1) % Capacity;
			count--;
		}
		if ( count == 0 || _times[start] > now ) return;

		// At most 130 ASCII bytes per pose with separators, 60 more for six local bounds and two empty
		// strings on an object change. Reserve every pose before spending the rest on identifiers, newest first.
		var remaining = ByteLimit - 16 - count * 130;
		var rows = new JsonArray();
		var id = 0;
		var previous = 0;
		for ( int n = 0; n < count; n++ )
		{
			var i = (start + n) % Capacity;
			if ( _times[i] > now ) break;
			var removed = _states[i] == SuperuserReplayProps.Removed;
			var first = !removed && _ids[i] != previous;
			if ( first ) id++;
			previous = removed ? 0 : _ids[i];
			var row = new JsonArray();
			row.Add( JsonValue.Create( (int)Math.Round( (_times[i] - zero) * 1000.0 ) ) );
			row.Add( JsonValue.Create( id ) );
			row.Add( JsonValue.Create( _states[i] ) );
			rows.Add( row );
			if ( removed ) continue;
			Vector( row, _positions[i], 16f );
			var q = _rotations[i].Normal;
			row.Add( JsonValue.Create( (int)MathF.Round( q.x * 32767f ) ) );
			row.Add( JsonValue.Create( (int)MathF.Round( q.y * 32767f ) ) );
			row.Add( JsonValue.Create( (int)MathF.Round( q.z * 32767f ) ) );
			row.Add( JsonValue.Create( (int)MathF.Round( q.w * 32767f ) ) );
			Vector( row, _scales[i], 1024f );
			Vector( row, _points[i], 16f );
			if ( !first ) continue;
			// Round outwards so even very thin objects keep their measured volume.
			var min = _bounds[i].Mins * 16f;
			var max = _bounds[i].Maxs * 16f;
			row.Add( JsonValue.Create( (int)MathF.Floor( min.x ) ) );
			row.Add( JsonValue.Create( (int)MathF.Floor( min.y ) ) );
			row.Add( JsonValue.Create( (int)MathF.Floor( min.z ) ) );
			row.Add( JsonValue.Create( (int)MathF.Ceiling( max.x ) ) );
			row.Add( JsonValue.Create( (int)MathF.Ceiling( max.y ) ) );
			row.Add( JsonValue.Create( (int)MathF.Ceiling( max.z ) ) );
			remaining -= 60;
		}
		for ( int n = rows.Count - 1; n >= 0; n-- )
		{
			var row = rows[n] as JsonArray;
			if ( row.Count != 22 ) continue;
			var i = (start + n) % Capacity;
			remaining -= Identifier( row, _paths[i], SuperuserReplayProps.MaxPath, remaining );
			var source = _sources[i] == _paths[i] ? "" : _sources[i];
			remaining -= Identifier( row, source, SuperuserReplayProps.MaxSource, remaining );
		}
		clip["props"] = rows;
	}

	static int Identifier( JsonArray row, string value, int limit, int remaining )
	{
		if ( !SuperuserReplayProps.Label( value, limit ) ) value = "";
		var node = JsonValue.Create( value );
		var bytes = value == "" ? 0 : node.ToJsonString().Length - 2;
		if ( bytes > remaining )
		{
			row.Add( JsonValue.Create( "" ) );
			return 0;
		}
		row.Add( node );
		return bytes;
	}

	static void Vector( JsonArray row, Vector3 value, float units )
	{
		row.Add( JsonValue.Create( (int)MathF.Round( value.x * units ) ) );
		row.Add( JsonValue.Create( (int)MathF.Round( value.y * units ) ) );
		row.Add( JsonValue.Create( (int)MathF.Round( value.z * units ) ) );
	}
}
