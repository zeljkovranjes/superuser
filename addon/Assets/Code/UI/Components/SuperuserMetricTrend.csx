/// <summary>Last ten minutes of observations. No interpolation across a hidden dashboard or server restart.</summary>
public sealed class SuperuserMetricTrend : Sandbox.UI.Panel
{
	const int Capacity = 20;
	const float Interval = 30f;
	int[] _history = new int[Capacity];
	int _next;
	int _count;
	float _sampled;
	long _session;

	public SuperuserMetricTrend() { AddClass( "metric-trend" ); }

	public void Sample( int value, long session )
	{
		var now = RealTime.Now;
		if ( session != _session || now - _sampled > Interval * 2f )
		{
			_count = 0;
			_next = 0;
			_session = session;
			DeleteChildren( true );
		}
		if ( _count > 0 && now - _sampled < Interval ) return;
		_sampled = now;
		_history[_next] = value;
		_next = (_next + 1) % Capacity;
		_count = Math.Min( _count + 1, Capacity );
		if ( _count < 2 ) return;
		var max = 1;
		for ( int i = 0; i < _count; i++ ) max = Math.Max( max, _history[i] );
		for ( int i = 0; i < _count; i++ )
		{
			var bar = i < ChildrenCount ? GetChild( i, false ) : AddChild<Sandbox.UI.Panel>( "trend-sample" );
			bar.Style.Height = Sandbox.UI.Length.Percent( 100f * _history[(_next + Capacity - _count + i) % Capacity] / max );
		}
	}
}
