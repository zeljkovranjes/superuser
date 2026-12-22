/// <summary>All apps draw from one client frame allowance. Charge just completed work, not time spent idle.</summary>
public sealed class SBGuiFrame
{
	public const double Seconds = 0.002;
	// Ticks a studio page may draw in one frame. A long page appears a few frames later instead of holding one up.
	public const long Page = 40000;
	// One expensive render yields the frame, but only repeated severe stalls pause the app.
	// A studio page is opened on purpose and builds a whole form at once, so it may take longer before that counts.
	public static bool ShouldPause( double elapsed, ref int slow, bool studio = false )
	{
		if ( elapsed > (studio ? 0.050 : 0.010) ) return ++slow >= 5;
		if ( slow > 0 ) slow--;
		return false;
	}
	public int Steps;
	public double Used;
	public bool Full => Used >= Seconds || Steps >= SBVm.MaximumSteps;
	public void Begin() { Steps = 0; Used = 0; }
	public void Charge( int steps, double elapsed ) { Steps += steps; Used += elapsed; }
}
