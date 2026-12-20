/// <summary>Paints the optional wake track. The native slider owns focus, snapping and all pointer input.</summary>
public sealed class SuperuserWake
{
	public float Height;
	public float Rest;
	public float Sensitivity;
	public float Reach;
	public float Skew;
	public float Glide;
	public float Smoothing;
	Sandbox.UI.Panel _track;
	Sandbox.UI.Panel[] _bars;
	int[] _sizes;
	int _lit;
	float _gap;
	float _width;
	float _head;
	float _speed;
	float _goal;
	float _last;
	bool _moving;

	public void Build( Sandbox.UI.Panel track, int count, float gap )
	{
		_track = track;
		_gap = gap;
		_bars = new Sandbox.UI.Panel[count];
		_sizes = new int[count];
		for ( var i = 0; i < count; i++ ) _bars[i] = track.AddChild<Sandbox.UI.Panel>( "wake-bar" );
	}

	public void Move( float share, bool animate )
	{
		_goal = share;
		if ( animate && !SuperuserMotion.Calm( _track ) )
		{
			if ( !_moving ) _last = RealTime.Now;
			_moving = true;
			return;
		}
		_head = share;
		_speed = 0f;
		_moving = false;
		Paint();
	}

	public void Tick()
	{
		var width = _track.Box.Rect.Width * _track.ScaleFromScreen;
		if ( width != _width )
		{
			_width = width;
			_track.Style.ColumnGap = Sandbox.UI.Length.Pixels( MathF.Min( _gap, width / _bars.Length * 0.55f ) );
		}
		if ( !_moving ) return;
		var now = RealTime.Now;
		var dt = now - _last;
		if ( dt <= 0f ) return;
		_last = now;
		var delta = (_goal - _head) * (1f - MathF.Exp( -6f * dt / Glide ));
		_head += delta;
		_speed += (delta / dt - _speed) * (1f - MathF.Exp( -2000f * dt / Smoothing ));
		if ( SuperuserMotion.Calm( _track ) || (MathF.Abs( _goal - _head ) < 0.0001f && MathF.Abs( _speed ) < 0.01f) ) Move( _goal, false );
		else Paint();
	}

	void Paint()
	{
		var at = _head * _bars.Length;
		var lit = Math.Clamp( (int)MathF.Round( at ), 0, _bars.Length );
		while ( _lit < lit ) _bars[_lit++].AddClass( "lit" );
		while ( _lit > lit ) _bars[--_lit].RemoveClass( "lit" );
		var power = MathF.Min( 1f, MathF.Abs( _speed ) * Sensitivity / 3.2f );
		power *= power * (3f - 2f * power);
		var radius = 1.5f + (Reach - 1.5f) * power;
		for ( var i = 0; i < _bars.Length; i++ )
		{
			var d = i + 0.5f - at;
			var r = radius * (d * _speed < 0f ? 1f + Skew : 1f - Skew * 0.5f);
			var shoulder = MathF.Max( 0f, 1f - d * d / (r * r) );
			var size = (int)MathF.Round( Rest + (Height - Rest) * power * shoulder * shoulder );
			if ( size == _sizes[i] ) continue;
			_sizes[i] = size;
			_bars[i].Style.Height = Sandbox.UI.Length.Pixels( size );
		}
	}
}
