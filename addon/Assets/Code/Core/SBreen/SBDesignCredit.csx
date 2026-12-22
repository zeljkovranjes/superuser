/// <summary>Ten percent burst plus 90% refill in any second, including after a long idle period.</summary>
public sealed class SBDesignCredit
{
	int _burst, _rate;
	double _available, _updated;
	public SBDesignCredit( int limit )
	{
		_burst = limit / 10;
		_rate = limit - _burst;
		_available = _burst;
	}

	public bool CanSend( int length, double now )
	{
		if ( now > _updated )
		{
			_available = Math.Min( _burst, _available + (now - _updated) * _rate );
			_updated = now;
		}
		return _available >= length;
	}

	public bool Idle( double now ) => now - _updated >= 1;
	public void Spend( int length ) => _available -= length;
}
