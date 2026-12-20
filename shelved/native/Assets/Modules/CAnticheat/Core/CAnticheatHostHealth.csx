/// <summary>
/// Whether the host itself just hitched: a long gap between two host frames freezes every player's recorded movement
/// at once and then lets it jump ahead, which reads as a stall, a teleport, a burst of speed or a mid-air kick for
/// everyone. Movement checks leave players alone for a moment after one (measured on the live server of 2026-12-16:
/// 87 % of honest fake-lag flags and 66 % of honest teleport flags came within 3 s of another player's).
/// </summary>
public sealed class CAnticheatHostHealth
{
	/// <summary>A gap between host frames at least this long is a hitch (10 frames a second).</summary>
	public const double Hitch = 0.1;

	double _last = -1;

	/// <summary>When the last hitch ended (host clock); far in the past when none.</summary>
	public double HitchAt { get; private set; } = -1000000;

	/// <summary>How long the last hitch lasted (s).</summary>
	public double HitchSeconds { get; private set; }

	/// <summary>Once a host frame.</summary>
	public void Frame( double now )
	{
		if ( _last >= 0 && (now < _last || now - _last >= Hitch) )
		{
			HitchAt = now;
			HitchSeconds = Math.Max( 0.0, now - _last );
		}

		_last = now;
	}

	/// <summary>Whether a hitch ended in the last <paramref name="seconds"/>.</summary>
	public bool HitchedWithin( double now, double seconds ) => now - HitchAt <= seconds;

	public void Reset()
	{
		_last = -1.0;
		HitchAt = -1000000.0;
		HitchSeconds = 0.0;
	}
}
