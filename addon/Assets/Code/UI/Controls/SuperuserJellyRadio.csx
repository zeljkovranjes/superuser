/// <summary>One keyboard stop for a row of choices. A pick pushes its neighbours aside without reflowing the row.</summary>
public sealed class SuperuserJellyRadio : Sandbox.UI.Panel
{
	List<string> _values = new List<string>();
	List<Sandbox.UI.Panel> _chips = new List<Sandbox.UI.Panel>();
	int _index;
	float _width;
	float _selectedWidth;
	// Three independent spring channels per chip: displacement, horizontal scale and vertical scale.
	float[] _position;
	float[] _velocity;
	float[] _target;
	float[] _delay;
	bool _moving;
	float _last;

	public string Value { get; private set; } = "";
	public System.Action<string> Changed { get; set; }

	public void Build( string options, string value, bool disabled )
	{
		var names = new List<string>();
		foreach ( var raw in (options ?? "").Split( ',' ) )
		{
			var name = raw.Trim();
			if ( name == "" || names.Contains( name ) ) continue;
			names.Add( name );
			if ( names.Count == 12 ) break;
		}
		Choices( names, names, value, disabled );
	}

	public void Choices( List<string> values, List<string> labels, string value, bool disabled )
	{
		AddClass( "superuser-jelly-radio" );
		SetClass( "disabled", disabled );
		for ( int i = 0; i < values.Count; i++ )
		{
			var chip = AddChild<Sandbox.UI.Panel>( "jelly-chip" );
			var skin = chip.AddChild<Sandbox.UI.Panel>( "jelly-skin" );
			SuperuserText.Clip( skin.AddChild( new Sandbox.UI.Label( labels[i], "jelly-label" ) ) );
			Bind( chip, i );
			_values.Add( values[i] );
			_chips.Add( chip );
		}
		AcceptsFocus = !disabled && _chips.Count > 0;
		if ( _chips.Count == 0 ) return;
		_index = Math.Max( 0, _values.IndexOf( (value ?? "").Trim() ) );
		Value = _values[_index];
		_chips[_index].AddClass( "selected" );
		_position = new float[_chips.Count * 3];
		_velocity = new float[_position.Length];
		_target = new float[_position.Length];
		_delay = new float[_position.Length];
	}

	void Bind( Sandbox.UI.Panel chip, int index )
	{
		System.Action pick = () => { Focus(); Pick( index ); };
		chip.AddEventListener( "onclick", pick );
	}

	void Pick( int index )
	{
		if ( !AcceptsFocus || HasClass( "disabled" ) || index == _index ) return;
		Set( _values[index], true );
	}

	public void Set( string value, bool notify )
	{
		var index = _values.IndexOf( value );
		if ( index < 0 || index == _index ) return;
		_chips[_index].RemoveClass( "selected" );
		_index = index;
		_chips[index].AddClass( "selected" );
		Value = value;
		if ( _width > 0f ) Apply( !SuperuserMotion.Calm( this ) );
		var changed = Changed;
		if ( notify && changed is not null ) changed( value );
	}

	void Apply( bool animate )
	{
		_selectedWidth = _chips[_index].Box.Rect.Width * ScaleFromScreen;
		var push = _selectedWidth * 0.1f + 6f;
		for ( var i = 0; i < _chips.Count; i++ )
		{
			var far = Math.Abs( i - _index );
			var at = i * 3;
			// A quick second pick redirects a moving chip immediately, preserving its velocity.
			var moving = _moving && (_position[at] != _target[at] || _position[at + 1] != _target[at + 1] || _position[at + 2] != _target[at + 2]);
			var delay = moving ? 0f : far * 0.022f;
			_delay[at] = delay;
			_delay[at + 1] = delay;
			_delay[at + 2] = delay + 0.032f;
			_target[at] = i == _index ? 0f : (i < _index ? -push : push) * (far < 2 ? 1f : 0.72f);
			_target[at + 1] = far == 0 ? 1.2f : 1f - 0.05f / far;
			_target[at + 2] = _target[at + 1];
			if ( animate ) continue;
			for ( var j = at; j < at + 3; j++ )
			{
				_position[j] = _target[j];
				_velocity[j] = 0f;
			}
			Paint( i );
		}
		_moving = animate;
		if ( animate ) _last = RealTime.Now;
	}

	void Paint( int index )
	{
		var at = index * 3;
		var dx = SuperuserArgumentParser.Format( Math.Round( (double)_position[at], 2 ) );
		var sx = SuperuserArgumentParser.Format( Math.Round( (double)_position[at + 1], 3 ) );
		var sy = SuperuserArgumentParser.Format( Math.Round( (double)_position[at + 2], 3 ) );
		_chips[index].Style.Set( "transform", "translateX(" + dx + "px) scaleX(" + sx + ") scaleY(" + sy + ")" );
	}

	// Exact underdamped spring step. The motion stays stable across long frames and interrupted picks.
	bool Spring( int at, float dt, float stiffness, float mass, float damping )
	{
		var displacement = _position[at] - _target[at];
		var speed = _velocity[at];
		if ( displacement == 0f && speed == 0f ) return false;
		var wait = _delay[at];
		_delay[at] = MathF.Max( 0f, wait - dt );
		dt -= wait;
		if ( dt <= 0f ) return true;
		var frequency = stiffness / mass;
		var decay = damping * MathF.Sqrt( frequency );
		var wave = MathF.Sqrt( frequency - decay * decay );
		var fade = MathF.Exp( -decay * dt );
		var cos = fade * MathF.Cos( wave * dt );
		var sin = fade * MathF.Sin( wave * dt ) / wave;
		var offset = displacement * cos + (speed + decay * displacement) * sin;
		var velocity = speed * cos - (decay * speed + frequency * displacement) * sin;
		var epsilon = at % 3 == 0 ? 0.01f : 0.0002f;
		var done = MathF.Abs( offset ) < epsilon && MathF.Abs( velocity ) < epsilon * 20f;
		_position[at] = done ? _target[at] : _target[at] + offset;
		_velocity[at] = done ? 0f : velocity;
		return !done;
	}

	public override void Tick()
	{
		base.Tick();
		if ( _chips.Count == 0 ) return;
		var width = Box.Rect.Width * ScaleFromScreen;
		if ( width <= 0f ) return;
		if ( width != _width )
		{
			_width = width;
			var widest = 0f;
			foreach ( var chip in _chips ) widest = MathF.Max( widest, chip.Box.Rect.Width * ScaleFromScreen );
			var room = Sandbox.UI.Length.Pixels( MathF.Ceiling( widest * 0.13f ) + 8f );
			Style.PaddingLeft = room;
			Style.PaddingRight = room;
			Apply( false );
			return;
		}
		if ( _selectedWidth != _chips[_index].Box.Rect.Width * ScaleFromScreen || _moving && SuperuserMotion.Calm( this ) )
		{
			Apply( false );
			return;
		}
		if ( !_moving ) return;
		var now = RealTime.Now;
		var dt = now - _last;
		if ( dt <= 0f ) return;
		_last = now;
		_moving = false;
		for ( var i = 0; i < _chips.Count; i++ )
		{
			var at = i * 3;
			var x = _position[at];
			var sx = _position[at + 1];
			var sy = _position[at + 2];
			var k = 580f * (1f - 0.12f * Math.Min( 3, Math.Abs( i - _index ) ));
			if ( Spring( at, dt, k, 0.9f, 0.75f ) ) _moving = true;
			if ( Spring( at + 1, dt, k * 1.24f, 0.8f, 0.45f ) ) _moving = true;
			if ( Spring( at + 2, dt, k * 0.86f, 0.95f, 0.75f ) ) _moving = true;
			if ( x != _position[at] || sx != _position[at + 1] || sy != _position[at + 2] ) Paint( i );
		}
	}

	public override void OnButtonTyped( Sandbox.UI.ButtonEvent e )
	{
		if ( !AcceptsFocus ) { base.OnButtonTyped( e ); return; }
		var key = e.Button.ToLowerInvariant();
		var n = _chips.Count;
		var next = _index;
		if ( key == "right" || key == "down" ) next = (_index + 1) % n;
		else if ( key == "left" || key == "up" ) next = (_index + n - 1) % n;
		else if ( key == "home" ) next = 0;
		else if ( key == "end" ) next = n - 1;
		else if ( key != "space" && key != "enter" && key != "pad_enter" ) { base.OnButtonTyped( e ); return; }
		e.StopPropagation = true;
		Pick( next );
	}
}
