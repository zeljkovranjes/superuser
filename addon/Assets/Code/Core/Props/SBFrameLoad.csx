/// <summary>Measure real frame intervals against the last healthy baseline, including recovery hysteresis.</summary>
public sealed class SBFrameLoad
{
	public bool Lagging { get; private set; }
	int _slowPercent;
	int _frames;
	float _last = -1f;
	float _average;
	int _samples;
	int _slow;
	int _stable;

	public SBFrameLoad( int percent, int frames )
	{
		_slowPercent = percent;
		_frames = frames;
	}

	public void SampleLoad( float now )
	{
		if ( _slowPercent == 0 || now == _last ) return;
		var delta = now - _last;
		var first = _last < 0f;
		_last = now;
		if ( first || delta <= 0f ) return;
		if ( _samples >= 12 && (delta > 2f || delta >= _average * (1f + _slowPercent / 100f)) )
		{
			_stable = 0;
			if ( ++_slow >= _frames || delta > 2f ) Lagging = true;
			return;
		}
		_slow = 0;
		if ( Lagging && ++_stable >= _frames ) Lagging = false;
		if ( _samples < 12 ) _samples++;
		_average += (delta - _average) / _samples;
	}
}
