/// <summary>All apps draw from one client frame allowance. Charge just completed work, not time spent idle.</summary>
public sealed class SBGuiFrame
{
	public const double Seconds = 0.002;
	// One expensive render yields the frame, but only repeated severe stalls pause the app.
	public static bool ShouldPause( double elapsed, ref int slow )
	{
		if ( elapsed > 0.010 ) return ++slow >= 5;
		if ( slow > 0 ) slow--;
		return false;
	}
	public int Steps;
	public double Used;
	public bool Full => Used >= Seconds || Steps >= SBVm.MaximumSteps;
	public void Begin() { Steps = 0; Used = 0; }
	public void Charge( int steps, double elapsed ) { Steps += steps; Used += elapsed; }
}
