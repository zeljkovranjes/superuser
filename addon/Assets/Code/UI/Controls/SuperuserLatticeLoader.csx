public sealed class SuperuserLatticeLoader : Sandbox.UI.Panel
{
	Sandbox.UI.Panel[] _cells;
	Sandbox.UI.Label _timer;
	float _start, _step;
	bool _working;
	int _previous = -1, _time = -1;

	// Keep one grid per host across page changes. Settled rows never construct a loader.
	public static void SetBusy( Sandbox.UI.Panel host, bool busy )
	{
		if ( host.HasClass( "lattice-busy" ) == busy ) return;
		host.SetClass( "lattice-busy", busy );
		if ( !busy || host.HasClass( "lattice-ready" ) ) return;
		host.AddClass( "lattice-ready" );
		var loader = host.AddChild( new SuperuserLatticeLoader() );
		loader.AddClass( "lattice-inline" );
		loader.Build( "", "working", 3, "orbit", 90, false, 0 );
	}

	public void Build( string label, string status, int grid, string pattern, int step, bool timer, int elapsed )
	{
		AddClass( "lattice-loader" );
		_working = status == "working";
		if ( _working && !HasClass( "lattice-inline" ) ) AddClass( "lattice-working" );
		_step = step * 0.001f;
		_start = RealTime.Now - elapsed * 0.001f;
		if ( !_working )
		{
			var mark = AddChild( new SuperuserStatusMark( label ) );
			mark.Show( status == "done" ? "done" : "failed", -1f, false );
		}
		else
		{
			var cells = AddChild<Sandbox.UI.Panel>( "lattice" );
			var orbit = pattern == "orbit";
			_cells = new Sandbox.UI.Panel[orbit ? 4 * (grid - 1) : grid * grid];
			for ( var y = 0; y < grid; y++ )
			{
				var row = cells.AddChild<Sandbox.UI.Panel>( "lattice-row" );
				for ( var x = 0; x < grid; x++ )
				{
					var cell = row.AddChild<Sandbox.UI.Panel>( "lattice-cell" );
					var last = grid - 1;
					if ( !orbit ) _cells[y * grid + (y % 2 == 0 ? x : last - x)] = cell;
					else if ( y == 0 ) _cells[x] = cell;
					else if ( x == last ) _cells[last + y] = cell;
					else if ( y == last ) _cells[3 * last - x] = cell;
					else if ( x == 0 ) _cells[4 * last - y] = cell;
				}
			}
		}
		if ( timer ) _timer = AddChild( new Sandbox.UI.Label( "", "call-time" ) );
		Paint( elapsed * 0.001f );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _working && IsVisible ) Paint( RealTime.Now - _start );
	}

	void Paint( float seconds )
	{
		var tenths = (int)(seconds * 10f);
		if ( _timer is not null && _time != tenths )
		{
			_time = tenths;
			_timer.Text = (tenths / 10) + "." + (tenths % 10) + "s";
		}
		if ( !_working ) return;
		var slot = (int)(seconds / _step) % _cells.Length;
		if ( slot == _previous || _previous >= 0 && SuperuserMotion.Calm( this ) ) return;
		_previous = slot;
		for ( int i = 0; i < _cells.Length; i++ )
		{
			var distance = (slot - i + _cells.Length) % _cells.Length;
			_cells[i].SetClass( "lead", distance == 0 );
			_cells[i].SetClass( "trail", distance == 1 || distance == 2 );
		}
	}
}
