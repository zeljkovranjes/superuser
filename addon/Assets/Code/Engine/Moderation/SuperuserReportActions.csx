/// <summary>
/// Player reports on the host: /report files a report against another player (journaled before replying, staff with
/// admin.reports.read alerted); /reports lists open reports (newest first, paged) or resolves one as handled or
/// dismissed (journaled, reporter notified if online).
/// </summary>
public static class SuperuserReportActions
{
	const int MaximumPageDigits = 4;

	/// <summary>Files a player report; console is refused, vanished targets are never revealed to non-staff.</summary>
	public static SuperuserCommandResult File( SuperuserHostState state, SuperuserHost host, Connection caller, string actor, SuperuserArguments arguments )
	{
		if ( caller is null ) return SuperuserCommandResult.Refused( "unsupported", "Only players can file a report." );
		var target = arguments.Player( "target" );
		var reason = arguments.Text( "reason" ).Trim();
		if ( !SuperuserModerationRecord.IsReason( reason ) )
			return SuperuserCommandResult.Refused( "invalid", $"Say what happened in 1-{SuperuserModerationRecord.MaximumReasonLength} characters." );
		var id = Guid.NewGuid().ToString();
		var refused = state.Commit( SuperuserJournalChange.Report( SuperuserReportChanges.File( id, actor, target, reason, SuperuserHostState.Now() ) ) );
		if ( refused is not null ) return refused;

		var report = state.Data.Reports.ById( id );
		state.AlertReport( host, report );
		foreach ( var script in state.Modules.Scripts.Active )
		{
			if ( script.Listens( "report.created" ) )
				script.Observer( "report.created", new List<SBValue> { new SBValue( "player", target ), SBDataValue.Text( id ) } );
		}
		return SuperuserCommandResult.Success( $"Report #{report.ShortId} filed about {state.WhoFor( target, actor )}. Staff have been notified." );
	}

	/// <summary>Lists open reports, or marks one handled or dismissed.</summary>
	public static SuperuserCommandResult Reports( SuperuserHostState state, SuperuserHost host, string actor, SuperuserArguments arguments )
	{
		var what = arguments.Has( "what" ) ? arguments.Text( "what" ).Trim().ToLowerInvariant() : "1";
		if ( what == "claim" || what == "handle" || what == "dismiss" ) return Resolve( state, host, actor, arguments, what );
		return List( state, actor, what, arguments.Has( "id" ) );
	}

	static SuperuserCommandResult List( SuperuserHostState state, string actor, string what, bool extra )
	{
		if ( !state.Has( actor, SuperuserPermissions.ReportsRead ) )
			return SuperuserCommandResult.Refused( "denied", $"You can't read reports ({SuperuserPermissions.ReportsRead} is required)." );
		if ( extra || !IsPage( what ) )
			return SuperuserCommandResult.Refused( "invalid", "Use /reports [page], /reports claim <id>, /reports handle <id> [note], or /reports dismiss <id> [note]." );

		var page = state.Data.Reports.Page( state.ReportAccess( actor ), int.Parse( what ) - 1, "open", "", null );
		if ( page.Total == 0 ) return SuperuserCommandResult.Success( "No open reports." );

		var now = SuperuserHostState.Now();
		var lines = new List<string> { $"Open reports: {page.Total}, page {page.Page + 1} of {page.Pages}" };
		foreach ( var report in page.Items )
		{
			var age = SuperuserDuration.Span( Math.Max( 0, now - report.Created ) );
			lines.Add( $"#{report.ShortId} ({age} ago): {state.WhoFor( report.Reporter, actor )} reported {state.WhoFor( report.Target, actor )}: {report.Text}" );
		}

		return SuperuserCommandResult.Success( string.Join( "\n", lines ) );
	}

	static SuperuserCommandResult Resolve( SuperuserHostState state, SuperuserHost host, string actor, SuperuserArguments arguments, string verb )
	{
		if ( !state.Has( actor, SuperuserPermissions.ReportsHandle ) )
			return SuperuserCommandResult.Refused( "denied", $"You can't resolve reports ({SuperuserPermissions.ReportsHandle} is required)." );
		var access = state.ReportAccess( actor );
		if ( !access.CanRead )
			return SuperuserCommandResult.Refused( "denied", "You can't read player reports." );
		if ( !arguments.Has( "id" ) ) return SuperuserCommandResult.Refused( "invalid", $"Give the report ID: /reports {verb} <id>." );

		var rawId = arguments.Text( "id" ).Trim();
		var report = state.Data.Reports.Find( rawId, access );
		if ( report is null ) return SuperuserCommandResult.Refused( "notfound", state.Data.Reports.LookupProblem( rawId, access ) );
		if ( !report.IsOpen )
			return SuperuserCommandResult.Refused( "nochange", $"Report #{report.ShortId} is already {(report.State == SuperuserReportState.Handled ? "handled" : "dismissed")}." );

		var note = arguments.Has( "note" ) ? arguments.Text( "note" ).Trim() : "";
		if ( verb == "claim" && note != "" ) return SuperuserCommandResult.Refused( "invalid", "Only include a resolution note when closing a report." );
		var change = access.Action( report, verb, note, SuperuserHostState.Now() );
		if ( change is null ) return SuperuserCommandResult.Refused( "denied", "Your rank cannot handle this report." );
		var refused = state.Commit( change );
		if ( refused is not null ) return refused;
		if ( verb == "claim" ) return SuperuserCommandResult.Success( $"Claimed report #{report.ShortId}." );

		var handle = verb == "handle";
		var reporter = state.FindPlayer( report.Reporter );
		if ( reporter is not null && state.ReportAccess( report.Reporter ).NotifyReporter( report ) )
			state.Notify( host, reporter, handle ? $"Your report #{report.ShortId} was handled by staff." : $"Your report #{report.ShortId} was dismissed by staff." );
		var done = handle ? "Handled" : "Dismissed";
		return SuperuserCommandResult.Success( $"{done} report #{report.ShortId} ({state.WhoFor( report.Reporter, actor )} on {state.WhoFor( report.Target, actor )})." );
	}

	static bool IsPage( string text )
	{
		if ( text.Length == 0 || text.Length > MaximumPageDigits ) return false;
		for ( var i = 0; i < text.Length && i < MaximumPageDigits; i++ )
			if ( text[i] < '0' || text[i] > '9' ) return false;
		return int.Parse( text ) >= 1;
	}
}
