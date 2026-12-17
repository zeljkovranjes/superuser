/// <summary>
/// Early checkpoints after staff actions while remote storage is in use, so a change reaches the remote copy at once:
/// one is due 1 s after the action (actions in that second share it), never sooner than max( <see cref="ShortestGap"/>,
/// <see cref="Factor"/> times the last checkpoint's length ) after the last checkpoint, none while a checkpoint takes
/// longer than <see cref="Cutoff"/>, and at most <see cref="MostEarly"/> in any <see cref="WindowSeconds"/>. Past that,
/// changes wait for the normal 45 s checkpoint. Times are seconds on the caller's clock.
/// </summary>
public sealed class SuperuserRemoteSaveBudget
{
	public static readonly double Cutoff = 0.5;
	public static readonly double Factor = 20.0;
	public static readonly double ShortestGap = 2.0;
	public static readonly int MostEarly = 20;
	public static readonly double WindowSeconds = 600.0;

	// When the last MostEarly early checkpoints were due, oldest at _next (a ring)
	double[] _early = new double[20];
	int _next;
	double _lastAt = -1000000.0;
	double _lastSeconds;

	public SuperuserRemoteSaveBudget()
	{
		for ( var i = 0; i < _early.Length; i++ ) _early[i] = -1000000.0;
	}

	/// <summary>When the early checkpoint is due; -1 when none is.</summary>
	public double Due { get; private set; } = -1.0;

	/// <summary>A staff action asks for an early checkpoint. True when one was set (or is set already).</summary>
	public bool Ask( double now )
	{
		if ( Due >= 0.0 ) return true;
		if ( _lastSeconds > Cutoff || now - _early[_next] < WindowSeconds ) return false;
		Due = Math.Max( now + 1.0, _lastAt + Math.Max( ShortestGap, Factor * _lastSeconds ) );
		_early[_next] = Due;
		_next = (_next + 1) % MostEarly;
		return true;
	}

	/// <summary>Whether the early checkpoint is due now.</summary>
	public bool IsDue( double now ) => Due >= 0.0 && now >= Due;

	/// <summary>A checkpoint ran at <paramref name="now"/> and took <paramref name="seconds"/>.</summary>
	public void Checkpointed( double now, double seconds )
	{
		_lastAt = now;
		_lastSeconds = seconds;
		Due = -1.0;
	}
}
