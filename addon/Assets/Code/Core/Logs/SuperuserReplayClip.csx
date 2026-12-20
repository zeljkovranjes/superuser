/// <summary>
/// One local review. Decode the host's page once and keep the two independent clocks: pellets can share a time,
/// and the last shot can land beyond the last movement sample. Seeking never consumes or reorders the evidence.
/// </summary>
public sealed class SuperuserReplayClip
{
	const int MaxFrames = 151;
	const int MaxTraces = 128;
	const float MaxSeconds = 10f;

	public string Name { get; private set; }
	public float Duration { get; private set; }
	public float[] Times { get; private set; }
	public Vector3[] Positions { get; private set; }
	public Angles[] Views { get; private set; }
	public Vector3[] Velocities { get; private set; }
	public string[] Weapons { get; private set; }
	public int[] Flags { get; private set; }
	public bool[] Snaps { get; private set; }
	public float[] Shots { get; private set; }
	public Vector3[] Starts { get; private set; }
	public Vector3[] Ends { get; private set; }
	public bool[] Hits { get; private set; }
	public float[] Wounds { get; private set; } = new float[0];
	public float[] Incidents { get; private set; } = new float[0];
	public string[] Checks { get; private set; } = new string[0];
	public SuperuserReplayWeapon Weapon { get; private set; } = new SuperuserReplayWeapon();
	public SuperuserReplayProps Props { get; private set; }
	public bool Partial { get; private set; }
	public bool Victim { get; private set; }
	public float Offset { get; private set; }
	public List<SuperuserReplayClip> Others { get; private set; } = new List<SuperuserReplayClip>();

	// A single, reusable cursor. Discrete values (weapon, flags) always belong to the preceding sample.
	public int Frame { get; private set; }
	public int Shot { get; private set; }
	public float Time { get; private set; }
	public Vector3 Position { get; private set; }
	public Angles View { get; private set; }

	SuperuserReplayClip( int frames, int traces )
	{
		Times = new float[frames];
		Positions = new Vector3[frames];
		Views = new Angles[frames];
		Velocities = new Vector3[frames];
		Weapons = new string[frames];
		Flags = new int[frames];
		Snaps = new bool[frames];
		Shots = new float[traces];
		Starts = new Vector3[traces];
		Ends = new Vector3[traces];
		Hits = new bool[traces];
	}

	/// <summary>Reject the entire page on malformed evidence, never manufacture a sample at the origin.</summary>
	public static SuperuserReplayClip Read( JsonObject item, string map )
	{
		if ( item is null || string.IsNullOrEmpty( map ) ) return null;
		try
		{
			if ( item["map"] is not JsonValue key || key.GetValue<string>() != map ) return null;
			var name = SuperuserJson.Text( item, "name", 256, "Replay" );
			var clip = SuperuserJson.Object( item, "clip", "Replay" );
			var frames = SuperuserJson.Array( clip, "frames", MaxFrames, "Replay" );
			var traces = SuperuserJson.Array( clip, "traces", MaxTraces, "Replay" );
			if ( frames.Count == 0 ) return null;
			var result = new SuperuserReplayClip( frames.Count, traces.Count );
			result.Name = name;
			for ( int i = 0; i < frames.Count; i++ )
				if ( !result.ReadFrame( frames[i] as JsonArray, i ) ) return null;
			for ( int i = 0; i < traces.Count; i++ )
				if ( !result.ReadTrace( traces[i] as JsonArray, i ) ) return null;
			if ( result.Times[0] != 0f && (traces.Count == 0 || result.Shots[0] != 0f) ) return null;
			if ( !result.Weapon.Read( clip, frames.Count ) || !result.ReadEvents( clip ) ) return null;
			result.Props = SuperuserReplayProps.Read( clip );
			if ( result.Props is null ) return null;
			if ( result.Props.Times.Length > 0 ) result.Duration = MathF.Max( result.Duration, result.Props.Times[result.Props.Times.Length - 1] );
			result.Partial = clip["partial"] is not null && clip["partial"].GetValue<bool>();
			if ( item["offset"] is not null )
			{
				result.Offset = item["offset"].GetValue<float>();
				if ( !float.IsFinite( result.Offset ) || MathF.Abs( result.Offset ) > MaxSeconds ) return null;
				result.Victim = item["victim"].GetValue<bool>();
			}
			result.Seek( 0f );
			return result;
		}
		catch ( Exception )
		{
			// JsonNode.GetValue rejects non-numeric, null and incorrectly typed fields.
			return null;
		}
	}

	public bool AddActors( JsonObject item, string map )
	{
		if ( item["actors"] is null ) return true;
		if ( item["actors"] is not JsonArray actors || Others.Count + actors.Count > 32 ) return false;
		for ( int i = 0; i < actors.Count; i++ )
		{
			if ( actors[i] is not JsonObject actor || actor["offset"] is null ) return false;
			actor["map"] = JsonValue.Create( map );
			var track = Read( actor, map );
			if ( track is null ) return false;
			Others.Add( track );
		}
		return true;
	}

	bool ReadEvents( JsonObject clip )
	{
		if ( clip.ContainsKey( "incidents" ) )
		{
			var markers = SuperuserJson.Array( clip, "incidents", 32, "Replay" );
			Incidents = new float[markers.Count];
			Checks = new string[markers.Count];
			for ( int i = 0; i < markers.Count; i++ )
			{
				if ( markers[i] is not JsonArray row || row.Count != 2 ) return false;
				var time = Number( row, 0 );
				if ( time < 0f || time > MaxSeconds || (i > 0 && time < Incidents[i - 1]) ) return false;
				var check = row[1].GetValue<string>();
				if ( string.IsNullOrEmpty( check ) || check.Length > 64 ) return false;
				Incidents[i] = time;
				Checks[i] = check;
				Duration = MathF.Max( Duration, time );
			}
		}
		if ( clip.ContainsKey( "wounds" ) )
		{
			var hits = SuperuserJson.Array( clip, "wounds", MaxTraces, "Replay" );
			Wounds = new float[hits.Count];
			for ( int i = 0; i < hits.Count; i++ )
			{
				var time = Number( hits, i );
				if ( time < 0f || time > MaxSeconds || (i > 0 && time < Wounds[i - 1]) ) return false;
				Wounds[i] = time;
				Duration = MathF.Max( Duration, time );
			}
		}
		return true;
	}

	public static Rotation Blend( Rotation a, Rotation b, float amount ) => Rotation.Slerp( a, b, amount, true );

	bool ReadFrame( JsonArray row, int i )
	{
		if ( row is null || row.Count != 12 ) return false;
		var time = Number( row, 0 );
		if ( time < 0f || time > MaxSeconds || (i > 0 && time <= Times[i - 1]) ) return false;
		Times[i] = time;
		Positions[i] = Point( row, 1 );
		Views[i] = new Angles( Number( row, 4 ), Number( row, 5 ), Number( row, 6 ) );
		Velocities[i] = Point( row, 7 );
		Weapons[i] = row[10].GetValue<string>();
		Flags[i] = row[11].GetValue<int>();
		if ( Weapons[i] is null || Weapons[i].Length > 32 || Flags[i] < 0 || Flags[i] > 15 ) return false;
		// A visual marker only, not a detection. Compare actual directions so a yaw wrap or roll isn't a snap.
		if ( i > 0 && (Flags[i - 1] & 4) == 0 && (Flags[i] & 4) == 0 && time - Times[i - 1] <= 0.15f )
		{
			var a = Views[i - 1].Forward;
			var b = Views[i].Forward;
			Snaps[i] = a.x * b.x + a.y * b.y + a.z * b.z < 0.819152f; // > 35 degrees
		}
		Duration = time;
		return true;
	}

	bool ReadTrace( JsonArray row, int i )
	{
		if ( row is null || row.Count != 8 ) return false;
		var time = Number( row, 0 );
		if ( time < 0f || time > MaxSeconds || (i > 0 && time < Shots[i - 1]) ) return false;
		Shots[i] = time;
		Starts[i] = Point( row, 1 );
		Ends[i] = Point( row, 4 );
		Hits[i] = row[7].GetValue<bool>();
		Duration = MathF.Max( Duration, time );
		return true;
	}

	static Vector3 Point( JsonArray row, int i ) => new Vector3( Number( row, i ), Number( row, i + 1 ), Number( row, i + 2 ) );

	static float Number( JsonArray row, int i )
	{
		var value = row[i].GetValue<float>();
		// Leave room for camera offsets, projection and squared distances even on invalid input.
		if ( !float.IsFinite( value ) || MathF.Abs( value ) > 100000000f ) throw new Exception( "Replay value out of range." );
		return value;
	}

	// Index of the last item at or before the cursor (-1 before the first).
	static int Before( float[] times, float at )
	{
		var low = 0;
		var high = times.Length;
		while ( low < high )
		{
			var mid = (low + high) / 2;
			if ( times[mid] <= at ) low = mid + 1;
			else high = mid;
		}
		return low - 1;
	}

	public void Seek( float at )
	{
		Time = Math.Clamp( at, 0f, Duration );
		Shot = Before( Shots, Time );
		Props.Seek( Time );
		Frame = Math.Max( 0, Before( Times, Time ) );
		var next = Frame + 1;
		var a = Views[Frame];
		// Don't show a player flying from the death location to a new spawn.
		if ( next == Times.Length || Time <= Times[Frame] || (Flags[Frame] & 4) != 0 )
		{
			Weapon.Seek( Frame, 0f );
			Position = Positions[Frame];
			View = a;
			return;
		}
		var share = (Time - Times[Frame]) / (Times[next] - Times[Frame]);
		Weapon.Seek( Frame, share );
		Position = Positions[Frame] + (Positions[next] - Positions[Frame]) * share;
		var b = Views[next];
		View = new Angles( Turn( a.pitch, b.pitch, share ), Turn( a.yaw, b.yaw, share ), Turn( a.roll, b.roll, share ) );
	}

	static float Turn( float a, float b, float share )
	{
		var delta = (b - a) % 360f;
		if ( delta > 180f ) delta -= 360f;
		if ( delta < -180f ) delta += 360f;
		return a + delta * share;
	}
}
