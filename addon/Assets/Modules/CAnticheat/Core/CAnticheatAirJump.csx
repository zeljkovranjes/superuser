/// <summary>
/// Air jumps in a player's history: gravity only ever takes vertical speed away from someone in the air, so a sudden
/// gain of about a jump's speed while nothing was under their feet (before it, and for a moment after it) is a jump
/// made in mid-air. Vertical speed is read from the recorded heights over a short span either side of each tick, with
/// gravity's share over that span given back, so a free fall reads 0 and a jump reads about the jump speed.
/// </summary>
public sealed class CAnticheatAirJump
{
	/// <summary>
	/// After the kick the player must be going up at least this share of it: uneven updates of someone falling read as
	/// a kick while they keep falling (27 of 101 honest flags), a jump in mid-air goes up.
	/// </summary>
	public const double RiseShare = 0.3;

	/// <summary>The host time of the strongest kick found.</summary>
	public double At { get; private set; }

	/// <summary>Its gain in upward speed (units/s).</summary>
	public double Kick { get; private set; }

	/// <summary>Seconds in the air before it (at least the history's length when no footing is in it).</summary>
	public double Airborne { get; private set; }

	/// <summary>Where the player last stood before it (the oldest tick when no footing is in the history).</summary>
	public float BackX { get; private set; }
	public float BackY { get; private set; }
	public float BackZ { get; private set; }

	/// <summary>Where the player was just before the kick (for the support test at that spot).</summary>
	public float FromX { get; private set; }
	public float FromY { get; private set; }
	public float FromZ { get; private set; }

	/// <summary>
	/// Where the kick began (its lowest point): a landing between two of the host's looks has ground right there
	/// (live server, 2026-12-16: 13 of 101 honest flags had touched down a moment earlier), a jump in mid-air hasn't.
	/// </summary>
	public float KickX { get; private set; }
	public float KickY { get; private set; }
	public float KickZ { get; private set; }

	/// <summary>
	/// Looks at the ticks after <paramref name="since"/> up to <paramref name="latest"/> (each needs
	/// <paramref name="after"/> seconds recorded after it) for a gain of at least <paramref name="least"/> units/s in
	/// upward speed, read over <paramref name="span"/> either side of the tick a span back (where the kick shows whole),
	/// while no tick from <paramref name="grace"/> before that to <paramref name="after"/> past it stood on anything.
	/// <paramref name="gravity"/> in units/s². True with the strongest such kick in <see cref="Kick"/> and the others.
	/// </summary>
	public bool Find( CAnticheatHistory history, double since, double latest, double span, double grace, double after, double gravity, double least )
	{
		Kick = 0.0;
		if ( history is null || history.Ticks < 3 ) return false;
		var oldest = history.TickTime( history.Ticks - 1 );
		for ( int back = 0; back < history.Ticks; back++ )
		{
			var t = history.TickTime( back );
			if ( t > latest ) continue;
			if ( t <= since ) break;
			var start = t - 2 * span;
			// The grace before the kick must be in the history, or a jump off the ground can't be told apart
			if ( t - span - grace < oldest || start < oldest ) break;
			if ( !history.Seek( start ) ) continue;
			var z0 = history.SeekZ;
			var x0 = history.SeekX;
			var y0 = history.SeekY;
			if ( !history.Seek( t - span ) ) continue;
			var z1 = history.SeekZ;
			var x1 = history.SeekX;
			var y1 = history.SeekY;
			var kick = ((history.TickZ( back ) - z1) - (z1 - z0)) / span + gravity * span;
			if ( kick < least || kick <= Kick ) continue;
			if ( (history.TickZ( back ) - z1) / span < least * RiseShare ) continue;
			// A one-update height correction can look like a powerful kick, then immediately resume falling.
			// The history already covers the follow-through; require a rise there too.
			if ( after > 0 && (!history.Seek( t + Math.Min( span, after ) ) || history.SeekZ <= history.TickZ( back )) ) continue;
			var footing = LastFooting( history, t + after );
			if ( footing >= 0 && history.TickTime( footing ) >= t - span - grace ) continue;
			Keep( history, footing, t, kick, x0, y0, z0 );
			KickX = x1;
			KickY = y1;
			KickZ = z1;
		}

		return Kick > 0;
	}

	void Keep( CAnticheatHistory history, int footing, double t, double kick, float x0, float y0, float z0 )
	{
		var back = footing >= 0 ? footing : history.Ticks - 1;
		At = t;
		Kick = kick;
		Airborne = t - history.TickTime( back );
		BackX = history.TickX( back );
		BackY = history.TickY( back );
		BackZ = history.TickZ( back );
		FromX = x0;
		FromY = y0;
		FromZ = z0;
	}

	// The newest tick at or before the time that stood on something (its back index), or -1
	static int LastFooting( CAnticheatHistory history, double time )
	{
		for ( int back = 0; back < history.Ticks; back++ )
		{
			if ( history.TickTime( back ) > time ) continue;
			if ( history.TickGrounded( back ) ) return back;
		}

		return -1;
	}
}
