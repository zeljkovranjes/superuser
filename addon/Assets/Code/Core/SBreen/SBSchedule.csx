/// <summary>Pure tick, schedule, cooldown and stopwatch calculations. All inputs come from the caller.</summary>
public static class SBSchedule
{
	const long Limit = (long)SuperuserArgumentParser.MaximumMagnitude;
	const long Prime = 2147483647L;

	public static SBValue Call( string name, List<SBValue> args )
	{
		switch ( name )
		{
			case "tick.interval":
				return Number( 1.0 / Positive( args[0] ) );
			case "tick.from_seconds":
				return TickFromSeconds( NonNegative( args[0] ), Positive( args[1] ) );
			case "tick.to_seconds":
				return Number( ReadInt( args[0] ) / Positive( args[1] ) );
			case "tick.step_count":
				return SBDataValue.Int( StepCount( NonNegative( args[0] ), NonNegative( args[1] ), Positive( args[2] ), OptionalInt( args, 3, 8, 1, 1000000 ) ) );
			case "tick.step_remainder":
				return StepRemainder( NonNegative( args[0] ), NonNegative( args[1] ), Positive( args[2] ), OptionalInt( args, 3, 8, 1, 1000000 ) );
			case "tick.frame_alpha":
				return FrameAlpha( NonNegative( args[0] ), Positive( args[1] ) );
			case "tick.snap_time":
				return SnapTime( Read( args[0] ), Positive( args[1] ) );
			case "tick.every_n":
				return SBDataValue.Bool( (ReadInt( args[0] ) - OptionalInt( args, 2, 0, -Limit, Limit )) % ReadInt( args[1], 1, Limit ) == 0 );
			case "tick.delta_clamped":
				return Number( Math.Min( NonNegative( args[0] ), Positive( args[1] ) ) * OptionalNonNegative( args, 2, 1.0 ) );
			case "tick.fps_from_ms":
				return Number( 1000.0 / Positive( args[0] ) );
			case "tick.budget_ratio":
				return Number( NonNegative( args[0] ) * Positive( args[1] ) / 1000.0 );
			case "tick.interp_delay":
				return Number( NonNegative( args[1] ) / Positive( args[0] ) );
			case "tick.rewind_tick":
				return RewindTick( args );

			case "schedule.reps_done":
				return SBDataValue.Int( RepsDone( Read( args[0] ), Positive( args[1] ), ReadInt( args[2], 1, Limit ), Read( args[3] ) ) );
			case "schedule.reps_left":
				var totalReps = ReadInt( args[2], 1, Limit );
				return SBDataValue.Int( totalReps - RepsDone( Read( args[0] ), Positive( args[1] ), totalReps, Read( args[3] ) ) );
			case "schedule.time_left":
				return RepeatNext( args, true );
			case "schedule.next_fire":
				return RepeatNext( args, false );
			case "schedule.in_window":
				return InWindow( Read( args[0] ), Read( args[1] ), NonNegative( args[2] ) );
			case "schedule.window_remaining":
				return WindowRemaining( Read( args[0] ), Read( args[1] ), NonNegative( args[2] ) );
			case "schedule.in_cycle_window":
				return InCycleWindow( args );
			case "schedule.backoff":
				return Backoff( Positive( args[0] ), ReadInt( args[1], 0, Limit ), ReadMin( args[2], 1.0 ), Read( args[3] ) );
			case "schedule.jitter":
				return Jitter( NonNegative( args[0] ), Unit( Read( args[1] ) ), ReadInt( args[2] ), ReadInt( args[3] ) );
			case "schedule.stagger_at":
				return Number( Read( args[0] ) + ReadInt( args[2], 0, Limit ) * NonNegative( args[1] ) );
			case "schedule.phase_index":
				return SBDataValue.Int( PhaseIndex( NonNegative( args[0] ), ParseRow( args[1], 1, true, true ) ) );
			case "schedule.phase_remaining":
				return Number( PhaseRemaining( NonNegative( args[0] ), ParseRow( args[1], 1, true, true ) ) );
			case "schedule.overlap":
				return Overlap( Read( args[0] ), Read( args[1] ), Read( args[2] ), Read( args[3] ) );

			case "cooldown.ready":
				return SBDataValue.Bool( Read( args[1] ) >= Read( args[0] ) );
			case "cooldown.remaining":
				return Number( Math.Max( 0.0, Read( args[0] ) - Read( args[1] ) ) );
			case "cooldown.until":
				return Number( Read( args[0] ) + NonNegative( args[1] ) );
			case "cooldown.trigger":
				var readyAt = Read( args[0] );
				var now = Read( args[1] );
				var duration = NonNegative( args[2] );
				return Number( now >= readyAt ? now + duration : readyAt );
			case "cooldown.extend":
				return CooldownExtend( args );
			case "cooldown.reduce":
				return Number( Math.Max( Read( args[1] ), Read( args[0] ) - NonNegative( args[2] ) ) );
			case "cooldown.gcd":
				return Number( Math.Max( 0.0, Math.Max( Read( args[0] ), Read( args[1] ) ) - Read( args[2] ) ) );
			case "cooldown.tokens":
				return Number( RefillTokens( NonNegative( args[0] ), Read( args[1] ), Read( args[2] ), Positive( args[3] ), Positive( args[4] ) ) );
			case "cooldown.token_wait":
				return TokenWait( args );
			case "cooldown.window_count":
				return SBDataValue.Int( WindowCount( ParseRow( args[0], 0, false, false ), Read( args[1] ), Positive( args[2] ) ) );
			case "cooldown.window_wait":
				return WindowWait( ParseRow( args[0], 0, false, false ), Read( args[1] ), Positive( args[2] ), (int)ReadInt( args[3], 1, SBVm.MaximumItems ) );
			case "cooldown.escalate":
				return Escalate( NonNegative( args[0] ), ReadInt( args[1], 0, Limit ), ReadMin( args[2], 1.0 ), Read( args[3] ) );

			case "stopwatch.elapsed":
				return Number( Math.Max( 0.0, Read( args[1] ) - Read( args[0] ) - OptionalNonNegative( args, 2, 0.0 ) ) );
			case "stopwatch.pause_add":
				return Number( NonNegative( args[0] ) + Math.Max( 0.0, Read( args[2] ) - Read( args[1] ) ) );
			case "stopwatch.lap_durations":
				return SBDataValue.Text( LapDurations( ParseRow( args[0], 0, false, true ) ) );
			case "stopwatch.best_lap_index":
				return SBDataValue.Int( BestLapIndex( ParseRow( args[0], 1, false, true ) ) );
			case "stopwatch.split_delta":
				return SplitDelta( NonNegative( args[0] ), ParseRow( args[1], 1, false, true ), args[2] );
			case "stopwatch.pace_eta":
				return PaceEta( NonNegative( args[0] ), NonNegative( args[1] ), args.Count > 2 ? Positive( args[2] ) : 1.0 );
			case "stopwatch.playtime_total":
				return PlaytimeTotal( ReadInt( args[0], 0, Limit ), ReadInt( args[1] ), ReadInt( args[2] ) );
			case "stopwatch.active_playtime":
				return Number( Math.Max( 0.0, NonNegative( args[0] ) - NonNegative( args[1] ) ) );
			case "stopwatch.active_ratio":
				return ActiveRatio( NonNegative( args[0] ), NonNegative( args[1] ) );
			case "stopwatch.milestone_remaining":
				return Number( Math.Max( 0.0, NonNegative( args[1] ) - NonNegative( args[0] ) ) );
			case "stopwatch.format_hms_ms":
				return SBDataValue.Text( FormatHmsMs( ReadRange( args[0], 0.0, 1000000000000.0 ) ) );
			case "stopwatch.format_nice":
				return SBDataValue.Text( FormatNice( ReadInt( args[0], 0, Limit ) ) );
		}
		throw new Exception( "Unknown schedule operation." );
	}

	static bool InRange( double value ) => double.IsFinite( value ) && Math.Abs( value ) <= SuperuserArgumentParser.MaximumMagnitude;

	static SBValue Number( double value )
	{
		if ( !InRange( value ) ) throw new Exception( "Schedule result out of range." );
		return SBDataValue.Number( value );
	}

	static double Read( SBValue arg )
	{
		if ( !SBChecker.Number( arg.Kind ) || !SuperuserArgumentParser.IsNumber( arg.Text ) ) throw new Exception( "Expected a number." );
		var value = SuperuserArgumentParser.ReadNumber( arg.Text );
		if ( !InRange( value ) ) throw new Exception( "Schedule argument out of range." );
		return value;
	}

	static double Positive( SBValue arg )
	{
		var value = Read( arg );
		if ( value <= 0.0 ) throw new Exception( "Expected a positive number." );
		return value;
	}

	static double NonNegative( SBValue arg )
	{
		var value = Read( arg );
		if ( value < 0.0 ) throw new Exception( "Expected a non-negative number." );
		return value;
	}

	static double OptionalNonNegative( List<SBValue> args, int index, double fallback ) => index < args.Count ? NonNegative( args[index] ) : fallback;

	static double ReadMin( SBValue arg, double min )
	{
		var value = Read( arg );
		if ( value < min ) throw new Exception( "Schedule argument below minimum." );
		return value;
	}

	static double ReadRange( SBValue arg, double min, double max )
	{
		var value = Read( arg );
		if ( value < min || value > max ) throw new Exception( "Schedule argument out of range." );
		return value;
	}

	static double Unit( double value )
	{
		if ( value < 0.0 || value > 1.0 ) throw new Exception( "Expected a value from 0 to 1." );
		return value;
	}

	static long ReadInt( SBValue arg, long min = -Limit, long max = Limit )
	{
		if ( arg.Kind != "int" || arg.Text.Length > 19 || !SuperuserArgumentParser.IsInteger( arg.Text ) ) throw new Exception( "Expected an integer." );
		var value = SuperuserArgumentParser.ReadInteger( arg.Text );
		if ( value < min || value > max ) throw new Exception( "Schedule integer out of range." );
		return value;
	}

	static long OptionalInt( List<SBValue> args, int index, long fallback, long min, long max ) => index < args.Count ? ReadInt( args[index], min, max ) : fallback;

	static List<double> ParseRow( SBValue arg, int minimum, bool positiveOnly, bool nonNegativeOnly )
	{
		if ( !SBChecker.Text( arg.Kind ) ) throw new Exception( "Expected a numeric text.pack row." );
		var fields = SBDatasets.Unpack( arg.Text, 32 );
		if ( fields is null || fields.Count < minimum ) throw new Exception( "Expected a valid numeric text.pack row." );
		var values = new List<double>( fields.Count );
		foreach ( var field in fields )
		{
			if ( !SuperuserArgumentParser.IsNumber( field ) ) throw new Exception( "Expected plain numbers in text.pack row." );
			var value = SuperuserArgumentParser.ReadNumber( field );
			if ( !InRange( value ) ) throw new Exception( "Row number out of range." );
			if ( positiveOnly && value <= 0.0 ) throw new Exception( "Expected positive numbers in row." );
			if ( nonNegativeOnly && value < 0.0 ) throw new Exception( "Expected non-negative numbers in row." );
			values.Add( value );
		}
		return values;
	}

	static SBValue TickFromSeconds( double seconds, double tickRate )
	{
		var raw = seconds * tickRate;
		if ( !double.IsFinite( raw ) || raw > Limit ) throw new Exception( "Tick count out of range." );
		var ticks = (long)Math.Floor( raw + 0.5 );
		if ( ticks > Limit ) throw new Exception( "Tick count out of range." );
		return SBDataValue.Int( ticks );
	}

	static long StepCount( double accumulator, double delta, double tickRate, long maxSteps )
	{
		var rawSteps = (accumulator + delta) * tickRate;
		if ( !double.IsFinite( rawSteps ) || rawSteps >= maxSteps ) return maxSteps;
		return (long)Math.Floor( rawSteps );
	}

	static SBValue StepRemainder( double accumulator, double delta, double tickRate, long maxSteps )
	{
		var total = accumulator + delta;
		var rawSteps = total * tickRate;
		if ( !double.IsFinite( rawSteps ) || rawSteps >= maxSteps ) return Number( 0.0 );
		var steps = (long)Math.Floor( rawSteps );
		return Number( Math.Max( 0.0, total - steps / tickRate ) );
	}

	static SBValue FrameAlpha( double remainder, double tickRate )
	{
		var alpha = remainder * tickRate;
		return Number( !double.IsFinite( alpha ) ? 1.0 : Math.Clamp( alpha, 0.0, 1.0 ) );
	}

	static SBValue SnapTime( double seconds, double tickRate )
	{
		var raw = seconds * tickRate;
		if ( !InRange( raw ) ) throw new Exception( "Snapped tick out of range." );
		var rounded = raw >= 0.0 ? Math.Floor( raw + 0.5 ) : Math.Ceiling( raw - 0.5 );
		return Number( rounded / tickRate );
	}

	static SBValue RewindTick( List<SBValue> args )
	{
		var serverTick = ReadInt( args[0] );
		var pingMs = NonNegative( args[1] );
		var tickRate = Positive( args[2] );
		var interp = OptionalNonNegative( args, 3, 0.0 );
		var rawRewind = (pingMs / 1000.0 + interp) * tickRate;
		long rewind;
		if ( args.Count > 4 )
		{
			var maxRewind = ReadInt( args[4], 0, Limit );
			if ( !double.IsFinite( rawRewind ) || rawRewind >= maxRewind ) rewind = maxRewind;
			else
			{
				rewind = (long)Math.Floor( rawRewind + 0.5 );
				if ( rewind > maxRewind ) rewind = maxRewind;
			}
		}
		else
		{
			if ( !double.IsFinite( rawRewind ) || rawRewind > Limit ) throw new Exception( "Rewind ticks out of range." );
			rewind = (long)Math.Floor( rawRewind + 0.5 );
			if ( rewind > Limit ) throw new Exception( "Rewind ticks out of range." );
		}
		var target = serverTick - rewind;
		if ( target < -Limit || target > Limit ) throw new Exception( "Rewind tick out of range." );
		return SBDataValue.Int( target );
	}

	static long RepsDone( double started, double interval, long maxReps, double now )
	{
		if ( now < started + interval ) return 0L;
		var count = (now - started) / interval;
		if ( !double.IsFinite( count ) || count >= maxReps ) return maxReps;
		return (long)Math.Floor( count );
	}

	static SBValue RepeatNext( List<SBValue> args, bool relative )
	{
		var started = Read( args[0] );
		var interval = Positive( args[1] );
		var maxReps = ReadInt( args[2], 1, Limit );
		var now = Read( args[3] );
		var done = RepsDone( started, interval, maxReps, now );
		if ( done >= maxReps ) return Number( -1.0 );
		var next = started + (done + 1L) * interval;
		if ( !InRange( next ) ) throw new Exception( "Schedule fire time out of range." );
		return Number( relative ? Math.Max( 0.0, next - now ) : next );
	}

	static SBValue InWindow( double now, double start, double duration )
	{
		var end = start + duration;
		if ( !double.IsFinite( end ) ) throw new Exception( "Window end out of range." );
		return SBDataValue.Bool( now >= start && now < end );
	}

	static SBValue WindowRemaining( double now, double start, double duration )
	{
		var end = start + duration;
		if ( !double.IsFinite( end ) ) throw new Exception( "Window end out of range." );
		if ( now < start || now >= end ) return Number( 0.0 );
		return Number( Math.Max( 0.0, end - now ) );
	}

	static SBValue InCycleWindow( List<SBValue> args )
	{
		var now = Read( args[0] );
		var period = Positive( args[1] );
		var active = ReadRange( args[2], 0.0, period );
		var anchor = args.Count > 3 ? Read( args[3] ) : 0.0;
		var offset = (now - anchor) % period;
		if ( offset < 0.0 ) offset += period;
		if ( offset >= period ) offset = 0.0;
		return SBDataValue.Bool( offset < active );
	}

	static SBValue Backoff( double baseSeconds, long attempt, double factor, double maxSeconds )
	{
		if ( maxSeconds < baseSeconds ) throw new Exception( "Expected maxSeconds >= baseSeconds." );
		if ( attempt == 0 || factor == 1.0 ) return Number( baseSeconds );
		var delay = baseSeconds * Math.Pow( factor, attempt );
		return Number( !double.IsFinite( delay ) ? maxSeconds : Math.Min( maxSeconds, delay ) );
	}

	static long Mix( long key, long n )
	{
		var a = key % Prime;
		if ( a < 0 ) a += Prime;
		var b = n % Prime;
		if ( b < 0 ) b += Prime;
		var h = (a * 48271L + b + 19937L) % Prime;
		h = ((h ^ (h >> 16)) * 73244475L) % Prime;
		h = ((h ^ (h >> 16)) * 73244475L) % Prime;
		return (h ^ (h >> 16)) % Prime;
	}

	static SBValue Jitter( double delay, double ratio, long seed, long index )
	{
		var sample = Mix( seed, index );
		var signed = 2.0 * ((double)sample / (Prime - 1)) - 1.0;
		return Number( Math.Max( 0.0, delay * (1.0 + ratio * signed) ) );
	}

	static int PhaseIndex( double elapsed, List<double> phases )
	{
		var sum = 0.0;
		for ( var i = 0; i < phases.Count; i++ )
		{
			sum += phases[i];
			if ( elapsed < sum ) return i;
		}
		return -1;
	}

	static double PhaseRemaining( double elapsed, List<double> phases )
	{
		var sum = 0.0;
		for ( var i = 0; i < phases.Count; i++ )
		{
			sum += phases[i];
			if ( elapsed < sum ) return Math.Max( 0.0, sum - elapsed );
		}
		return 0.0;
	}

	static SBValue Overlap( double startA, double endA, double startB, double endB )
	{
		if ( endA < startA || endB < startB ) throw new Exception( "Interval end must be at least start." );
		return Number( Math.Max( 0.0, Math.Min( endA, endB ) - Math.Max( startA, startB ) ) );
	}

	static SBValue CooldownExtend( List<SBValue> args )
	{
		var readyAt = Read( args[0] );
		var now = Read( args[1] );
		var extra = NonNegative( args[2] );
		var next = Math.Max( readyAt, now ) + extra;
		if ( args.Count > 3 )
		{
			var maxRemaining = NonNegative( args[3] );
			next = Math.Min( next, now + maxRemaining );
		}
		return Number( next );
	}

	static double RefillTokens( double stored, double lastAt, double now, double rate, double capacity )
	{
		var elapsed = Math.Max( 0.0, now - lastAt );
		var added = elapsed * rate;
		return !double.IsFinite( added ) ? capacity : Math.Min( capacity, stored + added );
	}

	static SBValue TokenWait( List<SBValue> args )
	{
		var capacity = Positive( args[4] );
		var rate = Positive( args[3] );
		var cost = args.Count > 5 ? ReadRange( args[5], 0.0, capacity ) : 1.0;
		if ( cost <= 0.0 ) throw new Exception( "Expected a positive token cost." );
		var tokens = RefillTokens( NonNegative( args[0] ), Read( args[1] ), Read( args[2] ), rate, capacity );
		return Number( tokens >= cost ? 0.0 : (cost - tokens) / rate );
	}

	static long WindowCount( List<double> timestamps, double now, double windowSeconds )
	{
		var start = now - windowSeconds;
		long count = 0;
		foreach ( var t in timestamps )
			if ( t > start && t <= now ) count++;
		return count;
	}

	static SBValue WindowWait( List<double> timestamps, double now, double windowSeconds, int limit )
	{
		var start = now - windowSeconds;
		var active = new List<double>( timestamps.Count );
		foreach ( var t in timestamps )
			if ( t > start && t <= now ) active.Add( t );
		if ( active.Count < limit ) return Number( 0.0 );
		active.Sort();
		return Number( Math.Max( 0.0, active[active.Count - limit] + windowSeconds - now ) );
	}

	static SBValue Escalate( double baseSeconds, long strikes, double multiplier, double maxSeconds )
	{
		if ( maxSeconds < baseSeconds ) throw new Exception( "Expected maxSeconds >= baseSeconds." );
		if ( strikes == 0 ) return Number( 0.0 );
		var delay = baseSeconds * Math.Pow( multiplier, strikes - 1L );
		return Number( !double.IsFinite( delay ) ? maxSeconds : Math.Min( maxSeconds, delay ) );
	}

	static string LapDurations( List<double> splits )
	{
		if ( splits.Count == 0 ) return "";
		var laps = new List<string>( splits.Count );
		var previous = 0.0;
		for ( var i = 0; i < splits.Count; i++ )
		{
			if ( splits[i] < previous ) throw new Exception( "Cumulative splits must be non-decreasing." );
			laps.Add( SuperuserArgumentParser.Format( splits[i] - previous ) );
			previous = splits[i];
		}
		return SBDatasets.Pack( laps );
	}

	static long BestLapIndex( List<double> laps )
	{
		var bestIndex = 0;
		var bestValue = laps[0];
		for ( var i = 1; i < laps.Count; i++ )
		{
			if ( laps[i] < bestValue )
			{
				bestValue = laps[i];
				bestIndex = i;
			}
		}
		return bestIndex;
	}

	static SBValue SplitDelta( double currentElapsed, List<double> targets, SBValue indexArg )
	{
		var index = (int)ReadInt( indexArg, 0, targets.Count - 1 );
		return Number( currentElapsed - targets[index] );
	}

	static SBValue PaceEta( double elapsed, double progress, double target )
	{
		if ( progress >= target ) return Number( 0.0 );
		if ( progress == 0.0 || elapsed == 0.0 ) return Number( -1.0 );
		return Number( elapsed * (target - progress) / progress );
	}

	static SBValue PlaytimeTotal( long savedSeconds, long sessionStart, long now )
	{
		var session = now > sessionStart ? now - sessionStart : 0L;
		if ( session > Limit - savedSeconds ) throw new Exception( "Playtime total out of range." );
		return SBDataValue.Int( savedSeconds + session );
	}

	static SBValue ActiveRatio( double totalSeconds, double afkSeconds )
	{
		if ( totalSeconds == 0.0 ) return Number( 0.0 );
		return Number( Math.Clamp( 1.0 - afkSeconds / totalSeconds, 0.0, 1.0 ) );
	}

	static string Pad( long value, int width ) => SuperuserArgumentParser.Whole( value ).PadLeft( width, '0' );

	static string FormatHmsMs( double seconds )
	{
		var totalMs = (long)Math.Floor( seconds * 1000.0 + 0.5 );
		var ms = totalMs % 1000;
		var totalSec = totalMs / 1000;
		var s = totalSec % 60;
		var m = (totalSec / 60) % 60;
		var h = totalSec / 3600;
		return Pad( h, 2 ) + ":" + Pad( m, 2 ) + ":" + Pad( s, 2 ) + "." + Pad( ms, 3 );
	}

	static string FormatNice( long seconds )
	{
		if ( seconds == 0 ) return "0s";
		var sb = new StringBuilder();
		AppendUnit( sb, seconds / 604800L, "w" );
		AppendUnit( sb, seconds % 604800L / 86400L, "d" );
		AppendUnit( sb, seconds % 86400L / 3600L, "h" );
		AppendUnit( sb, seconds % 3600L / 60L, "m" );
		AppendUnit( sb, seconds % 60L, "s" );
		return sb.ToString();
	}

	static void AppendUnit( StringBuilder sb, long count, string suffix )
	{
		if ( count <= 0 ) return;
		if ( sb.Length > 0 ) sb.Append( ' ' );
		sb.Append( SuperuserArgumentParser.Whole( count ) ).Append( suffix );
	}
}
