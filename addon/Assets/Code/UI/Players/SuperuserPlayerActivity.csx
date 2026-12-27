/// <summary>
/// The overview previews the exact player query opened in Logs. Ordinary flag pages omit manual recordings and
/// replay metadata, so only the Anticheat tab asks for the player's recent investigation entries separately.
/// </summary>
public sealed class SuperuserPlayerActivity : Sandbox.UI.Panel
{
	const int Limit = 4;
	SuperuserMenuLogQuery _query = new SuperuserMenuLogQuery();
	List<SuperuserLogLine> _entries = new List<SuperuserLogLine>();
	List<SuperuserActivityRow> _rows = new List<SuperuserActivityRow>();
	List<SuperuserButton> _watch = new List<SuperuserButton>();
	Sandbox.UI.Panel _recordings;
	SuperuserStatusMark _empty;
	int _stamp = -1;
	bool _canWatch;
	bool _report;
	long _expires;
	Sandbox.UI.Panel _heading;

	public SuperuserPlayerActivity( bool clips )
	{
		AddClass( "player-activity hidden" );
		_query.Kind = clips ? "anticheat" : "all";
		_heading = SuperuserSectionHeader.Add( this, SuperuserLocale.Text( clips ? "Saved clips" : "Recent activity" ) );
		if ( clips )
		{
			// Automatic recordings are linked directly from their detection, not repeated here.
			_query.Command = "clip";
			_recordings = AddChild<Sandbox.UI.Panel>( "player-recordings" );
		}
		_empty = SuperuserEmptyState.Add( this, "" );
	}

	// A ticket shows ordinary activity and a separate, time-limited stream of detections and manual clips.
	public void ReportContext( bool checks )
	{
		_report = true;
		if ( !checks ) return;
		_query.Kind = "anticheat";
		_heading.Delete( true );
		_heading = SuperuserSectionHeader.Add( this, SuperuserLocale.Text( "Anticheat / Last 5 minutes" ) );
		SetChildIndex( _heading, 0 );
	}

	public void Clear()
	{
		if ( _stamp == -1 ) return;
		_stamp = -1;
		_entries.Clear();
		_empty.Loading( false );
		AddClass( "hidden" );
	}

	// Called on tab or data changes only. Every new log entry invalidates the page: what shows stays until the
	// replacement is in, or the block blinks and moves everything under it.
	public void Refresh( SuperuserMenuData data, string steamId )
	{
		var clips = _recordings is not null;
		var checks = _report && _query.Kind == "anticheat";
		var allowed = data.Has( SuperuserPermissions.AuditRead ) || data.Has( SuperuserPermissions.ResultsOwn );
		var canWatch = data.LogKinds().Contains( "anticheat" ) && SuperuserLogActions.CanWatch( this );
		if ( !allowed || ((clips || checks) && !canWatch) )
		{
			Clear();
			return;
		}
		if ( _canWatch != canWatch )
		{
			_canWatch = canWatch;
			Clear();
		}
		_query.Player = steamId;
		if ( clips || checks ) _query.Target = steamId;
		var page = data.Log( _query );
		var pending = page.State == "pending";
		var kept = pending && _stamp > 0;
		var now = checks ? System.DateTime.UtcNow.Ticks : 0L;
		if ( (_expires == 0 || now < _expires) && (kept || page.Stamp == _stamp) ) return;
		_expires = 0;
		// Something ran out while waiting: only that goes
		var source = kept ? _entries : page.Entries;
		if ( !kept ) _stamp = page.Stamp;
		_entries = new List<SuperuserLogLine>();
		if ( kept || page.State == "ok" )
		{
			for ( int i = 0; i < source.Count && _entries.Count < Limit; i++ )
			{
				var entry = source[i];
				if ( entry.Kind == "anticheat" && (!canWatch || (_report && !checks)) ) continue;
				if ( checks )
				{
					var expires = entry.AtTicks + 3000000000L;
					if ( entry.Kind != "anticheat" || entry.TargetSteamId != steamId || expires <= now ) continue;
					if ( _expires == 0 || expires < _expires ) _expires = expires;
				}
				var watch = canWatch && entry.ClipId != "";
				if ( clips && (!watch || entry.TargetSteamId != steamId) ) continue;
				var slot = _entries.Count;
				_entries.Add( entry );
				if ( !clips ) BindRow( slot, entry );
				if ( watch ) BindWatch( slot, entry );
				else if ( slot < _watch.Count && _watch[slot] is not null ) _watch[slot].AddClass( "hidden" );
			}
		}
		for ( int i = _entries.Count; i < _rows.Count; i++ ) _rows[i].AddClass( "hidden" );
		for ( int i = _entries.Count; i < _watch.Count; i++ ) if ( _watch[i] is not null ) _watch[i].AddClass( "hidden" );
		var empty = _entries.Count == 0;
		SetClass( "hidden", (clips || checks) && empty && page.State != "failed" );
		_empty.SetClass( "hidden", !empty );
		_empty.Loading( pending );
		if ( !empty ) return;
		if ( page.State == "failed" ) _empty.Text = page.Problem != "" ? page.Problem : SuperuserLocale.Text( "No answer from the server yet." );
		else _empty.Text = SuperuserLocale.Text( pending ? "Loading…" : "Nothing logged yet." );
	}

	void BindRow( int slot, SuperuserLogLine entry )
	{
		if ( slot == _rows.Count )
		{
			var row = AddChild( new SuperuserActivityRow() );
			row.SetClass( "alt", slot % 2 == 1 );
			_rows.Add( row );
		}
		_rows[slot].Player = _query.Player;
		_rows[slot].Bind( entry );
	}

	void BindWatch( int slot, SuperuserLogLine entry )
	{
		while ( _watch.Count <= slot ) _watch.Add( null );
		if ( _watch[slot] is null )
		{
			System.Action watch = () => { Watch( slot ); };
			if ( _recordings is not null ) _watch[slot] = SuperuserTagPill.Add( _recordings, "", "moderation", watch );
			else
			{
				_watch[slot] = _rows[slot].AddChild( new SuperuserButton( SuperuserLocale.Text( "Watch Clip" ), "secondary", watch ) );
				_watch[slot].AddClass( "player-watch" );
			}
		}
		var button = _watch[slot];
		button.RemoveClass( "hidden" );
		if ( _recordings is not null )
		{
			var clock = SuperuserLogsTime.FilterClock( entry.AtTicks, System.DateTime.UtcNow.Ticks );
			button.Text = SuperuserLocale.Text( "Watch Clip" ) + "  /  " + clock + "  /  " + entry.Command;
		}
		button.Tooltip = SuperuserLogsTime.Exact( entry.AtTicks ) + "\n" + SuperuserLogsRows.Details( entry );
	}

	void Watch( int slot )
	{
		if ( slot >= _entries.Count || !SuperuserLogActions.CanWatch( this ) ) return;
		var clip = _entries[slot].ClipId;
		if ( clip != "" ) SuperuserLogReplay.Watch( this, clip );
	}
}
