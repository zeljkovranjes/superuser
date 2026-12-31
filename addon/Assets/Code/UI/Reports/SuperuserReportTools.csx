/// <summary>One strip per pooled row. Never dispatch against a ticket captured before a live rebind.</summary>
public sealed class SuperuserReportTools
{
	SuperuserReportsSection _queue;
	SuperuserTableRowView _view;
	SuperuserButton _claim;
	SuperuserIconButton _spectate;
	SuperuserIconButton _goto;
	Sandbox.UI.Label _wait;
	string _urgency = "";
	long _minutes = -1;
	string _duration = "";

	public SuperuserReportTools( SuperuserTableRowView view, SuperuserReportsSection queue )
	{
		_view = view;
		_queue = queue;
		_wait = view.GetChild( 3, false ) as Sandbox.UI.Label;
		var bar = view.AddChild<Sandbox.UI.Panel>( "player-tools ui-compact-actions" );
		System.Action take = Claim;
		_claim = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Claim" ), "secondary", take ) );
		_spectate = Utility( bar, "spectate" );
		_goto = Utility( bar, "goto" );
	}

	SuperuserIconButton Utility( Sandbox.UI.Panel bar, string action )
	{
		System.Action run = () =>
		{
			var ticket = _queue.Ticket( _view.Key );
			if ( ticket is null || !ticket.Open || ticket.ReadOnlyStaff ) return;
			var data = SuperuserMenuSections.Data( _view );
			if ( !data.Has( SuperuserPermissions.ReportsRead ) ) return;
			System.Func<SuperuserMenuPlayer> current = () => SuperuserLogActions.Online( data, ticket.TargetSteamId );
			SuperuserPlayerMenu.Run( _view, action, current );
		};
		return bar.AddChild( new SuperuserIconButton( SuperuserPlayersText.ActionIcon( action ), SuperuserPlayersText.ActionName( action ), "", run ) );
	}

	void Claim()
	{
		var ticket = _queue.Ticket( _view.Key );
		if ( ticket is not null && ticket.Waiting ) Change( SuperuserMenuSections.Root( _view ), ticket, "claim", "" );
	}

	public static bool CanHandle( SuperuserMenuData data, SuperuserMenuReport ticket )
		=> ticket.Open && ticket.CanHandle && data.Has( SuperuserPermissions.ReportsRead ) && data.Has( SuperuserPermissions.ReportsHandle );

	public static bool Busy( SuperuserMenuData data, string id )
	{
		foreach ( var request in data.Requests() )
			if ( request.State == "pending" && request.Command.StartsWith( "reports " ) && request.Command.Contains( id ) ) return true;
		return false;
	}

	public static void Change( SuperuserMenuRoot root, SuperuserMenuReport ticket, string verb, string note )
	{
		if ( !CanHandle( root.Data, ticket ) || Busy( root.Data, ticket.Id ) ) return;
		var line = "reports " + verb + " " + ticket.Id;
		if ( !string.IsNullOrWhiteSpace( note ) ) line += " " + SuperuserMenuLines.Quote( note.Trim() );
		root.Change( line, "", "" );
	}

	public void Bind( SuperuserMenuReport ticket, SuperuserMenuRoot root )
	{
		var data = root.Data;
		_view.SetClass( "staff-target", ticket.StaffTarget );
		var player = ticket.Open && !ticket.ReadOnlyStaff && root.Allowed( "players" ) ? SuperuserLogActions.Online( data, ticket.TargetSteamId ) : null;
		_claim.SetClass( "hidden", !ticket.Waiting || !CanHandle( data, ticket ) );
		_claim.SetEnabled( !Busy( data, ticket.Id ), "" );
		_spectate.SetClass( "hidden", player is null || !player.Actions.Contains( "spectate" ) );
		_goto.SetClass( "hidden", player is null || !player.Actions.Contains( "goto" ) );
	}

	public void Age( SuperuserMenuReport ticket, long now )
	{
		var seconds = ticket.WaitSeconds( now );
		var tone = ticket.Urgency( seconds );
		if ( _urgency != tone )
		{
			if ( _urgency != "" ) _view.RemoveClass( "urgency-" + _urgency );
			if ( tone != "" ) _view.AddClass( "urgency-" + tone );
			_urgency = tone;
		}
		_wait.SetClass( "warn", ticket.Waiting && tone == "warn" );
		_wait.SetClass( "error", ticket.Waiting && tone == "error" );
		if ( _minutes != seconds / 60 )
		{
			_minutes = seconds / 60;
			_duration = _minutes == 0 ? "<1m" : _minutes < 60 ? _minutes + "m" : _minutes < 1440 ? _minutes / 60 + "h " + _minutes % 60 + "m" : _minutes / 1440 + "d";
		}
		if ( _wait.Text != _duration ) _wait.Text = _duration;
	}

	public static void Status( SuperuserTableRowView view, SuperuserReportsSection queue )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "report-status" );
		var badge = SuperuserStatusBadge.Add( cell, "", "" );
		var staff = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "", "report-staff" ) ) );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) return;
			var ticket = queue.Ticket( row.Key );
			badge.Set( ticket.Status, ticket.Tone );
			staff.Text = ticket.Open ? ticket.ClaimedBy : ticket.ClosedBy;
		};
		view.AddCustomCell( cell, bind );
	}

	public static void Players( SuperuserTableRowView view, SuperuserReportsSection queue )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "report-names" );
		var target = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "", "report-target" ) ) );
		cell.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "by" ), "report-by" ) );
		var reporter = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "", "report-reporter" ) ) );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) return;
			var ticket = queue.Ticket( row.Key );
			target.Text = ticket.Target;
			reporter.Text = ticket.Reporter;
		};
		view.AddCustomCell( cell, bind );
	}

	public static void Reason( SuperuserTableRowView view, SuperuserReportsSection queue )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "report-reason" );
		System.Action choose = () =>
		{
			var ticket = queue.Ticket( view.Key );
			if ( ticket is not null ) queue.Choose( ticket.Category );
		};
		var tag = SuperuserTagPill.Add( cell, "", "", choose );
		var preview = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "", "report-preview" ) ) );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) return;
			var ticket = queue.Ticket( row.Key );
			SuperuserTagPill.Set( tag, SuperuserLocale.Text( ticket.Category ), ticket.TagTone );
			preview.Text = ticket.Text;
		};
		view.AddCustomCell( cell, bind );
	}
}
