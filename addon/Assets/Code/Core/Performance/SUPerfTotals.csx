/// <summary>Rolling sums of one-second records. A record enters and leaves each window once, however long the window is.</summary>
public sealed class SUPerfTotals
{
	SUPerfWindow _records = new SUPerfWindow( 4 );
	SUPerfSpan[] _spans = new SUPerfSpan[3];

	public void Add( double time, double total, double count, double peak )
	{
		_records.Begin( time );
		_records.Set( 1, total );
		_records.Set( 2, count );
		_records.Set( 3, peak );
	}

	public SUPerfSpan Over( int seconds, double now )
	{
		var slot = seconds == 60 ? 0 : seconds == 300 ? 1 : 2;
		_spans[slot] ??= new SUPerfSpan();
		_spans[slot].Sync( _records, now - seconds );
		return _spans[slot];
	}
}

public sealed class SUPerfSpan
{
	public double Total;
	public double Count;
	public double Peak = -1;
	int _first;
	int _next;
	// Records no later one has exceeded, so the peak of a window needs no rescan when an old one leaves.
	int[] _peaks = new int[SUPerfWindow.Capacity];
	int _head;
	int _tail;

	public void Sync( SUPerfWindow records, double cutoff )
	{
		var start = records.Rolls - records.Since( cutoff );
		if ( _next < start || _first < records.Rolls - records.Count )
		{
			_first = start;
			_next = start;
			_head = 0;
			_tail = 0;
			Total = 0;
			Count = 0;
		}
		while ( _next < records.Rolls )
		{
			var back = records.Rolls - 1 - _next;
			var peak = records.At( back, 3 );
			Total += records.At( back, 1 );
			Count += records.At( back, 2 );
			while ( _tail > _head && records.At( records.Rolls - 1 - _peaks[(_tail - 1) % _peaks.Length], 3 ) <= peak ) _tail--;
			_peaks[_tail++ % _peaks.Length] = _next++;
		}
		while ( _first < start )
		{
			var back = records.Rolls - 1 - _first;
			Total -= records.At( back, 1 );
			Count -= records.At( back, 2 );
			if ( _head < _tail && _peaks[_head % _peaks.Length] == _first ) _head++;
			_first++;
		}
		if ( _first == _next ) Total = 0;
		Peak = _head == _tail ? -1 : records.At( records.Rolls - 1 - _peaks[_head % _peaks.Length], 3 );
	}
}
