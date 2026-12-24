/// <summary>
/// Runs a command line for a caller on the host: the dispatcher's checks (permission, arguments, rank and immunity
/// against every target), then the audit intent, the command itself (Superuser's or a module's) and the audit outcome.
/// The intent reaches the journal on disk before anything changes: with the command's first change (see
/// <see cref="SuperuserHostState.Commit"/>), or alone before a module's handler runs. Read-only commands aren't
/// audited; refusals for lack of rank are.
/// </summary>
public static class SuperuserCommandRunner
{
	public static SuperuserCommandResult Run( SuperuserHostState state, SuperuserHost host, Connection caller, string line )
	{
		if ( !state.IsReady ) return SuperuserCommandResult.Refused( "unsupported", "Superuser is still starting; try again in a moment." );
		var actor = caller is null ? SuperuserRankResolver.Console : SuperuserHostState.PlayerId( caller );
		if ( actor is null ) return SuperuserCommandResult.Refused( "denied", "Your Steam ID couldn't be read." );
		var actorName = caller is null ? "Console" : caller.DisplayName;
		var dispatch = state.Dispatcher.Prepare( actor, line, state.Resolver, state.Candidates( actor ) );
		return Finish( state, host, caller, actor, actorName, dispatch, Arguments( line ) );
	}

	/// <summary>
	/// Runs a command given as tokens (its name first) as the server console, with <paramref name="actorName"/> (e.g. a
	/// module's title) as the actor's name in the audit: the same checks, journal, audit and moderation history as a
	/// typed line, without quoting anything (see <see cref="Superuser.Kick"/>).
	/// </summary>
	public static SuperuserCommandResult RunAs( SuperuserHostState state, SuperuserHost host, string actorName, List<string> tokens )
	{
		if ( !state.IsReady ) return SuperuserCommandResult.Refused( "unsupported", "Superuser is still starting; try again in a moment." );
		var actor = SuperuserRankResolver.Console;
		var dispatch = state.Dispatcher.PrepareTokens( actor, tokens, state.Resolver, state.Candidates( actor ) );
		return Finish( state, host, null, actor, actorName, dispatch, SuperuserTokenizer.Join( tokens, 1 ) );
	}

	/// <summary>
	/// An external addon's action (<see cref="SuperuserActor"/>): as the player it handles, whose audit entry then names
	/// the addon, or as the console under the addon's own name.
	/// </summary>
	public static SuperuserCommandResult RunAddon( SuperuserHostState state, SuperuserHost host, Connection caller, string label, List<string> tokens )
	{
		if ( caller is null ) return RunAs( state, host, label, tokens );
		var actor = SuperuserHostState.PlayerId( caller );
		if ( actor is null || !state.IsReady ) return SuperuserCommandResult.Refused( "denied", "A connected player is required." );
		var dispatch = state.Dispatcher.PrepareTokens( actor, tokens, state.Resolver, state.Candidates( actor ) );
		return Finish( state, host, caller, actor, caller.DisplayName, dispatch, "[" + label + "] " + SuperuserTokenizer.Join( tokens, 1 ) );
	}

	/// <summary>
	/// A command from another server of the network, as the staff member who gave it: they aren't here, but their rank,
	/// immunity and limits on this server count, and the audit names them and the server they were on.
	/// </summary>
	public static SuperuserCommandResult RunRemote( SuperuserHostState state, SuperuserHost host, string actor, string name, string origin, List<string> tokens )
	{
		var dispatch = state.Dispatcher.PrepareTokens( actor, tokens, state.Resolver, state.Candidates( actor ) );
		var from = origin == "" ? "" : "[" + origin + "] ";
		return Finish( state, host, null, actor, name, dispatch, from + SuperuserTokenizer.Join( tokens, 1 ) );
	}

	public static string WorldPermission( string verb )
	{
		if ( verb == "mapcountdown" || verb == "mapcancel" ) return SuperuserPermissions.ScriptMap;
		if ( verb == "lock" || verb == "unlock" ) return "admin.world.lock";
		if ( verb == "cleanprops" || verb == "freezeprops" ) return SuperuserPermissions.ScriptProps;
		if ( verb == "release" ) return "admin.players.jail";
		if ( verb == "resetmovement" || verb == "exitnoclip" || verb == "collision" ) return "admin.players.movement";
		if ( verb == "return" || verb == "unstuck" ) return "admin.players.teleport";
		return "admin.players." + verb;
	}

	static SuperuserCommandResult World( SuperuserHostState state, SuperuserHost host, Connection caller, string actor, string module, string target, List<string> tokens )
	{
		var verb = tokens[0];
		var map = verb == "mapcountdown" || verb == "mapcancel";
		var access = verb == "lock" || verb == "unlock";
		var permission = WorldPermission( verb );
		var player = target == "" ? null : state.FindPlayer( target );
		var label = "[sBreen: " + module + "] " + SuperuserTokenizer.Join( tokens, 1 );
		var targets = new List<string>();
		if ( target != "" ) targets.Add( target );
		var self = actor == target;
		if ( !state.Has( actor, permission ) || (!map && !access && (player is null || (self ? !SBSelfPolicy.Allows( verb )
			: state.Resolver.Immunity( actor ) <= state.Resolver.Immunity( target ) || !state.Resolver.MayAct( actor, permission, target ).IsAllowed))) )
		{
			var reason = self && !SBSelfPolicy.Allows( verb ) ? "You can't do this to yourself." : "Permission or immunity denied this action.";
			state.AuditRefusal( actor + "|" + verb, actor, caller.DisplayName, verb, label, targets, reason );
			return SuperuserCommandResult.Refused( "denied", reason );
		}
		var id = Guid.NewGuid().ToString();
		state.Journal.Begin( state.Audit( id, SuperuserAuditStage.Intent, actor, caller.DisplayName, verb, label, targets, "", "" ) );
		SuperuserCommandResult result;
		try
		{
			var value = tokens.Count > 1 ? tokens[1] : "";
			if ( verb == "mapcountdown" ) value += ":" + tokens[2];
			result = host.Adapter is null ? SuperuserCommandResult.Refused( "failed", "No game adapter." )
				: host.Adapter.ScriptAction( caller, module, verb, player, value );
		}
		catch ( Exception e )
		{
			Log.Warning( "[sBreen: " + module + "] " + verb + ": " + e.Message );
			result = SuperuserCommandResult.Refused( "failed", "Game action failed." );
		}
		state.Journal.End( state.Store, state.Audit( id, SuperuserAuditStage.Outcome, actor, caller.DisplayName, verb, label, targets, result.Outcome, result.Message ) );
		if ( result.Outcome == "success" ) state.AwaitSave( caller );
		return result;
	}

	// Not RunAs: preserve the actual caller, recheck rank and reject a script which shadows a disabled command.
	public static SuperuserCommandResult ScriptAction( SuperuserHostState state, Connection caller, string module, string owner, string target, List<string> tokens )
	{
		var actor = SuperuserHostState.PlayerId( caller );
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || host.State != state || actor is null || !state.IsReady || !SuperuserHost.IsHostMachine() )
			return SuperuserCommandResult.Refused( "denied", "Original caller required." );
		if ( owner != SuperuserDispatcher.SuperuserOwner ) return World( state, host, caller, actor, module, target, tokens );
		if ( state.Dispatcher.OwnerOf( tokens[0] ) != owner )
			return SuperuserCommandResult.Refused( "denied", "The required host command is unavailable." );
		var command = state.Dispatcher.Find( tokens[0] );
		var label = "[sBreen: " + module + "] ";
		if ( command is null || command.Name != tokens[0] || command.ExecutionPolicy != SuperuserExecutionPolicy.ChangesState )
			return SuperuserCommandResult.Refused( "denied", "Invalid action binding." );
		if ( target != "" && (!SuperuserSteamId.IsValid( target ) || target == actor || state.Resolver.Immunity( actor ) <= state.Resolver.Immunity( target )
			|| !state.Resolver.MayAct( actor, command.Permission, target ).IsAllowed) )
		{
			state.AuditRefusal( actor + "|" + command.Name, actor, caller.DisplayName, command.Name, label + target, null, "Target protected by permission or immunity." );
			return SuperuserCommandResult.Refused( "denied", "Target protected by permission or immunity." );
		}
		var dispatch = state.Dispatcher.PrepareTokens( actor, tokens, state.Resolver, state.Candidates( actor ) );
		if ( dispatch.IsReady && target != "" && (dispatch.Targets.Count != 1 || dispatch.Targets[0] != target) )
			return SuperuserCommandResult.Refused( "denied", "The selected target changed." );
		return Finish( state, host, caller, actor, caller.DisplayName, dispatch, label + SuperuserTokenizer.Join( tokens, 1 ) );
	}

	/// <summary>
	/// A module panel, key or menu entry runs one of that module's own commands as the player who used it: the ordinary
	/// permission, argument, immunity and audit path. A module can never name another module's or Superuser's command here.
	/// </summary>
	public static SuperuserCommandResult RunModule( SuperuserHostState state, Connection caller, string module, string command, List<string> arguments,
		string surface = "", SBGuiGrant lease = null )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		var actor = SuperuserHostState.PlayerId( caller );
		if ( host is null || host.State != state || actor is null || !state.IsReady || !SuperuserHost.IsHostMachine() || state.FindPlayer( actor ) != caller )
			return SuperuserCommandResult.Refused( "denied", "A connected player is required." );
		if ( state.IsMigrated || !SBOverrides.Allowed( state, "client_input" ) || surface == "" && !SBOverrides.Allowed( state, "menus" ) )
			return SuperuserCommandResult.Refused( "denied", "Module input is disabled." );
		if ( !SBParser.IsId( module ) || !SuperuserKey.IsValid( command ) || arguments.Count > 16 )
			return SuperuserCommandResult.Refused( "invalid", "Invalid module command." );
		var name = module + "." + command;
		if ( state.Dispatcher.OwnerOf( name ) != module || state.Dispatcher.Find( name )?.Name != name )
			return SuperuserCommandResult.Refused( "unsupported", "This module does not offer that command." );
		var tokens = new List<string> { name };
		foreach ( var argument in arguments )
		{
			if ( argument is null || argument.Length > 1024 || SBChatText.Clean( argument, 1024 ) != argument )
				return SuperuserCommandResult.Refused( "invalid", "Module arguments must be plain text of up to 1024 characters." );
			tokens.Add( argument );
		}
		var dispatch = state.Dispatcher.PrepareTokens( actor, tokens, state.Resolver, state.Candidates( actor ) );
		if ( dispatch.IsReady )
		{
			SBInstance script = null;
			SBHandler handler = null;
			foreach ( var instance in state.Modules.Scripts.Active ) if ( instance.Program.Id == module ) script = instance;
			if ( script is not null ) foreach ( var candidate in script.Program.Commands ) if ( candidate.QualifiedName == name ) handler = candidate;
			if ( handler is null || !script.Enabled( handler.Gate ) || surface != "" && (lease is null || script.Gui is null || !script.Gui.Current( caller, actor, surface, lease.Version )) )
				return SuperuserCommandResult.Refused( "denied", "Module action no longer available." );
			if ( SBGuiPolicy.Review( handler ) )
				return SBGuiPending.Ask( host, script, caller, actor, handler, tokens, dispatch, surface, lease );
		}
		return Finish( state, host, caller, actor, caller.DisplayName, dispatch, SuperuserTokenizer.Join( tokens, 1 ) );
	}

	// Re-resolve after the native prompt: changed rank, module, action, prop or selector invalidates approval.
	public static void ConfirmModule( SBHub hub, Connection caller, Guid ticket, bool run )
	{
		if ( !SuperuserHost.IsHostMachine() || caller is null || hub.GameObject.Network.Owner is not null || ticket == Guid.Empty ) return;
		var reviews = hub.Gui.Reviews;
		var host = SuperuserHost.Find( hub.Scene );
		if ( host is null || host.State is null ) return;
		var state = host.State;
		var pending = reviews.ContainsKey( caller.Id ) ? reviews[caller.Id] : null;
		if ( pending is null || !pending.Ticket.Take( caller.Id, ticket, RealTime.NowDouble ) )
		{
			if ( run && state.SpendRequest( caller ) ) state.Notify( host, caller, "This review expired. Nothing was run." );
			return;
		}
		reviews.Remove( caller.Id );
		if ( !run ) return;
		if ( !pending.Current( host, caller ) || !state.SpendRequest( caller ) )
		{
			state.Notify( host, caller, "This action is no longer available. Nothing was run." );
			return;
		}
		var script = pending.Script;
		var actor = pending.Actor;
		var dispatch = state.Dispatcher.PrepareTokens( actor, pending.Tokens, state.Resolver, state.Candidates( actor ) );
		if ( !dispatch.IsReady || dispatch.Owner != script.Program.Id || dispatch.Command.Name != pending.Tokens[0] || !SBGuiPolicy.SameTargets( pending.Targets, dispatch.Targets ) )
		{
			state.Notify( host, caller, "The action or its targets changed. Nothing was run." );
			return;
		}
		var previous = script.Subject;
		script.Subject = pending.Subject;
		var success = false;
		if ( pending.ProfileLease is not null ) SUPerfActions.BeginReview( host, pending );
		try
		{
			var result = Finish( state, host, caller, actor, caller.DisplayName, dispatch, SuperuserTokenizer.Join( pending.Tokens, 1 ) );
			success = result.Outcome == "success";
			if ( result.Message != "" ) state.Notify( host, caller, result.Message );
		}
		finally
		{
			script.Subject = previous;
			if ( pending.ProfileLease is not null ) SUPerfActions.EndReview( host, pending, success );
		}
	}

	static SuperuserCommandResult Finish( SuperuserHostState state, SuperuserHost host, Connection caller, string actor, string actorName,
		SuperuserDispatch dispatch, string arguments )
	{
		// storage connect carries an access key: the audit and journal keep the action and the address's origin only
		if ( dispatch.Command is not null && dispatch.Command.Name == "storage" ) arguments = SuperuserRemoteAddress.AuditArguments( arguments );
		// network link, revoke, undo and config carry the pairing secret
		if ( dispatch.Command is not null && dispatch.Command.Name == "network" ) arguments = SUNetCommand.AuditArguments( arguments );
		// Review notes are private to the anticheat team, including when a request is denied.
		if ( dispatch.Command is not null && (dispatch.Command.Name == "acreview" || dispatch.Command.PrivateArguments) ) arguments = "";
		if ( !dispatch.IsReady )
		{
			if ( dispatch.Outcome == "denied" && dispatch.Command is not null )
				state.AuditRefusal( actor + "|" + dispatch.Command.Name, actor, actorName, dispatch.Command.Name, arguments, null, dispatch.Message );
			return SuperuserCommandResult.Refused( dispatch.Outcome, dispatch.Message + Choices( dispatch ) );
		}

		var command = dispatch.Command;
		state.Performance.Traffic( command.Name );
		if ( dispatch.Owner == SuperuserClaim.Owner ) arguments = "";
		if ( state.Modules.Scripts.Projects.ContainsKey( dispatch.Owner ) ) arguments = "[sBreen: " + dispatch.Owner + "] " + arguments;
		else if ( state.Modules.Entry( dispatch.Owner ) is SuperuserModuleEntry addon && addon.External ) arguments = "[" + SuperuserAddonRules.Label( addon.Title, addon.Id, addon.Package ) + "] " + arguments;
		var asked = state.Remote.Gate( state, caller, actor, dispatch.Owner == SuperuserDispatcher.SuperuserOwner ? command.Name : "", dispatch.Arguments );
		if ( asked is not null ) return asked;
		var gated = SuperuserSettingActions.Gate( state, actor, dispatch );
		if ( gated is not null )
		{
			state.AuditRefusal( actor + "|" + command.Name, actor, actorName, command.Name, arguments, null, gated.Message );
			return gated;
		}

		// Interceptors see only the canonical command and caller, never arguments, passwords or response text.
		// Console and the recovery path cannot be locked out by an installed project.
		var hooks = caller is not null && dispatch.Owner != SuperuserClaim.Owner && command.Name != "module" && command.Name != "storage" && command.Name != "network" && command.Name != "testrank";
		// An addon may kick or demote the caller in there. Compared, because open commands decide for themselves who may run them
		return hooks ? Asked( state, host, caller, actor, actorName, dispatch, arguments, state.Modules.AnyAddon() && Stands( state, caller, actor, command ) )
			: Complete( state, host, caller, actor, actorName, dispatch, arguments, false );
	}

	// Modules and addons may cancel it, then it runs
	static SuperuserCommandResult Asked( SuperuserHostState state, SuperuserHost host, Connection caller, string actor, string actorName,
		SuperuserDispatch dispatch, string arguments, bool stood )
	{
		var unfinished = state.Modules.Unfinished;
		// Everyone is asked again, so nobody's say is skipped: the addon that never ended pauses by then
		System.Func<SuperuserCommandResult> again = () => Asked( state, host, caller, actor, actorName, dispatch, arguments, stood );
		SuperuserCommandResult refused = null;
		var ended = false;
		try
		{
			refused = Refusal( state, caller, actor, actorName, dispatch, stood );
			ended = true;
		}
		finally
		{
			// s&box cut an addon off, and everything that waits for it: a ban must still happen
			if ( !ended ) unfinished.Add( again );
		}
		return refused ?? Complete( state, host, caller, actor, actorName, dispatch, arguments, true );
	}

	static SuperuserCommandResult Refusal( SuperuserHostState state, Connection caller, string actor, string actorName, SuperuserDispatch dispatch, bool stood )
	{
		var command = dispatch.Command;
		if ( state.Modules.Scripts.Intercept( caller, command.Name, "" ) )
		{
			state.AuditRefusal( actor + "|" + command.Name, actor, actorName, command.Name, "", null, "Cancelled by sBreen." );
			return SuperuserCommandResult.Refused( "denied", "Cancelled by a server module." );
		}
		if ( state.Modules.AnyAddon() && state.Modules.AddonMayCancel( state, "OnCommandRunning", module => module.OnCommandRunning( command.Name, caller, dispatch.Targets.ToList() ) ) )
		{
			state.AuditRefusal( actor + "|" + command.Name, actor, actorName, command.Name, "", dispatch.Targets, "Cancelled by " + state.Modules.CancelledBy + "." );
			return SuperuserCommandResult.Refused( "denied", state.Modules.CancelledWhy == "" ? "Cancelled by a server addon." : state.Modules.CancelledBy + ": " + state.Modules.CancelledWhy );
		}
		if ( !stood || Stands( state, caller, actor, command ) || state.FindPlayer( actor ) == caller && state.Dispatcher.IsOpen( command.Name ) ) return null;
		return SuperuserCommandResult.Refused( "denied", "You can't run this any more." );
	}

	// Allowed and heard: the audit intent, the command and its outcome
	static SuperuserCommandResult Complete( SuperuserHostState state, SuperuserHost host, Connection caller, string actor, string actorName,
		SuperuserDispatch dispatch, string arguments, bool hooks )
	{
		var command = dispatch.Command;
		var audited = command.ExecutionPolicy == SuperuserExecutionPolicy.ChangesState;
		if ( command.Name == "storage" && (dispatch.Arguments.Text( "action" ) == "status" || dispatch.Arguments.Text( "action" ) == "remote") ) audited = false;
		if ( command.Name == "network" && SUNetCommand.ReadOnly( dispatch.Arguments ) ) audited = false;
		if ( dispatch.Owner == SuperuserDispatcher.SuperuserOwner ) SuperuserCommands.NameTargets( state, actor, dispatch );
		var id = Guid.NewGuid().ToString();
		if ( audited ) state.Journal.Begin( state.Audit( id, SuperuserAuditStage.Intent, actor, actorName, command.Name, arguments, dispatch.Targets, "", "" ) );
		System.Action<SuperuserCommandResult> ended = outcome => state.Journal.End( state.Store,
			state.Audit( id, SuperuserAuditStage.Outcome, actor, actorName, command.Name, arguments, dispatch.Targets, outcome.Outcome, outcome.Message ) );
		System.Func<SuperuserCommandResult> cutOff = () =>
		{
			var own = state.Modules.Entry( dispatch.Owner ) is not null;
			var failed = SuperuserCommandResult.Refused( "failed", own ? $"/{command.Name} never ended, so s&box cut it off." : $"An addon never ended, so s&box cut /{command.Name} off." );
			if ( audited ) ended( failed );
			return failed;
		};
		var unfinished = state.Modules.Unfinished;
		SuperuserCommandResult result = null;
		try { result = Execute( state, host, caller, actor, actorName, dispatch, audited ); }
		finally
		{
			// It still gets its outcome and its answer
			if ( result is null ) unfinished.Add( cutOff );
		}
		if ( audited ) ended( result );
		else if ( result.Outcome == "denied" )
		{
			// A read-only command refused for rank: recorded like the dispatcher's own refusals, throttled per actor and command
			state.AuditRefusal( actor + "|" + command.Name, actor, actorName, command.Name, arguments, dispatch.Targets, result.Message );
		}

		if ( audited && result.Outcome == "success" )
		{
			if ( state.Storage.Unsaved ) result.MarkUnsaved();
			state.AwaitSave( caller );
			// Only staff and the console: players' own audited commands (report, vote, buddy) wait for the normal save
			if ( actor == SuperuserRankResolver.Console || state.IsStaff( actor ) ) state.Storage.SaveSoon();
			SuperuserStaffEcho.After( state, host, actor, actorName, command.Name );
		}
		if ( hooks )
		{
			System.Func<SuperuserCommandResult> done = () => result;
			var told = false;
			try
			{
				state.Modules.Scripts.Intercept( caller, command.Name, result.Outcome );
				told = true;
			}
			finally
			{
				// A module called an addon that never ended: the command itself is over, and the player reads how it went
				if ( !told ) unfinished.Add( done );
			}
			if ( !state.Modules.AnyAddon() ) return result;
			System.Action<SuperuserModule> ran = module => module.OnCommandRan( command.Name, caller, dispatch.Targets.ToList(), result.Outcome );
			state.Modules.Addons.News.Add( "ran", ran );
		}
		return result;
	}

	static bool Stands( SuperuserHostState state, Connection caller, string actor, SuperuserCommandDescriptor command ) =>
		state.FindPlayer( actor ) == caller && state.Has( actor, command.PermissionFor( state.Resolver, actor ) );

	static SuperuserCommandResult Execute( SuperuserHostState state, SuperuserHost host, Connection caller, string actor, string actorName,
		SuperuserDispatch dispatch, bool audited )
	{
		try
		{
			var builtIn = dispatch.Owner == SuperuserDispatcher.SuperuserOwner || dispatch.Owner == SuperuserClaim.Owner;
			if ( builtIn ) return SuperuserCommands.Run( state, host, caller, actor, dispatch );
			var unsaved = audited ? state.Journal.WriteIntent( state.Store ) : null;
			if ( unsaved is not null ) return SuperuserCommandResult.Refused( "failed", "Could not queue this command: " + unsaved );
			return state.Modules.Command( state, caller, dispatch );
		}
		catch ( Exception e )
		{
			Log.Warning( $"Superuser: /{dispatch.Command.Name} from {actorName} failed: {e.Message}" );
			return SuperuserCommandResult.Refused( "failed", $"/{dispatch.Command.Name} failed: {e.Message}" );
		}
	}

	/// <summary>The answer a client receives: {"id","outcome","text"}.</summary>
	public static string AnswerJson( string id, string outcome, string text )
	{
		var root = new JsonObject();
		root["id"] = JsonValue.Create( id ?? "" );
		root["outcome"] = JsonValue.Create( outcome ?? "" );
		root["text"] = JsonValue.Create( text ?? "" );
		return root.ToJsonString();
	}

	/// <summary>A command's answer: {"id","outcome","text"}, plus "undo" (command lines, '\n' between them) when it can be undone.</summary>
	public static string ResultJson( string id, SuperuserCommandResult result )
	{
		var root = new JsonObject();
		root["id"] = JsonValue.Create( id ?? "" );
		root["outcome"] = JsonValue.Create( result.Outcome ?? "" );
		root["text"] = JsonValue.Create( result.Message ?? "" );
		if ( result.Outcome == "success" && result.Undo != "" ) root["undo"] = JsonValue.Create( result.Undo );
		if ( result.Listing is not null ) root["listing"] = result.Listing;
		return root.ToJsonString();
	}

	// What follows the command name, as typed (the audit entry cuts it to fit)
	static string Arguments( string line )
	{
		var text = (line ?? "").Trim();
		var space = text.IndexOf( ' ' );
		return space < 0 ? "" : text.Substring( space + 1 ).Trim();
	}

	static string Choices( SuperuserDispatch dispatch )
	{
		if ( dispatch.Choices.Count == 0 ) return "";
		var names = new List<string>();
		foreach ( var choice in dispatch.Choices ) names.Add( $"{choice.DisplayName} ({choice.SteamId})" );
		return " Did you mean: " + string.Join( ", ", names ) + "?";
	}
}
