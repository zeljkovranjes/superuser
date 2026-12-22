/// <summary>Published observers kept 5,000 steps each. New events cannot multiply their allowance by adding handlers.</summary>
public static class SBEventBudget
{
	public static SBVm Begin( string name )
	{
		if ( name == "stop" ) return SBVm.ForStop();
		if ( name.StartsWith( "gui." ) || name.StartsWith( "data." ) || name.StartsWith( "exports." )
			|| SBMenuCatalog.Combat( name ) || name == "player.use" || name == "prop.removed" || name == "vehicle.enter"
			|| name == "vehicle.exit" || name == "chat.typing" || name == "game.state"
			|| name == "combat.batch" || name == "combat.summary" ) return new SBVm();
		return null;
	}

	public static SBVm Handler( SBVm shared ) => shared ?? new SBVm();

	// A legacy request is indivisible. Apply backpressure between requests, not halfway through one.
	public const int BatchSteps = 10000;
	public const int CallSteps = 100;
	public static bool More( int sent, int queued, int remaining ) => sent < queued && sent < 4 && remaining > CallSteps;
	public static int Cost( long before, long after ) => CallSteps + (int)(after - before);
}
