/// <summary>Engine-free counterpart to one player plus 31 or 63 stand-ins, seen by a second player.
/// Use real retained GUI nodes and projected panel coordinates, not camera, renderer or physics timings.</summary>
public sealed class SBFollowBench : SBHost
{
	SBGuiTemplates _templates;
	SBGuiState _state = new SBGuiState();
	Dictionary<string, SBPublicCell> _cells = new Dictionary<string, SBPublicCell>();
	SBFollowOptions _options;
	public override SBPublicCell Cell( string id, string key ) => _cells[id];
	SBFollowBudget _budget = new SBFollowBudget();
	SBFollowSelection _selection = new SBFollowSelection();
	SBFollowSight _sight = new SBFollowSight();
	int[] _tickets, _checks, _offers, _rank;
	int _field, _fps, _mode;
	bool[] _visible;
	SBFollowProjection[] _points;
	SBGuiRun[] _runs;
	int[] _since, _updated;
	string[] _values = new string[512];
	string[] _ids;
	int _limit, _frame;
	public int Placed, Updates, Oldest, Created, Traces, NearAgeMs, AimAgeMs, FarAgeMs;
	public long Movement, Jobs, Peak, Selection, Sight, Dispatch;
	public bool Wrong;

	public SBFollowBench( int limit, int fps, int mode )
	{
		_limit = limit;
		_fps = fps;
		_field = limit <= 32 ? 32 : 64;
		_mode = mode;
		_visible = new bool[_field];
		_checks = new int[_field];
		_offers = new int[_field];
		_rank = new int[_field];
		_points = new SBFollowProjection[_field + 1];
		_runs = new SBGuiRun[_field];
		_ids = new string[_field];
		_since = new int[_field];
		_updated = new int[_field];
		_tickets = new int[_field];
		var program = SBCompiler.Compile( "module \"followbench\" {} gui.surface(\"plate\",layer:\"nameplate\",width:1,height:1) "
			+ "on(\"gui.open\")(s){gui.template(\"plate\")} on(\"gui.render\")(s){gui.follow(\"head\",offscreen:true,limit:" + limit + ") "
			+ "gui.line(5,-5,29,-30,1,\"#ffffff\",\"leg\") gui.text(\"{value}\",\"\",\"value\") gui.bind(\"followbench:frame\")}" );
		var surface = program.Gui.Surfaces["plate"];
		_templates = new SBGuiTemplates( program, null );
		for ( int i = 0; i < _values.Length; i++ ) _values[i] = "frame " + i;
		for ( int i = 0; i <= _field; i++ )
		{
			_points[i] = new SBFollowProjection();
			if ( i == _field ) break;
			_ids[i] = (76561198000000001L + i).ToString();
			_since[i] = 1;
			_cells.Add( _ids[i], new SBPublicCell() );
			_runs[i] = new SBGuiRun( program, surface, _state, this ) { Templates = _templates };
			_points[i].Bind( _runs[i], _ids[i] );
		}
		// Warm only the design, not a single measured panel. Build slices depend on the host's timer.
		var seed = new SBGuiRun( program, surface, _state, this ) { Templates = _templates, Subject = _ids[0], Projected = _points[0] };
		for ( int slice = 1; slice <= 128 && seed.Pending; slice++ ) seed.Render( -200 + slice );
		_options = _templates.Uniform( surface );
		if ( _options is null ) throw new Exception( "The shared follow template did not finish compiling." );
		for ( int i = 0; i <= _field; i++ )
		{
			if ( !_options.Allows( i == _field, i == _field, false, i == 12 ) ) continue;
			_points[i].Locate( 70f + i % 16 * 110f, 280f + i / 16 * 185f, 1920f, 1080f, 95f + 2f * i, true, i == 12, _options );
		}
		if ( _points[_field].Available ) throw new Exception( "The viewer was included in the visible field." );
	}

	public void Step( bool busy )
	{
		_frame++;
		var changing = _mode == 2;
		var walking = _mode != 0;
		if ( changing || _frame == 1 )
		{
			_state.Revision++;
			for ( int i = 0; i < _field; i++ ) _cells[_ids[i]].Set( _values[_frame] );
		}
		var started = DateTime.UtcNow.Ticks;
		_budget.Begin();
		var now = (double)_frame / _fps;
		var delta = 1f / _fps;
		var cadence = SBFollowBudget.Cadence( 1.0 / _fps );
		var changed = false;
		var due = 0;
		var offers = 0;
		var shift = _frame % 24 == 0 ? -23f : 1f;
		var travel = shift * 0.1f;
		for ( int i = 0; i < _field; i++ )
		{
			var p = _points[i];
			var distance = p.Distance + (walking ? travel : 0f);
			if ( distance > _options.Far ) { p.Forget(); changed = true; continue; }
			if ( walking ) p.Locate( p.X + shift, p.Y, 1920f, 1080f, distance, true, p.Aimed, _options );
			if ( now >= p.MustCheck || now >= p.NextCheck && (_frame + i) % 3 == 0 && p.Wants( true, !walking, now ) ) _checks[due++] = i;
			if ( !_visible[i] || p.Fading )
			{
				var show = p.Step( _options, true, delta );
				if ( show != _visible[i] ) { _visible[i] = show; changed = true; }
			}
			if ( changing && (_frame >= p.NextValue || now >= p.ValueBy) && _rank[i] != 0 ) _offers[offers++] = i;
		}
		var sightStart = DateTime.UtcNow.Ticks;
		var traces = 0;
		var expiring = 0;
		var cutoff = now + SBFollowSight.Tolerance;
		_sight.Begin( 1.0 / _fps );
		for ( int j = 0; j < due; j++ )
		{
			var i = _checks[j];
			var p = _points[i];
			var shown = _rank[i] != 0 && _updated[i] != 0;
			if ( cutoff >= p.RefreshBy && p.Traced )
			{
				if ( now > p.Expires ) _tickets[expiring++] = i;
				if ( shown && p.Clear ) { _sight.Reserve( p.CheckedFrame ); continue; }
			}
			_sight.Offer( shown, p.CheckedFrame );
		}
		while ( true )
		{
			// Five microseconds per modeled ray; no fake physics cost in the CPU timings.
			var next = _sight.Take( traces * 50L );
			if ( next < 0 ) break;
			_points[_checks[next]].Sight( true, now, _frame );
			traces++;
		}
		for ( int i = 0; i < expiring; i++ )
		{
			var id = _tickets[i];
			if ( !_sight.Expire( _points[id], now, false, _rank[id] != 0 && _updated[id] != 0 ) ) continue;
			_visible[id] = false;
			changed = true;
		}
		var sorted = DateTime.UtcNow.Ticks;
		var rank = _selection.Due( now, changed, walking );
		if ( rank && !changed && !_selection.Crowded )
		{
			rank = false;
			var previous = 0f;
			for ( int i = 0; i < _selection.Count; i++ )
			{
				var distance = _points[_selection.Index[i]].Distance;
				if ( distance < previous ) { rank = true; break; }
				previous = distance;
			}
		}
		if ( rank )
		{
			_selection.Begin();
			for ( int i = 0; i < _field; i++ )
			{
				_rank[i] = 0;
				if ( _visible[i] ) _selection.Offer( i, _points[i].Distance, 1, _limit );
			}
			_selection.Finish();
			for ( int i = 0; i < _selection.Count; i++ )
			{
				var id = _selection.Index[i];
				_rank[id] = i + 1;
				_points[id].Select( i );
			}
		}
		var placed = DateTime.UtcNow.Ticks;
		var period = SBFollowBudget.Period( _selection.Count, cadence );
		var scan = rank || Created < _selection.Count;
		var candidates = scan ? _selection.Count : offers;
		for ( int i = 0; i < candidates; i++ )
		{
			var id = scan ? _selection.Index[i] : _offers[i];
			var build = _updated[id] == 0;
			var point = _points[id];
			if ( scan && !build && (!changing || _frame < point.NextValue && now < point.ValueBy) ) continue;
			if ( !build && point.Combat && now >= point.ValueBy ) _budget.Require();
			else _budget.Offer( _since[id], point.Distance, point.Aimed, build, false, !build && point.Combat );
			_tickets[_budget.Count - 1] = id;
		}
		var jobs = DateTime.UtcNow.Ticks;
		while ( true )
		{
			var next = _budget.Take( busy ? SBFollowBudget.NormalTicks : 0, false );
			if ( next < 0 ) break;
			var id = _tickets[next];
			var run = _runs[id];
			if ( !run.Render( _frame ) || run.TotalSteps != 0 ) Wrong = true;
			if ( run.Renders == 1 ) Created++;
			_points[id].Applied( _frame, period, cadence, now );
			_since[id] = _frame + 1;
			_updated[id] = changing ? _frame : 1;
		}
		var finished = DateTime.UtcNow.Ticks;
		Traces = Math.Max( traces, Traces );
		Placed = 0;
		for ( int i = 0; i < _selection.Count; i++ )
		{
			var id = _selection.Index[i];
			var point = _points[id];
			var run = _runs[id];
			if ( !point.Placed( run ) ) continue;
			if ( id >= _limit || run.Subject != _ids[id] || point.X < 0 || point.X >= point.Width || point.Y < 0 || point.Y >= point.Height
				|| point.Alpha <= 0 || run.Tree.Ordered.Count != 2 || run.Tree.Nodes["value"].Text != _values[_updated[id]] ) Wrong = true;
			Placed++;
			if ( _frame <= 40 ) continue;
			if ( run.Tree.Nodes["value"].Text == _values[_frame] ) Updates++;
			if ( !changing || busy ) continue;
			var age = _frame - _updated[id];
			Oldest = Math.Max( Oldest, age );
			var ms = (int)Math.Round( age * 1000.0 / _fps );
			if ( point.Aimed ) AimAgeMs = Math.Max( AimAgeMs, ms );
			if ( i < 8 ) NearAgeMs = Math.Max( NearAgeMs, ms );
			else FarAgeMs = Math.Max( FarAgeMs, ms );
		}
		if ( (traces - 1) * 50L >= _sight.Ticks || _sight.UncheckedHides != 0 || _budget.Builds > 2 || _frame > 40 && Placed != _limit || NearAgeMs > 100 || AimAgeMs > 100 ) Wrong = true;
		if ( _frame <= 40 ) return;
		Movement += sightStart - started;
		Sight += sorted - sightStart;
		Selection += placed - sorted;
		Dispatch += jobs - placed;
		Jobs += finished - jobs;
		Peak = Math.Max( Peak, finished - started );
	}

	public void Removal( List<string> failures )
	{
		var run = _runs[8];
		var point = _points[8];
		var label = run.Tree.Nodes["value"];
		var line = run.Tree.Nodes["leg"];
		var last = label.Text;
		var x = point.X;
		Step( true );
		if ( point.X == x || label.Text != last || Placed != _limit || _budget.Served != 0 ) failures.Add( "An exhausted frame blocked motion, blinked or updated content." );
		if ( point.Keep( true, true, true ) || point.Placed( run ) || point.Read( "distance" ) != "" ) failures.Add( "A vanished tag survived a busy frame." );
		var next = new SBFollowProjection();
		next.Bind( run, _ids[1] );
		if ( next.Placed( run ) || run.Projected != next || !run.Dirty ) failures.Add( "Rebinding exposed the old subject." );
		next.Locate( 60f, 250f, 1920f, 1080f, 150f, true, false, _options );
		next.Sight( true, 2, 120 );
		next.Step( _options, true, 0.02f );
		_cells[_ids[1]].Set( "new" );
		if ( next.Placed( run ) ) failures.Add( "Placement resumed before a new subject was fully bound." );
		if ( !run.Render( ++_frame ) || !next.Placed( run ) || run.Tree.Nodes["value"].Text != "new" || run.Tree.Nodes["leg"].Serial != line.Serial
			|| _templates.Builds != 1 ) failures.Add( "A new subject could not reuse the existing panel, line and template." );
		var neighbor = _runs[2];
		var neighborText = neighbor.Tree.Nodes["value"].Text;
		_cells[_ids[1]].Clear();
		run.Dirty = true;
		_frame++;
		_budget.Begin();
		_budget.Offer( 1, 50f, false, true, false );
		_budget.Require();
		_budget.Offer( 2, 100f, false, true, false );
		if ( _budget.Take( 99999, true ) != 1 || !run.Render( _frame ) || run.Tree.Nodes["value"].Text == "new" || run.TotalSteps != 0
			|| !next.Placed( run ) || !_points[2].Placed( neighbor ) || neighbor.Tree.Nodes["value"].Text != neighborText || _budget.Builds != 0
			|| _budget.Take( 0, false ) < 0 || _budget.Take( 0, false ) < 0 || _budget.Builds != 2 )
			failures.Add( "A withdrawn value survived the frame, disturbed another label or consumed a build." );
	}
}

public static class SBFollowScheduleTests
{
	// The benchmark times multiple refresh rates with up to 64 projections and real retained-node binding.
	public const int Budget = 100000000;
	static SBFollowBench Measure( int limit, int frames, int fps, int mode )
	{
		var data = new SBFollowBench( limit, fps, mode );
		for ( int i = 0; i < frames + 40; i++ ) data.Step( false );
		return data;
	}

	public static string Benchmark()
	{
		var report = "";
		foreach ( var limit in new int[] { 16, 32, 64 } )
		foreach ( var fps in new int[] { 20, 60, 200 } )
		{
			if ( limit < 64 && fps != 60 ) continue;
			for ( int mode = 0; mode < 3; mode++ )
			{
				var data = Measure( limit, 120, fps, mode );
				if ( data.Wrong ) throw new Exception( "Lost a projected label at " + fps + " FPS." );
				report += "fps=" + fps + " mode=" + mode + " placed=" + data.Placed + " updates=" + data.Updates
					+ " aim/near/far(ms)=" + data.AimAgeMs + "/" + data.NearAgeMs + "/" + data.FarAgeMs
					+ " motion=" + data.Movement / 1200.0 + " sight=" + data.Sight / 1200.0
					+ " select=" + data.Selection / 1200.0 + " queue=" + data.Dispatch / 1200.0 + " bind=" + data.Jobs / 1200.0
					+ " us=" + (data.Movement + data.Sight + data.Selection + data.Dispatch + data.Jobs) / 1200.0 + " peak=" + data.Peak / 10.0 + "\n";
			}
		}
		return report;
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var q = new SBFollowBudget();
		q.Begin();
		q.Offer( 1, 200f, false, false, false );
		q.Offer( 19, 90f, false, false, false );
		q.Offer( 20, 80f, false, false, false );
		q.Offer( 20, 190f, true, false, false );
		if ( q.Take( 0, false ) != 3 || q.Take( 100, false ) != 2 || q.Take( 200, false ) != 0 || q.Take( 12000, false ) != -1 )
			failures.Add( "Lost aimed, nearest, longest-waiting priority or elapsed-time cutoff." );
		q.Begin();
		q.Offer( 1, 10f, true, true, true );
		q.Offer( 2, 15f, false, true, false );
		q.Offer( 2, 20f, false, true, false );
		q.Offer( 2, 25f, false, true, false );
		if ( q.Take( 0, true ) != 1 || q.Take( 12001, true ) != 2 || q.Take( 12002, false ) != -1 ) failures.Add( "Full frame executed a script or built too many trees." );
		q = new SBFollowBudget();
		q.Begin();
		q.Offer( 1, 400f, false, false, false );
		for ( int i = 0; i < 8; i++ ) q.Offer( 20, i + 30f, false, false, false, true );
		q.Offer( 20, 500f, true, false, false, true );
		if ( q.Take( 0, false ) != 9 ) failures.Add( "The aimed subject lost priority to older distant data." );
		for ( int i = 0; i < 8; i++ )
			if ( q.Take( 1000 + 1000 * i, false ) != i + 1 ) failures.Add( "A near update was capped by count instead of time." );
		if ( q.Take( SBFollowBudget.NormalTicks, false ) != -1 ) failures.Add( "The far field exceeded the work deadline." );
		var close = new SBFollowProjection { Rank = 7 };
		var far = new SBFollowProjection { Rank = 8 };
		close.Applied( 20, 24, 6, 1 );
		far.Applied( 20, 24, 6, 1 );
		q.Begin();
		q.Offer( 1, 110f, false, false, false );
		if ( close.Combat && 1.1 >= close.ValueBy ) q.Require();
		if ( far.Combat || q.Take( SBFollowBudget.NormalTicks, true ) != 1 || q.Take( SBFollowBudget.NormalTicks, true ) != -1 )
			failures.Add( "An ordinary refresh displaced the eighth player's last frame before 100 ms." );
		far.Select( 1 );
		if ( far.NextValue > 23 ) failures.Add( "A new near target inherited a distant refresh slot." );
		far.Select( 13 );
		far.Aimed = true;
		if ( !far.Combat ) failures.Add( "A distant aimed player did not receive the combat deadline." );
		var ages = new int[SBFollowOptions.Maximum];
		for ( int i = 1; i <= 3 * ages.Length; i++ )
		{
			q.Begin();
			for ( int j = 0; j < ages.Length; j++ ) q.Offer( ages[j], 10f + j, j == 0, false, false, j < 8 );
			ages[q.Take( 0, false )] = i;
		}
		foreach ( var last in ages ) if ( last == 0 ) failures.Add( "Continuous aim starved a distant subject when only one job fit." );
		for ( int limit = 16; limit <= SBFollowOptions.Maximum; limit *= 2 )
		{
			var data = Measure( limit, 60, 60, 2 );
			if ( data.Wrong || data.Placed != limit || data.Created != limit || data.Updates < 240 || data.Oldest > limit * 3 / 8 || data.Traces <= 6 )
				failures.Add( "Visible frame budget, reuse or staleness failed for limit " + limit + ": " + data.Placed + "/" + data.Created + "/" + data.Updates + "/" + data.Oldest );
			data.Removal( failures );
		}
		foreach ( var fps in new int[] { 20, 200 } )
		{
			var field = Measure( 64, 10, fps, 2 );
			if ( field.Wrong || field.Placed != 64 || field.Updates < 40 ) failures.Add( "Visible tags starved new players at " + fps + " FPS." );
		}
		return failures;
	}
}
