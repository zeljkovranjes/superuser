/// <summary>Exact nearest-rank statistics over the selected samples, not a percentile of percentiles.</summary>
public sealed class SUPerfDistribution
{
	const int Capacity = SUPerfWindow.Capacity * 144;
	List<double> _frames = new List<double>( Capacity );
	int _head;
	int _rolled;
	int _seen;
	SUPerfWindow _rolls = new SUPerfWindow( 4 );
	double[] _p99 = new double[3];

	public void Add( double ms )
	{
		if ( _seen < Capacity ) _frames.Add( ms );
		else _frames[_head] = ms;
		_head = (_head + 1) % Capacity;
		if ( _seen < Capacity ) _seen++;
	}

	public void Roll( double now, SUPerfFrames sample )
	{
		_rolled = _head;
		_rolls.Begin( now );
		_rolls.Set( 1, sample.Count );
		_rolls.Set( 2, sample.Total );
		_rolls.Set( 3, sample.Peak );
		_p99[0] = -1;
		_p99[1] = -1;
		_p99[2] = -1;
	}

	public JsonObject Stats( int seconds )
	{
		var length = _rolls.Length( seconds );
		var count = 0;
		var peak = 0.0;
		var total = 0.0;
		for ( int i = 0; i < length; i++ )
		{
			count += (int)_rolls.At( i, 1 );
			total += _rolls.At( i, 2 );
			peak = Math.Max( peak, _rolls.At( i, 3 ) );
		}
		var slot = seconds == 60 ? 0 : seconds == 300 ? 1 : 2;
		if ( count > 0 && count <= _seen && _p99[slot] < 0 )
		{
			var tail = Math.Min( _rolled, count );
			var sample = _frames.GetRange( _rolled - tail, tail );
			if ( count > tail ) sample.AddRange( _frames.GetRange( Capacity - count + tail, count - tail ) );
			sample.Sort();
			_p99[slot] = sample[count - 1 - count / 100];
		}
		var row = new JsonObject();
		row["avgMs"] = count > 0 ? JsonValue.Create( Math.Round( total / count, 3 ) ) : null;
		row["peakMs"] = count > 0 ? JsonValue.Create( Math.Round( peak, 3 ) ) : null;
		row["p99Ms"] = _p99[slot] >= 0 ? JsonValue.Create( Math.Round( _p99[slot], 3 ) ) : null;
		return row;
	}
}
