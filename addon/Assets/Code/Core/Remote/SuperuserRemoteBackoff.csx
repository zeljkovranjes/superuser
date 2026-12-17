/// <summary>
/// When remote storage may try again after a request got nothing: 5 s after the first failure, doubling with each one
/// after it, at most 5 minutes; the first answer ends it. While failing, one request at a time. Each failed download is
/// a line in the host console, so a service that stays down costs a few lines and then one every 5 minutes.
/// </summary>
public sealed class SuperuserRemoteBackoff
{
	public static readonly double FirstSeconds = 5.0;
	public static readonly double MostSeconds = 300.0;

	/// <summary>Failures since the last answer.</summary>
	public int Fails { get; private set; }

	/// <summary>Nothing starts before this (seconds, the caller's clock).</summary>
	public double HoldUntil { get; private set; }

	/// <summary>When the first of the current failures happened (the caller's clock), -1 while answers come.</summary>
	public double FailingSince { get; private set; } = -1.0;

	public bool MayStart( double now ) => now >= HoldUntil;

	public void Answered()
	{
		Fails = 0;
		HoldUntil = 0.0;
		FailingSince = -1.0;
	}

	public void Missed( double now )
	{
		if ( Fails == 0 ) FailingSince = now;
		Fails++;
		var pause = Math.Min( MostSeconds, FirstSeconds * Math.Pow( 2.0, Math.Min( Fails - 1, 16 ) ) );
		HoldUntil = Math.Max( HoldUntil, now + pause );
	}
}
