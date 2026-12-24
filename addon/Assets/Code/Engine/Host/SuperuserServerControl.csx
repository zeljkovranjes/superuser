/// <summary>
/// What staff do to the server itself, in any game: tell everyone something, change the map through the game's adapter, and
/// restart. Scripts can only stop a server: a restart is offered only once the owner said that the host starts it again
/// (<see cref="SUNetSettings.Restarts"/>).
/// </summary>
public sealed class SuperuserServerControl
{
	const int DefaultSeconds = 10;
	const int MostSeconds = 300;

	double _closeAt = -1.0;
	int _said;

	/// <summary>The average frame of the last seconds, in milliseconds.</summary>
	public double FrameMs { get; private set; }
	/// <summary>The same, taken twice a minute: menus aren't sent a new one every second.</summary>
	public double ShownFrameMs { get; private set; }
	double _shownAt;

	public bool Restarting => _closeAt >= 0.0;

	/// <summary>Why this server can't be restarted from Superuser, "" when it can.</summary>
	public static string RestartProblem( SuperuserHostState state )
	{
		if ( !Networking.IsDedicatedServer ) return "Only a dedicated server can be restarted.";
		return SUNetSettings.On( state, SUNetSettings.Restarts ) ? "" : "Superuser can only stop this server. An owner has to turn on \"My host starts this server again\" in Settings first.";
	}

	public static string MapProblem( SuperuserHost host ) => host.Adapter is null ? "This game can't change maps from Superuser." : host.Adapter.MapProblem();

	public SuperuserCommandResult Announce( SuperuserHost host, string actor, SuperuserArguments arguments )
	{
		var text = SuperuserAuditEntry.Brief( arguments.Text( "message" ).Trim(), 256 );
		if ( text == "" ) return SuperuserCommandResult.Refused( "invalid", "Type a message." );
		host.Notice( "Announcement: " + text );
		return SuperuserCommandResult.Success( "Told everyone: " + text );
	}

	public SuperuserCommandResult ChangeMap( SuperuserHost host, string actor, SuperuserArguments arguments )
	{
		var map = arguments.Text( "map" ).Trim().ToLowerInvariant();
		var problem = MapProblem( host );
		if ( problem != "" ) return SuperuserCommandResult.Refused( "unsupported", problem );
		if ( map == "cancel" )
			return host.Adapter.CancelMap() ? SuperuserCommandResult.Success( "Cancelled the map change." ) : SuperuserCommandResult.Refused( "nochange", "No map change can be cancelled now." );
		var seconds = arguments.Has( "seconds" ) ? (int)arguments.Integer( "seconds" ) : DefaultSeconds;
		problem = host.Adapter.ChangeMap( actor, map, seconds );
		return problem is null ? SuperuserCommandResult.Success( $"Changing the map to {map} in {seconds} seconds." ) : SuperuserCommandResult.Refused( "conflict", problem );
	}

	public SuperuserCommandResult Restart( SuperuserHostState state, SuperuserHost host, SuperuserArguments arguments )
	{
		var when = arguments.Has( "when" ) ? arguments.Text( "when" ).Trim().ToLowerInvariant() : DefaultSeconds.ToString();
		if ( when == "cancel" )
		{
			if ( !Restarting ) return SuperuserCommandResult.Refused( "nochange", "No restart is pending." );
			_closeAt = -1.0;
			host.Notice( "The restart was cancelled." );
			return SuperuserCommandResult.Success( "Cancelled the restart." );
		}
		var problem = RestartProblem( state );
		if ( problem != "" ) return SuperuserCommandResult.Refused( "unsupported", problem );
		if ( Restarting ) return SuperuserCommandResult.Refused( "conflict", "The server is restarting already." );
		var seconds = SuperuserArgumentParser.IsInteger( when ) ? SuperuserArgumentParser.ReadInteger( when ) : -1;
		if ( seconds < 0 || seconds > MostSeconds ) return SuperuserCommandResult.Refused( "invalid", $"Choose 0 to {MostSeconds} whole seconds." );
		_closeAt = RealTime.NowDouble + Math.Max( 3, seconds );
		_said = int.MaxValue;
		return SuperuserCommandResult.Success( seconds == 0 ? "Restarting the server now." : $"Restarting the server in {seconds} seconds." );
	}

	public void Update( SuperuserHostState state, SuperuserHost host )
	{
		FrameMs = FrameMs <= 0.0 ? RealTime.Delta * 1000.0 : FrameMs * 0.98 + RealTime.Delta * 1000.0 * 0.02;
		if ( RealTime.NowDouble >= _shownAt )
		{
			ShownFrameMs = Math.Round( FrameMs, 1 );
			_shownAt = RealTime.NowDouble + 30.0;
		}
		if ( _closeAt < 0.0 ) return;
		var left = (int)Math.Ceiling( _closeAt - RealTime.NowDouble );
		foreach ( var mark in new int[] { 1, 5, 10, 30, 60, 120, 300 } )
		{
			if ( left > mark || _said <= mark ) continue;
			_said = mark;
			host.Notice( left <= 1 ? "The server is restarting now." : $"The server restarts in {left} seconds." );
			break;
		}
		// The network first hears that the restart was accepted: it then counts as done once this server checks in again
		if ( left > 0 || !state.Remote.Actions.MayClose( state ) ) return;
		_closeAt = -1.0;
		state.Flush();
		Log.Info( "Superuser: closing the server for a restart." );
		Game.Close();
	}
}
