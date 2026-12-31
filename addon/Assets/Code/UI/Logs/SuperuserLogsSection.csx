/// <summary>Host-paged logs. Pausing keeps the displayed page, even if the feed invalidates its cache.</summary>
public sealed class SuperuserLogsSection : SuperuserMenuSection
{
	const string StyleSheetPath = "/Code/UI/Logs/SuperuserLogs.scss";
	const int PinnedRows = 5;
	const int MostSelected = 100;

	Sandbox.UI.Panel _body;
	SuperuserMenuData _data;
	SuperuserLogsFilters _filters;
	SuperuserLogsList _list;
	SuperuserTable _table;
	SuperuserPager _pager;
	Sandbox.UI.Panel _selectionBar;
	SuperuserButton _copy;
	SuperuserButton _emptyClear;
	SuperuserLogDetail _detail;
	SuperuserBansProblem _problem;
	SuperuserMenuLogQuery _query = new SuperuserMenuLogQuery();
	SuperuserMenuLogQuery _next = new SuperuserMenuLogQuery();
	SuperuserMenuLogQuery _counts = new SuperuserMenuLogQuery();
	SuperuserMenuLogPage _counted;
	int _newEntries;
	int _logAccess = -1;
	bool _focusSearch;
	SuperuserMenuLogPage _request;
	SuperuserMenuLogPage _page;
	List<SuperuserTableRow> _rows = new List<SuperuserTableRow>();
	List<SuperuserTableRow> _pool = new List<SuperuserTableRow>();
	List<SuperuserLogLine> _shown = new List<SuperuserLogLine>();
	List<SuperuserLogsTools> _tools = new List<SuperuserLogsTools>();
	List<string> _picked = new List<string>();
	List<SuperuserLogLine> _selected = new List<SuperuserLogLine>();
	string _anchor = "";
	string _activityLink;
	string _activityPlayer = "";
	string _inspectOnArrival;
	int _shownVersion = -1;
	int _shownStamp = -1;
	bool _menuOpen = true;
	bool _paused;
	bool _auditRead;
	bool _chatRead;
	bool _canWatch;
	bool _canManage;
	bool _measureActions;
	float _actionWidth;

	public override string Id() => "logs";
	public override string Title() => SuperuserLocale.Text( "Logs" );
	public override string Icon() => "inbox";
	public override int Order() => 50;
	public override string Permission() => SuperuserPermissions.AuditRead + "|" + SuperuserPermissions.ResultsOwn;
	public override float PopWidth() => 960f;
	public override float PopHeight() => 600f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.AddClass( "logs" );
		body.StyleSheet.Load( StyleSheetPath );
		System.Action changed = Filtered;
		System.Action live = Live;
		System.Func<string, bool> keys = SearchKey;
		_filters = new SuperuserLogsFilters( body, _query, changed, live, keys );
		_list = body.AddChild( new SuperuserLogsList( this ) );
		_table = _list.AddChild( new SuperuserTable() );
		_table.AddClass( "dense responsive host-page" );
		_table.ToggleSelection = true;
		SuperuserLogsRows.Columns( _table );
		_filters.BindNames( _table );
		System.Action clearFilters = _filters.Clear;
		_emptyClear = SuperuserEmptyState.Action( _table.EmptyState, SuperuserLocale.Text( "Clear Filters" ), clearFilters );
		_emptyClear.AddClass( "hidden" );
		System.Action<string> selected = Selected;
		_table.SelectionChanged = selected;
		System.Action<string> activated = OpenRow;
		_table.RowActivated = activated;
		System.Action<string> context = key =>
		{
			var index = Index( key );
			if ( index >= 0 ) SBPageActions.Context( null, _body, "logs", _shown[index].Id );
		};
		_table.RowMenu = context;
		var footer = body.AddChild<Sandbox.UI.Panel>( "logs-footer ui-footer" );
		_pager = footer.AddChild( new SuperuserPager() );
		System.Action<int> turned = Turn;
		_pager.Changed = turned;
		_selectionBar = footer.AddChild<Sandbox.UI.Panel>( "logs-selection hidden" );
		System.Action copy = CopySelected;
		_copy = _selectionBar.AddChild( new SuperuserButton( "", "secondary", copy ) );
		_copy.Tooltip = SuperuserLocale.Text( "Copy selected entries (Ctrl+C)" );
		System.Action clear = ClearSelection;
		_selectionBar.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Clear selection" ), "Esc", clear ) );
		_problem = body.AddChild( new SuperuserBansProblem() );
		System.Action retry = Retry;
		_problem.Retry = retry;
		_detail = _table.ScrollBody.AddChild( new SuperuserLogDetail() );
		_table.ExpandedRow = _detail;
	}

	public override void Shown()
	{
		_data = SuperuserMenuSections.Data( _body );
		Compact( !SuperuserMenuSections.MenuOpen( _body ) );
	}

	public override void Hidden()
	{
		if ( _data is not null ) _data.ForgetLogs();
		_focusSearch = false;
		ResetView( true );
	}

	public override void Update()
	{
		if ( _body is null || _data is null ) return;
		var open = SuperuserMenuSections.MenuOpen( _body );
		if ( open != _menuOpen ) Compact( !open );
		if ( _measureActions ) MeasureActions();
		if ( _menuOpen )
		{
			_filters.Typing();
			if ( !_paused && _page is not null && (MathF.Abs( _table.ScrollBody.ScrollOffset.y ) > 1f || (_table.ScrollBody.HasHovered && Input.MouseWheel.y > 0f)) ) Pause( true );
			Keys();
		}
		if ( _request is not null && _request.State == "pending" && RealTime.Now - _request.AskedAt >= SuperuserMenuData.LogPageSeconds && _problem.HasClass( "hidden" ) )
			_problem.Show( SuperuserLocale.Text( "No answer from the server yet." ) );
		if ( _data.Version() == _shownVersion ) return;
		_shownVersion = _data.Version();
		var audit = _data.Has( SuperuserPermissions.AuditRead );
		var chat = _data.Has( SuperuserPermissions.ChatRead );
		var watch = SuperuserLogActions.CanWatch( _body );
		var manage = SuperuserLogActions.CanManage( _body );
		if ( _filters.Refresh( _data ) || _logAccess != _data.LogAccessVersion || audit != _auditRead || chat != _chatRead || watch != _canWatch || manage != _canManage )
		{
			_logAccess = _data.LogAccessVersion;
			_auditRead = audit;
			_chatRead = chat;
			_canWatch = watch;
			_canManage = manage;
			ResetView( true );
		}
		// Resolve activity links after access and the visible tabs settle. A cached page can answer immediately.
		if ( _activityLink is not null )
		{
			var key = _activityLink;
			_activityLink = null;
			_filters.Investigate( _activityPlayer, 0 );
			if ( _page is null ) _inspectOnArrival = key;
			else InspectActivity( key );
			return;
		}
		var stamp = _shownStamp;
		if ( !_paused || _page is null ) Ask();
		if ( _paused && _page is not null && _page.State == "ok" ) CountNew();
		if ( !_menuOpen || _page is null || stamp != _shownStamp ) return;
		for ( int i = 0; i < _shown.Count; i++ )
		{
			// A confirmed review may update the entry while we're reading a frozen page.
			if ( _tools[i].ReviewChanged() ) { Draw(); break; }
		}
		if ( _canManage ) _detail.ClipAccess();
	}

	void Compact( bool compact )
	{
		_menuOpen = !compact;
		_shownVersion = -1;
		_focusSearch = false;
		_body.SetClass( "pinned", compact );
		if ( compact )
		{
			_data.ForgetLogs();
			_filters.Latest();
		}
		ResetView( true );
	}

	void Pause( bool paused )
	{
		if ( _paused == paused ) return;
		_paused = paused;
		_newEntries = 0;
		_counted = null;
		_query.Through = 0;
		_filters.Paused( paused, 0 );
		if ( paused && _page is not null && _page.State == "ok" )
		{
			Freeze();
			_request = null;
			_table.Loading( false );
			_problem.Hide();
		}
	}

	void Freeze()
	{
		_counted = _page;
		_query.Through = _page.Snapshot;
		_counts.CopyFrom( _query );
		_counts.Expanded.Clear();
		_counts.Page = 0;
		_counts.Through = 0;
	}

	// A feed invalidation removes the last answer from the cache. Only then ask for the next delta.
	void CountNew()
	{
		if ( _counted is null || _counted.Snapshot == 0 || (!_counted.CountInvalidated && _data.LogPages().Contains( _counted )) ) return;
		_counts.Since = _counted.Snapshot;
		var answer = _data.Log( _counts );
		if ( answer.State != "ok" ) return;
		_counted = answer;
		if ( answer.CountInvalidated )
		{
			_counts.Since = answer.Snapshot;
			_data.Log( _counts );
		}
		if ( answer.NewCount == 0 ) return;
		_newEntries += answer.NewCount;
		_filters.Paused( true, _newEntries );
	}

	void Live()
	{
		if ( !_paused ) { Pause( true ); return; }
		_filters.Latest();
		ResetView( true );
		Retry();
	}

	void Retry()
	{
		_problem.Hide();
		_page = null;
		_shownStamp = -1;
		_request = _data.LogAgain( _query );
		_table.Loading( true );
	}

	void Filtered()
	{
		ResetView( true );
		Ask();
	}

	public void Around( long ticks ) => _filters.Investigate( "", ticks );
	public void FilterPlayer( string id ) => _filters.Investigate( id, 0 );
	public void ActionFilter( SuperuserLogLine entry ) => _filters.ActionFilter( entry );

	void Turn( int page )
	{
		if ( page > 0 ) Pause( true );
		_query.Page = page;
		ResetView( false );
		Ask();
	}

	// A page turn preserves expanded groups and checked entries. A query or access change discards both.
	void ResetView( bool reset )
	{
		_inspectOnArrival = null;
		_request = null;
		_page = null;
		_shownStamp = -1;
		_table.Select( "" );
		_table.ScrollBody.ScrollOffset = Vector2.Zero;
		_table.ScrollBody.ScrollVelocity = Vector2.Zero;
		_table.Loading( true );
		_emptyClear.AddClass( "hidden" );
		_problem.Hide();
		_anchor = "";
		if ( _rows.Count != 0 )
		{
			_rows.Clear();
			_shown.Clear();
			_table.SetRows( _rows );
			for ( int i = 0; i < _tools.Count; i++ ) _tools[i].Clear();
		}
		if ( reset )
		{
			Pause( false );
			ClearSelection();
			_query.Expanded.Clear();
			_pager.Set( 0, 1 );
		}
		Pause( _menuOpen && (_query.Page != 0 || _query.AroundTicks > 0 || _selected.Count > 0) );
	}

	void Ask()
	{
		if ( _data is null ) return;
		_request = _data.Log( _query );
		if ( _request.State == "pending" )
		{
			_table.Loading( true );
			return;
		}
		_table.Loading( false );
		if ( _request.Stamp == _shownStamp ) return;
		_page = _request;
		_shownStamp = _page.Stamp;
		if ( _page.State == "failed" ) _problem.Show( _page.Problem != "" ? _page.Problem : "The server couldn't read this log." );
		else _problem.Hide();
		_table.Empty = _page.State == "failed" ? "" : Empty();
		_emptyClear.SetClass( "hidden", !_menuOpen || _page.State != "ok" || _page.Entries.Count != 0 || !_filters.Filtered() );
		if ( _page.State == "ok" )
		{
			_query.Page = Math.Min( _query.Page, _page.Pages - 1 );
			if ( _paused && _counted is null ) Freeze();
		}
		Draw();
		if ( _inspectOnArrival is not null )
		{
			InspectActivity( _inspectOnArrival );
			_inspectOnArrival = null;
		}
		_pager.Set( _query.Page, _page.State == "ok" ? _page.Pages : 1 );
		if ( !_menuOpen || _page.State != "ok" || _query.Page + 1 >= _page.Pages ) return;
		_next.CopyFrom( _query );
		_next.Through = _page.Snapshot;
		_next.Page++;
		_data.Log( _next );
	}

	string Empty()
	{
		if ( _filters.Filtered() ) return SuperuserLocale.Text( "Nothing matches these filters." );
		if ( !_auditRead ) return SuperuserLocale.Text( "Nothing yet. You see only your own actions." );
		return SuperuserLocale.Text( "Nothing logged yet." );
	}

	static string GroupKey( SuperuserLogLine entry ) => entry.Kind + ":" + entry.GroupId;

	// The host already paged visible entries. Never collapse a second time on the client.
	void Draw()
	{
		_shown.Clear();
		_rows.Clear();
		var entries = _page.Entries;
		var count = _page.State == "ok" ? Math.Min( entries.Count, SuperuserMenuLogPage.PageSize ) : 0;
		var targets = false;
		var outcomes = false;
		for ( int i = 0; i < count; i++ )
		{
			var entry = entries[i];
			if ( entry.TargetSteamId != "" ) targets = true;
			var slot = _shown.Count;
			if ( slot == _pool.Count ) _pool.Add( SuperuserLogsRows.NewRow() );
			var row = _pool[slot];
			SuperuserLogsRows.Fill( row, entry, entry.Kind == "" ? _query.Kind : entry.Kind );
			if ( row.CellAt( SuperuserLogsRows.OutcomeColumn ) != "" ) outcomes = true;
			_rows.Add( row );
			_shown.Add( entry );
			if ( !_menuOpen && _rows.Count == PinnedRows ) break;
		}
		_table.SetClass( "no-targets", !targets );
		_table.SetClass( "no-outcomes", !outcomes );
		_table.SetRows( _rows );
		for ( int i = 0; i < _shown.Count; i++ ) SuperuserLogsRows.People( _table.ViewAt( i ), _shown[i] );
		_measureActions = _shown.Count > 0;
		if ( !_menuOpen ) return;
		for ( int i = 0; i < _shown.Count; i++ )
		{
			var entry = _shown[i];
			if ( i == _tools.Count ) _tools.Add( new SuperuserLogsTools( this, _body, _table.ViewAt( i ) ) );
			var badge = entry.GroupCount > 1 && (i == 0 || entry.GroupIndex == 0);
			_tools[i].Bind( entry, badge && _query.Expanded.Contains( GroupKey( entry ) ), badge, _canManage, _canWatch );
			var picked = _picked.IndexOf( _rows[i].Key );
			if ( picked >= 0 ) _selected[picked] = entry;
		}
		for ( int i = _shown.Count; i < _tools.Count; i++ ) _tools[i].Clear();
		Marks();
		if ( _table.Selected != "" && Index( _table.Selected ) < 0 ) _table.Select( "" );
		else ShowDetail( _table.Selected );
	}

	// Measure outside the cell. A caption clipped once keeps its shortened intrinsic width on rebind.
	void MeasureActions()
	{
		var width = 0f;
		for ( int i = 0; i < _shown.Count; i++ )
		{
			var cell = _table.ViewAt( i ).GetChild( SuperuserLogsRows.ActionColumn, false );
			var pill = cell.GetChild( 0, false );
			var label = pill.GetChild( 0, false ) as Sandbox.UI.Label;
			var style = label.ComputedStyle;
			// Several feed updates can arrive before a new row has had its first layout.
			if ( style is null || style.FontSize is null || pill.Box.Rect.Width == 0f ) return;
			var scope = new Sandbox.TextRendering.Scope( label.Text, Color.White, style.FontSize.Value.GetPixels( 0f ), style.FontFamily, style.FontWeight ?? 500 );
			var caption = MathF.Ceiling( (scope.Measure().x + pill.Box.Rect.Width - pill.Box.RectInner.Width) * _table.ScaleFromScreen ) + 4f;
			pill.Style.Width = Sandbox.UI.Length.Pixels( caption );
			width = MathF.Max( width, caption + (cell.Box.Rect.Width - cell.Box.RectInner.Width) * _table.ScaleFromScreen );
		}
		_measureActions = false;
		if ( width == _actionWidth ) return;
		_actionWidth = width;
		SuperuserLogsGrip.Width( _table, SuperuserLogsRows.ActionColumn, width );
	}

	public void Expand( SuperuserLogLine entry )
	{
		var at = _shown.IndexOf( entry );
		if ( at < 0 || _page is null ) return;
		Pause( true );
		var key = GroupKey( entry );
		var size = SuperuserMenuLogPage.PageSize;
		var before = _query.Page;
		if ( _query.Expanded.Remove( key ) )
		{
			// Collapsing a continuation returns to the page with the original group header.
			_query.Page = Math.Max( 0, (before * size + at - entry.GroupIndex) / size );
		}
		else
		{
			if ( _query.Expanded.Count == SuperuserMenuRequest.MostExpanded ) _query.Expanded.RemoveAt( 0 );
			_query.Expanded.Add( key );
			if ( at == size - 1 ) _query.Page++;
		}
		if ( _query.Page != before ) _table.ScrollBody.ScrollOffset = Vector2.Zero;
		_page = null;
		_shownStamp = -1;
		Ask();
	}

	int Index( string key )
	{
		for ( int i = 0; i < _rows.Count; i++ ) if ( _rows[i].Key == key ) return i;
		return -1;
	}

	public void Pick( string key, bool range )
	{
		var at = Index( key );
		if ( at < 0 ) return;
		var anchor = range ? Index( _anchor ) : -1;
		if ( anchor >= 0 )
		{
			for ( int i = Math.Min( anchor, at ); i <= Math.Max( anchor, at ); i++ ) AddPick( i );
		}
		else
		{
			_anchor = key;
			var picked = _picked.IndexOf( key );
			if ( picked < 0 ) AddPick( at );
			else
			{
				_picked.RemoveAt( picked );
				_selected.RemoveAt( picked );
			}
		}
		Pause( true );
		Marks();
		_list.Focus();
	}

	void AddPick( int index )
	{
		var key = _rows[index].Key;
		if ( _selected.Count >= MostSelected || _picked.Contains( key ) ) return;
		_picked.Add( key );
		_selected.Add( _shown[index] );
	}

	void ClearSelection()
	{
		_picked.Clear();
		_selected.Clear();
		_anchor = "";
		Marks();
	}

	void Marks()
	{
		_selectionBar.SetClass( "hidden", _selected.Count == 0 );
		if ( _selected.Count != 0 ) _copy.Text = SuperuserLocale.Text( "Copy selected" ) + " (" + _selected.Count + ")";
		for ( int i = 0; i < _shown.Count && i < _tools.Count; i++ )
			_tools[i].Mark( _picked.Contains( _rows[i].Key ), _selected.Count >= MostSelected );
	}

	void CopySelected()
	{
		if ( _selected.Count != 0 ) SuperuserLogActions.Copy( _body, _selected );
	}

	public string Clipboard()
	{
		var entries = _selected;
		if ( entries.Count == 0 )
		{
			var index = Index( _table.Selected );
			if ( index < 0 ) return "";
			entries = new List<SuperuserLogLine> { _shown[index] };
		}
		return SuperuserLogActions.CanCopy( _body, entries ) ? SuperuserLogCopy.Format( entries ) : "";
	}

	void Selected( string key )
	{
		if ( key != "" )
		{
			_anchor = key;
			Pause( true );
		}
		ShowDetail( key );
	}

	void ShowDetail( string key )
	{
		var index = Index( key );
		if ( index >= 0 )
		{
			// The body's empty state and reset button precede the pooled rows.
			var body = _table.ScrollBody;
			body.SetChildIndex( _detail, body.ChildrenCount - SuperuserTable.PageSize + index );
		}
		_detail.Show( index < 0 ? null : _shown[index] );
	}

	// Double-clicking a screenshot audit entry opens that screenshot (or the player's kept screenshots) in the viewer.
	void OpenRow( string key )
	{
		if ( _data is null || !_data.Has( SuperuserPermissions.Screenshot ) ) return;
		var at = Index( key );
		if ( at < 0 ) return;
		var entry = _shown[at];
		if ( entry.Command != "screenshot" && entry.Command != "screenshots" ) return;
		var target = entry.TargetSteamId;
		var shotId = ShotIdOf( entry );
		if ( target == "" && shotId == "" ) return;
		SuperuserScreenshotViewer.Open( _body, target, shotId );
	}

	static string ShotIdOf( SuperuserLogLine entry )
	{
		var text = (entry.Text ?? "").Trim();
		if ( SuperuserScreenshotRecord.IsId( text ) ) return text;
		var msg = entry.Message ?? "";
		if ( msg.StartsWith( "Screenshot " ) )
		{
			var end = msg.IndexOf( ' ', 11 );
			var candidate = end > 11 ? msg.Substring( 11, end - 11 ) : "";
			if ( SuperuserScreenshotRecord.IsId( candidate ) ) return candidate;
		}
		return "";
	}

	// Wait until the opening key's character event has passed, so "/" isn't inserted into the search.
	public void QueueSearch() => _focusSearch = true;

	void Keys()
	{
		if ( _focusSearch )
		{
			_focusSearch = false;
			if ( SuperuserMenuSections.Root( _body ).LogSearch( false ) ) _filters.Focus();
		}
		if ( _list.HasFocus ) return;
		var key = "";
		if ( Input.Keyboard.Pressed( "f" ) && (Input.Keyboard.Down( "ctrl" ) || Input.Keyboard.Down( "lctrl" ) || Input.Keyboard.Down( "rctrl" )) ) key = "f";
		else if ( Input.Keyboard.Pressed( "up" ) ) key = "up";
		else if ( Input.Keyboard.Pressed( "down" ) ) key = "down";
		else if ( Input.Keyboard.Pressed( "left" ) ) key = "left";
		else if ( Input.Keyboard.Pressed( "right" ) ) key = "right";
		else if ( Input.Keyboard.Pressed( "enter" ) ) key = "enter";
		if ( key != "" && !SuperuserLayer.AnyOpen( SuperuserLayer.Host( _body ) ) ) Key( key, key == "f" );
	}

	bool SearchKey( string key ) => (key == "up" || key == "down" || key == "enter") && Key( key, false );

	public bool Key( string key, bool ctrl )
	{
		if ( ctrl && key == "f" ) { _filters.Focus(); return true; }
		if ( key == "left" || key == "right" ) return _pager.Key( key );
		if ( key == "up" || key == "down" )
		{
			if ( !_table.Key( key ) ) return false;
			// Enter now belongs to the selected row, not a button on the row we left.
			if ( _table.HasFocus ) _list.Focus();
			var row = _table.ViewAt( Index( _table.Selected ) ).Box.Rect;
			var view = _table.ScrollBody.Box.Rect;
			var offset = _table.ScrollBody.ScrollOffset;
			if ( row.Top < view.Top ) offset.y -= view.Top - row.Top;
			else if ( row.Bottom > view.Bottom ) offset.y += row.Bottom - view.Bottom;
			_table.ScrollBody.ScrollOffset = offset;
			return true;
		}
		if ( _table.Selected == "" ) return false;
		if ( key == "space" ) { Pick( _table.Selected, false ); return true; }
		if ( key != "enter" && key != "pad_enter" ) return false;
		OpenRow( _table.Selected );
		return true;
	}

	public override bool Back()
	{
		if ( _table is null ) return false;
		if ( _selected.Count != 0 ) { ClearSelection(); return true; }
		if ( _table.Selected != "" ) { _table.Select( "" ); return true; }
		if ( !_filters.HasInput() ) return false;
		_filters.Clear();
		return true;
	}

	void InspectActivity( string key )
	{
		// A fresh event may have displaced the requested entry. Never select a different row by position.
		if ( key != "" && Index( key ) >= 0 ) _table.Select( key );
	}

	/// <summary>External player links still open the audit log with that exact target.</summary>
	public override void Open( string key )
	{
		if ( _table is null || (key ?? "") == "" ) return;
		_activityPlayer = "";
		if ( key.StartsWith( "player/" ) )
		{
			var split = key.IndexOf( '/', "player/".Length );
			if ( split < 0 ) return;
			var id = key.Substring( "player/".Length, split - "player/".Length );
			if ( !SuperuserSteamId.IsValid( id ) ) return;
			_activityPlayer = id;
			_activityLink = key.Substring( split + 1 );
			_shownVersion = -1;
			return;
		}
		if ( key.StartsWith( "activity/" ) )
		{
			_activityLink = key.Substring( "activity/".Length );
			_shownVersion = -1;
			return;
		}
		_activityLink = null;
		if ( _data is null ) _data = SuperuserMenuSections.Data( _body );
		_filters.OpenTarget( key );
	}
}
