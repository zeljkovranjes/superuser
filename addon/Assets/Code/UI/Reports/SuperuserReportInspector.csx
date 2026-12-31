/// <summary>Follows a single report, not a moving page slot. Live answers never rebuild a staff draft.</summary>
public sealed class SuperuserReportInspector : Sandbox.UI.Panel
{
	SuperuserMenuRoot _root;
	SuperuserMenuQuery _detail;
	SuperuserMenuReport _ticket;
	System.Action _close;
	SuperuserChip _status;
	Sandbox.UI.Label _staff;
	Sandbox.UI.Label _resolution;
	SuperuserButton _claim;
	SuperuserButton _resolve;
	SuperuserButton _dismiss;
	SuperuserReportPerson _target;
	SuperuserReportPerson _reporter;
	SuperuserPlayerActivity _activity;
	SuperuserPlayerActivity _checks;
	Sandbox.UI.Panel _footer;
	Sandbox.UI.Panel _punishments;
	Sandbox.UI.Panel _automatic;
	SuperuserButton _warn;
	SuperuserButton _kick;
	SuperuserButton _ban;
	SuperuserToggle _onSuccess;
	SuperuserTextField _note;
	int _submitted;
	int _access;

	public void Build( SuperuserMenuRoot root, SuperuserMenuReport ticket, System.Action close )
	{
		_root = root;
		_close = close;
		_ticket = ticket;
		_access = root.Data.LogAccessVersion;
		_detail = SuperuserRanksRules.Query( "reports", "detail", ticket.Id, 0 );
		AddClass( "player-profile report-inspector" );
		var header = AddChild<Sandbox.UI.Panel>( "report-header ui-compact-actions" );
		header.AddChild( new Sandbox.UI.Label( SuperuserLocale.Format( "Report #{0}", ticket.ShortId, null, null ), "ticket-id" ) );
		_status = SuperuserStatusBadge.Add( header, ticket.Status, ticket.Tone );
		SuperuserStatusBadge.Add( header, SuperuserLocale.Text( ticket.Category ), ticket.Category == "Cheating" ? "error" : "muted" );
		header.AddChild<Sandbox.UI.Panel>( "report-space" );
		_claim = Decision( header, "Claim", "claim", "primary" );
		_resolve = Decision( header, "Resolve", "handle", "primary" );
		_dismiss = Decision( header, "Dismiss", "dismiss", "secondary" );
		SuperuserIconButton.Close( header, close );

		var body = AddChild<Sandbox.UI.Panel>( "report-body superuser-scroll" );
		var people = body.AddChild<Sandbox.UI.Panel>( "report-people" );
		_target = new SuperuserReportPerson( people, root, "Target", ticket.TargetSteamId, ticket.Target );
		_reporter = new SuperuserReportPerson( people, root, "Reporter", ticket.ReporterSteamId, ticket.Reporter );
		var message = body.AddChild<Sandbox.UI.Panel>( "report-message ui-card" );
		var title = SuperuserSectionHeader.Add( message, SuperuserLocale.Text( "Report message" ) );
		title.AddChild( new Sandbox.UI.Label( SuperuserLogsTime.Exact( ticket.CreatedTicks ), "report-time" ) );
		message.AddChild( new Sandbox.UI.Label( ticket.Text, "report-text" ) );
		_staff = message.AddChild( new Sandbox.UI.Label( "", "report-time" ) );
		_resolution = message.AddChild( new Sandbox.UI.Label( "", "report-text report-note" ) );
		_checks = body.AddChild( new SuperuserPlayerActivity( false ) );
		_checks.ReportContext( true );
		_activity = body.AddChild( new SuperuserPlayerActivity( false ) );
		_activity.ReportContext( false );

		_footer = AddChild<Sandbox.UI.Panel>( "report-footer" );
		_note = SuperuserSearchInput.Plain( _footer, SuperuserLocale.Text( "Resolution note for staff (optional)" ), "", 180 );
		_punishments = _footer.AddChild<Sandbox.UI.Panel>( "report-punishments" );
		_warn = Punishment( "warn" );
		_kick = Punishment( "kick" );
		_ban = Punishment( "ban" );
		_automatic = _punishments.AddChild<Sandbox.UI.Panel>( "report-auto" );
		_automatic.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Resolve report on punish" ) ) );
		_onSuccess = _automatic.AddChild( new SuperuserToggle() );
		System.Action<bool> toggle = value => { Refresh(); };
		_onSuccess.Changed = toggle;
		Refresh();
	}

	SuperuserButton Decision( Sandbox.UI.Panel bar, string label, string verb, string kind )
	{
		System.Action choose = () =>
		{
			if ( !_ticket.Open || _ticket.Waiting != (verb == "claim") || !Valid() || Pending() ) return;
			SuperuserReportTools.Change( _root, _ticket, verb, verb == "claim" ? "" : _note.Text );
		};
		return bar.AddChild( new SuperuserButton( SuperuserLocale.Text( label ), kind, choose ) );
	}

	bool Valid() => _root.Data.Has( SuperuserPermissions.ReportsRead ) && _root.Data.LogAccessVersion == _access;

	bool Pending()
	{
		var result = _submitted == 0 ? null : _root.Data.Result( _submitted );
		return (result is not null && result.State == "pending") || SuperuserReportTools.Busy( _root.Data, _ticket.Id );
	}

	public void Refresh()
	{
		if ( !Valid() ) { _close(); return; }
		var data = _root.Data;
		var page = data.Page( _detail );
		if ( page.State == "failed" || (page.State == "ok" && page.Items.Count == 0) ) { _close(); return; }
		if ( page.State == "ok" && page.Items[0] is SuperuserMenuReport live && live.Id == _ticket.Id ) _ticket = live;
		SetClass( "staff-target", _ticket.StaffTarget );
		var canHandle = SuperuserReportTools.CanHandle( data, _ticket );
		var claimed = !_ticket.Waiting && _ticket.Open;
		var busy = Pending();
		_status.Set( _ticket.Status, _ticket.Tone );
		_claim.SetClass( "hidden", !canHandle || claimed );
		_resolve.SetClass( "hidden", !canHandle || !claimed );
		_dismiss.SetClass( "hidden", !canHandle || !claimed );
		_claim.SetEnabled( !busy, "" );
		_resolve.SetEnabled( !busy, "" );
		_dismiss.SetEnabled( !busy, "" );
		_staff.SetClass( "hidden", _ticket.Waiting );
		if ( !_ticket.Waiting )
		{
			var who = claimed ? _ticket.ClaimedBy : _ticket.ClosedBy;
			_staff.Text = _ticket.Status + " " + SuperuserLocale.Text( "by" ) + " " + who + "  /  " + SuperuserLogsTime.Exact( claimed ? _ticket.ClaimedTicks : _ticket.ClosedTicks );
		}
		_resolution.SetClass( "hidden", _ticket.Resolution == "" );
		_resolution.Text = _ticket.Resolution;
		var target = _target.Refresh( !_ticket.ReadOnlyStaff );
		_reporter.Refresh( !_ticket.ReadOnlyStaff );
		_checks.Refresh( data, _ticket.TargetSteamId );
		_activity.Refresh( data, _ticket.TargetSteamId );

		var warn = ShowAction( _warn, target, "warn", busy );
		var kick = ShowAction( _kick, target, "kick", busy );
		var ban = ShowAction( _ban, target, "ban", busy );
		var actions = warn || kick || ban;
		var note = canHandle && (claimed || (actions && _onSuccess.Value));
		_automatic.SetClass( "hidden", !canHandle );
		_punishments.SetClass( "hidden", !actions );
		_note.SetClass( "hidden", !note );
		_footer.SetClass( "hidden", !actions && !note );
	}

	bool ShowAction( SuperuserButton button, SuperuserMenuProfile target, string action, bool busy )
	{
		var show = _ticket.Open && !_ticket.ReadOnlyStaff && target is not null && target.Actions.Contains( action ) && (action != "kick" || target.Online);
		button.SetClass( "hidden", !show );
		button.SetEnabled( !busy, "" );
		return show;
	}

	SuperuserButton Punishment( string action )
	{
		System.Action run = () => { Punish( action ); };
		var button = _punishments.AddChild( new SuperuserButton( SuperuserPlayersText.ActionName( action ), "secondary", run ) );
		button.AddClass( action == "warn" ? "caution" : "destructive" );
		return button;
	}

	bool Allowed( string action )
	{
		if ( !Valid() || !_ticket.Open || _ticket.ReadOnlyStaff || Pending() || Parent is null ) return false;
		var target = SuperuserPlayerMenu.Profile( _root, _ticket.TargetSteamId );
		return target is not null && target.Actions.Contains( action ) && (action != "kick" || target.Online);
	}

	void Punish( string action )
	{
		if ( !Allowed( action ) ) return;
		System.Func<bool> allowed = () => Allowed( action );
		System.Action<int> sent = request =>
		{
			_submitted = request;
			if ( !_onSuccess.Value || !SuperuserReportTools.CanHandle( _root.Data, _ticket ) ) return;
			ResolveAfter( _root, request, _ticket, _note.Text, _access );
		};
		SuperuserPlayerActions.OpenForm( this, _ticket.TargetSteamId, _ticket.Target, action, allowed, sent );
	}

	// Capture only the ticket and the access generation; the user may have closed this drawer before the answer.
	static void ResolveAfter( SuperuserMenuRoot root, int request, SuperuserMenuReport ticket, string note, int access )
	{
		System.Action resolve = () =>
		{
			if ( root.Data.LogAccessVersion == access ) SuperuserReportTools.Change( root, ticket, "handle", note );
		};
		root.Data.Result( request ).OnSuccess = resolve;
	}
}

/// <summary>The profile grant list is also the source of rank and presence; report access alone never reveals them.</summary>
public sealed class SuperuserReportPerson
{
	SuperuserMenuRoot _root;
	string _id;
	string _name;
	Sandbox.UI.Panel _presence;
	SuperuserChip _rank;
	SuperuserButton _spectate;
	SuperuserButton _goto;
	SuperuserButton _bring;
	SuperuserButton _profile;
	bool _utilities;

	public SuperuserReportPerson( Sandbox.UI.Panel parent, SuperuserMenuRoot root, string role, string id, string name )
	{
		_root = root;
		_id = id;
		_name = name;
		var row = parent.AddChild<Sandbox.UI.Panel>( "report-person ui-compact-actions" );
		row.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( role ), "report-role" ) );
		var portrait = row.AddChild<Sandbox.UI.Panel>( "profile-portrait" );
		portrait.AddChild( new SuperuserAvatar() ).Show( id );
		_presence = portrait.AddChild<Sandbox.UI.Panel>( "player-presence" );
		SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( name, "report-name" ) ) );
		_rank = SuperuserStatusBadge.Add( row, "", "" );
		row.AddChild<Sandbox.UI.Panel>( "report-space" );
		_spectate = Utility( row, "spectate" );
		_goto = Utility( row, "goto" );
		_bring = Utility( row, "bring" );
		System.Action open = () =>
		{
			if ( root.Data.Has( SuperuserPermissions.ReportsRead ) && root.Allowed( "players" ) ) SuperuserMenuSections.PlayerWindow( row, id );
		};
		_profile = row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Open profile" ), "ghost", open ) );
	}

	SuperuserButton Utility( Sandbox.UI.Panel row, string action )
	{
		System.Action run = () =>
		{
			if ( !_utilities || !_root.Data.Has( SuperuserPermissions.ReportsRead ) ) return;
			var head = SuperuserPlayerMenu.Profile( _root, _id );
			if ( head is null || !head.Online || !head.Actions.Contains( action ) ) return;
			if ( action == "spectate" ) SuperuserPlayerMenu.Spectate( row, _id );
			else SuperuserPlayerMenu.Teleport( row, action, _id, _name );
		};
		return row.AddChild( new SuperuserButton( SuperuserPlayersText.ActionName( action ), "ghost", run ) );
	}

	public SuperuserMenuProfile Refresh( bool utilities )
	{
		_utilities = utilities;
		var head = SuperuserPlayerMenu.Profile( _root, _id );
		var online = head is not null && head.Online;
		_profile.SetClass( "hidden", !_root.Allowed( "players" ) );
		_presence.SetClass( "hidden", head is null );
		_presence.SetClass( "online", online );
		_rank.SetClass( "hidden", head is null || head.Rank == "" );
		if ( head is not null ) _rank.Set( head.RankTitle == "" ? head.Rank : head.RankTitle, SuperuserPlayersText.RankTone( head.Rank ) );
		_spectate.SetClass( "hidden", !utilities || !online || !head.Actions.Contains( "spectate" ) );
		_goto.SetClass( "hidden", !utilities || !online || !head.Actions.Contains( "goto" ) );
		_bring.SetClass( "hidden", !utilities || !online || !head.Actions.Contains( "bring" ) );
		return head;
	}
}
