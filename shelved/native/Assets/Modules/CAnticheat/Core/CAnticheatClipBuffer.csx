/// <summary>
/// One connection's rolling replay. Fixed value arrays; only Freeze builds JSON. Frames and events share the
/// host clock, but an event needn't coincide with a frame. Time zero is the first retained observation of either.
/// </summary>
public sealed class CAnticheatClipBuffer
{
	public const double Seconds = 10.0;
	public const double Interval = 1.0 / 12.0;
	public const int MostFrames = 151;
	public const int MostTraces = 128;
	public const int MostBytes = 114688;
	public CAnticheatReplayEvents Events { get; private set; } = new CAnticheatReplayEvents();
	public CAnticheatGunBuffer Guns { get; private set; } = new CAnticheatGunBuffer();
	public CAnticheatPropBuffer Props { get; private set; } = new CAnticheatPropBuffer();
	public double StartTime { get; private set; }
	public const int Ducked = 1;
	public const int Grounded = 2;
	public const int Dead = 4;
	public const int Aiming = 8;

	double[] _times = new double[MostFrames];
	Vector3[] _feet = new Vector3[MostFrames];
	Angles[] _eyes = new Angles[MostFrames];
	Vector3[] _velocity = new Vector3[MostFrames];
	string[] _weapons = new string[MostFrames];
	int[] _flags = new int[MostFrames];
	int _frames;
	int _next;
	double _due;

	double[] _events = new double[MostTraces];
	Vector3[] _starts = new Vector3[MostTraces];
	Vector3[] _ends = new Vector3[MostTraces];
	bool[] _hits = new bool[MostTraces];
	int _traces;
	int _nextTrace;

	public bool Due( double now ) => now >= _due;

	// Untrusted coordinates outside the playback domain (including NaN) can't poison the rest of a clip.
	static bool Number( float value ) => value >= -100000000f && value <= 100000000f;

	public static bool Point( Vector3 value ) => Number( value.x ) && Number( value.y ) && Number( value.z );

	/// <summary>Captures at 12 Hz without inventing catch-up frames after a hitch. Death is a final, immediate pose.</summary>
	public void Frame( double now, Vector3 feet, Angles eyes, Vector3 velocity, string weapon, int flags )
	{
		if ( !Due( now ) && (flags & Dead) == 0 ) return;
		if ( !Point( feet ) || !Point( velocity ) || !Number( eyes.pitch ) || !Number( eyes.yaw ) || !Number( eyes.roll ) ) return;
		// An event in the same millisecond replaces that frame rather than giving playback a zero-length step.
		var last = (_next + MostFrames - 1) % MostFrames;
		var replace = _frames > 0 && now - _times[last] <= 0.001;
		var i = replace ? last : _next;
		Guns.Begin( i, now );
		_times[i] = now;
		_feet[i] = feet;
		_eyes[i] = eyes;
		_velocity[i] = velocity;
		_weapons[i] = weapon;
		_flags[i] = flags;
		if ( !replace )
		{
			_next = (_next + 1) % MostFrames;
			if ( _frames < MostFrames ) _frames++;
		}

		// Retain the cadence across non-integral host frame rates, but reset the phase after a stall.
		_due = _frames == 1 || now - _due >= Interval || (flags & Dead) != 0 ? now + Interval : _due + Interval;
	}

	/// <summary>Host weapon ray (false) or the damage event's actual claimed path (true). Never sample-gated.</summary>
	public void Trace( double now, Vector3 start, Vector3 end, bool hit )
	{
		if ( !Point( start ) || !Point( end ) ) return;
		_events[_nextTrace] = now;
		_starts[_nextTrace] = start;
		_ends[_nextTrace] = end;
		_hits[_nextTrace] = hit;
		_nextTrace = (_nextTrace + 1) % MostTraces;
		if ( _traces < MostTraces ) _traces++;
	}

	// Walk both histories backwards. Include someone who left the scene before the report, not just whoever is there now.
	public bool Near( CAnticheatClipBuffer other, double since )
	{
		var a = 0;
		var b = 0;
		while ( a < _frames && b < other._frames )
		{
			var i = (_next + MostFrames - 1 - a) % MostFrames;
			var j = (other._next + MostFrames - 1 - b) % MostFrames;
			if ( _times[i] < since || other._times[j] < since ) break;
			var delta = _times[i] - other._times[j];
			if ( Math.Abs( delta ) <= 0.125 && (_feet[i] - other._feet[j]).LengthSquared <= 768f * 768f ) return true;
			if ( delta >= 0.0 ) a++;
			if ( delta <= 0.0 ) b++;
		}
		return false;
	}

	/// <summary>Returns an independent snapshot, or null if there is no playable pose in the last ten seconds.</summary>
	public string Freeze( double now )
	{
		var first = now - Seconds;
		var count = _frames;
		var start = (_next + MostFrames - count) % MostFrames;
		while ( count > 0 && _times[start] < first )
		{
			start = (start + 1) % MostFrames;
			count--;
		}

		if ( count == 0 || _times[start] > now ) return null;
		var zero = _times[start];
		var traces = _traces;
		var trace = (_nextTrace + MostTraces - traces) % MostTraces;
		while ( traces > 0 && _events[trace] < first )
		{
			trace = (trace + 1) % MostTraces;
			traces--;
		}

		if ( traces > 0 && _events[trace] < zero ) zero = _events[trace];
		var frames = new JsonArray();
		var previous = "";
		var title = "";
		for ( int n = 0; n < count; n++ )
		{
			var i = (start + n) % MostFrames;
			if ( _times[i] > now ) break;
			var row = new JsonArray();
			row.Add( JsonValue.Create( Math.Round( (_times[i] - zero) * 1000.0 ) / 1000.0 ) );
			Vector( row, _feet[i] );
			var eyes = _eyes[i];
			row.Add( JsonValue.Create( Round( eyes.pitch ) ) );
			row.Add( JsonValue.Create( Round( eyes.yaw ) ) );
			row.Add( JsonValue.Create( Round( eyes.roll ) ) );
			Vector( row, _velocity[i] );
			if ( _weapons[i] != previous )
			{
				previous = _weapons[i];
				title = Weapon( previous );
			}

			row.Add( JsonValue.Create( title ) );
			row.Add( JsonValue.Create( _flags[i] ) );
			frames.Add( row );
		}

		var paths = new JsonArray();
		for ( int n = 0; n < traces; n++ )
		{
			var i = (trace + n) % MostTraces;
			if ( _events[i] > now ) break;
			var row = new JsonArray();
			row.Add( JsonValue.Create( Math.Round( (_events[i] - zero) * 1000.0 ) / 1000.0 ) );
			Vector( row, _starts[i] );
			Vector( row, _ends[i] );
			row.Add( JsonValue.Create( _hits[i] ) );
			paths.Add( row );
		}

		var clip = new JsonObject();
		clip["frames"] = frames;
		clip["traces"] = paths;
		StartTime = zero;
		Events.Write( clip, zero, now );
		Guns.Write( clip, start, frames.Count );
		Props.Write( clip, zero, now );
		// ToJsonString's default encoder escapes non-ASCII, so the length is the UTF-8 byte count.
		var text = clip.ToJsonString();
		return text.Length <= MostBytes ? text : null;
	}

	static double Round( double value ) => Math.Round( value * 100.0 ) / 100.0;

	static void Vector( JsonArray row, Vector3 v )
	{
		row.Add( JsonValue.Create( Round( v.x ) ) );
		row.Add( JsonValue.Create( Round( v.y ) ) );
		row.Add( JsonValue.Create( Round( v.z ) ) );
	}

	// 32 characters at most, and 84 encoded bytes even for heavily escaped labels. Together with 12 bytes
	// per coordinate this leaves room for both full rings in a single module answer, including its envelope.
	static string Weapon( string value )
	{
		if ( string.IsNullOrEmpty( value ) ) return "";
		var end = Math.Min( 32, value.Length );
		var left = 84;
		for ( int i = 0; i < end; i++ )
		{
			var c = value[i];
			left -= (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == ' ' || c == '-' || c == '_' ? 1 : 6;
			if ( left >= 0 ) continue;
			end = i;
			break;
		}

		if ( end == value.Length ) return value;
		if ( end > 0 && char.IsHighSurrogate( value[end - 1] ) ) end--;
		return value.Substring( 0, end );
	}
}
