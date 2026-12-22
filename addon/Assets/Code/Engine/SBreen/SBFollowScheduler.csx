/// <summary>One queue per client. Membership is checked before dispatch; camera-dependent placement
/// runs once in pre-render. Optional work never delays an expired sight result or a withdrawn value.</summary>
public sealed class SBFollowScheduler
{
	public SBFollowRoster Roster = new SBFollowRoster();
	public int Frame, Placed, Updates, Traces;
	public int Cadence;
	double _near, _aim, _far;
	public int NearAgeMs => (int)Math.Round( (Now - _near) * 1000 );
	public int AimAgeMs => (int)Math.Round( (Now - _aim) * 1000 );
	public int FarAgeMs => (int)Math.Round( (Now - _far) * 1000 );
	public long MoveTicks, SightTicks, WorkTicks;
	public int Builds => _budget.Builds;
	public int UncheckedHides => _sight.UncheckedHides;
	public bool Ordered
	{
		get
		{
			foreach ( var set in _sets ) if ( set.Frame == Frame && !set.Ordered() ) return false;
			return true;
		}
	}
	public double Now;
	double _due;
	SBFollowBudget _budget = new SBFollowBudget();
	SBFollowAnchor[] _jobs = new SBFollowAnchor[SBFollowBudget.Capacity];
	SBFollowSight _sight = new SBFollowSight();
	List<SBFollowAnchor> _checks = new List<SBFollowAnchor>();
	List<SBFollowAnchor> _expiring = new List<SBFollowAnchor>();
	List<SBFollowSet> _sets = new List<SBFollowSet>();
	Sandbox.UI.Panel _root;
	SBFollowScreen _screen;
	SBGuiFrame _frame;

	public void Clear()
	{
		_sets.Clear();
		_root = null;
		Roster.Clear();
		if ( _screen.IsValid() ) _screen.GameObject.Destroy();
		_screen = null;
	}

	public void Begin()
	{
		_sets.Clear();
		_root = null;
		Frame++;
		_budget.Begin();
		Placed = Updates = Traces = 0;
		_sight.UncheckedHides = 0;
		_near = _aim = _far = Now;
		MoveTicks = SightTicks = WorkTicks = 0;
	}

	public void Queue( SBFollowSet set ) => _sets.Add( set );

	public void Run( Sandbox.UI.Panel root, double now, SBGuiFrame frame )
	{
		if ( _sets.Count == 0 )
		{
			if ( Roster.Host is not null || _screen is not null ) Clear();
			return;
		}
		if ( !_screen.IsValid() ) _screen = SBFollowScreen.Create( _sets[0].App.Hub );
		_root = root;
		_frame = frame;
	}

	public void Draw( Sandbox.UI.Panel root )
	{
		if ( _root is null || _root != root ) return;
		_root = null;
		if ( !_screen.IsValid() || !_screen.Ready ) return;
		root = _screen.Panel;
		var now = RealTime.NowDouble;
		var elapsed = Now == 0 ? 1.0 / 60 : now - Now;
		Cadence = SBFollowBudget.Cadence( elapsed );
		_sight.Begin( elapsed );
		Now = now;
		_due = now + SBFollowSight.Tolerance;
		_near = _aim = _far = now;
		for ( int i = 0; i < _sets.Count; i++ )
		{
			var set = _sets[i];
			if ( set.Frame != Frame || set.App.Failed ) continue;
			try
			{
				if ( set.App.Blocked ) set.Suspend();
				else set.Draw( root, now );
			}
			catch ( Exception error ) { set.App.Fail( error ); }
		}
		CheckSight();
		Service( root, now );
	}

	public void Age( SBFollowProjection point )
	{
		if ( point.PendingAt < 0 ) return;
		if ( point.Aimed && point.PendingAt < _aim ) _aim = point.PendingAt;
		if ( point.Rank < SBFollowBudget.CloseCount )
		{
			if ( point.PendingAt < _near ) _near = point.PendingAt;
		}
		else if ( point.PendingAt < _far ) _far = point.PendingAt;
	}

	public void Offer( SBFollowAnchor item, bool build, bool script )
	{
		if ( item.Waiting == 0 ) item.Waiting = Frame;
		_jobs[_budget.Count] = item;
		if ( item.Withdrawn || !script && !build && item.Projection.Combat && Now >= item.Projection.ValueBy ) _budget.Require();
		else _budget.Offer( item.Waiting, item.Distance, item.Actor.Aimed, build, script, !build && item.Projection.Combat );
	}

	public void Sight( SBFollowAnchor item )
	{
		var point = item.Projection;
		_checks.Add( item );
		var shown = item.Shown;
		if ( _due >= point.RefreshBy && point.Traced )
		{
			if ( Now > point.Expires ) _expiring.Add( item );
			if ( shown && point.Clear ) { _sight.Reserve( point.CheckedFrame ); return; }
		}
		_sight.Offer( shown, point.CheckedFrame );
	}

	void CheckSight()
	{
		if ( _checks.Count == 0 ) return;
		var start = DateTime.UtcNow.Ticks;
		var slot = _sight.Take( 0 );
		while ( slot >= 0 )
		{
			var item = _checks[slot];
			if ( !item.Set.App.Failed && item.Projection.Available )
			{
				try { item.Trace(); }
				catch ( Exception error ) { item.Set.App.Fail( error ); }
				Traces++;
			}
			slot = _sight.Take( DateTime.UtcNow.Ticks - start );
		}
		foreach ( var item in _expiring ) item.Expire( _sight );
		_expiring.Clear();
		_checks.Clear();
		SightTicks += DateTime.UtcNow.Ticks - start;
	}

	void Service( Sandbox.UI.Panel root, double now )
	{
		if ( _budget.Count == 0 ) return;
		var start = DateTime.UtcNow.Ticks;
		// Reserve a first grant even on a crowded frame; wall checks and placement can't be deferred.
		var prior = Math.Min( MoveTicks + SightTicks, SBFollowBudget.NormalTicks - 1 );
		while ( true )
		{
			var slot = _budget.Take( prior + WorkTicks, _frame.Full );
			if ( slot < 0 ) break;
			var item = _jobs[slot];
			var app = item.Set.App;
			if ( !app.Failed && !app.Blocked && item.Drawing && item.Actor.Active )
			{
				var before = RealTime.NowDouble;
				try
				{
					if ( item.Mount is null ) item.Set.Attach( item, root );
					var mount = item.Mount;
					var steps = mount.Run.TotalSteps;
					item.Waiting = 0;
					mount.Tick( root, now );
					app.Charge( before, mount.Run.TotalSteps - steps );
				}
				catch ( Exception error ) { app.TemplateError( item.Mount, error ); }
			}
			WorkTicks = DateTime.UtcNow.Ticks - start;
		}
		for ( int i = 0; i < _budget.Count; i++ )
		{
			var item = _jobs[i];
			if ( item.Shown ) Age( item.Projection );
			_jobs[i] = null;
		}
		WorkTicks = DateTime.UtcNow.Ticks - start;
	}
}
