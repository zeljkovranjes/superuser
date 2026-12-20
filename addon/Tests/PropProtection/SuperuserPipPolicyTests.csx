public static class SuperuserPipPolicyTests
{
	public static List<string> Run()
	{
		var failures = new List<string>();
		var files = new SuperuserSettingsFiles();
		var saved = files.Module( "moderation" );
		saved.Set( SuperuserPipPolicy.Guard, "", "true" );
		saved.Set( SuperuserPipPolicy.Wires, "", "3" );
		saved.Set( SuperuserPipPolicy.Fanout, "", "2" );
		saved.Set( SuperuserPipPolicy.Nodes, "", "2" );
		saved.Set( SuperuserPipPolicy.Delay, "", "40" );
		saved.Set( SuperuserPipPolicy.DelayBudget, "", "60" );
		var registry = new SuperuserSettingRegistry();
		var policy = new SuperuserPipPolicy();
		policy.Begin( registry );
		Bypass( failures, policy, "Other games, even with saved Sandbox settings" );

		SuperuserPipPolicy.Declare( registry, files );
		policy.Begin( registry );
		if ( !policy.Active || !policy.MayDrive( "a", "a", false ) || !policy.MayDrive( "a", null, false ) || !policy.MayDrive( null, null, false )
			|| !policy.MayDrive( "a", "b", true ) || policy.MayDrive( "a", "b", false ) || policy.MayDrive( null, "b", true ) )
			failures.Add( "The source must own the receiver or have a grant; map-only circuits are exempt." );
		if ( !registry.Definition( SuperuserPipPolicy.Fanout ).OwnersOnly || registry.Definition( SuperuserPipPolicy.Nodes ).Refusal( "33" ) is null
			|| registry.Definition( SuperuserPipPolicy.Delay ).Refusal( "-1" ) is null ) failures.Add( "Only owners can configure bounded wiring limits." );

		var first = Guid.Parse( "2af99291-00a0-493e-a854-b8ad98c00dd8" );
		var second = Guid.Parse( "ea264448-5abf-4f43-a824-ea41a6203deb" );
		if ( !policy.StartWire( 2 ) || !policy.Node( first, 0.25f, 20f ) || !policy.Node( second, 0.5f, 20f ) || !policy.Admit( "a", "button", "one" )
			|| !policy.Admit( "a", "button", "one" ) ) failures.Add( "Exact wire and delay ceilings are inclusive; revisiting a page costs nothing." );
		if ( !policy.StartWire( 1 ) || !policy.Node( first, 0.5f, 20.1f ) || policy.Admit( "a", "seat", "two" ) )
			failures.Add( "Delays are cumulative across outputs owned by one player." );
		if ( !policy.StartWire( 1 ) || !policy.Node( first, 0.5f, 20f ) || !policy.Admit( "a", "button", "two" ) )
			failures.Add( "Refused wires must not consume a player's delay budget." );
		if ( !policy.StartWire( 0 ) || policy.Admit( "a", "button", "three" ) || !policy.Admit( "a", "seat", "four" ) || policy.Admit( "a", "camera", "five" )
			|| !policy.Admit( "b", "camera-b", "six" ) ) failures.Add( "Per-output and per-owner allowances are separate; one player cannot spend another's share." );
		policy.Begin( registry );
		if ( !policy.StartWire( 0 ) || !policy.Admit( "a", "button", "three" ) ) failures.Add( "Removed wires free capacity next pass." );

		if ( policy.StartWire( 3 ) || !policy.StartWire( 2 ) || !policy.Node( first, 0.25f, 40f ) || policy.Node( second, 0.5f, 0.1f ) )
			failures.Add( "Too many modifiers or too much total travel time on one wire." );
		foreach ( var position in new List<float> { 0f, 1f, -0.1f, float.NaN, float.PositiveInfinity } )
		{
			policy.StartWire( 1 );
			if ( policy.Node( first, position, 0f ) ) failures.Add( "Invalid position was accepted." );
		}
		foreach ( var seconds in new List<float> { -0.1f, float.NaN, float.PositiveInfinity } )
		{
			policy.StartWire( 1 );
			if ( policy.Node( first, 0.5f, seconds ) ) failures.Add( "Invalid delay was accepted." );
		}
		policy.StartWire( 2 );
		if ( policy.Node( Guid.Empty, 0.25f, 0f ) || !policy.Node( first, 0.5f, 0f ) || policy.Node( first, 0.75f, 0f )
			|| policy.Node( second, 0.5f, 0f ) || policy.Node( second, 0.25f, 0f ) ) failures.Add( "Modifiers must be identified, distinct and in travel order." );
		if ( SuperuserPipPolicy.OutputName( "SignalOutput FutureSensorPulse" ) != "FutureSensorPulse" || SuperuserPipPolicy.OutputName( "Boolean On" ) is not null
			|| SuperuserPipPolicy.OutputName( "OtherSignalOutput Trigger" ) is not null || SuperuserPipPolicy.OutputName( "SignalOutput Child.Port" ) is not null
			|| SuperuserPipPolicy.Port( " " ) || SuperuserPipPolicy.Port( null ) ) failures.Add( "Discover unfamiliar output names by exact type, not device or arbitrary property names." );

		saved.Set( SuperuserPipPolicy.Protect, "", "false" );
		saved.Set( SuperuserPipPolicy.Nodes, "", "0" );
		registry.Refresh( files, "moderation" );
		policy.Begin( registry );
		if ( !policy.MayDrive( "a", "b", false ) || policy.StartWire( 1 ) || !policy.StartWire( 0 ) || !policy.Admit( "a", "light", "direct" ) )
			failures.Add( "Disabling ownership checks does not disable the direct-wires-only policy." );
		saved.Set( SuperuserPipPolicy.Wires, "", "0" );
		registry.Refresh( files, SuperuserPipPolicy.Wires );
		policy.Begin( registry );
		if ( !policy.StartWire( 0 ) || policy.Admit( "a", "button", "one" ) || !policy.Admit( null, "map", "map light" ) )
			failures.Add( "A zero player budget preserves unowned map circuits." );
		saved.Set( SuperuserPipPolicy.Guard, "", "false" );
		registry.Refresh( files, SuperuserPipPolicy.Guard );
		policy.Begin( registry );
		Bypass( failures, policy, "Opting out" );
		return failures;
	}

	static void Bypass( List<string> failures, SuperuserPipPolicy policy, string reason )
	{
		if ( policy.Active || !policy.MayDrive( "a", "b", false ) || !policy.StartWire( 100 ) || !policy.Node( Guid.Empty, 1f, 1000f )
			|| !policy.Admit( "a", "button", "one" ) ) failures.Add( reason + " must bypass PiP enforcement." );
	}
}
