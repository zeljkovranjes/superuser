/// <summary>Private chronological scalar samples. Times may repeat or arrive out of order.</summary>
public sealed class SBBufferRing
{
	string[] _text;
	double[] _times;
	double[] _numbers;
	bool[] _numeric;
	SBGeometry[] _points;
	List<SBValue> _part;
	int _next;
	public int Count;
	public int Characters;
	public int Capacity => _text.Length;

	public SBBufferRing( int capacity )
	{
		_text = new string[capacity];
		_times = new double[capacity];
		_numbers = new double[capacity];
		_numeric = new bool[capacity];
	}

	public SBBufferRing Copy()
	{
		var copy = new SBBufferRing( Capacity ) { _next = _next, Count = Count, Characters = Characters };
		for ( int i = 0; i < Capacity; i++ )
		{
			copy._text[i] = _text[i];
			copy._times[i] = _times[i];
			copy._numbers[i] = _numbers[i];
			copy._numeric[i] = _numeric[i];
		}
		if ( _points is null ) return copy;
		copy.Spatial( (int)SuperuserArgumentParser.ReadInteger( _part[1].Text ) );
		for ( int i = 0; i < Capacity; i++ ) copy._points[i] = _points[i];
		return copy;
	}

	public int Growth( string value ) => value.Length - (Count == Capacity ? _text[_next].Length : 0);

	public void Spatial( int field )
	{
		_points = new SBGeometry[Capacity];
		_part = new List<SBValue> { null, SBDataValue.Int( field ) };
	}

	public bool Near( SBGeometry center, double squared, double since, double until )
	{
		if ( _points is null ) return false;
		for ( int i = Count - 1; i >= 0; i-- )
		{
			var slot = Slot( i );
			var point = _points[slot];
			if ( point is null || _times[slot] < since || _times[slot] > until ) continue;
			var x = point.X( 0 ) - center.X( 0 );
			var y = point.Y( 0 ) - center.Y( 0 );
			var z = point.Z( 0 ) - center.Z( 0 );
			if ( x*x + y*y + z*z <= squared ) return true;
		}
		return false;
	}

	public string Shift()
	{
		var slot = Slot( 0 );
		var value = _text[slot];
		Characters -= value.Length;
		_text[slot] = null;
		if ( _points is not null ) _points[slot] = null;
		Count--;
		return value;
	}

	public void Push( SBValue value, double at, int growth )
	{
		if ( _points is not null )
		{
			_part[0] = value;
			_points[_next] = SBGeometry.Single( SBDataText.Call( "text.part", _part ).Text );
			_part[0] = null;
		}
		Characters += growth;
		_text[_next] = value.Text;
		_times[_next] = at;
		_numeric[_next] = SBChecker.Number( value.Kind );
		if ( _numeric[_next] ) _numbers[_next] = SuperuserArgumentParser.ReadNumber( value.Text );
		_next = (_next + 1) % Capacity;
		if ( Count < Capacity ) Count++;
	}

	int Slot( int index ) => (_next + Capacity - Count + index) % Capacity;
	public string At( int index ) => _text[Slot( index )];
	public double Time( int index ) => _times[Slot( index )];

	public int Index( double at )
	{
		for ( int i = Count - 1; i >= 0; i-- ) if ( Time( i ) <= at ) return i;
		return -1;
	}

	public int CountBetween( double since, double until )
	{
		var count = 0;
		for ( int i = 0; i < Count; i++ )
		{
			var stamp = Time( i );
			if ( stamp >= since && stamp <= until ) count++;
		}
		return count;
	}

	// Welford's update avoids subtracting two large sums when a window barely varies.
	public double Stat( string name, double since, double until, List<double> sorted )
	{
		var n = 0;
		var sum = 0.0;
		var mean = 0.0;
		var squares = 0.0;
		var low = 0.0;
		var high = 0.0;
		for ( int i = 0; i < Count; i++ )
		{
			var slot = Slot( i );
			if ( !_numeric[slot] || _times[slot] < since || _times[slot] > until ) continue;
			var sample = _numbers[slot];
			if ( n == 0 || sample < low ) low = sample;
			if ( n == 0 || sample > high ) high = sample;
			n++;
			sum += sample;
			var delta = sample - mean;
			mean += delta / n;
			squares += delta * (sample - mean);
			if ( sorted is not null ) sorted.Add( sample );
		}
		if ( name == "min" ) return low;
		if ( name == "max" ) return high;
		if ( name == "sum" ) return sum;
		if ( name == "mean" ) return mean;
		if ( name == "deviation" ) return n < 2 ? 0 : Math.Sqrt( Math.Max( 0.0, squares ) / (n - 1) );
		if ( name != "median" ) throw new Exception( "Unknown buffer statistic." );
		if ( n == 0 ) return 0;
		sorted.Sort();
		return (sorted[(n - 1) / 2] + sorted[n / 2]) * 0.5;
	}
}
