/// <summary>Runs the real frame encoder, membership and budgeted channel dispatch. Records one lease's
/// packet sequence for client timing; excludes the game's property getters and engine RPC framing.</summary>
public sealed class SBPublicBenchmark
{
	readonly SBPublicFixture _data = new SBPublicFixture( 64 );
	readonly SBPublicFrame _frame = new SBPublicFrame();
	readonly List<SBPublicChannel> _groups = new List<SBPublicChannel>();
	readonly List<string> _wire = new List<string>();
	readonly Guid _version = Guid.NewGuid();
	readonly string[] _keys = new string[8];
	readonly string[] _values = new string[100];
	readonly SBPublicCell[] _slots = new SBPublicCell[64];
	SBPublicCache _cache;
	int _sent;

	void Record( string packet ) { _wire.Add( packet ); _sent += packet.Length; }
	void Fanout( string packet ) { _sent += packet.Length; }

	public static List<string> Measure( Func<long> allocated )
	{
		var lines = new List<string>();
		Slots();
		new SBPublicBenchmark().Run( 64, 1, false, 80, allocated );
		new SBPublicBenchmark().Run( 16, 4, true, 12, allocated );
		lines.Add( Slots() );
		foreach ( var worst in new bool[] { false, true } )
			foreach ( var clients in new int[] { 1, 16, 64 } )
				foreach ( var groups in new int[] { 1, 4 } )
					if ( clients >= groups ) lines.Add( new SBPublicBenchmark().Run( clients, groups, worst, worst ? 8 : 30, allocated ) );
		Churn( false, 60, 0 );
		foreach ( var fps in new double[] { 60, 20 } )
			foreach ( var changes in new double[] { 0, 2, 5, 20 } )
				foreach ( var friends in new bool[] { false, true } ) lines.Add( Churn( friends, fps, changes ) );
		return lines;
	}

	// How old a value gets while one module sets and clears a status on another player, over 12 simulated seconds.
	// Grouping, time slices and withdrawal are the shipped ones; the engine's roster and properties are not measured.
	static string Churn( bool friends, double fps, double changes )
	{
		var data = new SBPublicFixture( 64 );
		var frame = new SBPublicFrame();
		var keys = new SBPublicKeys();
		foreach ( var key in new string[] { "name", "rank", "team", "roles", "health", "armor", "ammo", "reserve", "speed", "srv:flag" } ) keys.Add( key );
		if ( friends ) keys.All();
		var buddies = new SuperuserPropProtectionBuddies();
		var visible = new Dictionary<string, SBPublicRow>();
		for ( int i = 0; i < 64; i++ )
		{
			data.Rows[i].Slot = i;
			data.Rows[i].Ticket = data.Tickets[i];
			frame.Subject( data.Tickets[i], false );
			visible["76561198" + SBPublicFixture.Id( i )] = data.Rows[i];
		}
		var lease = Guid.NewGuid();
		var cache = new SBPublicCache( lease );
		var inbox = new List<string>();
		var groups = new List<SBPublicChannel>();
		for ( int i = 0; i < 64; i++ )
		{
			var access = new SBPublicAccess { Keys = keys };
			SBPublicChannel group = null;
			foreach ( var existing in groups ) if ( existing.Access.Same( access ) ) group = existing;
			if ( group is null ) { group = new SBPublicChannel( access ); groups.Add( group ); }
			var viewer = new SBPublicRecipient();
			if ( i == 0 ) viewer.Send = packet => inbox.Add( packet );
			else viewer.Send = packet => { };
			var id = "76561198" + SBPublicFixture.Id( i );
			if ( friends ) buddies.Add( id, "76561198" + SBPublicFixture.Id( (i + 5) % 64 ) );
			if ( friends ) viewer.Marks = SBPublicMarks.Encode( buddies, id, visible, access.Hidden );
			viewer.Join( group, lease );
		}
		bool running = false, sampled = false, flag = false;
		int at = 0, round = 0, done = 0;
		double nextChange = 1, last = 0, oldest = 0, first = -1, seen = -1;
		long peak = 0;
		for ( int f = 0; f < fps * 12; f++ )
		{
			var now = f / fps;
			var start = DateTime.UtcNow.Ticks;
			var deadline = start + SBPublicFrame.Budget( 1 / fps );
			if ( changes > 0 && now >= nextChange )
			{
				nextChange += 1 / changes;
				flag = !flag;
				if ( !flag )
				{
					data.Rows[7].SentRevision = -2;
					var slot = frame.Withdraw( data.Tickets[7], "srv:flag" );
					foreach ( var group in groups ) group.Withdraw( data.Tickets[7], slot, "srv:flag" );
				}
			}
			if ( running || frame.Due( now ) )
			{
				if ( !running ) { frame.Begin( keys.Hot ); running = true; sampled = false; at = 0; round++; }
				while ( at < 64 && DateTime.UtcNow.Ticks < deadline )
				{
					var row = data.Rows[at++];
					row.Begin();
					var v = 1 + round % 100;
					row.Vitals( v, v, v, v, v );
					row.Values["team"] = "Blue";
					row.Values["rank"] = "Builder";
					row.Values["roles"] = "builder,player";
					if ( flag && row == data.Rows[7] ) row.Values["srv:flag"] = "x";
					row.End();
					frame.Add( row );
				}
				if ( at == 64 && !sampled ) { frame.Finish(); sampled = true; }
				if ( sampled && frame.Dispatch( groups, deadline, SBPublicFrame.Burst( 1 / fps ) ) ) { running = false; done++; }
			}
			if ( f > 60 ) peak = Math.Max( peak, DateTime.UtcNow.Ticks - start );
			foreach ( var packet in inbox ) if ( !cache.Receive( lease, packet ) ) throw new Exception( "Rejected a busy update." );
			inbox.Clear();
			var cell = cache.Cell( data.Tickets[63], "health" );
			if ( cell is not null && cell.Available && cell.Number != seen )
			{
				if ( first < 0 ) first = now;
				else oldest = Math.Max( oldest, now - last );
				seen = cell.Number;
				last = now;
			}
			if ( first >= 0 ) oldest = Math.Max( oldest, now - last );
		}
		if ( friends && cache.Value( data.Tickets[5], "buddy", true ) != "true" ) throw new Exception( "Lost the viewer's own mark." );
		return "churn viewers=64 own_buddies=" + friends + " groups=" + groups.Count + " fps=" + fps + " changes_s=" + changes + " first_ms=" + Math.Round( first * 1000 )
			+ " oldest_ms=" + Math.Round( oldest * 1000 ) + " rounds=" + done + " max_slice_us=" + peak / 10.0;
	}

	static string Slots()
	{
		var cells = new SBPublicCell[64];
		var raw = new double[64];
		var cell = new SBPublicCell { Number = 4 };
		for ( int i = 0; i < 64; i++ ) { cells[i] = cell; raw[i] = 4; }
		double sum = 0;
		var t = DateTime.UtcNow.Ticks;
		for ( int j = 0; j < 100; j++ ) for ( int i = 0; i < 64; i++ ) sum += 4;
		var plain = DateTime.UtcNow.Ticks;
		for ( int j = 0; j < 100; j++ ) for ( int i = 0; i < 64; i++ ) sum += raw[i];
		var array = DateTime.UtcNow.Ticks;
		for ( int j = 0; j < 100; j++ ) for ( int i = 0; i < 64; i++ ) sum += cell.Number;
		var field = DateTime.UtcNow.Ticks;
		for ( int j = 0; j < 100; j++ ) for ( int i = 0; i < 64; i++ ) sum += cells[i].Number;
		var both = DateTime.UtcNow.Ticks;
		if ( sum != 102400 ) throw new Exception( "Invalid read" );
		return "Slot loop ns (including accumulation): constant=" + (plain - t) / 64.0 + " double[]=" + (array - plain) / 64.0
			+ " field=" + (field - array) / 64.0 + " cell[].Number=" + (both - field) / 64.0;
	}

	void Setup( int viewers, int groups, bool worst )
	{
		_cache = new SBPublicCache( _version );
		for ( int i = 0; i < 100; i++ ) _values[i] = i.ToString();
		for ( int i = 0; i < 8; i++ ) _keys[i] = "server:stat" + i;
		var keys = new SBPublicKeys();
		foreach ( var key in new string[] { "name", "rank", "team", "prefix", "health", "armor", "ammo", "reserve", "speed" } ) keys.Add( key );
		if ( worst ) keys.All();
		for ( int i = 0; i < 64; i++ )
		{
			var row = _data.Rows[i];
			row.Slot = i;
			row.Ticket = _data.Tickets[i];
			_frame.Tickets.Add( row.Ticket );
		}
		if ( groups > 1 ) keys.Add( "server:badge" );
		for ( int i = 0; i < groups; i++ )
		{
			var access = new SBPublicAccess { Keys = keys };
			access.Gates.Add( _keys[i] );
			_groups.Add( new SBPublicChannel( access ) );
		}
		for ( int i = 0; i < viewers; i++ )
		{
			var target = new SBPublicRecipient();
			if ( i == 0 ) target.Send = Record;
			else target.Send = Fanout;
			target.Join( _groups[i % groups], _version );
		}
	}

	string Run( int viewers, int groups, bool worst, int runs, Func<long> allocated )
	{
		Setup( viewers, groups, worst );
		long sample = 0, encode = 0, fanout = 0, apply = 0, reads = 0, bytes = 0, memory = 0, peak = 0;
		var slices = 0;
		var oldest = 0;
		long clientPeak = 0;
		double total = 0;
		for ( int tick = 0; tick <= runs; tick++ )
		{
			_wire.Clear();
			var opened = slices;
			_sent = 0;
			var before = allocated();
			var start = DateTime.UtcNow.Ticks;
			var slice = start;
			var budget = 4000L;
			_frame.Begin( worst ? 255 : 31 );
			for ( int i = 0; i < 64; i++ )
			{
				var row = _data.Rows[i];
				row.Begin();
				var v = (i + tick) % 100;
				row.Vitals( v, v + 1, v + 2, v + 3, v + 4 );
				row.Values["team"] = "Blue";
				row.Values["rank"] = "Builder";
				if ( groups > 1 ) { row.Values["server:badge"] = "Badge"; row.Gates["server:badge"] = _keys[i % groups]; }
				if ( worst )
				{
					row.Number( SBPublicRow.Ping, v + 5 );
					row.Number( SBPublicRow.Kills, v + 6 );
					row.Number( SBPublicRow.Deaths, v + 7 );
					for ( int j = 0; j < 8; j++ ) row.Values[_keys[j]] = _values[(i + tick + j) % 100];
				}
				row.End();
				if ( tick != 0 && DateTime.UtcNow.Ticks - slice >= budget ) { peak = Math.Max( peak, DateTime.UtcNow.Ticks - slice ); slices++; slice = DateTime.UtcNow.Ticks; }
			}
			var sampled = DateTime.UtcNow.Ticks;
			for ( int i = 0; i < 64; i++ )
			{
				_frame.Add( _data.Rows[i] );
				if ( tick != 0 && DateTime.UtcNow.Ticks - slice >= budget ) { peak = Math.Max( peak, DateTime.UtcNow.Ticks - slice ); slices++; slice = DateTime.UtcNow.Ticks; }
			}
			_frame.Finish();
			var encoded = DateTime.UtcNow.Ticks;
			while ( !_frame.Dispatch( _groups, slice + budget ) )
			{
				if ( tick != 0 ) { peak = Math.Max( peak, DateTime.UtcNow.Ticks - slice ); slices++; }
				slice = DateTime.UtcNow.Ticks;
			}
			var sent = DateTime.UtcNow.Ticks;
			var used = allocated() - before;
			var now = DateTime.UtcNow.Ticks;
			foreach ( var packet in _wire )
			{
				var began = DateTime.UtcNow.Ticks;
				if ( !_cache.Receive( _version, packet ) ) throw new Exception( "Invalid grouped update" );
				if ( tick > 0 ) clientPeak = Math.Max( clientPeak, DateTime.UtcNow.Ticks - began );
			}
			var applied = DateTime.UtcNow.Ticks;
			if ( tick == 0 )
			{
				for ( int i = 0; i < 64; i++ ) _slots[i] = _cache.Cell( _data.Tickets[i], "health" );
				continue;
			}
			var slots = _slots;
			for ( int i = 0; i < 64; i += 4 ) total += slots[i].Number + slots[i + 1].Number + slots[i + 2].Number + slots[i + 3].Number;
			reads += DateTime.UtcNow.Ticks - applied;
			if ( slots[20].Number != (20 + tick) % 100 || _sent == 0 ) throw new Exception( "Stale audience" );
			foreach ( var packet in _wire ) for ( int i = 0; i < packet.Length; i++ ) bytes += packet[i] < 128 ? 1 : packet[i] < 2048 ? 2 : 3;
			sample += sampled - start;
			encode += encoded - sampled;
			fanout += sent - encoded;
			apply += applied - now;
			memory += used;
			peak = Math.Max( peak, sent - slice );
			slices++;
			oldest = Math.Max( oldest, slices - opened );
		}
		if ( total <= 0 ) throw new Exception( "No input" );
		var n = 10.0 * runs;
		var hz = Math.Min( 10.0, 60.0 * runs / slices );
		return (worst ? "worst" : "typical") + " viewers=" + viewers + " groups=" + groups + " sample_us=" + sample / n + " encode_us=" + encode / n
			+ " dispatch_us=" + fanout / n + " server_us=" + (sample + encode + fanout) / n + " client_us=" + apply / n + " bytes_s=" + (long)(bytes * viewers * hz / runs)
			+ " alloc_B=" + memory / runs + " max_slice_us=" + peak / 10.0 + " max_client_packet_us=" + clientPeak / 10.0
			+ " slot_ns=" + reads * 100.0 / (runs * 64) + " frames=" + slices * 1.0 / runs + " max_frames=" + oldest;
	}
}
