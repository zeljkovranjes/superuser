/// <summary>One lazy service on the host-owned hub. Never dispatch into a module from a network callback.</summary>
public sealed class SBPeerPulse
{
	SBPeerPulseBook _book = new SBPeerPulseBook();
	double _next;

	public static SBValue Send( SBInstance script, List<SBValue> args )
	{
		if ( script.EventName != "motion.sample" || !script.ListensAfterRun( "pulse.result" ) || !Networking.IsHost || !Networking.IsActive
			|| !script.State.IsReady || script.State.IsMigrated ) return SBDataValue.Bool( false );
		var player = SBMotion.Resolve( script, args[0] );
		if ( player is null || player.IsHost || player.IsDedicatedServer || player.IsConnectionLost ) return SBDataValue.Bool( false );
		var hub = SBHub.Find();
		return SBDataValue.Bool( hub is not null && !hub.Scene.IsLoading && hub.SendPulse( script, player, SBMotion.Read( args[1] ) ) );
	}

	public static void Forget( SBInstance script )
	{
		if ( script.Program.Capabilities.Contains( "pulse.send" ) ) SBHub.Find()?.ForgetPulses( script );
	}

	public Guid Begin( SBInstance script, Connection player, double timeout ) => _book.Begin( script, player.Id, player, RealTime.NowDouble, timeout, player.Ping );
	public void ForgetListener( SBInstance script ) => _book.Forget( script );
	public void Disconnect( Connection player ) => _book.Disconnect( player.Id, player );

	public void Receive( Connection caller, Guid ticket )
	{
		if ( caller is not null && !caller.IsHost && caller.IsActive ) _book.Receive( caller.Id, caller, ticket, RealTime.NowDouble );
	}

	public void Tick( SBHub hub )
	{
		if ( _book.Count == 0 ) return;
		var now = RealTime.NowDouble;
		if ( now < _next ) return;
		_next = now + 0.1;
		if ( !Networking.IsHost || !Networking.IsActive || hub.GameObject.Network.Owner is not null || hub.Scene != Game.ActiveScene || hub.Scene.IsLoading )
		{
			_book = new SBPeerPulseBook();
			return;
		}
		for ( int i = 0; i < 8; i++ )
		{
			var probe = _book.Take( now );
			if ( probe is null ) break;
			var script = (SBInstance)probe.Listener;
			var player = (Connection)probe.Session.Peer;
			if ( !script.Listens( "pulse.result" ) || !script.State.IsReady || script.State.IsMigrated || !script.State.Modules.Scripts.Active.Contains( script )
				|| player.IsConnectionLost ) continue;
			var id = SBMotion.Visible( script, player );
			if ( id is not null ) script.Observer( "pulse.result", probe.Arguments( id ) );
		}
	}
}
