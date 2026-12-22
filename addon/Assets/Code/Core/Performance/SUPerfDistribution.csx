/// <summary>Rolling nearest rank at 0.01 ms resolution. Three histograms share one circular queue of timed bins.</summary>
public sealed class SUPerfDistribution
{
	const int Capacity = SUPerfWindow.Capacity * 144;
	int[] _bins = new int[Capacity];
	double[] _time = new double[Capacity];
	int _head;
	int _rolled;
	SUPerfHistogram _minute = new SUPerfHistogram();
	SUPerfHistogram _five = new SUPerfHistogram();
	SUPerfHistogram _fifteen = new SUPerfHistogram();
	SUPerfWindow _rolls = new SUPerfWindow( 4 );
	JsonObject[] _stats = new JsonObject[3];

	public void Add( double ms )
	{
		var slot = _head % Capacity;
		if ( _head >= Capacity )
		{
			_minute.Evict( _head - Capacity, _bins[slot] );
			_five.Evict( _head - Capacity, _bins[slot] );
			_fifteen.Evict( _head - Capacity, _bins[slot] );
		}
		_bins[slot] = (int)Math.Min( 65535, Math.Round( ms * 100 ) );
		_head++;
	}

	public void Roll( double now, SUPerfFrames sample )
	{
		_stats[0] = null;
		_stats[1] = null;
		_stats[2] = null;
		_rolls.Begin( now );
		_rolls.Set( 1, sample.Count );
		_rolls.Set( 2, sample.Total );
		_rolls.Set( 3, sample.Peak );
		while ( _rolled < _head )
		{
			var slot = _rolled++ % Capacity;
			_time[slot] = now;
			var bin = _bins[slot];
			_minute.Add( bin );
			_five.Add( bin );
			_fifteen.Add( bin );
		}
		_minute.Expire( _time, _bins, _head, now - 60 );
		_five.Expire( _time, _bins, _head, now - 300 );
		_fifteen.Expire( _time, _bins, _head, now - 900 );
	}

	public JsonObject Stats( int seconds )
	{
		var slot = seconds == 60 ? 0 : seconds == 300 ? 1 : 2;
		if ( _stats[slot] is not null ) return _stats[slot].DeepClone() as JsonObject;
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
		var histogram = seconds == 60 ? _minute : seconds == 300 ? _five : _fifteen;
		var p99 = histogram.P99( count );
		var row = new JsonObject();
		row["avgMs"] = count > 0 ? JsonValue.Create( Math.Round( total / count, 3 ) ) : null;
		row["peakMs"] = count > 0 ? JsonValue.Create( Math.Round( peak, 3 ) ) : null;
		row["p99Ms"] = p99 >= 0 ? JsonValue.Create( p99 ) : null;
		_stats[slot] = row.DeepClone() as JsonObject;
		return row;
	}
}

public sealed class SUPerfHistogram
{
	int[] _bins = new int[65536];
	int[] _pages = new int[256];
	int _first;
	int _count;
	public void Add( int bin )
	{
		_bins[bin]++;
		_pages[bin / 256]++;
		_count++;
	}
	public void Evict( int index, int bin )
	{
		if ( index != _first ) return;
		_bins[bin]--;
		_pages[bin / 256]--;
		_first++;
		_count--;
	}
	public void Expire( double[] times, int[] bins, int head, double cutoff )
	{
		while ( _first < head && times[_first % times.Length] <= cutoff ) Evict( _first, bins[_first % bins.Length] );
	}
	public double P99( int count )
	{
		if ( count == 0 || count != _count ) return -1;
		var rank = count / 100;
		var page = 255;
		while ( rank >= _pages[page] ) rank -= _pages[page--];
		var bin = page * 256 + 255;
		while ( rank >= _bins[bin] ) rank -= _bins[bin--];
		return bin == 65535 ? -1 : bin / 100.0;
	}
}
