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
		return lines;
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
