/// <summary>Server-side, single use. The approving client only echoes the nonce, never a command or target.</summary>
public sealed class SBGuiPending
{
	public SBGuiTicket Ticket;
	public SBInstance Script;
	public string Actor, Command, Surface;
	public List<string> Tokens, Targets;
	public GameObject Subject;
	public bool Context;
	public Guid Version;
	public SUPerfLease ProfileLease;
	public SUPerfTarget ProfileTarget;
	public SBPerfAction ProfileAction;
	int _settings;

	public bool Alive( Guid id, double now )
	{
		if ( Ticket.Until <= now || !Script.Enabled( "" ) || !Script.State.Modules.Scripts.Active.Contains( Script ) || Script.State.Settings.Version != _settings ) return false;
		var player = Script.State.FindPlayer( Actor );
		return player is not null && player.Id == id;
	}

	public static SuperuserCommandResult Ask( SuperuserHost host, SBInstance script, Connection caller, string actor, SBHandler handler,
		List<string> tokens, SuperuserDispatch dispatch, string surface, SBGuiGrant lease )
	{
		var hub = SBHub.Ensure( host );
		var reviews = hub.Gui.Reviews;
		if ( reviews.Count >= SuperuserArgumentParser.MaximumOnlinePlayers && !reviews.ContainsKey( caller.Id ) ) return SuperuserCommandResult.Refused( "busy", "Too many reviews." );
		if ( reviews.ContainsKey( caller.Id ) && reviews[caller.Id].Alive( caller.Id, RealTime.NowDouble ) )
			return SuperuserCommandResult.Refused( "busy", "A command is already awaiting review." );
		var pending = new SBGuiPending { Actor = actor, Command = handler.Name, Script = script, Subject = script.Subject, Context = script.Subject is not null, _settings = script.State.Settings.Version,
			Ticket = new SBGuiTicket( caller.Id, RealTime.NowDouble ), Tokens = tokens, Targets = dispatch.Targets, Surface = surface, Version = lease is null ? Guid.Empty : lease.Version };
		var person = dispatch.Targets.Count == 1 ? host.State.FindPlayer( dispatch.Targets[0] ) : null;
		var target = person is null ? "" : SBChatText.Clean( person.DisplayName, 64 );
		var description = new StringBuilder( SBGuiPolicy.Warning( handler, target ) );
		description.Append( "\n" );
		if ( pending.Context ) description.Append( "Scene object: " ).Append( SBChatText.Clean( pending.Subject.Name, 64 ) ).Append( " · " ).Append( pending.Subject.Id.ToString() ).Append( "\n" );
		foreach ( var id in dispatch.Targets )
		{
			var player = host.State.FindPlayer( id );
			description.Append( "Target: " ).Append( SBChatText.Clean( player?.DisplayName ?? "", 64 ) ).Append( " (" ).Append( id ).Append( ")\n" );
		}
		if ( tokens.Count > 1 ) description.Append( "\n" ).Append( SuperuserTokenizer.Join( tokens, 1 ) );
		if ( description.Length > 1024 ) return SuperuserCommandResult.Refused( "invalid", "Too much text to review safely." );
		reviews[caller.Id] = pending;
		var server = host.State.Performance;
		if ( server.CommandModule == script && server.CommandAction.Handler == handler && server.CommandLease.Viewer == caller )
		{
			pending.ProfileAction = server.CommandAction;
			pending.ProfileLease = server.CommandLease;
			pending.ProfileTarget = server.CommandTarget;
			var request = new JsonObject();
			request["confirm"] = JsonValue.Create( pending.Ticket.Nonce.ToString() );
			request["verb"] = JsonValue.Create( "custom" );
			request["module"] = JsonValue.Create( script.Program.Id );
			request["command"] = JsonValue.Create( handler.Name );
			request["description"] = JsonValue.Create( description.ToString() );
			host.SendProfile( caller, request.ToJsonString() );
		}
		else if ( caller == Connection.Local ) SBGuiReview.Show( hub, pending.Ticket.Nonce, script.Program.Id, handler.Name, description.ToString() );
		else using ( Rpc.FilterInclude( caller ) ) hub.GuiReview( pending.Ticket.Nonce, script.Program.Id, handler.Name, description.ToString() );
		return new SuperuserCommandResult( "review", "Review this action before running it." );
	}

	public bool Current( SuperuserHost host, Connection caller )
	{
		var state = host.State;
		if ( state is null || !state.IsReady || state.IsMigrated || !Script.Enabled( "" ) || !state.Modules.Scripts.Active.Contains( Script )
			|| !Alive( caller.Id, RealTime.NowDouble ) || state.FindPlayer( Actor ) != caller || !SBOverrides.Allowed( state, "client_input" ) ) return false;
		foreach ( var target in Targets ) if ( state.FindPlayer( target ) is null ) return false;
		if ( state.Vanish.IsVanished( Actor ) ) return false;
		if ( ProfileLease is not null && !SUPerfActions.ReviewCurrent( host, this ) ) return false;
		if ( Surface != "" ) return Script.Gui is not null && Script.Gui.Current( caller, Actor, Surface, Version );
		if ( !SBOverrides.Allowed( state, "menus" ) ) return false;
		return !Context || Subject.IsValid() && SBMenuOffer.Recheck( Script, caller, Subject, Command, Tokens.Skip( 1 ).ToList() );
	}
}
