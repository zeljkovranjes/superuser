// Synthetic transport, not a claim about s&box's wire protocol. Keep source tick, receipt,
// host frames, and the <=10 Hz observer separate. Sync may omit intermediate values:
// https://sbox.game/dev/doc/networking/sync-properties and /networking/networked-objects
readonly record struct Link( int Tick, int Ping, int Jitter = 0, int Loss = 0, int Batch = 0,
	bool Buffered = false, int Frames = 100, int Stride = 1, bool Variable = false )
{
	public override string ToString() => $"{Tick}Hz/{(Variable ? "varying" : Ping.ToString())}ms±{Jitter}/{Loss}%/{Batch}ms/{(Buffered ? "lerp" : "raw")}/{Frames}fps/{Stride}x";
	public int RTT( double wall ) => Variable ? ((int)wall % 4) switch { 1 => 340, 2 => 520, 3 => 230, _ => Ping } : Ping;

	public static IEnumerable<Link> Profiles( bool matrix )
	{
		Link[] links = [new( 60, 8 ), new( 20, 90, 30, 5, Buffered: true ), new( 30, 220, 70, 12, Frames: 60 ),
			new( 128, 450, 120, 20, 250, Frames: 30 ), new( 20, 700, 160, 25, 150, true )];
		foreach ( var link in links )
		{
			if ( !matrix ) yield return link;
			else foreach ( var tick in new[] { 20, 30, 60, 128 } ) yield return link with { Tick = tick };
		}
		// 65-96 visible peers: round robin groups of 32 at each observer tick.
		yield return new( 60, 220, 70, 12, 150, true, Stride: 3 );
		yield return new( 30, 90, 35, 10, 0, Variable: true );
		// One player's spacing on a 160-player host, not 160 simultaneous VM states.
		yield return new( 60, 90, 30, 5, Frames: 60, Stride: 5 );
	}

	// Stateless mixing keeps the exact same loss/jitter trace for every case and preset.
	static double Uniform( int n )
	{
		uint x = (uint)n + 0x9e3779b9;
		x = (x ^ x >> 16) * 0x7feb352d;
		x = (x ^ x >> 15) * 0x846ca68b;
		return (x ^ x >> 16) / 4294967296.0;
	}

	double Arrival( double send, int sequence, bool spike )
	{
		var at = send + (RTT( send ) / 2.0 + (2 * Uniform( 2 * sequence ) - 1) * Jitter) / 1000;
		if ( Batch > 0 ) at = Math.Ceiling( at * 1000 / Batch ) * Batch / 1000;
		// Held updates (not a host hitch): the observer still sees the old pose during the gap.
		if ( spike )
		{
			if ( at is >= 6 and < 7.85 ) at = 7.85;
			if ( at is >= 9.7 and < 11.55 ) at = 11.55;
			if ( at is >= 13 and < 14.85 ) at = 14.85;
		}
		return at;
	}

	static double Simulation( Scenario s, double wall ) => wall - (s.Pause ? Math.Clamp( wall - 10.05, 0, 3 ) : 0);

	// Snapshot interpolation between received poses, never extrapolate past the latest one.
	// Buffer hypothesis: three send intervals plus jitter, not an engine constant.
	// https://gafferongames.com/post/snapshot_interpolation/
	static Pose Sample( (double Time, Pose Pose) before, (double Time, Pose Pose) after, double at )
	{
		var (t0, a) = before;
		var (t1, b) = after;
		if ( at <= t0 ) return a;
		if ( a.Body != b.Body || !a.Finite || !b.Finite ) return a;
		var f = (at - t0) / (t1 - t0);
		return a with { X = a.X + f * (b.X - a.X), Z = a.Z + f * (b.Z - a.Z) };
	}

	public void Replay( Scenario s, TraceHost host )
	{
		var hz = s.Oversample ? Tick * 8 : Tick;
		var packets = new List<(double Arrival, double Sent)>( (int)(s.End * hz) );
		for ( var i = 1; i <= s.End * hz; i++ )
		{
			if ( Uniform( 2 * i + 1 ) * 100 < Loss ) continue;
			var sent = i / (double)hz;
			if ( s.Oversample && sent < s.Start && i % 8 != 0 ) continue;
			var at = Arrival( sent, i, s.Spike );
			if ( s.LongGap && at is >= 11 and < 15.5 ) at = 15.5;
			packets.Add( (at, sent) );
		}
		packets.Sort();
		var received = Buffered ? new Queue<(double Time, Pose Pose)>() : null;
		var latest = 0.0;
		var before = (Time: 0.0, Pose: s.Path( 0 ));
		var delay = (Ping / 2.0 + Jitter) / 1000 + 3.0 / hz;
		var head = 0;
		var nextSample = 0.0;
		var rounds = 0;
		var shot = 0;
		var request = 0;
		var pending = 0;
		var requestHz = s.Flood ? 600 : 4;
		var moved = false;
		for ( var frame = 0; frame <= s.End * Frames; frame++ )
		{
			var now = frame / (double)Frames;
			if ( s.Hitch && now is >= 9.75 and < 11.55 ) continue;
			while ( head < packets.Count && packets[head].Arrival <= now )
			{
				var sent = packets[head++].Sent;
				if ( sent <= latest ) continue;
				latest = sent;
				var next = (sent, s.Path( Simulation( s, sent ) ));
				if ( Buffered ) received.Enqueue( next );
				else before = next;
			}
			if ( Buffered )
				while ( received.Count > 0 && received.Peek().Time <= now - delay ) before = received.Dequeue();
			var pose = Buffered && received.Count > 0 ? Sample( before, received.Peek(), now - delay ) : before.Pose;
			host.Frame( now, Simulation( s, now ), pose );
			if ( !moved && now >= s.Start && (s.Moved || s.Exempt || s.Impact) )
			{
				if ( s.Moved ) host.Move();
				if ( s.Exempt ) host.Command( "acexempt" );
				if ( s.Impact ) host.Impact();
				moved = true;
			}
			// Reliable event streams retain order, including multiple arrivals on one frame.
			while ( s.FireEvery > 0 && Arrival( s.Start + shot * s.FireEvery, shot, s.Spike ) <= now )
			{
				host.Fire();
				shot++;
			}
			while ( Arrival( s.Start + request / (double)requestHz, request, s.Spike ) <= now )
			{
				pending++;
				request++;
			}
			if ( now < nextSample ) continue;
			nextSample = now + 0.1;
			if ( pending > 0 ) host.Request( pending );
			pending = 0;
			if ( rounds++ % Stride == 0 ) host.Sample();
		}
	}
}
