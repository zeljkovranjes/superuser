// Adapted from React Bits CometDial, David Haz (2026). License in SuperuserFields.scss.
/// <summary>A 320 degree sBreen dial. The committed number is stepped; the ring follows the unrounded grip.</summary>
public sealed class SuperuserCometDial : Sandbox.UI.Panel
{
	const float Start = 110f;
	const float Sweep = 320f;
	const float Radians = 0.01745329252f;
	SuperuserNumeric _grid = new SuperuserNumeric();
	Sandbox.UI.Panel _track;
	Sandbox.UI.Panel _ring;
	Sandbox.UI.Label _figure;
	Sandbox.UI.Label _unit;
	Bitmap _ink;
	Texture _trackTexture;
	Texture _ringTexture;
	Rect _arc = new Rect( 20f, 20f, 160f, 160f );
	bool _held, _dragging, _moving, _dirty;
	int _side;
	Vector2 _press, _lastPoint;
	float[] _samples = new float[4];
	float[] _times = new float[4];
	int _count;
	float _reading, _goal, _velocity, _trail, _damping, _lastTime;
	float _shown = float.NaN;

	public float Value { get; private set; }
	public System.Action<float> Changed { get; set; }

	public SuperuserCometDial()
	{
		AddClass( "superuser-comet-dial" );
		_track = AddChild<Sandbox.UI.Panel>( "dial-track" );
		_ring = AddChild<Sandbox.UI.Panel>( "dial-ring" );
		var readout = AddChild<Sandbox.UI.Panel>( "dial-readout" );
		_figure = readout.AddChild( new Sandbox.UI.Label( "", "dial-figure" ) );
		_unit = readout.AddChild( new Sandbox.UI.Label( "", "dial-unit" ) );
	}

	public void Build( float min, float max, float step, float value, string unit, bool disabled )
	{
		_grid.Build( min, max, step );
		Value = _grid.Snap( value );
		AcceptsFocus = !disabled && _grid.Range > 0f;
		SetClass( "disabled", !AcceptsFocus );
		if ( !AcceptsFocus && HasFocus ) Blur();
		_held = false;
		_dragging = false;
		RemoveClass( "dragging" );
		_unit.Text = unit ?? "";
		_unit.SetClass( "empty", _unit.Text.Length == 0 );
		var digits = Math.Max( _grid.Format( _grid.Min ).Length, _grid.Format( _grid.Max ).Length );
		var width = digits * 2 + _unit.Text.Length;
		SetClass( "compact", width > 10 );
		SetClass( "small", width > 15 );
		_shown = float.NaN;
		Rest( _grid.Share( Value ) );
	}

	void Commit( float value )
	{
		var next = _grid.Snap( value );
		if ( next == Value ) return;
		Value = next;
		System.Action<float> changed = Changed;
		if ( changed is not null ) changed( next );
	}

	// Angles grow clockwise. Crossing the gap holds the endpoint we approached instead of wrapping.
	float Sample( Vector2 point )
	{
		_lastPoint = point;
		var offset = point - Box.Rect.Size * 0.5f;
		var degrees = (MathF.Atan2( offset.y, offset.x ) / Radians - Start + 720f) % 360f;
		if ( degrees > Sweep ) degrees = _side > 0 || (_side == 0 && degrees < 340f) ? Sweep : 0f;
		else _side = degrees > Sweep * 0.5f ? 1 : -1;
		var at = degrees / Sweep;
		var slot = _count % 4;
		_samples[slot] = at;
		_times[slot] = RealTime.Now;
		_count++;
		Commit( _grid.Min + at * _grid.Range );
		return at;
	}

	protected override void OnMouseDown( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left || _held || !AcceptsFocus || HasClass( "disabled" ) ) return;
		_press = MousePosition;
		if ( (_press - Box.Rect.Size * 0.5f).Length < Box.Rect.Width * 0.22f ) return;
		e.StopPropagation();
		Focus();
		_held = true;
		AddClass( "dragging" );
		_side = 0;
		_count = 0;
		Sample( _press );
		Launch( _velocity );
	}

	void Drag()
	{
		var point = MousePosition;
		if ( point == _lastPoint ) return;
		if ( !_dragging && (point - _press).Length * ScaleFromScreen < 10f ) return;
		_dragging = true;
		_goal = Sample( point );
		if ( !_moving ) _lastTime = RealTime.Now;
		_moving = true;
	}

	protected override void OnMouseUp( Sandbox.UI.MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( !_held || e.MouseButton != MouseButtons.Left ) return;
		e.StopPropagation();
		var active = HasFocus && AcceptsFocus && !HasClass( "disabled" );
		if ( active ) Drag();
		Release( active );
	}

	void Release( bool active )
	{
		_held = false;
		RemoveClass( "dragging" );
		_dirty = true;
		if ( !_dragging ) return;
		_dragging = false;
		var first = _count > 4 ? _count % 4 : 0;
		var last = (_count - 1) % 4;
		var velocity = 0f;
		if ( active && RealTime.Now - _times[last] <= 0.08f && !SuperuserMotion.Calm( this ) )
		{
			velocity = (_samples[last] - _samples[first]) / MathF.Max( 0.001f, _times[last] - _times[first] );
			// Sum of the reference's 0.99 per millisecond geometric decay, in seconds.
			Commit( _grid.Min + (_samples[last] + 0.099f * velocity) * _grid.Range );
		}
		Launch( velocity );
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		if ( !_held && AcceptsFocus && !HasClass( "disabled" ) )
		{
			var value = _grid.Nudge( Value, e.Button.ToLowerInvariant(), e.HasShift );
			if ( !float.IsNaN( value ) )
			{
				e.StopPropagation = true;
				Commit( value );
				Launch( 0f );
				return;
			}
		}
		base.OnButtonTyped( e );
	}

	void Launch( float speed )
	{
		_goal = _grid.Share( Value );
		if ( SuperuserMotion.Calm( this ) ) { Rest( _goal ); return; }
		_damping = 0.8f + 0.1f * MathF.Min( 1f, MathF.Abs( speed ) / 2f );
		_velocity = speed;
		_lastTime = RealTime.Now;
		_moving = true;
		_dirty = true;
	}

	void Rest( float at )
	{
		_goal = at;
		_reading = at;
		_velocity = 0f;
		_trail = 0f;
		_moving = false;
		_dirty = true;
		Show();
	}

	void Show()
	{
		var n = !_moving && !_dragging ? Value : _grid.Min + _reading.Clamp( 0f, 1f ) * _grid.Range;
		var digits = MathF.Round( n * _grid.Scale );
		if ( digits == _shown ) return;
		_shown = digits;
		_figure.Text = _grid.Format( digits == 0f ? 0f : digits / _grid.Scale );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _held )
		{
			if ( !HasFocus || !AcceptsFocus || HasClass( "disabled" ) ) Release( false );
			else Drag();
		}
		if ( _moving ) Advance();
		if ( !_dirty || !IsVisible || Box.Rect.Width <= 0f ) return;
		if ( _ink is null ) MakeTrack();
		Paint();
		_dirty = false;
	}

	void Advance()
	{
		if ( SuperuserMotion.Calm( this ) ) { Rest( _goal ); return; }
		var now = RealTime.Now;
		var dt = MathF.Min( 0.05f, now - _lastTime );
		if ( dt <= 0f ) return;
		_lastTime = now;
		var before = _reading;
		if ( _dragging )
		{
			_reading += (_goal - _reading) * (1f - MathF.Exp( -dt / 0.06f ));
			_velocity = (_reading - before) / dt;
		}
		else
		{
			// Exact damped spring step (mass 1, stiffness 375). Independent of frame rate.
			var decay = _damping * MathF.Sqrt( 375f );
			var frequency = MathF.Sqrt( 375f - decay * decay );
			var envelope = MathF.Exp( -decay * dt );
			var c = MathF.Cos( frequency * dt ) * envelope;
			var s = MathF.Sin( frequency * dt ) * envelope / frequency;
			var distance = before - _goal;
			_reading = _goal + distance * c + (_velocity + decay * distance) * s;
			_velocity = _velocity * c - (decay * _velocity + 375f * distance) * s;
		}
		_trail += ((_reading - before) / dt - _trail) * (1f - MathF.Exp( -dt / 0.05f ));
		if ( MathF.Abs( _goal - _reading ) < 0.0001f && MathF.Abs( _velocity ) < 0.002f && MathF.Abs( _trail ) < 0.002f )
		{
			Rest( _goal );
			return;
		}
		_dirty = true;
		Show();
	}

	Vector2 Point( float angle, float radius )
	{
		return new Vector2( 100f + MathF.Cos( angle * Radians ) * radius, 100f + MathF.Sin( angle * Radians ) * radius );
	}

	// One static layer for the ruler, one reusable bitmap for the moving arc. Both are tinted by SCSS.
	void MakeTrack()
	{
		_ink = new Bitmap( 200, 200, false );
		_ink.SetAntialias( true );
		_ink.Clear( Color.Transparent );
		for ( int i = 0; i <= 40; i++ )
		{
			var major = i % 5 == 0;
			var angle = Start + i * 8f;
			_ink.SetPen( Color.White.WithAlpha( major ? 0.48f : 0.21f ), major ? 1.6f : 1f );
			_ink.DrawLine( Point( angle, major ? 59f : 63f ), Point( angle, 66f ) );
		}
		_ink.SetPen( Color.White.WithAlpha( 0.16f ), 5f );
		_ink.DrawArc( _arc, Start, Sweep );
		_trackTexture = _ink.ToTexture( false );
		_track.Style.BackgroundImage = _trackTexture;
	}

	void Paint()
	{
		_ink.Clear( Color.Transparent );
		var degrees = _reading.Clamp( 0f, 1f ) * Sweep;
		if ( degrees > 0.16f )
		{
			_ink.SetPen( Color.White.WithAlpha( 0.8f ), 5f );
			_ink.DrawArc( _arc, Start, degrees );
		}
		var strength = MathF.Min( 1f, MathF.Abs( _trail ) / 4f );
		var segment = 15f * strength;
		for ( int i = 0; i < 12 && segment >= 0.01f; i++ )
		{
			var a = degrees + (_trail > 0f ? -i - 1 : i) * segment;
			var from = MathF.Max( a, 0f );
			var length = MathF.Min( a + segment, Sweep ) - from;
			if ( length < 0.01f ) break;
			var weight = strength * (1f - i / 12f);
			_ink.SetPen( Color.White.WithAlpha( weight ), 5f + 12f * weight );
			_ink.DrawArc( _arc, Start + from, length );
		}
		var head = Point( Start + degrees, 80f );
		_ink.SetFill( Color.White.WithAlpha( _held ? 0.19f : 0.09f ) );
		_ink.DrawCircle( head, 14.875f );
		_ink.SetFill( Color.White );
		_ink.DrawCircle( head, 8.5f );
		if ( _ringTexture is null )
		{
			_ringTexture = _ink.ToTexture( false );
			_ring.Style.BackgroundImage = _ringTexture;
		}
		else _ringTexture.Update( _ink );
	}

	public override void OnDeleted()
	{
		if ( _track.IsValid ) _track.Style.BackgroundImage = null;
		if ( _ring.IsValid ) _ring.Style.BackgroundImage = null;
		if ( _trackTexture is not null ) _trackTexture.Dispose();
		if ( _ringTexture is not null ) _ringTexture.Dispose();
		if ( _ink is not null ) _ink.Dispose();
		base.OnDeleted();
	}
}
