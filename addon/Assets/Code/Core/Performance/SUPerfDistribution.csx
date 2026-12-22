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
	SUPerfTotals _rolls = new SUPerfTotals();
	double _now;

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
		_now = now;
		_rolls.Add( now, sample.Total, sample.Count, sample.Peak );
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
		var span = _rolls.Over( seconds, _now );
		var histogram = seconds == 60 ? _minute : seconds == 300 ? _five : _fifteen;
		var p99 = histogram.P99( (int)span.Count, span.Peak );
		var row = new JsonObject();
		row["avgMs"] = span.Count > 0 ? JsonValue.Create( Math.Round( span.Total / span.Count, 3 ) ) : null;
		row["peakMs"] = span.Count > 0 ? JsonValue.Create( Math.Round( span.Peak, 3 ) ) : null;
		row["p99Ms"] = p99 >= 0 ? JsonValue.Create( p99 ) : null;
		return row;
	}
}

public sealed class SUPerfHistogram
{
	int[] _bins = new int[65536];
	int[] _pages = new int[256];
	int[] _lines = new int[4096];
	int _first;
	int _count;
	public void Add( int bin )
	{
		_bins[bin]++;
		_pages[bin / 256]++;
		_lines[bin / 16]++;
		_count++;
	}
	public void Evict( int index, int bin )
	{
		if ( index != _first ) return;
		_bins[bin]--;
		_pages[bin / 256]--;
		_lines[bin / 16]--;
		_first++;
		_count--;
	}
	public void Expire( double[] times, int[] bins, int head, double cutoff )
	{
		while ( _first < head && times[_first % times.Length] <= cutoff ) Evict( _first, bins[_first % bins.Length] );
	}
	// Walks down from the peak: 256 bins, then 16, then one at a time.
	public double P99( int count, double peak )
	{
		if ( count == 0 || count != _count ) return -1;
		var rank = count / 100;
		var page = (int)Math.Min( 65535, Math.Round( peak * 100 ) ) / 256;
		while ( rank >= _pages[page] ) { rank -= _pages[page]; page--; }
		var line = page * 16 + 15;
		while ( rank >= _lines[line] ) { rank -= _lines[line]; line--; }
		var bin = line * 16 + 15;
		while ( rank >= _bins[bin] ) { rank -= _bins[bin]; bin--; }
		return bin == 65535 ? -1 : bin / 100.0;
	}
}
