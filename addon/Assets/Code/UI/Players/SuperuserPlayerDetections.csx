/// <summary>The host summarizes retained detections, not just the current page. The player list owns paging and empty states.</summary>
public sealed class SuperuserPlayerDetections : Sandbox.UI.Panel
{
	Sandbox.UI.Label _total;
	Sandbox.UI.Label _highest;
	Sandbox.UI.Label _last;

	public SuperuserPlayerDetections()
	{
		AddClass( "player-detections hidden" );
		var strip = AddChild( new SuperuserMetricStrip() );
		_total = new Sandbox.UI.Label( "" );
		_highest = new Sandbox.UI.Label( "" );
		_last = new Sandbox.UI.Label( "" );
		strip.AddMetric( SuperuserLocale.Text( "Total flags" ), _total );
		strip.AddMetric( SuperuserLocale.Text( "Highest severity" ), _highest );
		strip.AddMetric( SuperuserLocale.Text( "Last detection" ), _last );
	}

	public void Clear()
	{
		AddClass( "hidden" );
		_total.Text = "";
		_highest.Text = "";
		_last.Text = "";
		_last.Tooltip = "";
	}

	public void Fill( SuperuserMenuPage page, Sandbox.UI.Panel rows )
	{
		rows.DeleteChildren( true );
		var first = page.Items.Count == 0 ? null : page.Items[0] as JsonObject;
		var summary = first is null ? null : first["summary"] as JsonObject;
		var now = System.DateTime.UtcNow.Ticks;
		if ( summary is null ) Clear();
		else
		{
			_total.Text = page.Count.ToString();
			_highest.Text = Severity( summary, SuperuserMenuHostRows.Bool( summary, "failed" ) );
			Time( _last, SuperuserMenuHostRows.Long( summary, "lastAt" ), now );
			RemoveClass( "hidden" );
		}

		for ( int i = 0; i < page.Items.Count && i < SuperuserMenuPage.PageSize; i++ )
		{
			var flag = page.Items[i] as JsonObject;
			if ( flag is not null ) Row( rows, flag, now, i % 2 == 1 );
		}
	}

	static void Time( Sandbox.UI.Label label, long seconds, long now )
	{
		var ticks = seconds > 0 ? SuperuserUtc.ToDateTime( seconds ).Ticks : 0L;
		label.Text = SuperuserLogsTime.FilterClock( ticks, now );
		label.Tooltip = SuperuserLogsTime.Exact( ticks );
	}

	static string Severity( JsonObject item, bool failed )
	{
		var action = SuperuserLocale.Text( SuperuserMenuHostRows.Text( item, "severity" ) );
		if ( failed ) return SuperuserLocale.Text( "Failed" ) + ": " + action;
		if ( SuperuserMenuHostRows.Bool( item, "dryRun" ) ) return SuperuserLocale.Text( "Dry run" ) + ": " + action;
		return action;
	}

	void Row( Sandbox.UI.Panel rows, JsonObject flag, long now, bool alternate )
	{
		var row = rows.AddChild<Sandbox.UI.Panel>( "player-flag activity-row interactive" );
		row.SetClass( "alt", alternate );
		var words = row.AddChild<Sandbox.UI.Panel>( "detection-words" );
		var line = words.AddChild<Sandbox.UI.Panel>( "detection-line" );
		var severity = Severity( flag, SuperuserMenuHostRows.Text( flag, "failed" ) != "" );
		var badge = SuperuserStatusBadge.Add( line, severity, SuperuserMenuHostRows.Text( flag, "severityTone" ) );
		badge.Tooltip = severity + "\n" + SuperuserLocale.Text( "Strikes" ) + ": " + SuperuserMenuHostRows.Float( flag, "strikes" );
		var check = SuperuserLocale.Text( SuperuserMenuHostRows.Text( flag, "checkTitle" ) );
		SuperuserText.Clip( line.AddChild( new Sandbox.UI.Label( check ) ) ).AddClass( "player-flag-check" );
		var when = line.AddChild( new Sandbox.UI.Label( "" ) );
		when.AddClass( "player-flag-when" );
		Time( when, SuperuserMenuHostRows.Long( flag, "at" ), now );
		SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( SuperuserMenuHostRows.Text( flag, "reason" ) ) ) ).AddClass( "player-flag-detail" );

		var id = SuperuserMenuHostRows.Text( flag, "id" );
		System.Action open = () => { SuperuserMenuDiscovery.OpenOverlay( this, "canticheat", id ); };
		row.AddEventListener( "onclick", open );

		var clip = SuperuserMenuHostRows.Text( flag, "clipId" );
		if ( clip == "" || !SuperuserLogActions.CanWatch( this ) ) return;
		System.Action watch = () => { SuperuserLogReplay.Watch( this, clip ); };
		row.AddChild( new SuperuserButton( SuperuserLocale.Text( "Watch Clip" ), "secondary", watch ) ).AddClass( "player-watch" );
	}
}
