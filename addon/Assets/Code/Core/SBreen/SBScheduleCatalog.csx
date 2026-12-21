/// <summary>Pure tick, schedule, cooldown and stopwatch math. Times and rows come from the caller; no actual timers or host state.</summary>
public static class SBScheduleCatalog
{
	public static void Load()
	{
		SBCatalog.Pure( 15, "tick.interval", "tickRate:number", "number", "Seconds per simulation tick (1 / tickRate) for a positive tick rate." );
		SBCatalog.Pure( 15, "tick.from_seconds", "seconds:number tickRate:number", "int", "Convert non-negative seconds to whole simulation ticks at positive tickRate, rounding half away from zero." );
		SBCatalog.Pure( 15, "tick.to_seconds", "ticks:int tickRate:number", "number", "Convert signed simulation ticks to seconds at positive tickRate." );
		SBCatalog.Pure( 15, "tick.step_count", "accumulator:number delta:number tickRate:number maxSteps?:int", "int", "Fixed-timestep simulation ticks due for non-negative accumulator + delta at positive tickRate, capped by maxSteps (1-1000000, default 8)." );
		SBCatalog.Pure( 15, "tick.step_remainder", "accumulator:number delta:number tickRate:number maxSteps?:int", "number", "Unconsumed accumulator seconds after fixed-timestep ticks, dropping backlog beyond maxSteps (1-1000000, default 8)." );
		SBCatalog.Pure( 15, "tick.frame_alpha", "remainder:number tickRate:number", "number", "Render interpolation fraction in 0..1 from non-negative remainder seconds at positive tickRate." );
		SBCatalog.Pure( 15, "tick.snap_time", "seconds:number tickRate:number", "number", "Snap signed seconds to the nearest simulation tick boundary at positive tickRate." );
		SBCatalog.Pure( 15, "tick.every_n", "tick:int intervalTicks:int phase?:int", "bool", "True when signed tick matches positive intervalTicks offset by phase (default 0)." );
		SBCatalog.Pure( 15, "tick.delta_clamped", "delta:number maxDelta:number timeScale?:number", "number", "Clamp non-negative frame delta to positive maxDelta and scale by non-negative timeScale (default 1)." );
		SBCatalog.Pure( 15, "tick.fps_from_ms", "frameMs:number", "number", "Instantaneous frames per second from positive frame duration in milliseconds." );
		SBCatalog.Pure( 15, "tick.budget_ratio", "usedMs:number tickRate:number", "number", "Fraction of one tick's millisecond budget consumed by non-negative usedMs; above 1 indicates overrun." );
		SBCatalog.Pure( 15, "tick.interp_delay", "tickRate:number interpRatio:number", "number", "Client interpolation buffer in seconds (interpRatio / tickRate) for positive tickRate and non-negative interpRatio." );
		SBCatalog.Pure( 15, "tick.rewind_tick", "serverTick:int pingMs:number tickRate:number interpSeconds?:number maxRewindTicks?:int", "int", "Lag-compensated tick rewound from serverTick by pingMs and optional interpSeconds (default 0), optionally capped at maxRewindTicks." );

		SBCatalog.Pure( 15, "schedule.reps_done", "started:number interval:number maxReps:int now:number", "int", "Completed repetitions in 0..maxReps by now for a finite repeating schedule with positive interval and maxReps." );
		SBCatalog.Pure( 15, "schedule.reps_left", "started:number interval:number maxReps:int now:number", "int", "Remaining repetitions in 0..maxReps at now for a finite repeating schedule with positive interval and maxReps." );
		SBCatalog.Pure( 15, "schedule.time_left", "started:number interval:number maxReps:int now:number", "number", "Seconds until the next scheduled fire at or after now, or -1 once all maxReps fires have elapsed." );
		SBCatalog.Pure( 15, "schedule.next_fire", "started:number interval:number maxReps:int now:number", "number", "Timestamp of the next scheduled repetition strictly after now for 1..maxReps, or -1 after the final fire." );
		SBCatalog.Pure( 15, "schedule.in_window", "now:number start:number duration:number", "bool", "True when now falls within [start, start + duration) for non-negative duration." );
		SBCatalog.Pure( 15, "schedule.window_remaining", "now:number start:number duration:number", "number", "Seconds remaining inside [start, start + duration), or 0 outside the window." );
		SBCatalog.Pure( 15, "schedule.in_cycle_window", "now:number period:number activeLength:number anchor?:number", "bool", "True during the first activeLength seconds of each repeating positive period from anchor (default 0)." );
		SBCatalog.Pure( 15, "schedule.backoff", "baseSeconds:number attempt:int factor:number maxSeconds:number", "number", "Bounded exponential retry delay min(maxSeconds, baseSeconds * factor^attempt) for attempt >= 0 and factor >= 1." );
		SBCatalog.Pure( 15, "schedule.jitter", "delay:number ratio:number seed:int index:int", "number", "Deterministic jittered delay in [delay * (1 - ratio), delay * (1 + ratio)] for non-negative delay and ratio in 0..1." );
		SBCatalog.Pure( 15, "schedule.stagger_at", "start:number spacing:number index:int", "number", "Scheduled timestamp start + index * spacing for non-negative index and spacing." );
		SBCatalog.Pure( 15, "schedule.phase_index", "elapsed:number durationsRow:string", "int", "Zero-based active phase at non-negative elapsed across a text.pack row of 1-32 positive durations, or -1 when finished." );
		SBCatalog.Pure( 15, "schedule.phase_remaining", "elapsed:number durationsRow:string", "number", "Seconds left in the active phase of a text.pack row of 1-32 positive durations, or 0 when finished." );
		SBCatalog.Pure( 15, "schedule.overlap", "startA:number endA:number startB:number endB:number", "number", "Shared seconds between two intervals [startA, endA] and [startB, endB] (end >= start), or 0 if disjoint." );

		SBCatalog.Pure( 15, "cooldown.ready", "readyAt:number now:number", "bool", "True when now is at or past the readyAt timestamp." );
		SBCatalog.Pure( 15, "cooldown.remaining", "readyAt:number now:number", "number", "Non-negative seconds remaining until readyAt." );
		SBCatalog.Pure( 15, "cooldown.until", "now:number duration:number", "number", "Ready timestamp now + duration for non-negative duration." );
		SBCatalog.Pure( 15, "cooldown.trigger", "readyAt:number now:number duration:number", "number", "Start a new non-negative cooldown at now + duration if ready, otherwise preserve readyAt." );
		SBCatalog.Pure( 15, "cooldown.extend", "readyAt:number now:number extra:number maxRemaining?:number", "number", "Extend max(readyAt, now) by non-negative extra seconds, optionally capping remaining wait at maxRemaining." );
		SBCatalog.Pure( 15, "cooldown.reduce", "readyAt:number now:number amount:number", "number", "Reduce readyAt by non-negative amount seconds without going earlier than now." );
		SBCatalog.Pure( 15, "cooldown.gcd", "readyAt:number globalReadyAt:number now:number", "number", "Effective remaining seconds considering both an ability readyAt and a shared globalReadyAt." );
		SBCatalog.Pure( 15, "cooldown.tokens", "storedTokens:number lastAt:number now:number ratePerSecond:number capacity:number", "number", "Refilled token bucket count in 0..capacity after advancing from lastAt to now at positive ratePerSecond." );
		SBCatalog.Pure( 15, "cooldown.token_wait", "storedTokens:number lastAt:number now:number ratePerSecond:number capacity:number cost?:number", "number", "Seconds until cost tokens (default 1, positive up to capacity) are available, or 0 if ready now." );
		SBCatalog.Pure( 15, "cooldown.window_count", "timestampsRow:string now:number windowSeconds:number", "int", "Count timestamps in a text.pack row (0-32 numbers) inside (now - windowSeconds, now] for positive windowSeconds." );
		SBCatalog.Pure( 15, "cooldown.window_wait", "timestampsRow:string now:number windowSeconds:number limit:int", "number", "Seconds until a sliding window of limit (1-32) events over positive windowSeconds has room, or 0 when under limit." );
		SBCatalog.Pure( 15, "cooldown.escalate", "baseSeconds:number strikes:int multiplier:number maxSeconds:number", "number", "Escalating delay: 0 for 0 strikes, otherwise min(maxSeconds, baseSeconds * multiplier^(strikes - 1))." );

		SBCatalog.Pure( 15, "stopwatch.elapsed", "started:number now:number pausedTotal?:number", "number", "Net elapsed seconds max(0, (now - started) - pausedTotal) for non-negative pausedTotal (default 0)." );
		SBCatalog.Pure( 15, "stopwatch.pause_add", "pausedTotal:number pausedAt:number now:number", "number", "Add non-negative pause span max(0, now - pausedAt) onto non-negative pausedTotal when resuming." );
		SBCatalog.Pure( 15, "stopwatch.lap_durations", "splitsRow:string", "string", "Convert a text.pack row of 0-32 non-decreasing non-negative cumulative splits into individual lap durations." );
		SBCatalog.Pure( 15, "stopwatch.best_lap_index", "lapsRow:string", "int", "Zero-based index of the shortest lap in a nonempty text.pack row of 1-32 non-negative lap durations." );
		SBCatalog.Pure( 15, "stopwatch.split_delta", "currentElapsed:number targetSplitsRow:string splitIndex:int", "number", "Signed time difference currentElapsed - targetSplit (negative means ahead) at zero-based splitIndex." );
		SBCatalog.Pure( 15, "stopwatch.pace_eta", "elapsed:number progress:number target?:number", "number", "Estimated seconds left to reach positive target (default 1) at current pace, 0 when reached, or -1 if unstarted." );
		SBCatalog.Pure( 15, "stopwatch.playtime_total", "savedSeconds:int sessionStart:int now:int", "int", "Add non-negative savedSeconds and current session max(0, now - sessionStart) within VM integer range." );
		SBCatalog.Pure( 15, "stopwatch.active_playtime", "totalSeconds:number afkSeconds:number", "number", "Active playtime max(0, totalSeconds - afkSeconds) from non-negative totals." );
		SBCatalog.Pure( 15, "stopwatch.active_ratio", "totalSeconds:number afkSeconds:number", "number", "Active fraction in 0..1 from non-negative totalSeconds and afkSeconds, returning 0 when totalSeconds is 0." );
		SBCatalog.Pure( 15, "stopwatch.milestone_remaining", "playedSeconds:number targetSeconds:number", "number", "Non-negative seconds remaining until targetSeconds of playtime." );
		SBCatalog.Pure( 15, "stopwatch.format_hms_ms", "seconds:number", "string", "Format non-negative seconds up to 1e12 as HH:MM:SS.mmm rounded to the nearest millisecond." );
		SBCatalog.Pure( 15, "stopwatch.format_nice", "seconds:int", "string", "Format non-negative whole seconds as full multi-unit playtime (e.g. 1w 2d 3h 4m 5s, or 0s)." );
	}
}
