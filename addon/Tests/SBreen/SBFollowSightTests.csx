/// <summary>Exercise the actual age ordering, elapsed-time grants and fail-closed expiry. The
/// simulated five-microsecond ray models throughput only; it does not time the engine's physics.</summary>
public static class SBFollowSightTests
{
	// Three independent two-second runs, with 64 projections per simulated frame.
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
			var offered = 0;
			var spent = 0L;
			var start = DateTime.UtcNow.Ticks;
			sight.Begin( 1.0 / fps );
			for ( int i = 0; i < field.Length; i++ )
			{
				var point = field[i];
				if ( !point.Wants( (i + frame) % 3 == 0, false, now ) ) continue;
				ids[offered++] = i;
				sight.Offer( point.Alpha > 0f, point.CheckedFrame );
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
				if ( point.Expire( now, false ) || point.Alpha == 0f ) throw new Exception( "Sight check starved at " + fps + " FPS." );
				oldest = Math.Max( oldest, frame - point.CheckedFrame );
			}
		}
		// With zero grants even a stationary camera must lose the old clear at the deadline.
		var stalled = field[0];
		stalled.Sight( true, 0, 0 );
		for ( int i = 1; i < fps / 5; i++ ) if ( stalled.Expire( (double)i / fps, false ) ) failures.Add( "A valid sight result expired early." );
		if ( !stalled.Expire( 0.2, false ) || stalled.Read( "clear" ) != "" || stalled.Alpha != 0f || stalled.Step( policy, true, 0.1f ) )
			failures.Add( "An expired clear result could reveal a subject behind a wall at " + fps + " FPS." );
		return "fps=" + fps + " checks/s=" + count + " maxAgeMs=" + oldest * 1000.0 / fps + " budgetUs=" + sight.Ticks / 10.0
			+ " sampleQueueUs=" + ticks / (10.0 * fps) + " modelRayUs=" + count * 5.0 / fps + "\n";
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
		Field( 20, failures );
		Field( 60, failures );
		Field( 200, failures );
		return failures;
	}
}
