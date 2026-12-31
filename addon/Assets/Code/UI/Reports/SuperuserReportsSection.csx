/// <summary>Open includes claimed tickets, as on Home. Search and category filtering precede host pagination.</summary>
public sealed class SuperuserReportsSection : SuperuserMenuSection
{
	Sandbox.UI.Panel _body;
	SuperuserMenuRoot _root;
	SuperuserMenuQuery _query = SuperuserRanksRules.Query( "reports", "", "", 0 );
	SuperuserSegmented _tabs;
	Sandbox.UI.Label _count;
	SuperuserTextField _search;
	SuperuserButton _unclaimed;
	SuperuserButton _clear;
	SuperuserButton _emptyClear;
	List<string> _categories = new List<string> { "Cheating", "RDM", "Harassment", "Prop Abuse", "Other" };
	List<SuperuserButton> _chips = new List<SuperuserButton>();
	SuperuserTable _table;
	SuperuserPager _pager;
	List<SuperuserTableRow> _rows = new List<SuperuserTableRow>();
	Dictionary<string, SuperuserMenuReport> _tickets = new Dictionary<string, SuperuserMenuReport>();
	List<SuperuserReportTools> _tools = new List<SuperuserReportTools>();
	Sandbox.UI.Panel _drawer;
	SuperuserReportInspector _inspector;
	string _typed = "";
	string _category = "";
	bool _waiting;
	float _typedAt = -1f;
	float _ageAt;
	int _version = -1;
	int _stamp = -1;

	public override string Id() => "reports";
	public override string Title() => SuperuserLocale.Text( "Reports" );
	public override string Icon() => "flag";
	public override int Order() => 18;
	public override string Permission() => SuperuserPermissions.ReportsRead;
	public override float PopWidth() => 930f;
	public override float PopHeight() => 610f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.StyleSheet.Load( "/Code/UI/Players/SuperuserPlayers.scss" );
		body.StyleSheet.Load( "/Code/UI/Reports/SuperuserReports.scss" );
		body.AddClass( "reports" );
		var list = body.AddChild<Sandbox.UI.Panel>( "reports-list" );
		var nav = list.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_count = _tabs.Add( "open", SuperuserLocale.Text( "Open" ), "", "" ).AddChild( new Sandbox.UI.Label( "", "players-count" ) );
		_tabs.Add( "claimed", SuperuserLocale.Text( "Claimed" ), "", "" );
		_tabs.Add( "resolved", SuperuserLocale.Text( "Resolved" ), "", "" );
		_tabs.Set( "open", false );
		System.Action<string> pick = tab => { _waiting = false; Apply(); };
		_tabs.Changed = pick;
		SuperuserStatusBadge.Add( nav, SuperuserLocale.Text( "Live" ), "ok" );
		list.AddChild( new SBExtensionTabs( "reports", nav ) );

		var bar = list.AddChild<Sandbox.UI.Panel>( "players-bar" );
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Target, reporter or reason" ), "", SuperuserMenuQuery.MostSearch );
		_search.AddClass( "ui-page-search" );
		System.Func<string, bool> keys = Key;
		_search.Keys = keys;
		foreach ( var category in _categories ) AddChip( bar, category );
		System.Action toggle = () => { _waiting = !_waiting; Apply(); };
		_unclaimed = SuperuserFilterChip.Add( bar, SuperuserLocale.Text( "Unclaimed" ), "", toggle );
		System.Action reset = Clear;
		_clear = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clear filters" ), "ghost ui-compact", reset ) );
		_clear.AddClass( "hidden" );

		_table = list.AddChild( new SuperuserTable() );
		_table.AddClass( "dense responsive host-page" );
		System.Action<SuperuserTableRowView> status = view => { SuperuserReportTools.Status( view, this ); };
		System.Action<SuperuserTableRowView> players = view => { SuperuserReportTools.Players( view, this ); };
		System.Action<SuperuserTableRowView> reason = view => { SuperuserReportTools.Reason( view, this ); };
		_table.AddCustomColumn( SuperuserLocale.Text( "Status" ), 0f, status );
		_table.AddCustomColumn( SuperuserLocale.Text( "Reported player" ), 0f, players );
		_table.AddCustomColumn( SuperuserLocale.Text( "Category / Reason" ), 0f, reason );
		_table.AddColumn( SuperuserLocale.Text( "Wait" ), 0f, false, true );
		_table.SetQuiet( 3 );
		_table.ActivateOnClick = true;
		System.Action<string> open = Open;
		_table.RowActivated = open;
		System.Action<string> context = id =>
		{
			var ticket = Ticket( id );
			if ( ticket is not null && !ticket.ReadOnlyStaff ) SBPageActions.Context( null, _body, "reports", id );
		};
		_table.RowMenu = context;
		_emptyClear = SuperuserEmptyState.Action( _table.EmptyState, SuperuserLocale.Text( "Clear filters" ), reset );
		_emptyClear.AddClass( "hidden" );
		_pager = list.AddChild( new SuperuserPager() );
		System.Action<int> turn = Turn;
		_pager.Changed = turn;
	}

	void AddChip( Sandbox.UI.Panel bar, string category )
	{
		System.Action choose = () => { Choose( category ); };
		_chips.Add( SuperuserFilterChip.Add( bar, SuperuserLocale.Text( category ), "", choose ) );
	}

	public void Choose( string category )
	{
		_category = _category == category ? "" : category;
		Apply();
	}

	void Clear()
	{
		_search.Text = "";
		_category = "";
		_waiting = false;
		Apply();
	}

	bool Filtered() => _waiting || _category != "" || _query.Search != "";

	void Apply()
	{
		_typed = _search.Text ?? "";
		_typedAt = -1f;
		_query.Search = _typed.Trim();
		var view = _waiting ? "unclaimed" : _tabs.Value;
		_query.Key = _category == "" ? (view == "open" ? "" : view) : view + ":" + _category;
		_unclaimed.SetClass( "hidden", _tabs.Value != "open" );
		SuperuserFilterChip.SetActive( _unclaimed, _waiting );
		for ( int i = 0; i < _chips.Count; i++ ) SuperuserFilterChip.SetActive( _chips[i], _categories[i] == _category );
		Turn( 0 );
	}

	void Turn( int page )
	{
		_query.Page = page;
		_table.ScrollBody.ScrollOffset = Vector2.Zero;
		_table.Select( "" );
		_stamp = -1;
		_version = -1;
	}

	bool Key( string key )
	{
		if ( key == "up" || key == "down" ) return _table.Key( key );
		if ( key != "enter" ) return false;
		if ( _typedAt >= 0f || _search.Text != _typed ) Apply();
		else if ( _table.Selected != "" ) Open( _table.Selected );
		return true;
	}

	public override void Shown() { _version = -1; }

	public override void Update()
	{
		if ( _body is null ) return;
		// Discovery builds the section before attaching it to the menu or its pop-out window.
		if ( _root is null ) _root = SuperuserMenuSections.Root( _body );
		if ( _root is null ) return;
		var data = _root.Data;
		if ( !data.Has( Permission() ) )
		{
			Close();
			if ( _tickets.Count > 0 || _count.Text != "" )
			{
				_tickets.Clear();
				_rows.Clear();
				_table.SetRows( _rows );
				_count.Text = "";
				_stamp = -1;
			}
			return;
		}
		if ( _drawer is null )
		{
			var text = _search.Text ?? "";
			if ( text != _typed ) { _typed = text; _typedAt = RealTime.Now; }
			if ( _typedAt >= 0f && RealTime.Now - _typedAt >= 0.25f ) Apply();
			if ( SuperuserMenuSections.MenuOpen( _body ) && !_search.HasFocus && !SuperuserLayer.AnyOpen( SuperuserLayer.Host( _body ) ) )
			{
				if ( Input.Keyboard.Down( "ctrl" ) && Input.Keyboard.Pressed( "f" ) ) _search.Focus();
				else if ( Input.Keyboard.Pressed( "up" ) ) Key( "up" );
				else if ( Input.Keyboard.Pressed( "down" ) ) Key( "down" );
				else if ( Input.Keyboard.Pressed( "enter" ) ) Key( "enter" );
			}
		}
		var changed = _version != data.Version();
		var tick = RealTime.Now >= _ageAt;
		if ( !changed && !tick ) return;
		if ( tick ) _ageAt = RealTime.Now + 1f;
		_version = data.Version();
		var page = data.Page( _query );
		if ( changed && (_stamp < 0 || page.Stamp != _stamp) ) Fill( page );
		if ( _inspector is not null ) _inspector.Refresh();
		var now = System.DateTime.UtcNow.Ticks;
		for ( int i = 0; i < _rows.Count; i++ )
		{
			var ticket = Ticket( _table.ViewAt( i ).Key );
			if ( ticket is null ) continue;
			if ( changed ) _tools[i].Bind( ticket, _root );
			_tools[i].Age( ticket, now );
		}
	}

	void Fill( SuperuserMenuPage page )
	{
		var pending = page.State == "pending";
		_tickets.Clear();
		_count.Text = page.State == "ok" ? page.OpenReports.ToString() : "";
		var count = 0;
		if ( page.State == "ok" )
		{
			_query.Page = Math.Min( _query.Page, page.Pages - 1 );
			foreach ( var item in page.Items )
			{
				if ( item is not SuperuserMenuReport report ) continue;
				_tickets[report.Id] = report;
				if ( count == _rows.Count ) _rows.Add( new SuperuserTableRow() );
				var row = _rows[count++];
				row.Key = report.Id;
				row.Cells.Clear();
				row.Cells.Add( report.Status );
				row.Cells.Add( report.Target );
				row.Cells.Add( report.Text );
				row.Cells.Add( "" );
				row.Cells.Add( report.Reporter );
				row.Cells.Add( report.ClaimedBy );
			}
		}
		while ( _rows.Count > count ) _rows.RemoveAt( _rows.Count - 1 );
		_stamp = pending ? -1 : page.Stamp;
		_table.Loading( pending );
		var empty = _tabs.Value == "claimed" ? "No claimed reports." : _tabs.Value == "resolved" ? "No resolved reports." : "No open reports.";
		_table.Empty = page.State == "failed" ? page.Problem : SuperuserLocale.Text( pending ? "Loading…" : Filtered() ? "Nothing matches these filters." : empty );
		_table.SetRows( _rows );
		while ( _tools.Count < count ) _tools.Add( new SuperuserReportTools( _table.ViewAt( _tools.Count ), this ) );
		_pager.Set( _query.Page, page.Pages );
		_emptyClear.SetClass( "hidden", !Filtered() || count > 0 || pending );
		_clear.SetClass( "hidden", !Filtered() || count == 0 );
	}

	public SuperuserMenuReport Ticket( string id ) => _tickets.ContainsKey( id ) ? _tickets[id] : null;

	public override void Open( string key )
	{
		if ( _root is null || !_root.Data.Has( Permission() ) ) return;
		var ticket = Ticket( key ?? "" );
		if ( ticket is null ) return;
		Close();
		_search.Blur();
		_table.Select( ticket.Id );
		_drawer = _body.AddChild<Sandbox.UI.Panel>( "players-drawer" );
		System.Action back = Close;
		_drawer.AddChild<Sandbox.UI.Panel>( "drawer-shade" ).AddEventListener( "onclick", back );
		_inspector = _drawer.AddChild( new SuperuserReportInspector() );
		_inspector.Build( _root, ticket, back );
		_version = -1;
	}

	void Close()
	{
		if ( _drawer is null ) return;
		_drawer.Delete( false );
		_drawer = null;
		_inspector = null;
		_version = -1;
	}

	public override bool Back()
	{
		if ( _drawer is not null ) { Close(); return true; }
		if ( _body is null || (!Filtered() && string.IsNullOrEmpty( _search.Text )) ) return false;
		Clear();
		return true;
	}
}
