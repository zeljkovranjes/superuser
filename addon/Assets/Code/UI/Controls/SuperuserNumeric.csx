/// <summary>Shared sBreen numeric grid. Step from the minimum and keep a short last interval reachable.</summary>
public sealed class SuperuserNumeric
{
	public float Min { get; private set; }
	public float Max { get; private set; }
	public float Step { get; private set; }
	public float Range => Max - Min;
	public float Scale { get; private set; }
	string _format;
	double _first;
	double _stride;
	double _last;

	public void Build( float min, float max, float step )
	{
		Min = min;
		Max = MathF.Max( min, max );
		Step = step > 0f ? step : 1f;
		Scale = 1f;
		_format = "0";
		// Use whole decimal units so e.g. ten 0.1 steps from -1 land exactly on zero.
		while ( Scale < 1000000f && (Fractional( Min ) || Fractional( Max ) || Fractional( Step )) )
		{
			_format += Scale == 1f ? ".0" : "0";
			Scale *= 10f;
		}
		_first = Math.Round( (double)Min * Scale );
		_stride = Math.Max( 1.0, Math.Round( (double)Step * Scale ) );
		_last = Math.Ceiling( (Math.Round( (double)Max * Scale ) - _first) / _stride );
	}

	bool Fractional( float n ) => (float)(Math.Round( (double)n * Scale ) / Scale) != n;

	public string Format( float n ) => n.ToString( _format );

	public float Share( float n ) => Range <= 0f ? 0f : ((n - Min) / Range).Clamp( 0f, 1f );

	float At( double index )
	{
		if ( index <= 0.0 ) return Min;
		if ( index >= _last ) return Max;
		return (float)((_first + index * _stride) / Scale);
	}

	double Index( float n )
	{
		if ( n <= Min ) return 0.0;
		if ( n >= Max ) return _last;
		var index = Math.Min( _last - 1.0, Math.Floor( ((double)n * Scale - _first) / _stride + 0.5 ) );
		return Max - n <= MathF.Abs( n - At( index ) ) ? _last : index;
	}

	public float Snap( float n ) => At( Index( n ) );

	// Count drag steps just like arrow keys, including the short interval when leaving Max.
	// Outside the grid keep the extra distance for the scrubber's elastic return.
	public float Scrub( float origin, float steps )
	{
		var index = Index( origin ) + steps + (origin - origin.Clamp( Min, Max )) / Step;
		if ( index < 0.0 ) return Min + (float)index * Step;
		if ( index > _last ) return Max + (float)(index - _last) * Step;
		return At( Math.Round( index ) );
	}

	public float Nudge( float from, string key, bool shift )
	{
		if ( key == "home" ) return Min;
		if ( key == "end" ) return Max;
		if ( key == "pageup" || key == "pgup" ) return At( Index( from ) + 10.0 );
		if ( key == "pagedown" || key == "pgdn" ) return At( Index( from ) - 10.0 );
		var count = shift ? 10.0 : 1.0;
		if ( key == "up" || key == "right" ) return At( Index( from ) + count );
		if ( key == "down" || key == "left" ) return At( Index( from ) - count );
		return float.NaN;
	}
}
