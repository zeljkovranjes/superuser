/// <summary>The engine completes a decision after all listeners return. Keep its event only until the next physics step.</summary>
public sealed class SBWorldSignalRequest
{
	public GameObject Root;
	public Connection Actor;
	public string Mode;
	public IPhysgunEvent.GrabEvent Beam;
	public PlayerCarryEvent Hand;
	public bool Cancelled => Beam is not null ? Beam.Cancelled : Hand is not null && Hand.Cancelled;

	public string Read( SBWorldSignalSandbox view, string field )
	{
		if ( view.Script.EventName != "gripState.request" && view.Script.EventName != "gripState.settled" ) return "";
		if ( field == "cancelled" ) return SBWorldSignalSandbox.Bool( Cancelled );
		if ( Hand is null ) return "";
		if ( field == "mass" ) return SBWorldSignalSandbox.Number( Hand.Mass );
		if ( field == "maxMass" ) return SBWorldSignalSandbox.Number( Hand.MaxMass );
		if ( field == "body" ) return view.Objects.Observe( Hand.Body?.GameObject );
		return "";
	}
}
