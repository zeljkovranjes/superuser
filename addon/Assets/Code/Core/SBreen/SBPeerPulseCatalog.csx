/// <summary>Connection liveness only. A client able to echo a challenge need not be running unmodified code.</summary>
public static class SBPeerPulseCatalog
{
	public static void Load()
	{
		SBCatalog.Add( "pulse.send", "target:player timeout:number", "bool", "motion.sample", "Request a private echo from a visible remote peer. Base timeout: 3-60 seconds plus bounded network allowance. Requires an enabled pulse.result handler. False if unavailable, limited or already pending for this module. No challenge data enters scripts." );
		SBCatalog.Event( "pulse.result", "target:player status:string sent:number rtt:number jitter:number timeout:number", "This module's echo outcome: answered, late (expired but seen during a 2s holdback), or unanswered. Seconds: server.clock sent time, round trip (-1 if unanswered), smoothed variation and total time allowed. Disconnects, observer changes and host stalls can discard observations. No caller authority; cannot attest client integrity." );
	}
}
