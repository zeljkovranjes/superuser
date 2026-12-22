/// <summary>Exercise the actual age ordering, elapsed-time grants and fail-closed expiry. The
/// simulated five-microsecond ray models throughput only; it does not time the engine's physics.</summary>
public static class SBFollowSightTests
{
	// Three independent two-second runs plus overload, with 64 projections per simulated frame.
	public const int Budget = 100000000;

	static string Field( int fps, List<string> failures )
	{
		var policy = new SBFollowOptions();
		var sight = new SBFollowSight();
		var field = new SBFollowProjection[64];
		var ids = new int[64];
		var count = 0;
		var oldest = 0;
		long ticks = 0;
		for ( int i = 0; i < field.Length; i++ )
		{
			var p = new SBFollowProjection();
			p.Locate( 20f + 10f * i, 250f, 1920f, 1080f, 120f, true, false, policy );
			p.Sight( true, 0, 0 );
			p.Step( policy, true, 1f );
			field[i] = p;
		}
		for ( int frame = 1; frame <= fps * 2; frame++ )
		{
			var now = (double)frame / fps;
			var cutoff = now + SBFollowSight.Tolerance;
			var offered = 0;
			var spent = 0L;
			var start = DateTime.UtcNow.Ticks;
			sight.Begin( 1.0 / fps );
			for ( int i = 0; i < field.Length; i++ )
			{
				var point = field[i];
				if ( !point.Wants( (i + frame) % 3 == 0, false, now ) ) continue;
				ids[offered++] = i;
				if ( cutoff >= point.RefreshBy && point.Clear && point.Alpha > 0f ) sight.Reserve( point.CheckedFrame );
				else sight.Offer( point.Alpha > 0f, point.CheckedFrame );
			}
			while ( true )
			{
				var slot = sight.Take( spent );
				if ( slot < 0 ) break;
				field[ids[slot]].Sight( true, now, frame );
				spent += 50L;
				if ( frame > fps ) count++;
			}
			if ( frame > fps ) ticks += DateTime.UtcNow.Ticks - start;
			foreach ( var point in field )
			{
				if ( sight.Expire( point, now, false, true ) || point.Alpha == 0f ) throw new Exception( "Sight check starved at " + fps + " FPS." );
				oldest = Math.Max( oldest, frame - point.CheckedFrame );
			}
		}
		// A late check is not a negative result. Only a complete stall for more than half
		// a second may hide a previously clear tag without checking it.
		var stalled = field[0];
		stalled.Sight( true, 0, 0 );
		for ( int i = 1; i <= fps / 2; i++ )
			if ( sight.Expire( stalled, (double)i / fps, false, true ) || stalled.Alpha == 0f || sight.UncheckedHides != 0 ) failures.Add( "A delayed check blinked." );
		if ( !sight.Expire( stalled, 0.501, false, true ) || stalled.Read( "clear" ) != "" || stalled.Alpha != 0f || stalled.Step( policy, true, 0.1f )
			|| sight.UncheckedHides != 1 || sight.Expire( stalled, 0.51, false, false ) )
			failures.Add( "A stopped wall checker did not retire the visible subject exactly once at " + fps + " FPS." );
		var delay = Overload( field, ids, fps, policy, failures );
		return "fps=" + fps + " checks/s=" + count + " maxAgeMs=" + oldest * 1000.0 / fps + " budgetUs=" + sight.Ticks / 10.0
			+ " sampleQueueUs=" + ticks / (10.0 * fps) + " modelRayUs=" + count * 5.0 / fps + " overloadedWallMs=" + delay + "\n";
	}

	static double Overload( SBFollowProjection[] field, int[] ids, int fps, SBFollowOptions policy, List<string> failures )
	{
		var sight = new SBFollowSight();
		for ( int i = 0; i < field.Length; i++ )
		{
			field[i].Sight( true, 0, 0 );
			field[i].Step( policy, true, 1f );
		}
		// Exhaust every normal time slice after a single ray. Keep the first 32 clear,
		// put a wall in front of the other 32 after a full second.
		var last = 0;
		for ( int frame = 1; frame <= fps + fps / 5; frame++ )
		{
			var now = (double)frame / fps;
			var cutoff = now + SBFollowSight.Tolerance;
			sight.Begin( 1.0 / fps );
			var offered = 0;
			for ( int i = 0; i < field.Length; i++ )
			{
				var point = field[i];
				if ( !point.Wants( (i + frame) % 3 == 0, true, now ) ) continue;
				ids[offered++] = i;
				if ( cutoff >= point.RefreshBy && point.Clear && point.Alpha > 0f ) sight.Reserve( point.CheckedFrame );
				else sight.Offer( point.Alpha > 0f, point.CheckedFrame );
			}
			var spent = 0L;
			while ( true )
			{
				var slot = sight.Take( spent );
				if ( slot < 0 ) break;
				var id = ids[slot];
				var point = field[id];
				var clear = frame <= fps || id < 32;
				var wasClear = point.Clear;
				point.Sight( clear, now, frame );
				if ( !clear && wasClear )
				{
					last = frame - fps;
					if ( point.Step( policy, false, 0f ) ) failures.Add( "A negative check left an occluded tag on screen." );
				}
				spent = sight.Ticks;
			}
			for ( int i = 0; i < field.Length; i++ )
			{
				var point = field[i];
				if ( sight.Expire( point, now, false, point.Alpha > 0f ) || sight.UncheckedHides != 0
					|| (frame <= fps || i < 32) && point.Alpha == 0f || point.Clear && frame - point.CheckedFrame > fps / 5 )
				{
					failures.Add( "A clear label blinked or missed its priority check under overload at " + fps + " FPS." );
					return -1;
				}
			}
		}
		for ( int i = 32; i < field.Length; i++ )
			if ( field[i].Alpha != 0f || field[i].Read( "clear" ) != "false" ) failures.Add( "The wall did not hide a visible tag within 200 ms at " + fps + " FPS." );
		return last * 1000.0 / fps;
	}

	public static string Benchmark()
	{
		var errors = new List<string>();
		return Field( 20, errors ) + Field( 60, errors ) + Field( 200, errors );
	}

	public static List<string> Run()
	{
		var failures = new List<string>();
		var sight = new SBFollowSight();
		sight.Begin( 1.0 / 60 );
		sight.Offer( false, 1 );
		sight.Offer( true, 9 );
		sight.Offer( true, 4 );
		sight.Offer( false, 2 );
		if ( sight.Take( 0 ) != 2 || sight.Take( 100 ) != 1 || sight.Take( 200 ) != 0 || sight.Take( 850 ) != -1 )
			failures.Add( "Sight ordering did not favor already visible labels, then oldest checks, under the deadline." );
		sight.Begin( 1.0 / 60 );
		sight.Offer( false, 0 );
		sight.Offer( true, 1 );
		sight.Reserve( 3 );
		sight.Reserve( 2 );
		if ( sight.Take( sight.Ticks ) != 3 || sight.Take( sight.Ticks ) != 2 || sight.Take( sight.Ticks ) != -1 )
			failures.Add( "An optional check consumed a priority grant or exceeded the deadline." );
		Field( 20, failures );
		Field( 60, failures );
		Field( 200, failures );
		return failures;
	}
}
