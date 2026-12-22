/// <summary>Encoded chart points over fixed groups of samples. A finished group never changes: a second costs a point or two, not the window.</summary>
public sealed class SUPerfTrace
{
	SUPerfWindow _source;
	int _seconds;
	int _step;
	bool _frames;
	List<string> _points = new List<string>();
	int _first;
	int _rolls;
	bool _open;

	public SUPerfTrace( SUPerfWindow source, int seconds, int points, bool frames )
	{
		_source = source;
		_seconds = seconds;
		_frames = frames;
		_step = Math.Max( 1, (seconds + points - 1) / points );
	}

	public bool Uses( SUPerfWindow source ) => _source == source;

	// One group a call. True once the newest sample is included.
	public bool Advance()
	{
		if ( _rolls == _source.Rolls ) return true;
		var newest = _source.Rolls - 1;
		var oldest = (newest + 1 - _source.Length( _seconds )) / _step;
		if ( oldest >= _first + _points.Count ) { _points.Clear(); _open = false; }
		if ( _points.Count == 0 ) _first = oldest;
		if ( oldest > _first ) { _points.RemoveRange( 0, oldest - _first ); _first = oldest; }
		// The last point stays open until its group is full.
		if ( _open ) _points.RemoveAt( _points.Count - 1 );
		var group = _first + _points.Count;
		var last = Math.Min( newest, group * _step + _step - 1 );
		_points.Add( Point( newest - last, last - group * _step + 1 ) );
		_open = last < group * _step + _step - 1;
		if ( last < newest ) return false;
		_rolls = _source.Rolls;
		return true;
	}

	/// <summary>The points as they are now. A later sample never changes a log already handed out.</summary>
	public SUPerfLog Log() => new SUPerfLog { First = _first, Items = _points.ToList() };

	string Point( int newest, int samples )
	{
		var point = new JsonArray();
		point.Add( JsonValue.Create( Math.Round( _source.At( newest, 0 ), 3 ) ) );
		if ( !_frames )
		{
			point.Add( JsonValue.Create( _source.At( newest, 1 ) ) );
			return point.ToJsonString();
		}
		point.Add( JsonValue.Create( Math.Round( _source.Bucket( newest, samples, 3, false ), 3 ) ) );
		point.Add( JsonValue.Create( Math.Round( _source.Bucket( newest, samples, 6, false ), 3 ) ) );
		point.Add( JsonValue.Create( Math.Round( _source.Bucket( newest, samples, 21, false ), 3 ) ) );
		point.Add( JsonValue.Create( Math.Round( Math.Max( _source.Bucket( newest, samples, 4, true ), _source.Bucket( newest, samples, 14, true ) ), 3 ) ) );
		return point.ToJsonString();
	}
}
