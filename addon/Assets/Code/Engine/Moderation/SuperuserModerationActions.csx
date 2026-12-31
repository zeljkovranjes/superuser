/// <summary>
/// Kick, ban, gag, warn and note, on the host, after the dispatcher checked permission, rank and immunity: each is
/// drafted, written to the journal (see <see cref="SuperuserHostState.Commit"/>), recorded in the moderation ledger,
/// and only then applied through the engine and told to the player.
/// </summary>
public static class SuperuserModerationActions
{
	const string NoReason = "No reason given.";

	public static SuperuserCommandResult Kick( SuperuserHostState state, SuperuserHost host, string actor, SuperuserArguments arguments )
	{
		var target = arguments.Player( "target" );
		var connection = state.FindPlayer( target );
		if ( connection is null ) return SuperuserCommandResult.Refused( "notfound", $"{target} isn't online any more." );
		var reason = Reason( arguments, "reason" );
		var refused = Record( state, SuperuserModerationKind.Kick, target, actor, reason, "", 0 );
		if ( refused is not null ) return refused;
		var who = state.Who( target );
		state.Kick( host, connection, reason );
		return SuperuserCommandResult.Success( $"Kicked {who}: {reason}" );
	}

	/// <summary>Bans or gags, within the caller's rank limits; a banned player online is kicked with the ban's text.</summary>
	public static SuperuserCommandResult Restrict( SuperuserHostState state, SuperuserHost host, string actor, SuperuserArguments arguments, SuperuserModerationKind kind )
	{
		var adapter = host.Adapter;
		if ( kind == SuperuserModerationKind.VoiceGag && (adapter is null || !adapter.CanGag()) && !Sandbox.Platform.Chat.Enabled )
			return SuperuserCommandResult.Refused( "unsupported", "This game has no chat or voice gag Superuser can enforce." );
		var step = SuperuserPunishmentStep.Restrict( kind, arguments.Duration( "length" ) );
		var limit = state.Data.Punishment.Limits.Check( state.Resolver, actor, step );
		if ( !limit.IsAllowed ) return SuperuserCommandResult.Refused( "denied", limit.Reason );
		return Apply( state, host, actor, arguments.Player( "target" ), step, Reason( arguments, "reason" ), "", Here( arguments, "reason" ) );
	}

	/// <summary>
	/// Lifts the player's ban or gag. Without admin.players.unban, admin.players.unban.own lifts only a ban the caller
	/// made themself.
	/// </summary>
	public static SuperuserCommandResult Lift( SuperuserHostState state, SuperuserHost host, string actor, SuperuserArguments arguments, SuperuserModerationKind kind )
	{
		var target = arguments.Player( "target" );
		var reason = Reason( arguments, "reason" );
		var now = SuperuserHostState.Now();
		var problem = state.Data.Ledger.CheckLift( target, kind, actor, reason, now );
		// Banned by another server of the network: they may come back in here, the ban itself stays that server's
		if ( problem is not null && state.Network.LiftHere( state, host, actor, target, kind ) is SuperuserCommandResult lifted ) return lifted;
		if ( problem is not null ) return SuperuserCommandResult.Refused( "nochange", problem );
		var active = state.Data.Ledger.Active( target, kind, now );
		if ( kind == SuperuserModerationKind.Ban && !state.Has( actor, SuperuserPermissions.Unban ) && (active.Actor != actor || active.Policy) )
			return SuperuserCommandResult.Refused( "denied", active.Policy
				? $"Ban {active.ShortId} was made by the warning policy, not by you ({SuperuserPermissions.Unban} lifts it)."
				: $"You can only lift bans you made; ban {active.ShortId} is by {Actor( state, active.Actor )} ({SuperuserPermissions.Unban} lifts any)." );
		var refused = state.Commit( SuperuserJournalChange.Lift( state.Data.Ledger, target, kind, actor, reason, now ) );
		if ( refused is not null ) return refused;
		var also = state.Network.LiftHere( state, host, actor, target, kind );
		if ( kind == SuperuserModerationKind.VoiceGag ) state.GagsChanged( host );
		return SuperuserCommandResult.Success( $"Lifted the {SuperuserPunishmentStep.Noun( kind )} {active.ShortId} on {state.Who( target )}: {reason}" + (also is null ? "" : "\n" + also.Message) );
	}

	/// <summary>
	/// A one-point warning, shown to the player in chat and as a centre notice (now, or on their next join); reaching a
	/// warning-points threshold applies its punishment.
	/// </summary>
	public static SuperuserCommandResult Warn( SuperuserHostState state, SuperuserHost host, string actor, SuperuserArguments arguments )
	{
		return WarnFor( state, host, actor, arguments.Player( "target" ), Reason( arguments, "reason" ), "", 1, Here( arguments, "reason" ) );
	}

	/// <summary>
	/// A warning worth <c>points</c> (from template <c>template</c>, "" for none), shown to the player; reaching a
	/// warning-points threshold applies its punishment.
	/// </summary>
	public static SuperuserCommandResult WarnFor( SuperuserHostState state, SuperuserHost host, string actor, string target, string reason, string template, int points, bool here = false )
	{
		var now = SuperuserHostState.Now();
		SuperuserModerationRecord record;
		try
		{
			record = state.Data.Ledger.DraftLog( Id(), SuperuserModerationKind.Warn, target, actor, reason, template, points, now );
		}
		catch ( Exception e )
		{
			return SuperuserCommandResult.Refused( "conflict", e.Message );
		}

		var refused = state.Network.Record( state, host, record, here );
		if ( refused is not null ) return refused;
		// Shown to the player now, or kept for their next join (also for /punish warning steps)
		var delivered = state.Warnings.Issued( state, host, record );
		var active = SuperuserWarningNotice.PointsText( state.Data.Punishment.Warnings.ActivePoints( state.Data.Ledger, target, now ) );
		var message = $"Warned {state.Who( target )}{state.Network.Where( record.Id )}: {reason} ({active} now). {delivered}";
		var escalation = SuperuserPunishmentRules.Escalation( state.Data.Punishment, state.Resolver, actor, state.Data.Ledger, target, points, now );
		var undo = $"unwarn {target} {record.Id}";
		if ( escalation is null ) return SuperuserCommandResult.Undoable( message, undo );
		if ( !escalation.IsAllowed ) return SuperuserCommandResult.Undoable( message + "\n" + escalation.Reason, undo );

		// The server's warning policy acts, not the warner: recorded and audited as such
		var policy = $"Policy escalation triggered by {state.Who( actor )}: {escalation.Reason}";
		var applied = Applied( state, host, actor, target, escalation.Step, Fit( policy ), "", true, here );
		state.Audit( Id(), SuperuserAuditStage.Outcome, actor, Name( state, actor ), "escalate", "", new List<string> { target }, applied.Outcome, policy + " " + applied.Message );
		// The warning is committed. A failed policy action must not invite a retry that adds points twice.
		if ( applied.Outcome != "success" ) return SuperuserCommandResult.Undoable( message + "\nEscalation failed: " + applied.Message, undo );
		return SuperuserCommandResult.Success( message + "\n" + policy + " " + applied.Message );
	}

	/// <summary>Removes one warning by its id (its points stop counting); the record stays in the player's history.</summary>
	public static SuperuserCommandResult Unwarn( SuperuserHostState state, string actor, SuperuserArguments arguments )
	{
		var target = arguments.Player( "target" );
		var id = arguments.Text( "warning" ).Trim();
		var ledger = state.Data.Ledger;
		var record = ledger.Find( id );
		if ( record is null ) return SuperuserCommandResult.Refused( "notfound", ledger.LookupProblem( id ) );
		var reason = Reason( arguments, "reason" );
		var now = SuperuserHostState.Now();
		var problem = ledger.CheckUnwarn( target, record.Id, actor, reason );
		if ( problem is not null ) return SuperuserCommandResult.Refused( "nochange", problem );
		var refused = state.Commit( SuperuserJournalChange.Unwarn( target, record.Id, actor, reason, now ) );
		if ( refused is not null ) return refused;
		return SuperuserCommandResult.Success( $"Removed a warning from {state.Who( target )}: {reason}" );
	}

	public static SuperuserCommandResult Note( SuperuserHostState state, string actor, SuperuserArguments arguments )
	{
		var target = arguments.Player( "target" );
		var text = Reason( arguments, "text" );
		var refused = Record( state, SuperuserModerationKind.Note, target, actor, text, "", 0 );
		if ( refused is not null ) return refused;
		return SuperuserCommandResult.Success( $"Noted on {state.Who( target )}." );
	}
	/// <summary>Removes one staff note by its id (revoked in the ledger so it leaves the notes list while staying audited).</summary>
	public static SuperuserCommandResult Unnote( SuperuserHostState state, string actor, SuperuserArguments arguments )
	{
		var target = arguments.Player( "target" );
		var id = arguments.Text( "note" ).Trim();
		var record = state.Data.Ledger.Find( id );
		if ( record is null || record.Kind != SuperuserModerationKind.Note || record.Target != target )
			return SuperuserCommandResult.Refused( "notfound", $"No note '{id}' exists on {state.Who( target )}." );
		if ( record.IsRevoked )
			return SuperuserCommandResult.Refused( "nochange", "That note was already removed." );
		var now = SuperuserHostState.Now();
		var refused = state.Commit( SuperuserJournalChange.Moderation( SuperuserModerationChanges.Revoke( record.Id, actor, "Removed by staff.", now ) ) );
		if ( refused is not null ) return refused;
		return SuperuserCommandResult.Success( $"Removed note from {state.Who( target )}." );
	}

	public static SuperuserCommandResult History( SuperuserHostState state, SuperuserArguments arguments )
	{
		var target = arguments.Player( "target" );
		var page = state.Data.Ledger.History( target, arguments.Has( "page" ) ? (int)arguments.Integer( "page" ) - 1 : 0 );
		if ( page.Total == 0 ) return SuperuserCommandResult.Success( $"{state.Who( target )} has no history." );
		var now = SuperuserHostState.Now();
		var lines = new List<string> { $"{state.Who( target )}: {page.Total} records, page {page.Page + 1} of {page.PageCount}" };
		foreach ( var record in page.Records )
			lines.Add( $"{SuperuserUtc.Text( record.Created )} {SuperuserModerationFormat.KindName( record.Kind )} {record.ShortId} by {Actor( state, record.Actor )}: {record.Reason}{State( state, record, now )}" );
		return SuperuserCommandResult.Success( string.Join( "\n", lines ) );
	}

	/// <summary>
	/// Records a ban, gag or kick step (from template <c>template</c>, "" for none) and applies it to the player if
	/// online. Warnings go through <see cref="WarnFor"/>.
	/// </summary>
	public static SuperuserCommandResult Apply( SuperuserHostState state, SuperuserHost host, string actor, string target, SuperuserPunishmentStep step, string reason,
		string template, bool here = false )
	{
		return Applied( state, host, actor, target, step, reason, template, false, here );
	}

	// As Apply; a ban or gag the warning policy makes (an escalation) is marked as the policy's, not the warner's own
	static SuperuserCommandResult Applied( SuperuserHostState state, SuperuserHost host, string actor, string target, SuperuserPunishmentStep step, string reason,
		string template, bool policy, bool here )
	{
		var ledger = state.Data.Ledger;
		var now = SuperuserHostState.Now();
		var connection = state.FindPlayer( target );
		var who = state.Who( target );
		if ( step.Kind == SuperuserModerationKind.Kick )
		{
			if ( connection is null ) return SuperuserCommandResult.Refused( "notfound", $"{who} isn't online to kick." );
			var refused = Record( state, SuperuserModerationKind.Kick, target, actor, reason, template, 0 );
			if ( refused is not null ) return refused;
			state.Kick( host, connection, reason );
			return SuperuserCommandResult.Success( $"Kicked {who}." );
		}

		SuperuserModerationRecord drafted;
		try
		{
			drafted = ledger.DraftRestriction( Id(), step.Kind, target, actor, reason, template, step.Duration, now );
			if ( policy ) drafted.MarkPolicy();
		}
		catch ( Exception e )
		{
			return SuperuserCommandResult.Refused( "conflict", e.Message );
		}

		// Journaled before the ledger changes, the kick and the answer
		var unsaved = state.Network.Record( state, host, drafted, here );
		if ( unsaved is not null ) return unsaved;
		var record = ledger.Active( target, step.Kind, now );
		if ( step.Kind == SuperuserModerationKind.Ban )
		{
			if ( connection is null ) state.ClearProps( host, target );
			else if ( !connection.IsHost ) state.Kick( host, connection, state.BanText( record, false ) );
			return SuperuserCommandResult.Success( $"Banned {who}{state.Network.Where( record.Id )} {SuperuserHostState.Until( record )}: {reason} (ID {record.ShortId})" );
		}

		state.GagsChanged( host );
		state.Notify( host, connection, SBChatText.Muted( reason ) );
		var action = host.Adapter is not null && host.Adapter.CanGag() ? "Gagged" : "Muted in text chat only:";
		return SuperuserCommandResult.Success( $"{action} {who}{state.Network.Where( record.Id )} {SuperuserHostState.Until( record )}: {reason}" );
	}

	// A warning, note or kick: drafted, journaled, then in the ledger. Null when recorded, else the refusal
	static SuperuserCommandResult Record( SuperuserHostState state, SuperuserModerationKind kind, string target, string actor, string reason, string template, int points )
	{
		SuperuserModerationRecord record;
		try
		{
			record = state.Data.Ledger.DraftLog( Id(), kind, target, actor, reason, template, points, SuperuserHostState.Now() );
		}
		catch ( Exception e )
		{
			return SuperuserCommandResult.Refused( "conflict", e.Message );
		}

		return state.Commit( SuperuserJournalChange.Record( record ) );
	}

	// Lifted (by whom) apart from expired (ran its length); edited records say so
	static string State( SuperuserHostState state, SuperuserModerationRecord record, long now )
	{
		var changed = record.EditCount > 0 ? $", changed {record.EditCount}x" : "";
		var status = record.Status( now );
		if ( status == SuperuserModerationRecord.RevokedStatus ) return $" (lifted by {Actor( state, record.RevokedBy )}: {record.RevokeReason}{changed})";
		if ( status == SuperuserModerationRecord.ActiveStatus ) return $" (in force {SuperuserHostState.Until( record )}{changed})";
		if ( status == SuperuserModerationRecord.ExpiredStatus ) return $" (expired {SuperuserUtc.Text( record.Expires )}{changed})";
		return changed == "" ? "" : $" ({changed.Substring( 2 )})";
	}

	static string Actor( SuperuserHostState state, string actor ) => actor == SuperuserRankResolver.Console ? "the console" : state.Who( actor );

	static string Reason( SuperuserArguments arguments, string name )
	{
		if ( !arguments.Has( name ) ) return NoReason;
		var text = SUNetScope.Strip( arguments.Text( name ) );
		if ( text == "" ) return NoReason;
		return text.Length > SuperuserModerationRecord.MaximumReasonLength ? text.Substring( 0, SuperuserModerationRecord.MaximumReasonLength ) : text;
	}

	static bool Here( SuperuserArguments arguments, string name ) => arguments.Has( name ) && SUNetScope.Here( arguments.Text( name ) );

	static string Id() => Guid.NewGuid().ToString();

	static string Name( SuperuserHostState state, string actor )
	{
		var connection = state.FindPlayer( actor );
		return connection is null ? "" : connection.DisplayName;
	}

	static string Fit( string text ) => text.Length > SuperuserModerationRecord.MaximumReasonLength ? text.Substring( 0, SuperuserModerationRecord.MaximumReasonLength ) : text;
}
