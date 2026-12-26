/// <summary>Struct columns, newest sample at offset zero. Windows use elapsed time, not sample count.</summary>
public sealed class SUPerfWindow
{
	public const int Capacity = 900;
	public static readonly string[] Fields = new string[] { "time", "ticks", "target", "frameMs", "peakMs", "p99Ms", "scriptMs", "awake", "bodies", "entities", "inKBs", "outKBs", "fps", "ping", "spikeMs", "props", "ragdolls", "particles", "decals", "joints", "npcs", "physicsMs", "stepMs", "sceneMs", "intervalMs", "limited", "scanAgeSec", "loadPct", "longestIntervalMs" };
	double[] _data;
	int _width;
	int _head = -1;
	public int Count;
	/// <summary>Samples ever taken: the newest has the number Rolls - 1, whatever the ring has dropped.</summary>
	public int Rolls;

	public SUPerfWindow( int width )
	{
		_width = width;
		_data = new double[width * Capacity];
	}

	public void Begin( double time )
	{
		_head = (_head + 1) % Capacity;
		if ( Count < Capacity ) Count++;
		Rolls++;
		Set( 0, time );
	}

	public void Set( int column, double value ) => _data[_head * _width + column] = value;

	public double At( int back, int column )
	{
		if ( back < 0 || back >= Count || column < 0 || column >= _width ) return -1;
		return _data[((_head + Capacity - back) % Capacity) * _width + column];
	}

	public int Length( int seconds ) => Since( At( 0, 0 ) - seconds );

	/// <summary>How many samples are newer than a time.</summary>
	public int Since( double cutoff )
	{
		var low = 0;
		var high = Count;
		while ( low < high )
		{
			var mid = (low + high) / 2;
			if ( At( mid, 0 ) > cutoff ) low = mid + 1;
			else high = mid;
		}
		return low;
	}

	public double Read( string field, int back )
	{
		for ( int i = 0; i < Fields.Length; i++ ) if ( Fields[i] == field ) return At( back, i );
		return -1;
	}

	public double Bucket( int newest, int samples, int field, bool maximum )
	{
		var total = 0.0;
		var count = 0;
		for ( int i = newest; i < newest + samples; i++ )
		{
			var value = At( i, field );
			if ( value < 0 ) continue;
			total = maximum ? Math.Max( total, value ) : total + value;
			count++;
		}
		return count == 0 ? -1 : maximum ? total : total / count;
	}

	/// <summary>One column's total as a share of another's, over the samples newer than a time; -1 when either is unknown.</summary>
	public double Share( int part, int whole, double cutoff )
	{
		var some = 0.0;
		var all = 0.0;
		for ( int i = Since( cutoff ) - 1; i >= 0; i-- )
		{
			if ( At( i, part ) < 0 || At( i, whole ) <= 0 ) return -1;
			some += At( i, part );
			all += At( i, whole );
		}
		return all == 0 ? -1 : some / all;
	}

	public JsonObject Row( int back )
	{
		var row = new JsonObject();
		for ( int i = 0; i < _width; i++ )
		{
			var value = At( back, i );
			row[Fields[i]] = value < 0 ? null : JsonValue.Create( Math.Round( value, 4 ) );
		}
		return row;
	}
}

public sealed class SUPerfFrames
{
	List<double> _samples = new List<double>();
	int _flushed;
	public double Total;
	public double Peak;
	public int Count;
	public void Add( double ms )
	{
		Total += ms;
		Count++;
		if ( ms > Peak ) Peak = ms;
		if ( Count <= 4000 ) _samples.Add( ms );
	}

	public int Waiting => _samples.Count - _flushed;
	// Frames reach the histograms in batches: one hot loop costs far less than a visit every frame.
	public void Flush( SUPerfDistribution distribution, double now )
	{
		while ( _flushed < _samples.Count ) distribution.Add( now, _samples[_flushed++] );
	}

	public double P99()
	{
		if ( Count == 0 || Count > 4000 ) return -1;
		_samples.Sort();
		return _samples[Count - 1 - Count / 100];
	}

	public void Clear()
	{
		_samples.Clear();
		_flushed = 0;
		Count = 0;
		Total = 0;
		Peak = 0;
	}

	public static double DefaultLimit( double budget ) => Math.Max( budget, 1000.0 / 60 ) * 1.5;
	public static bool Spike( double ms, double budget, double limit ) => limit > 0 && ms > limit || limit < 0 && ms > DefaultLimit( budget );
	public static bool Outside( double gap, double budget, double limit ) => gap > 25 && Spike( gap, budget, limit );
	public static double Load( double busyMs, double elapsedSeconds ) => busyMs / (elapsedSeconds * 10);
	public static string Health( double average, double budget, bool spike, double warning ) => spike ? "Critical" :
		warning > 0 && budget > 0 && average > warning * budget / 100 ? "Degraded" : "Healthy";
}
