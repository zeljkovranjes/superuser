/// <summary>A weapon selection is immutable. Movement samples reuse the same descriptor until the gun changes.</summary>
public sealed class CAnticheatGun
{
	public string Path { get; set; } = "";
	public string Source { get; set; } = "";
	public string Hold { get; set; } = "";
	public string Fallback { get; set; } = "";
	public bool HandRelative { get; set; }
	public Vector3 Mins { get; set; }
	public Vector3 Maxs { get; set; }
}

/// <summary>Indexed by the movement ring, including its wrap, same-tick replacements and forced death frames.</summary>
public sealed class CAnticheatGunBuffer
{
	CAnticheatGun[] _guns = new CAnticheatGun[CAnticheatClipBuffer.MostFrames];
	Vector3[] _positions = new Vector3[CAnticheatClipBuffer.MostFrames];
	Rotation[] _rotations = new Rotation[CAnticheatClipBuffer.MostFrames];
	Vector3[] _scales = new Vector3[CAnticheatClipBuffer.MostFrames];
	int _index;
	double _time;

	public void Begin( int index, double time )
	{
		_index = index;
		_time = time;
		_guns[index] = null;
	}

	public void Sample( double time, CAnticheatGun gun, Vector3 position, Rotation r, Vector3 scale )
	{
		if ( time != _time || !CAnticheatClipBuffer.Point( position ) || !CAnticheatClipBuffer.Point( scale ) ) return;
		if ( !float.IsFinite( r.x ) || !float.IsFinite( r.y ) || !float.IsFinite( r.z ) || !float.IsFinite( r.w ) ) return;
		_guns[_index] = gun;
		_positions[_index] = position;
		_rotations[_index] = r;
		_scales[_index] = scale;
	}

	public void Write( JsonObject clip, int start, int count )
	{
		var definitions = new JsonArray();
		var poses = new JsonArray();
		var models = new List<CAnticheatGun>();
		for ( int n = 0; n < count; n++ )
		{
			var i = (start + n) % CAnticheatClipBuffer.MostFrames;
			var gun = _guns[i];
			if ( gun is null ) continue;
			var id = models.IndexOf( gun );
			if ( id < 0 )
			{
				id = models.Count;
				models.Add( gun );
				var model = new JsonArray();
				model.Add( JsonValue.Create( gun.Path ) );
				model.Add( JsonValue.Create( gun.Source ) );
				model.Add( JsonValue.Create( gun.Hold ) );
				model.Add( JsonValue.Create( gun.Fallback ) );
				model.Add( JsonValue.Create( gun.HandRelative ) );
				Vector( model, gun.Mins );
				Vector( model, gun.Maxs );
				definitions.Add( model );
			}
			var row = new JsonArray();
			row.Add( JsonValue.Create( n ) );
			row.Add( JsonValue.Create( id ) );
			Vector( row, _positions[i] );
			var r = _rotations[i].Angles();
			Vector( row, new Vector3( r.pitch, r.yaw, r.roll ) );
			Vector( row, _scales[i] );
			poses.Add( row );
		}
		if ( definitions.Count == 0 ) return;
		clip["guns"] = definitions;
		clip["poses"] = poses;
	}

	static void Vector( JsonArray row, Vector3 value )
	{
		row.Add( JsonValue.Create( Math.Round( (double)value.x, 3 ) ) );
		row.Add( JsonValue.Create( Math.Round( (double)value.y, 3 ) ) );
		row.Add( JsonValue.Create( Math.Round( (double)value.z, 3 ) ) );
	}
}
