public sealed class SuperuserPerformanceActivity
{
	SuperuserPerformanceFeed _spikes = new SuperuserPerformanceFeed( SuperuserPerformanceModule.Spikes, 2f );
	SuperuserPerformanceFeed _events = new SuperuserPerformanceFeed( "propprotection.events", 2f );
	SuperuserTable _log;
	Sandbox.UI.Label _info;
	SuperuserButton _purge;
	int _purgeRequest;
	List<SuperuserTableRow> _rows = new List<SuperuserTableRow>();
	public bool Open { get; private set; }

	public void Build( Sandbox.UI.Panel parent )
	{
		var heading = SectionHeader.Toggle( parent, SuperuserLocale.Text( "Spike & spawn history" ), false );
		heading.AddClass( "perf-log-toggle" );
		var timeline = parent.AddChild<Sandbox.UI.Panel>( "perf-spike-log hidden" );
		System.Action toggle = () =>
		{
			Open = !Open;
			heading.SetClass( "expanded", Open );
			timeline.SetClass( "hidden", !Open );
		};
		heading.AddEventListener( "onclick", toggle );
		var actions = timeline.AddChild<Sandbox.UI.Panel>( "perf-tools" );
		_info = actions.AddChild( new Sandbox.UI.Label( "Waiting for host", "perf-note perf-summary" ) );
		System.Action purge = ConfirmPurge;
		_purge = actions.AddChild( new SuperuserButton( SuperuserLocale.Text( "Purge logs" ), "destructive ghost", purge ) );
		_purge.AddClass( "hidden" );
		_log = timeline.AddChild( new SuperuserTable() );
		_log.AddClass( "dense" );
		_log.AddColumn( "UTC", 0f, false, false );
		_log.AddColumn( "Spike (ms)", 92f, false, true );
		_log.AddColumn( "Awake", 76f, false, true );
		_log.AddColumn( "Entities", 86f, false, true );
		_log.AddColumn( "Spawned", 88f, false, true );
		_log.AddColumn( "Removed", 88f, false, true );
	}

	public void Reset()
	{
		_events.Reset( "" );
		_spikes.Reset( "" );
		_rows.Clear();
		_log.SetRows( _rows );
	}

	public void PurgeAccess( bool allowed )
	{
		_purge.SetClass( "hidden", !allowed );
	}

	bool CanPurge()
	{
		var data = SuperuserMenuSections.Data( _log );
		return data.Has( SuperuserPerformanceModule.View ) && data.Has( SuperuserPerformanceModule.Purge )
			&& SuperuserPerformanceFeed.Running( data, "performance" );
	}

	void ConfirmPurge()
	{
		if ( !CanPurge() ) return;
		System.Action yes = () =>
		{
			if ( !CanPurge() || _purgeRequest != 0 ) return;
			_purgeRequest = SuperuserMenuSections.Change( _log, "purgetimeline confirm", "", "" );
			_purge.SetEnabled( false, "Waiting for host" );
		};
		SuperuserModal.Confirm( _log, "Purge timeline logs?", "Clear all recorded spikes, spawns and cleanups for everyone on this server? Graphs, player stats and moderation logs stay intact. This can't be undone.", "Purge logs", yes );
	}

	public void Timeline( SuperuserMenuData data, bool owners, JsonObject stats )
	{
		if ( _purgeRequest != 0 )
		{
			var result = data.Result( _purgeRequest );
			if ( result is null || result.State != "pending" )
			{
				_purgeRequest = 0;
				if ( result is not null && result.State == "ok" )
				{
					data.ForgetPages( SuperuserPerformanceModule.Spikes );
					data.ForgetPages( "propprotection.events" );
				}
			}
		}
		_purge.SetEnabled( _purgeRequest == 0, "Waiting for host" );
		var changed = _spikes.Update( data );
		if ( owners && _events.Update( data ) ) changed = true;
		if ( !changed ) return;
		var threshold = stats is null ? "" : " ≥ " + stats["spikeMs"].ToString() + " ms";
		_info.Text = "Last 15 min  /  Latest 20 spikes" + threshold + (owners ? " and 20 seconds of prop activity (UTC)" : "");
		_rows.Clear();
		var spikes = _spikes.Page;
		var events = _events.Page;
		var a = 0;
		var b = 0;
		while ( _rows.Count < 40 )
		{
			var spike = spikes is not null && a < spikes.Items.Count ? spikes.Items[a] as JsonObject : null;
			var batch = events is not null && b < events.Items.Count ? events.Items[b] as JsonObject : null;
			if ( spike is null && batch is null ) break;
			var left = SuperuserMenuHostRows.Long( spike, "time" );
			var right = SuperuserMenuHostRows.Long( batch, "time" );
			var time = Math.Max( left, right );
			if ( left == time ) a++;
			else spike = null;
			if ( right == time ) b++;
			else batch = null;
			var row = new SuperuserTableRow();
			row.Key = time.ToString();
			row.Cells.Add( new DateTime( 621355968000000000L + time * 10000000L ).ToString( "HH:mm:ss" ) );
			row.Cells.Add( spike is null ? "–" : spike["worst"].ToString() );
			row.Cells.Add( spike is null ? "–" : spike["awake"].ToString() );
			row.Cells.Add( spike is null ? "–" : spike["entities"].ToString() );
			row.Cells.Add( batch is null ? "–" : batch["spawns"].ToString() );
			row.Cells.Add( batch is null ? "–" : batch["removed"].ToString() );
			row.Tones.Add( "" );
			row.Tones.Add( spike is null ? "" : "warn" );
			_rows.Add( row );
		}
		_log.Empty = _spikes.Problem != "" ? _spikes.Problem : owners && _events.Problem != "" ? _events.Problem : "No recent timeline activity";
		_log.SetRows( _rows );
	}

	public bool Ready( bool owners ) => _spikes.Page is not null && (!owners || _events.Page is not null);

	public void Report( JsonObject report, bool owners )
	{
		report["spikes"] = _spikes.Rows();
		if ( owners ) report["activity"] = _events.Rows();
	}
}
