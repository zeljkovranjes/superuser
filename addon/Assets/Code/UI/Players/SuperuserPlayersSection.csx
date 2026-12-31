/// <summary>
/// Players: a search over who is online (name or Steam ID, matched on the host; a full 17-digit Steam ID opens that
/// player directly, online or not), a table of them 20 a page (identity, state, latency and actions), who left lately
/// and everyone offline the server has seen
/// (last seen first, searched by any name they used), for actions on someone no longer here.
/// Ctrl+F searches, Up and Down move through the page, Enter or a click opens the player's inspector
/// (Escape comes back to the list) and the profile pops out into its own window from its header. A right-click on a row
/// offers only what this admin may do to that player. The host sends one page per ask; the table changes only when
/// that page's answer moves; the times tick twice a minute.
/// </summary>
public sealed class SuperuserPlayersSection : SuperuserMenuSection
{
	const string StyleSheetPath = "/Code/UI/Players/SuperuserPlayers.scss";
	const string ModeKey = "players/mode";
	const float TickSeconds = 30f;
	const float SearchSeconds = 0.25f;
	const int MostWindows = 4;

	Sandbox.UI.Panel _body;
	SuperuserMenuData _data;
	Sandbox.UI.Panel _list;
	SuperuserTextField _search;
	Sandbox.UI.Label _searchHint;
	SuperuserSegmented _mode;
	Sandbox.UI.Label _onlineCount;
	SuperuserButton _staff;
	SuperuserButton _warned;
	SuperuserButton _gagged;
	SuperuserButton _flagged;
	SuperuserButton _clear;
	SuperuserButton _emptyClear;
	Sandbox.UI.Panel _drawer;
	int _turnDirection;
	Dictionary<SuperuserTableRowView, SuperuserPlayerTools> _tools = new Dictionary<SuperuserTableRowView, SuperuserPlayerTools>();
	SuperuserTable _online;
	SuperuserTable _recent;
	SuperuserTable _seen;
	SuperuserPager _pager;
	SuperuserMenuQuery _query = new SuperuserMenuQuery();
	SuperuserMenuPage _page;
	List<SuperuserTableRow> _rows = new List<SuperuserTableRow>();
	List<SuperuserMenuPlayer> _shown = new List<SuperuserMenuPlayer>();
	List<string> _states = new List<string>();
	SuperuserPlayerProfile _profile;
	// The profiles popped out into windows, with their windows
	List<SuperuserPlayerProfile> _windows = new List<SuperuserPlayerProfile>();
	List<SuperuserWindow> _frames = new List<SuperuserWindow>();
	string _typed = "";
	float _typedAt = -1f;
	int _shownVersion = -1;
	int _shownStamp = -1;
	float _tickedAt = -100f;

	public override string Id() => "players";
	public override string Title() => SuperuserLocale.Text( "Players" );
	public override string Permission() => string.Join( "|", SuperuserPermissions.PlayerViewers() );
	public override string Icon() => "person";
	public override int Order() => 10;
	public override float PopWidth() => 880f;
	public override float PopHeight() => 600f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.StyleSheet.Load( StyleSheetPath );
		body.AddClass( "players" );
		_list = body.AddChild<Sandbox.UI.Panel>( "players-list" );
		BuildBar( _list );
		_searchHint = _list.AddChild( new Sandbox.UI.Label( "" ) );
		_searchHint.AddClass( "players-search-hint" );
		_searchHint.AddClass( "hidden" );
		_online = Table( "Online", "Nobody is online" );
		_recent = Table( "Left", "Nobody left lately" );
		_seen = Table( "Last seen", "Nobody offline yet" );
		System.Action reset = Clear;
		_emptyClear = SuperuserEmptyState.Action( _list, SuperuserLocale.Text( "Clear filters" ), reset );
		_emptyClear.AddClass( "hidden" );
		_pager = _list.AddChild( new SuperuserPager() );
		System.Action<int> turned = page => { Turn( page ); };
		_pager.Changed = turned;
		ShowMode( SuperuserUiMemory.Get( ModeKey, "players" ) );
	}

	// The previous shell can finish its native outro while another player opens.
	void MountDrawer()
	{
		_drawer = _body.AddChild<Sandbox.UI.Panel>( "players-drawer" );
		System.Action back = ShowList;
		var shade = _drawer.AddChild<Sandbox.UI.Panel>( "drawer-shade" );
		shade.AddEventListener( "onclick", back );
		_profile = _drawer.AddChild( new SuperuserPlayerProfile( false ) );
		_profile.BackTo = back;
		System.Action<int> step = Step;
		_profile.StepPlayer = step;
		System.Action popOut = () =>
		{
			OpenWindow( _body, _profile.SteamId );
			ShowList();
		};
		_profile.PopOutTo = popOut;
		System.Action<string> open = Open;
		_profile.OpenOther = open;
	}

	void BuildBar( Sandbox.UI.Panel parent )
	{
		var nav = parent.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_mode = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_mode.AddClass( "tabs" );
		_onlineCount = Count( _mode.Add( "players", SuperuserLocale.Text( "Online" ), "", "" ) );
		_mode.Add( "seen", SuperuserLocale.Text( "Offline" ), "", "" );
		_mode.Add( "recent", SuperuserLocale.Text( "Recently left" ), "", "" );
		System.Action<string> picked = ShowMode;
		_mode.Changed = picked;
		parent.AddChild( new SBExtensionTabs( "players", nav ) );

		var bar = parent.AddChild<Sandbox.UI.Panel>( "players-bar" );
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Name or Steam ID" ), SuperuserLocale.Text( "Search by name or Steam ID (Ctrl+F). A full Steam ID opens that player, online or not." ), SuperuserMenuQuery.MostSearch );
		_search.AddClass( "ui-page-search" );
		System.Func<string, bool> keys = SearchKey;
		_search.Keys = keys;
		_staff = Chip( bar, "staff", "Staff", "" );
		_warned = Chip( bar, "warned", "Warned", "" );
		_gagged = Chip( bar, "gagged", "Gagged", "" );
		_flagged = Chip( bar, "flagged", "Flagged", SuperuserLocale.Text( "Players with an active join alert" ) );
		System.Action clear = Clear;
		_clear = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clear filters" ), "ghost ui-compact", clear ) );
		_clear.AddClass( "hidden" );
	}

	SuperuserButton Chip( Sandbox.UI.Panel bar, string key, string text, string tip )
	{
		System.Action toggle = () =>
		{
			_query.Key = _query.Key == key ? "" : key;
			ApplySearch();
		};
		return SuperuserFilterChip.Add( bar, SuperuserLocale.Text( text ), tip, toggle );
	}

	void Clear()
	{
		_search.Text = "";
		_query.Key = "";
		ApplySearch();
	}

	void ApplySearch()
	{
		_typed = _search.Text ?? "";
		_typedAt = -1f;
		_query.Search = _typed.Trim();
		_searchHint.SetClass( "hidden", SuperuserSteamIdText.Find( _typed ) == "" );
		_query.Page = 0;
		_shownVersion = -1;
		_shownStamp = -1;
	}

	bool Filtered() => _query.Search != "" || _query.Key != "";

	void UpdateFilters()
	{
		var history = _data.Has( SuperuserPermissions.History );
		var online = _query.List == "players";
		if ( (!history && _query.Key == "warned") || (!online && _query.Key == "flagged") )
		{
			_query.Key = "";
			_query.Page = 0;
			_shownStamp = -1;
		}
		_warned.SetClass( "hidden", !history );
		_flagged.SetClass( "hidden", !online );
		SuperuserFilterChip.SetActive( _staff, _query.Key == "staff" );
		SuperuserFilterChip.SetActive( _warned, _query.Key == "warned" );
		SuperuserFilterChip.SetActive( _gagged, _query.Key == "gagged" );
		SuperuserFilterChip.SetActive( _flagged, _query.Key == "flagged" );
	}

	static Sandbox.UI.Label Count( Sandbox.UI.Panel cell )
	{
		var label = cell.AddChild( new Sandbox.UI.Label( "" ) );
		label.AddClass( "players-count" );
		return label;
	}

	// The online and recent tables share their columns but the last; the host orders them (join order, newest left
	// first), so headers don't sort; the table's own pager stays hidden (a page is at most 20)
	SuperuserTable Table( string last, string empty )
	{
		var table = new SuperuserTable();
		table.AddClass( "dense responsive host-page" );
		table.SetClass( "online", last == "Online" );
		table.SearchNames( _search, null, null );
		table.AddPlayerColumn( SuperuserLocale.Text( "Player" ), 0f, false );
		System.Action<SuperuserTableRowView> rank = view => { SuperuserPlayerTools.Rank( view ); };
		System.Action<SuperuserTableRowView> copy = view => { SuperuserPlayerTools.Copy( view ); };
		System.Action<SuperuserTableRowView> states = view => { SuperuserPlayerTools.States( view ); };
		table.AddCustomColumn( SuperuserLocale.Text( "Rank" ), 0f, rank );
		table.AddCustomColumn( SuperuserLocale.Text( "Steam ID" ), 0f, copy );
		table.AddCustomColumn( SuperuserLocale.Text( "State" ), 0f, states );
		table.AddColumn( SuperuserLocale.Text( "Warnings" ), 0f, false, true );
		if ( last == "Online" ) table.AddColumn( SuperuserLocale.Text( "Ping" ), 0f, false, true );
		table.AddColumn( SuperuserLocale.Text( last ), 0f, false, true );
		table.SetQuiet( last == "Online" ? 6 : 5 );
		table.Empty = SuperuserLocale.Text( empty );
		System.Action<string> menu = key => { RowMenu( key ); };
		table.RowMenu = menu;
		table.ActivateOnClick = true;
		System.Action<string> activated = key => { table.Select( key ); Open( key ); };
		table.RowActivated = activated;
		return table;
	}

	void ShowMode( string mode )
	{
		var list = mode == "recent" || mode == "seen" ? mode : "players";
		_mode.Set( list, false );
		SuperuserUiMemory.Set( ModeKey, list );
		_online.Parent = null;
		_recent.Parent = null;
		_seen.Parent = null;
		_query.List = list;
		Current().Parent = _list;
		_emptyClear.Parent = Current().EmptyState;
		_list.SetChildIndex( _pager, _list.ChildrenCount - 1 );
		_query.Page = 0;
		_shownStamp = -1;
		_shownVersion = -1;
	}

	SuperuserTable Current() => _query.List == "recent" ? _recent : _query.List == "seen" ? _seen : _online;

	void Turn( int page )
	{
		_query.Page = page;
		_shownStamp = -1;
		_shownVersion = -1;
	}

	public override void Shown()
	{
		_shownVersion = -1;
		_shownStamp = -1;
		_tickedAt = -100f;
	}

	public override void Update()
	{
		if ( _body is null ) return;
		if ( _drawer is not null )
		{
			if ( _turnDirection != 0 ) CompleteTurn();
			if ( SuperuserMenuSections.MenuOpen( _body ) && !_profile.HasFocus )
			{
				if ( Input.Keyboard.Pressed( "up" ) ) Step( -1 );
				else if ( Input.Keyboard.Pressed( "down" ) ) Step( 1 );
			}
			return;
		}
		var width = _body.Box.Rect.Width * _body.ScaleFromScreen;
		_list.SetClass( "condensed", width < 830f );
		if ( _data is null ) _data = SuperuserMenuSections.Data( _body );
		Typing();
		var version = _data.Version();
		var tick = RealTime.Now - _tickedAt >= TickSeconds;
		if ( version != _shownVersion || tick )
		{
			_shownVersion = version;
			Ask( tick );
		}
		if ( SuperuserMenuSections.MenuOpen( _body ) ) Keys();
	}

	// The page asked for now (kept pages come back at once; a stale one is fetched again); the rows change when its answer moved
	void Ask( bool tick )
	{
		UpdateFilters();
		var table = Current();
		_page = _data.Page( _query );
		_onlineCount.Text = _data.Players().Count.ToString();
		if ( _page is null || _page.State == "pending" )
		{
			// Retain the current page during refresh, never a different player's controls from another query.
			if ( _shownStamp < 0 && !table.HasClass( "loading" ) )
			{
				_shown.Clear();
				_rows.Clear();
				table.Empty = SuperuserLocale.Text( "Loading" );
				table.SetRows( _rows );
				table.Loading( true );
				_emptyClear.AddClass( "hidden" );
				_pager.Set( 0, 1 );
			}
			return;
		}
		table.Loading( false );
		if ( _page.Stamp == _shownStamp && !tick ) return;
		if ( tick ) _tickedAt = RealTime.Now;
		_shownStamp = _page.Stamp;
		table.Empty = _page.State == "failed" ? _page.Problem : SuperuserLocale.Text( Filtered() ? "Nothing matches these filters." : EmptyText() );
		Fill();
		var reset = Filtered() && _shown.Count == 0;
		_emptyClear.SetClass( "hidden", !reset );
		_clear.SetClass( "hidden", !Filtered() || reset );
		_pager.Set( _page.Query.Page, Math.Max( 1, _page.Pages ) );
	}

	string EmptyText() => _query.List == "recent" ? "Nobody left lately" : _query.List == "seen" ? "Nobody offline yet" : "Nobody is online";

	// The search goes to the host a quarter second after the last key
	void Typing()
	{
		var text = _search.Text ?? "";
		if ( text != _typed )
		{
			_typed = text;
			_typedAt = RealTime.Now;
			var id = SuperuserSteamIdText.Find( text );
			_searchHint.Text = id == "" ? "" : "Press Enter to open " + id + ", online or not.";
			_searchHint.SetClass( "hidden", id == "" );
		}
		if ( _typedAt < 0f || RealTime.Now - _typedAt < SearchSeconds ) return;
		ApplySearch();
	}

	// Ctrl+F, Up, Down and Enter while the game has the keyboard (a focused field keeps its own) and no popup is open
	void Keys()
	{
		if ( SuperuserLayer.AnyOpen( SuperuserLayer.Host( _body ) ) ) return;
		var ctrl = Input.Keyboard.Down( "ctrl" ) || Input.Keyboard.Down( "lctrl" ) || Input.Keyboard.Down( "rctrl" );
		if ( ctrl && Input.Keyboard.Pressed( "f" ) ) _search.Focus();
		else if ( Input.Keyboard.Pressed( "up" ) ) Current().Key( "up" );
		else if ( Input.Keyboard.Pressed( "down" ) ) Current().Key( "down" );
		else if ( Input.Keyboard.Pressed( "enter" ) && Current().Selected != "" ) Open( Current().Selected );
	}

	// The search field's own keys: Up and Down move through the page, Enter opens a typed Steam ID or the selected player
	bool SearchKey( string button )
	{
		if ( button == "up" || button == "down" ) return Current().Key( button );
		if ( button != "enter" ) return false;
		var id = SuperuserSteamIdText.Find( _search.Text );
		if ( id != "" ) Open( id );
		else if ( Current().Selected != "" ) Open( Current().Selected );
		return true;
	}

	// One table row per player on the page, kept and reused (cells set in place)
	void Fill()
	{
		var recent = _query.List != "players";
		_shown.Clear();
		var items = _page.Items;
		for ( int i = 0; i < items.Count && i < SuperuserMenuPage.PageSize; i++ )
		{
			var player = items[i] as SuperuserMenuPlayer;
			if ( player is not null ) _shown.Add( player );
		}
		while ( _rows.Count > _shown.Count ) _rows.RemoveAt( _rows.Count - 1 );
		var now = System.DateTime.UtcNow.Ticks;
		for ( int i = 0; i < _shown.Count; i++ )
		{
			if ( i >= _rows.Count ) _rows.Add( NewRow() );
			Row( _rows[i], _shown[i], recent, now );
		}
		var table = Current();
		table.SetRows( _rows );
		// Permissions can change even when the text in the cells hasn't changed.
		var logs = SuperuserMenuSections.Root( _body ).Allowed( "logs" ) && _data.Has( SuperuserPermissions.AuditRead );
		for ( int i = 0; i < _shown.Count; i++ )
		{
			var view = table.ViewAt( i );
			if ( !_tools.ContainsKey( view ) ) _tools[view] = new SuperuserPlayerTools( view, this );
			var player = _shown[i].SteamId == view.Key ? _shown[i] : Find( view.Key );
			if ( player is not null ) _tools[view].Bind( player, logs );
		}
	}

	static SuperuserTableRow NewRow()
	{
		var row = new SuperuserTableRow();
		for ( int c = 0; c < 7; c++ )
		{
			row.Cells.Add( "" );
			row.SortKeys.Add( null );
			row.SteamIds.Add( "" );
			row.Tones.Add( "" );
			row.Tips.Add( "" );
		}
		return row;
	}

	void Row( SuperuserTableRow row, SuperuserMenuPlayer player, bool recent, long now )
	{
		row.Key = player.SteamId;
		row.Cells[0] = player.Name;
		row.SteamIds[0] = player.SteamId;
		row.Cells[1] = SuperuserPlayersText.Rank( player.Prefix, player.RankTitle, player.RankEndsTicks, now );
		row.Tips[1] = SuperuserPlayersText.RankTip( player.RankEndsTicks );
		row.Tones[1] = SuperuserPlayersText.RankTone( player.Rank );
		row.Cells[2] = player.SteamId;
		SuperuserPlayersText.States( _states, player, false, now );
		row.Cells[3] = _states[0];
		row.Tones[3] = _states[1];
		row.Tips[3] = _states[2];
		row.Cells[4] = player.Warnings >= 0 ? player.Warnings.ToString() : "";
		row.Tones[4] = player.Warnings > 0 ? "warn" : "quiet";
		row.Tips[4] = player.Warnings < 0 ? "" : player.Warnings == 1 ? "1 warning on record" : player.Warnings + " warnings on record";
		if ( recent )
		{
			row.Cells[5] = SuperuserMenuTime.Ago( player.LeftTicks );
			row.Tones[5] = "duration";
			row.Cells[6] = "";
			row.Tips[6] = "";
			row.Tips[5] = SuperuserPlayersText.Utc( player.LeftTicks );
			return;
		}
		row.Cells[5] = player.Ping + " ms";
		row.Tones[5] = player.Ping >= 180 ? "error" : player.Ping >= 100 ? "warn" : "latency";
		row.Tips[5] = "";
		row.Tones[6] = "duration";
		row.Cells[6] = SuperuserMenuTime.Since( player.JoinedTicks );
		row.Tips[6] = "Joined " + SuperuserPlayersText.Utc( player.JoinedTicks );
	}

	SuperuserMenuPlayer Find( string steamId )
	{
		for ( int i = 0; i < _shown.Count; i++ )
			if ( _shown[i].SteamId == steamId ) return _shown[i];
		return null;
	}

	void RowMenu( string steamId )
	{
		var player = Find( steamId );
		if ( player is null ) return;
		var menu = SuperuserContextMenu.OpenAt( _body, Mouse.Position );
		System.Action<string> run = action => { RunAction( steamId, action ); };
		System.Action<string> open = Open;
		SuperuserPlayerMenu.Fill( menu, _body, player, run, open );
	}

	// A pooled row can change owners while a menu or a reason form is open.
	public void RunAction( string steamId, string action )
	{
		System.Func<SuperuserMenuPlayer> current = () => Find( steamId );
		SuperuserPlayerMenu.Run( _body, action, current );
	}

	/// <summary>Shows the player with Steam ID <paramref name="key"/> (online or not) in place; "" shows the list.</summary>
	public override void Open( string key )
	{
		if ( _body is null ) return;
		var trimmed = (key ?? "").Trim();
		var history = trimmed.StartsWith( "history:" ) && SuperuserMenuSections.Data( _body ).Has( SuperuserPermissions.History );
		if ( history ) trimmed = trimmed.Substring( 8 );
		var id = SuperuserSteamIdText.Find( trimmed );
		if ( id == "" && trimmed.Length == 17 && SuperuserSteamId.IsValid( trimmed ) ) id = trimmed;
		if ( id == "" )
		{
			ShowList();
			return;
		}
		_search.Blur();
		if ( _drawer is null ) MountDrawer();
		_turnDirection = 0;
		_profile.Show( id );
		Neighbours();
		if ( history ) _profile.ShowHistory();
	}

	// Follow the visible slots, including the table's local sort, rather than the host's unsorted page.
	int Slot()
	{
		var table = Current();
		for ( int i = 0; i < _shown.Count; i++ ) if ( table.ViewAt( i ).Key == _profile.SteamId ) return i;
		return -1;
	}

	void Neighbours()
	{
		var index = Slot();
		if ( index >= 0 ) Current().Select( _profile.SteamId );
		_profile.Neighbours( index >= 0 && (index > 0 || _query.Page > 0),
			index >= 0 && (index + 1 < _shown.Count || _query.Page + 1 < _page.Pages) );
	}

	void Step( int direction )
	{
		if ( _profile is null || _turnDirection != 0 || SuperuserLayer.AnyOpen( SuperuserLayer.Host( _body ) ) ) return;
		var index = Slot();
		if ( index < 0 ) return;
		var next = index + direction;
		if ( next >= 0 && next < _shown.Count )
		{
			Open( Current().ViewAt( next ).Key );
			return;
		}
		var to = _query.Page + direction;
		if ( to < 0 || to >= _page.Pages ) return;
		_turnDirection = direction;
		_profile.Neighbours( false, false );
		_query.Page = to;
		CompleteTurn();
	}

	void CompleteTurn()
	{
		var page = _data.Page( _query );
		if ( page is null || page.State == "pending" ) return;
		var direction = _turnDirection;
		_turnDirection = 0;
		if ( page.State != "ok" || page.Items.Count == 0 )
		{
			_query.Page -= direction;
			Neighbours();
			return;
		}
		_shownStamp = -1;
		Ask( false );
		if ( _shown.Count > 0 ) Open( Current().ViewAt( direction > 0 ? 0 : _shown.Count - 1 ).Key );
	}

	void ShowList()
	{
		if ( _drawer is null ) return;
		_query.Page -= _turnDirection;
		_turnDirection = 0;
		_drawer.Delete( false );
		_drawer = null;
		_profile = null;
		_shownVersion = -1;
	}

	/// <summary>After popup layers, Escape returns to the list or clears the current search.</summary>
	public override bool Back()
	{
		if ( _body is null ) return false;
		if ( _drawer is not null )
		{
			ShowList();
			return true;
		}
		if ( (_search.Text ?? "") == "" && !Filtered() ) return false;
		Clear();
		return true;
	}

	// All sections share the same four profile windows, even before the Players list has been built.
	public void OpenWindow( Sandbox.UI.Panel from, string steamId, string tab = "" )
	{
		var root = SuperuserMenuSections.Root( from );
		if ( root is null || string.IsNullOrEmpty( steamId ) ) return;
		for ( int i = _windows.Count - 1; i >= 0; i-- )
		{
			if ( !_frames[i].IsValid() ) Drop( i );
			else if ( _windows[i].SteamId == steamId )
			{
				if ( _frames[i].IsMinimised ) _frames[i].ToggleMinimised();
				root.SetChildIndex( _frames[i], root.ChildrenCount - 1 );
				if ( tab != "" ) _windows[i].InspectTab( tab );
				return;
			}
		}
		if ( _windows.Count >= MostWindows ) CloseWindow( _windows[0].Key );
		var window = new SuperuserWindow( SuperuserLocale.Text( "Player" ), "superuser/windows/player.json", 560f, 410f, 640f, 640f, true );
		window.AddClass( "players-window" );
		window.Body.AddClass( "flush" );
		var view = window.Body.AddChild( new SuperuserPlayerProfile( true ) );
		System.Action<string> open = id => { root.Go( "players", id ); };
		view.OpenOther = open;
		var key = view.Key;
		System.Action close = () => { CloseWindow( key ); };
		window.AddClose( close );
		_windows.Add( view );
		_frames.Add( window );
		root.Adopt( window );
		view.Show( steamId );
		if ( tab != "" ) view.InspectTab( tab );
	}

	void CloseWindow( int key )
	{
		for ( int i = 0; i < _windows.Count; i++ )
		{
			if ( _windows[i].Key != key ) continue;
			var view = _windows[i];
			var window = _frames[i];
			Drop( i );
			view.Show( "" );
			if ( window.IsValid() ) window.Delete( true );
			return;
		}
	}

	void Drop( int at )
	{
		_windows.RemoveAt( at );
		_frames.RemoveAt( at );
	}
}
