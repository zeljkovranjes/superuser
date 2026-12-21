public static class SBQueueKitTests
{
	static SBValue T( string text ) => SBDataValue.Text( text );
	static SBValue I( long n ) => SBDataValue.Int( n );
	static SBValue N( double n ) => SBDataValue.Number( n );
	static SBValue B( bool yes ) => SBDataValue.Bool( yes );

	static SBValue Call( string name, SBValue a = null, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		var args = new List<SBValue>();
		if ( a is not null ) args.Add( a );
		if ( b is not null ) args.Add( b );
		if ( c is not null ) args.Add( c );
		if ( d is not null ) args.Add( d );
		return SBQueueKit.Call( name, args );
	}

	static void Check( List<string> failures, string name, SBValue expected, SBValue a = null, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		try
		{
			var actual = Call( name, a, b, c, d );
			if ( actual.Kind != expected.Kind || actual.Text != expected.Text )
				failures.Add( name + " returned " + actual.Kind + ": " + actual.Text + " instead of " + expected.Kind + ": " + expected.Text );
		}
		catch ( Exception error ) { failures.Add( name + ": " + error.Message ); }
	}

	static void Reject( List<string> failures, string name, string reason, SBValue a = null, SBValue b = null, SBValue c = null, SBValue d = null )
	{
		try { Call( name, a, b, c, d ); failures.Add( name + " accepted invalid input: " + reason ); }
		catch ( Exception error )
		{
			if ( !error.Message.Contains( reason ) ) failures.Add( name + " unexpected error: " + error.Message );
		}
	}

	public static List<string> Run()
	{
		var f = new List<string>();
		var broken = new string( (char)55296, 1 );
		var abc = T( "1:a;1:b;1:c;" );
		var full32 = SBQueueKit.Call( "pack.repeat", new List<SBValue> { T( "x" ), I( 32 ) } );

		// queue.*
		Check( f, "queue.valid", B( true ), T( "" ) );
		Check( f, "queue.valid", B( true ), full32 );
		Check( f, "queue.valid", B( false ), T( "2:a;" ) );
		Check( f, "queue.valid", B( false ), T( "1:" + broken + ";" ) );
		Check( f, "queue.valid", B( false ), T( new string( 'x', 4097 ) ) );
		Check( f, "queue.valid", B( false ), T( full32.Text + "1:x;" ) );

		Check( f, "queue.count", I( 0 ), T( "" ) );
		Check( f, "queue.count", I( 3 ), abc );
		Reject( f, "queue.count", "Invalid packed", T( "3:a;" ) );

		var q = Call( "queue.push", T( "" ), T( "first" ) );
		q = Call( "queue.push", q, I( 42 ) );
		q = Call( "queue.push", q, B( true ) );
		Check( f, "queue.peek", T( "first" ), q );
		Check( f, "queue.peek", T( "" ), T( "" ) );
		q = Call( "queue.pop", q );
		Check( f, "queue.peek", T( "42" ), q );
		Check( f, "queue.pop", T( "4:true;" ), q );
		Check( f, "queue.pop", T( "" ), T( "" ) );
		Reject( f, "queue.push", "32", full32, T( "y" ) );
		Reject( f, "queue.push", "4096", T( "" ), T( new string( 'z', 4092 ) ) );
		Reject( f, "queue.push", "scalars", T( "" ), new SBValue( "player", "42" ) );

		Check( f, "queue.take", T( "1:a;1:b;" ), abc, I( 2 ) );
		Check( f, "queue.take", abc, abc, I( 4294967296L ) );
		Check( f, "queue.take", T( "" ), abc, I( 0 ) );
		Reject( f, "queue.take", "nonnegative", abc, I( -1 ) );

		Check( f, "queue.drop", T( "1:c;" ), abc, I( 2 ) );
		Check( f, "queue.drop", T( "" ), abc, I( 4294967296L ) );
		Reject( f, "queue.drop", "nonnegative", abc, I( -1 ) );

		Check( f, "queue.push_bounded", T( "1:b;1:c;1:d;" ), abc, T( "d" ), I( 3 ) );
		Check( f, "queue.push_bounded", T( "1:z;" ), abc, T( "z" ), I( 1 ) );
		Reject( f, "queue.push_bounded", "between 1 and 32", abc, T( "d" ), I( 0 ) );
		Reject( f, "queue.push_bounded", "between 1 and 32", abc, T( "d" ), I( 33 ) );

		Check( f, "queue.interleave", T( "1:a;1:1;1:b;1:2;1:c;" ), abc, T( "1:1;1:2;" ) );
		Check( f, "queue.interleave", abc, T( "" ), abc );
		Reject( f, "queue.interleave", "32", full32, T( "1:y;" ) );

		Check( f, "queue.batch_count", I( 0 ), T( "" ), I( 2 ) );
		Check( f, "queue.batch_count", I( 2 ), abc, I( 2 ) );
		Check( f, "queue.batch_at", T( "1:a;1:b;" ), abc, I( 2 ), I( 0 ) );
		Check( f, "queue.batch_at", T( "1:c;" ), abc, I( 2 ), I( 1 ) );
		Check( f, "queue.batch_at", T( "" ), abc, I( 2 ), I( 2 ) );
		Check( f, "queue.batch_at", T( "" ), abc, I( 2 ), I( 4294967296L ) );
		Reject( f, "queue.batch_count", "between 1 and 32", abc, I( 0 ) );
		Reject( f, "queue.batch_at", "nonnegative", abc, I( 2 ), I( -1 ) );

		// deque.*
		Check( f, "deque.push_front", T( "1:z;1:a;1:b;1:c;" ), abc, T( "z" ) );
		Reject( f, "deque.push_front", "32", full32, T( "z" ) );
		Check( f, "deque.peek_back", T( "c" ), abc );
		Check( f, "deque.peek_back", T( "" ), T( "" ) );
		Check( f, "deque.pop_back", T( "1:a;1:b;" ), abc );
		Check( f, "deque.pop_back", T( "" ), T( "" ) );
		Check( f, "deque.take_back", T( "1:b;1:c;" ), abc, I( 2 ) );
		Check( f, "deque.take_back", abc, abc, I( 4294967296L ) );
		Check( f, "deque.drop_back", T( "1:a;" ), abc, I( 2 ) );
		Check( f, "deque.drop_back", T( "" ), abc, I( 4294967296L ) );
		Check( f, "deque.push_front_bounded", T( "1:z;1:a;1:b;" ), abc, T( "z" ), I( 3 ) );
		Check( f, "deque.push_front_bounded", T( "1:z;" ), abc, T( "z" ), I( 1 ) );
		Check( f, "deque.rotate", T( "1:b;1:c;1:a;" ), abc, I( 1 ) );
		Check( f, "deque.rotate", T( "1:c;1:a;1:b;" ), abc, I( -1 ) );
		Check( f, "deque.rotate", T( "1:c;1:a;1:b;" ), abc, I( 4294967297L ) );
		Check( f, "deque.rotate", T( "" ), T( "" ), I( 5 ) );

		// stack.*
		Check( f, "stack.dup", T( "1:a;1:b;1:c;1:c;" ), abc );
		Check( f, "stack.dup", T( "" ), T( "" ) );
		Reject( f, "stack.dup", "32", full32 );
		Check( f, "stack.swap", T( "1:a;1:c;1:b;" ), abc );
		Reject( f, "stack.swap", "at least two", T( "1:a;" ) );
		Check( f, "stack.over", T( "1:a;1:b;1:c;1:b;" ), abc );
		Reject( f, "stack.over", "32", full32 );
		Check( f, "stack.rot", T( "1:b;1:c;1:a;" ), abc );
		Reject( f, "stack.rot", "at least three", T( "1:a;1:b;" ) );
		Check( f, "stack.peek_at", T( "c" ), abc, I( 0 ) );
		Check( f, "stack.peek_at", T( "a" ), abc, I( 2 ) );
		Check( f, "stack.peek_at", T( "" ), abc, I( 4294967296L ) );
		Reject( f, "stack.peek_at", "nonnegative", abc, I( -1 ) );
		Check( f, "stack.replace_top", T( "1:a;1:b;1:z;" ), abc, T( "z" ) );
		Check( f, "stack.replace_top", T( "1:9;" ), T( "" ), I( 9 ) );
		Check( f, "stack.unwind", T( "1:a;1:b;" ), T( "1:a;1:b;1:c;1:d;" ), T( "b" ) );
		Check( f, "stack.unwind", T( "" ), abc, T( "missing" ) );

		// waitlist.*
		Check( f, "waitlist.join", T( "1:a;1:b;1:c;1:d;" ), abc, T( "d" ) );
		Check( f, "waitlist.join", abc, abc, T( "b" ) );
		Reject( f, "waitlist.join", "32", full32, T( "new" ) );
		Check( f, "waitlist.leave", T( "1:a;1:c;" ), abc, T( "b" ) );
		Check( f, "waitlist.leave", abc, abc, T( "missing" ) );
		Check( f, "waitlist.position", I( 1 ), abc, T( "a" ) );
		Check( f, "waitlist.position", I( 3 ), abc, T( "c" ) );
		Check( f, "waitlist.position", I( 0 ), abc, T( "missing" ) );
		Check( f, "waitlist.prioritize", T( "1:c;1:a;1:b;" ), abc, T( "c" ) );
		Check( f, "waitlist.prioritize", T( "1:z;1:a;1:b;1:c;" ), abc, T( "z" ) );
		Check( f, "waitlist.prioritize", full32, full32, T( "x" ) );
		Reject( f, "waitlist.prioritize", "32", full32, T( "z" ) );
		Check( f, "waitlist.bump", T( "1:c;1:a;1:b;" ), abc, T( "c" ), I( 5 ) );
		Check( f, "waitlist.bump", T( "1:b;1:c;1:a;" ), abc, T( "a" ), I( -5 ) );
		Check( f, "waitlist.bump", abc, abc, T( "missing" ), I( 1 ) );
		Check( f, "waitlist.next_after", T( "c" ), abc, T( "b" ) );
		Check( f, "waitlist.next_after", T( "a" ), abc, T( "c" ) );
		Check( f, "waitlist.next_after", T( "a" ), abc, T( "missing" ) );
		Check( f, "waitlist.next_after", T( "" ), T( "" ), T( "a" ) );
		Check( f, "waitlist.prev_before", T( "c" ), abc, T( "a" ) );
		Check( f, "waitlist.prev_before", T( "b" ), abc, T( "c" ) );
		Check( f, "waitlist.prev_before", T( "c" ), abc, T( "missing" ) );
		Check( f, "waitlist.ready_batch", T( "1:a;1:c;" ), T( "1:a;1:b;1:c;1:d;" ), T( "1:d;1:c;1:a;" ), I( 2 ) );
		Check( f, "waitlist.ready_batch", T( "" ), abc, T( "1:a;" ), I( 0 ) );
		Check( f, "waitlist.defer_unready", T( "1:a;1:c;1:b;" ), abc, T( "1:c;1:a;" ) );
		Check( f, "waitlist.deal", T( "1:a;1:c;" ), T( "1:a;1:b;1:c;1:d;" ), I( 2 ), I( 0 ) );
		Check( f, "waitlist.deal", T( "1:b;1:d;" ), T( "1:a;1:b;1:c;1:d;" ), I( 2 ), I( 1 ) );
		Reject( f, "waitlist.deal", "between 0 and 1", abc, I( 2 ), I( 2 ) );

		// pack.*
		Check( f, "pack.of", T( "" ) );
		Check( f, "pack.of", T( "1:a;1:2;4:true;3:1.5;" ), T( "a" ), I( 2 ), B( true ), N( 1.5 ) );
		Check( f, "pack.repeat", T( "1:7;1:7;1:7;" ), I( 7 ), I( 3 ) );
		Check( f, "pack.repeat", T( "" ), T( "x" ), I( 0 ) );
		Reject( f, "pack.repeat", "4096", T( new string( 'x', 200 ) ), I( 21 ) );
		Check( f, "pack.range", T( "2:10;1:7;1:4;" ), I( 10 ), I( 3 ), I( -3 ) );
		Check( f, "pack.range", T( "1:0;1:1;1:2;" ), I( 0 ), I( 3 ) );
		Reject( f, "pack.range", "out of range", I( 1000000000000000L ), I( 2 ), I( 1 ) );
		var dupes = T( "1:a;1:b;1:a;1:b;1:b;" );
		Check( f, "pack.last_index", I( 2 ), dupes, T( "a" ) );
		Check( f, "pack.last_index", I( -1 ), dupes, T( "z" ) );
		var prefixed = T( "5:vip:a;7:admin:b;5:VIP:c;" );
		Check( f, "pack.find_prefix", I( 1 ), prefixed, T( "admin:" ) );
		Check( f, "pack.find_prefix", I( 0 ), prefixed, T( "VIP:" ), B( true ) );
		Check( f, "pack.find_prefix", I( -1 ), prefixed, T( "mod:" ) );
		Check( f, "pack.remove_all", T( "1:a;1:a;" ), dupes, T( "b" ) );
		Check( f, "pack.replace_all", T( "1:a;1:9;1:a;1:9;1:9;" ), dupes, T( "b" ), I( 9 ) );
		Reject( f, "pack.replace_all", "4096", dupes, T( "b" ), T( new string( 'x', 2000 ) ) );
		Check( f, "pack.dedupe_runs", T( "1:a;1:b;1:a;1:b;" ), dupes );
		Check( f, "pack.frequencies", T( "{\"a\":\"2\",\"b\":\"3\"}" ), dupes );
		Check( f, "pack.frequencies", T( "{}" ), T( "" ) );
		Check( f, "pack.mode", T( "b" ), dupes );
		Check( f, "pack.mode", T( "a" ), T( "1:a;1:b;1:b;1:a;" ) );
		Check( f, "pack.mode", T( "" ), T( "" ) );
		Check( f, "pack.same_bag", B( true ), T( "1:a;1:b;1:a;" ), T( "1:b;1:a;1:a;" ) );
		Check( f, "pack.same_bag", B( false ), T( "1:a;1:b;1:a;" ), T( "1:b;1:a;1:b;" ) );
		Check( f, "pack.sort_numbers", T( "2:-3;1:2;2:10;4:10.0;" ), T( "2:10;1:2;4:10.0;2:-3;" ) );
		Check( f, "pack.sort_numbers", T( "2:10;4:10.0;1:2;2:-3;" ), T( "2:10;1:2;4:10.0;2:-3;" ), B( true ) );
		Reject( f, "pack.sort_numbers", "decimal", T( "1:2;1:x;" ) );
		Check( f, "pack.sort_by", T( "3:bob;3:ada;3:cye;" ), T( "3:ada;3:bob;3:cye;" ), T( "2:10;1:2;2:20;" ), B( true ) );
		Check( f, "pack.sort_by", T( "3:cye;3:ada;3:bob;" ), T( "3:ada;3:bob;3:cye;" ), T( "2:10;1:2;2:20;" ), B( true ), B( true ) );
		Check( f, "pack.sort_by", T( "3:ada;3:bob;3:cye;" ), T( "3:ada;3:bob;3:cye;" ), T( "2:10;1:2;2:20;" ) );
		Check( f, "pack.sort_by", T( "3:bob;3:cye;3:ada;" ), T( "3:ada;3:bob;3:cye;" ), T( "1:z;1:a;1:a;" ) );
		Reject( f, "pack.sort_by", "same length", abc, T( "1:1;" ) );
		var s1 = Call( "pack.shuffle", abc, I( 7 ) );
		var s2 = Call( "pack.shuffle", abc, I( 7 ) );
		if ( s1.Text != s2.Text || Call( "pack.same_bag", s1, abc ).Text != "true" )
			failures.Add( "pack.shuffle was not deterministic or lost items." );
		Check( f, "pack.weighted_pick", T( "b" ), T( "1:a;1:b;1:c;" ), T( "1:0;1:2;1:6;" ), N( 0 ) );
		Check( f, "pack.weighted_pick", T( "c" ), T( "1:a;1:b;1:c;" ), T( "1:0;1:2;1:6;" ), N( 0.25 ) );
		Reject( f, "pack.weighted_pick", "Unit sample", abc, T( "1:1;1:1;1:1;" ), N( 1 ) );
		Reject( f, "pack.weighted_pick", "nonnegative", abc, T( "1:1;2:-1;1:1;" ), N( 0.5 ) );
		Reject( f, "pack.weighted_pick", "positive", abc, T( "1:0;1:0;1:0;" ), N( 0.5 ) );
		Reject( f, "pack.weighted_pick", "at least one", T( "" ), T( "" ), N( 0.5 ) );
		return f;
	}
}
