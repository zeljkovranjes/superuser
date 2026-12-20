using static SBDataValue;
using static SuperuserArgumentParser;

// Only the delivery schedule is synthetic. Exercise the same ticket book, outcomes, script,
// compiled gates, command permission checks and appends as the other host traces.
sealed partial class TraceHost
{
	readonly SBPeerPulseBook pulses = new();
	readonly Guid connection = new( "00000000-0000-0000-0000-000000000001" );
	object peer = new();
	Guid ticket;
	double challenged;
	int issued, missed, answered, late;

	SBValue Probe( List<SBValue> args )
	{
		Require( Handle( args[0] ) == Player.Text, "wrong target" );
		var next = pulses.Begin( this, connection, peer, clock, ReadNumber( args[1].Text ), ping );
		if ( next == Guid.Empty ) return Bool( false );
		issued++;
		ticket = next;
		challenged = clock;
		return Bool( true );
	}

	static void Require( bool ok, string why )
	{
		if ( !ok ) throw new Exception( "Peer pulse: " + why );
	}

	static void TransportGuards()
	{
		var book = new SBPeerPulseBook();
		object listener = new(), parallel = new(), a = new(), b = new();
		Guid first = new( 1, 0, 0, new byte[8] ), second = new( 2, 0, 0, new byte[8] );
		var x = book.Begin( listener, first, a, 0, 3, 0 );
		var y = book.Begin( listener, second, b, 0, 3, 0 );
		Require( x != Guid.Empty && y != Guid.Empty && x != y, "independent challenges" );
		Require( book.Begin( parallel, first, a, .1, 3, 0 ) == Guid.Empty, "per-peer send budget" );
		Require( book.Begin( listener, first, a, .5, 3, 0 ) == Guid.Empty, "overwrote in-flight" );
		var z = book.Begin( parallel, first, a, .5, 3, 0 );
		Require( z != Guid.Empty && x != z, "concurrent observers" );
		Require( !book.Receive( first, b, x, .5 ) && !book.Receive( second, b, x, .5 ) && !book.Receive( first, a, Guid.Empty, .5 ), "wrong actor or missing token" );
		Require( book.Receive( first, a, z, .625 ) && !book.Receive( first, a, z, .65 ), "duplicate before dispatch" );
		var result = book.Take( .75 );
		Require( result.Listener == parallel && result.Status == "answered" && result.RoundTrip == .125 && book.Take( .75 ) == null, "out of order" );
		Require( !book.Receive( first, a, z, .8 ) && book.Receive( first, a, x, .875 ), "replay displaced a live challenge" );
		result = book.Take( 1 );
		Require( result.Listener == listener && result.Session.Jitter > .125, "round-trip variation missing" );
		var fresh = book.Begin( listener, first, a, 1, 3, 0 );
		Require( fresh != x && !book.Receive( first, a, x, 1 ), "reused challenge" );
		book.Advance( 2 );
		book.Advance( 2.9 );
		Require( !book.Receive( second, b, y, 3 ) && !book.Receive( second, b, y, 3.1 ) && book.Take( 3.1 ).Status == "late", "deadline before expiry sweep" );
		book.Advance( 4 );
		Require( book.Receive( first, a, fresh, 4.1 ), "adaptive timeout ignored jitter" );
		book.Disconnect( first, a );
		Require( book.Take( 4.1 ) == null, "queued outcome crossed disconnect" );
		var old = book.Begin( listener, first, a, 4.2, 3, 0 );
		book.Disconnect( first, a );
		var current = book.Begin( listener, first, b, 4.3, 3, 0 );
		book.Disconnect( first, a );
		Require( old != Guid.Empty && !book.Receive( first, a, current, 4.4 ) && !book.Receive( first, b, old, 4.4 ) && book.Receive( first, b, current, 4.4 ), "reconnect identity" );
		book.Forget( listener );
		Require( book.Take( 4.5 ) == null, "stopped observer" );
		var stale = book.Begin( listener, first, b, 5, 3, 0 );
		Require( stale != Guid.Empty && book.Take( 15 ) == null && !book.Receive( first, b, stale, 15 ), "host stall" );
		var limited = book.Begin( listener, first, b, 16, 3, 0 );
		for ( int i = 0; i < 8; i++ ) Require( !book.Receive( first, b, stale, 16 ), "unknown reply" );
		Require( !book.Receive( first, b, limited, 16 ) && book.Receive( first, b, limited, 17 ), "reply rate cap/recovery" );
		book.Take( 17 );
		var expired = book.Begin( listener, first, b, 18, 3, 0 );
		for ( int i = 19; i < 26; i++ ) book.Advance( i );
		Require( !book.Receive( first, b, expired, 26 ) && book.Take( 26 ).Status == "unanswered" && book.Take( 26 ) == null, "past holdback or double timeout" );
		int admitted = 0;
		for ( int i = 3; i < 100; i++ )
			if ( book.Begin( listener, new Guid( i, 0, 0, new byte[8] ), new object(), 30, 3, 0 ) != Guid.Empty ) admitted++;
		Require( admitted > 0 && admitted < 97 && book.Begin( listener, first, b, 31, 3, 0 ) != Guid.Empty, "global burst cap/recovery" );

		// Do not conflate the two independent nonce namespaces. Exercise the legacy parts collector, not capture.
		var shot = new SuperuserScreenshotParts( "legacy", 0 );
		Require( shot.Accept( x.ToString(), 0, 1, "AAAA" ) != null && shot.Received == 0 && shot.Accept( "legacy", 0, 1, "AAAA" ) == null
			&& shot.Accept( "legacy", 0, 1, "AAAA" ) != null && shot.Expired( SuperuserScreenshotLimits.AnswerSeconds + 1, SuperuserScreenshotLimits.AnswerSeconds ), "screenshot nonce or replay protection" );
	}

	void Step( int t, string mode )
	{
		var poseNow = new Pose( mode == "idle" ? 0 : t * 50, Body: mode == "loading" ? 0 : 1 );
		var sim = mode == "paused" ? 0 : t;
		Frame( t - .016, sim, poseNow );
		Frame( t, sim, poseNow );
		if ( mode == "lag" ) ping = 1200;
		if ( ticket != Guid.Empty && (mode == "reply" || mode == "loss" && issued % 3 == 0 || mode == "late" && clock - challenged >= 4) )
		{
			pulses.Receive( connection, peer, ticket, clock );
			ticket = Guid.Empty;
		}
		if ( pulses.Take( clock ) is { } outcome )
		{
			if ( outcome.Status == "unanswered" ) missed++;
			if ( outcome.Status == "answered" ) answered++;
			if ( outcome.Status == "late" ) late++;
			Event( "pulse.result", outcome.Arguments( Player.Text ).ToArray() );
		}
		Sample();
	}

	public static void PulseGuards( SBProgram program )
	{
		TransportGuards();
		TraceHost Start()
		{
			var h = new TraceHost( program, new( "pulse", t => new( 50*t ) ), new( 60, 30 ), null );
			h.settings["heartbeat"] = Bool( true );
			h.settings["heartbeat_interval"] = Int( 4 );
			h.settings["heartbeat_timeout"] = Int( 3 );
			h.settings["heartbeat_misses"] = Int( 3 );
			h.settings["heartbeat_grace"] = Int( 120 );
			return h;
		}
		foreach ( var mode in new[] { "reply", "disabled", "loading", "lag", "paused", "idle", "loss", "late", "rank" } )
		{
			var host = Start();
			if ( mode == "disabled" ) host.settings["heartbeat"] = Bool( false );
			if ( mode == "rank" ) host.settings["ranks"] = Text( "member" );
			for ( int t = 1; t <= 170; t++ ) host.Step( t, mode );
			Require( host.Findings.Count == 0 && host.Alerts == 0, "false alert: " + mode );
			Require( mode switch {
				"reply" => host.answered > 3,
				"late" => host.late > 3 && host.answered == 0,
				"loss" => host.missed >= 4 && host.answered >= 2,
				"idle" or "paused" => host.missed >= 3,
				_ => host.issued == 0
			}, "bad observation count: " + mode );
		}
		var silent = Start();
		int i = 0;
		for ( ; i < 120; ) silent.Step( ++i, "drop" );
		Require( silent.issued == 0, "startup" );
		while ( silent.missed < 3 && i < 165 )
		{
			Require( silent.Alerts == 0 && silent.Findings.Count == 0, "premature finding" );
			silent.Step( ++i, "drop" );
		}
		Require( silent.Findings is [{ Check: "heartbeat", VL: 0 }] && silent.Alerts == 1 && silent.Cancellations == 0, "active silent peer not journaled and signalled" );
		for ( ; i < 190; ) silent.Step( ++i, "drop" );
		Require( silent.Findings.Count == 1 && silent.Alerts == 1, "repeat alert without cooldown" );
		foreach ( var reset in new[] { "hitch", "leave", "disable", "reset" } )
		{
			var host = Start();
			i = 0;
			while ( (host.missed < 2 || host.issued < 3) && i < 155 ) host.Step( ++i, "drop" );
			Require( host.missed == 2 && host.pulses.Count == 1, "pre-interruption" );
			if ( reset == "hitch" ) i += 10;
			if ( reset == "reset" ) host.Command( "acreset" );
			if ( reset == "leave" )
			{
				host.pulses.Disconnect( host.connection, host.peer );
				host.peer = new();
				host.Leave();
			}
			if ( reset == "disable" )
			{
				host.settings["heartbeat"] = Bool( false );
				host.pulses.Forget( host );
				host.Event( "setting.changed", Text( "basicanticheat.heartbeat" ) );
				host.Step( ++i, "drop" );
				host.settings["heartbeat"] = Bool( true );
				host.Event( "setting.changed", Text( "basicanticheat.heartbeat" ) );
			}
			for ( int t = 0; t < 11; t++ ) host.Step( ++i, "drop" );
			Require( host.Findings.Count == 0 && host.Alerts == 0 && (reset == "hitch" ? host.missed > 2 : host.issued == 3), "inherited streak: " + reset );
		}
		Console.WriteLine( "Peer pulse: isolated echoes, replay, expiry, caps, screenshot nonce, loss, loading, idle, lag, late, pause, stall, reconnect, opt-out and advisory-only finding passed." );
	}
}
