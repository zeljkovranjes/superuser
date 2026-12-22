/// <summary>The shared table owns filtering, stable sort, selection, paging and pooled rows.</summary>
public sealed class SBPanelTable : Sandbox.UI.Panel
{
	SBPage _page;
	SBViewWire _source;
	SBViewWire _node;
	SuperuserTextField _search;
	string _query = "";
	SuperuserTable _table;
	List<string> _checked;
	List<SuperuserButton> _checks;
	Sandbox.UI.Label _count;
	Sandbox.UI.Label _selection;
	List<SuperuserButton> _rowActions;
	List<SuperuserButton> _bulkActions;
	const float MinRefresh = 1.0f;
	const float PollInterval = 2.0f;
	string _bind;
	string _queryKey = "";
	string _filterBind = "";
	string _inspectTab = "";
	int _badgeCol = -1;
	int _colCount;
	bool _preview;
	bool _pending;
	bool _hasMore;
	int _serverPage;
	float _nextRefresh;
	float _lastRequest;
	string _snapshot;
	string _activeFilter = "";
	Dictionary<string, string> _rowLabels = new Dictionary<string, string>();
	SuperuserMenuRoot _root;
	Sandbox.UI.Panel _pageNav;
	SuperuserButton _prevBtn;
	SuperuserButton _nextBtn;
	Sandbox.UI.Label _pageLabel;

	public void Build( SBPage page, SBViewWire source, SBViewWire node, bool preview )
	{
		_page = page;
		_source = source;
		_node = node;
		_preview = preview;
		_bind = node.Arg( "bind", -1, "" );
		_queryKey = node.Arg( "query", -1, "" );
		_filterBind = node.Arg( "filter", -1, "" );
		_inspectTab = node.Arg( "inspect", -1, "" );
		if ( node.Spec.Args.ContainsKey( "badge" ) ) _badgeCol = (int)node.Number( "badge", -1, -1f, 0f, SuperuserUiLimits.MostColumns - 1 );
		AddClass( "sb-panel-table" );
		var title = node.Arg( "title", 2, "" );
		if ( title != "" ) SectionHeader.Add( this, title );
		if ( node.Arg( "search", -1, "" ) == "true" )
		{
			_search = SearchInput.Plain( this, SuperuserLocale.Text( "Search" ), "", 128 );
			_search.ReadOnly = preview;
		}
		var scroll = AddChild<Sandbox.UI.Panel>( "sb-table-scroll" );
		_table = scroll.AddChild( new SuperuserTable() );
		_table.AddClass( "dense sb-table" );
		var empty = node.Arg( "empty", -1, "" );
		if ( empty != "" ) _table.Empty = empty;
		_table.SetEmptyExtra( node.Arg( "emptyIcon", -1, "" ), node.Arg( "emptyHint", -1, "" ) );
		var labels = node.Arg( "columns", 0, "" ).Split( ',' );
		var count = Math.Min( labels.Length, SuperuserUiLimits.MostColumns );
		_colCount = count;
		var bulk = node.Spec.Args.ContainsKey( "bulk" );
		_table.Style.MinWidth = Sandbox.UI.Length.Pixels( 96f * count + (bulk ? 52f : 0f) + (_inspectTab != "" ? 112f : 0f) );
		for ( int c = 0; c < count; c++ )
		{
			var col = _table.AddColumn( labels[c], 0f, true, false );
			if ( col == _badgeCol ) _table.HeaderCell( col ).AddClass( "outcome" );
		}
		if ( _inspectTab != "" )
		{
			System.Action<SuperuserTableRowView> buildInspect = InspectCell;
			_table.AddCustomColumn( "", 112f, buildInspect );
		}
		if ( node.Spec.Args.ContainsKey( "actions" ) ) _rowActions = Actions( "actions" );
		if ( bulk )
		{
			_checked = new List<string>();
			_checks = new List<SuperuserButton>();
			System.Action<SuperuserTableRowView> build = CheckBox;
			_table.AddCustomColumn( "", 52f, build );
			_bulkActions = Actions( "bulk" );
		}
		var keyed = _bind != "" || _checked is not null || _rowActions is not null;
		if ( _queryKey != "" )
		{
			_table.Loading( !preview );
			if ( preview ) _table.Empty = "Host data is available on the installed page.";
			_table.Style.Height = Sandbox.UI.Length.Pixels( 84f + 32f * 4 );
			_pageNav = AddChild<Sandbox.UI.Panel>( "sb-row hidden" );
			System.Action prev = () => TurnPage( -1 );
			System.Action next = () => TurnPage( 1 );
			_prevBtn = _pageNav.AddChild( new SuperuserButton( "Previous", "ghost", prev ) );
			_pageLabel = _pageNav.AddChild( new Sandbox.UI.Label( "", "sb-field-label" ) );
			_nextBtn = _pageNav.AddChild( new SuperuserButton( "Next", "ghost", next ) );
			if ( _filterBind != "" )
			{
				System.Action<string, string> watch = ( key, value ) =>
				{
					if ( key != _filterBind || _activeFilter == value ) return;
					_activeFilter = value ?? "";
					_serverPage = 0;
					_nextRefresh = Math.Max( _lastRequest + MinRefresh, RealTime.Now );
				};
				_page.WatchPanelValue( watch );
			}
			if ( _bind != "" )
			{
				_table.ActivateOnClick = true;
				System.Action<string> toggle = ToggleSelect;
				_table.RowActivated = toggle;
				System.Action<string, string> watchBind = ( key, value ) =>
				{
					if ( key == _bind && (value ?? "") != _table.Selected ) _table.Select( value ?? "" );
				};
				_page.WatchPanelValue( watchBind );
			}
		}
		else
		{
			var rows = Rows( node.Arg( "rows", 1, "" ), count, keyed );
			_table.SetRows( rows );
			_table.Style.Height = Sandbox.UI.Length.Pixels( 84f + 32f * Math.Clamp( rows.Count, 1, 7 ) );
		}
		if ( node.Spec.Args.ContainsKey( "sort" ) ) _table.SortBy( (int)node.Number( "sort", -1, 0f, 0f, count - 1 ), node.Arg( "descending", -1, "" ) == "true" );
		if ( keyed )
		{
			System.Action<string> select = Selected;
			_table.SelectionChanged = select;
			Selected( "" );
		}
		if ( _checked is not null ) RefreshChecks();
	}

	static string SortKey( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text == "—" ) return "—";
		var i = 0;
		while ( i < text.Length && text[i] == ' ' ) i++;
		if ( i >= text.Length ) return text;
		var start = i;
		if ( text[i] == '+' || text[i] == '-' ) i++;
		var digits = 0;
		var dot = false;
		while ( i < text.Length )
		{
			var ch = text[i];
			if ( ch >= '0' && ch <= '9' ) { digits++; i++; continue; }
			if ( ch == '.' && !dot ) { dot = true; i++; continue; }
			break;
		}
		if ( digits == 0 ) return text;
		var raw = text.Substring( start, i - start );
		if ( raw[0] == '+' ) raw = raw.Substring( 1 );
		if ( !SuperuserArgumentParser.IsNumber( raw ) ) return text;
		var value = SuperuserArgumentParser.ReadNumber( raw );
		if ( !double.IsFinite( value ) || Math.Abs( value ) > 1000000000000.0 ) return text;
		return ((long)Math.Round( value * 1000.0 )).ToString();
	}

	void ToggleSelect( string id )
	{
		_table.Select( _table.Selected == id ? "" : id );
	}

	void TurnPage( int delta )
	{
		var next = Math.Max( 0, _serverPage + delta );
		if ( next == _serverPage || (delta > 0 && !_hasMore) ) return;
		_serverPage = next;
		_nextRefresh = Math.Max( _lastRequest + MinRefresh, RealTime.Now );
	}

	void InspectCell( SuperuserTableRowView slot )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "sb-check" );
		System.Action open = () =>
		{
			if ( _preview || !Current() || !SuperuserSteamId.IsValid( slot.Key ) ) return;
			if ( _root.Allowed( "players" ) ) SuperuserMenuSections.PlayerWindow( this, slot.Key, _node.Module + "/" + _inspectTab );
		};
		var button = cell.AddChild( new SuperuserButton( "Inspect", "ghost", open ) );
		System.Action<SuperuserTableRow> bind = row =>
		{
			var ok = row is not null && SuperuserSteamId.IsValid( row.Key );
			button.SetClass( "hidden", !ok );
		};
		slot.AddCustomCell( cell, bind );
	}

	bool Current()
	{
		if ( !IsValid || IsDeleting || Parent is null || _preview ) return false;
		_root ??= SuperuserMenuSections.Root( this );
		return _root is not null && _root.IsOpen && _root.Data.Has( _node.Arg( "perm", -1, "" ) ) && SBPageActions.Current( _root.Data, _source );
	}

	void Receive( JsonObject reply )
	{
		_pending = false;
		if ( !Current() ) return;
		var error = reply["error"]?.GetValue<string>() ?? "";
		if ( error != "" )
		{
			_table.Loading( false );
			_table.Empty = error;
			_table.SetRows( new List<SuperuserTableRow>() );
			return;
		}
		var snapshot = reply.ToJsonString();
		if ( snapshot == _snapshot ) return;
		_snapshot = snapshot;
		_hasMore = reply["hasMore"] is not null && reply["hasMore"].GetValue<bool>();
		var list = new List<SuperuserTableRow>();
		_rowLabels.Clear();
		if ( reply["rows"] is JsonArray items )
		{
			foreach ( var entry in items )
			{
				if ( entry is not JsonObject item ) continue;
				var row = new SuperuserTableRow { Key = item["id"]?.GetValue<string>() ?? "" };
				var rowTone = SBPageActions.Tone( item["tone"]?.GetValue<string>() ?? "" );
				var rowBadge = item["badge"] is not null ? item["badge"].GetValue<int>() : _badgeCol;
				var tip = item["tip"]?.GetValue<string>() ?? "";
				if ( item["cells"] is JsonArray cells )
				{
					for ( int c = 0; c < _colCount; c++ )
					{
						var text = c < cells.Count ? cells[c]?.GetValue<string>() ?? "" : "";
						row.Cells.Add( text );
						row.SortKeys.Add( SortKey( text ) );
						row.Tones.Add( c == rowBadge && rowTone != "" ? rowTone : "" );
						row.Tips.Add( tip );
					}
					if ( row.Key != "" && row.Cells.Count > 0 && row.Cells[0] != "" ) _rowLabels[row.Key] = row.Cells[0];
				}
				list.Add( row );
			}
		}
		_table.Loading( false );
		_table.SetRows( list );
		_table.Style.Height = Sandbox.UI.Length.Pixels( 84f + 32f * Math.Clamp( list.Count, 1, 10 ) );
		if ( _pageNav is not null )
		{
			var paged = _serverPage > 0 || _hasMore;
			_pageNav.SetClass( "hidden", !paged );
			if ( paged )
			{
				_prevBtn.SetEnabled( _serverPage > 0, "" );
				_nextBtn.SetEnabled( _hasMore, "" );
				_pageLabel.Text = "Page " + (_serverPage + 1);
			}
		}
	}

	static List<SuperuserTableRow> Rows( string text, int count, bool keyed )
	{
		var rows = new List<SuperuserTableRow>();
		var data = text.Split( ';' );
		for ( int i = 0; i < data.Length && i < SBPanelRules.MaxRows; i++ )
		{
			if ( data[i] == "" ) continue;
			var cells = data[i].Split( ',' );
			var row = new SuperuserTableRow();
			row.Key = keyed ? cells[0] : i.ToString();
			for ( int c = 0; c < count && c < cells.Length; c++ ) row.Cells.Add( cells[c] );
			rows.Add( row );
		}
		return rows;
	}

	void Selected( string id )
	{
		_page.SetPanelLabel( _bind, id != "" && _rowLabels.ContainsKey( id ) ? _rowLabels[id] : "" );
		_page.SetPanelValue( _bind, id );
		if ( _rowActions is null ) return;
		_selection.Text = id == "" ? SuperuserLocale.Text( "Select a row" ) : id;
		foreach ( var action in _rowActions ) action.SetEnabled( id != "" && !_preview, SuperuserLocale.Text( "Select a row" ) );
	}

	List<SuperuserButton> Actions( string key )
	{
		var bulk = key == "bulk";
		var bar = AddChild<Sandbox.UI.Panel>( "sb-row" );
		if ( bulk )
		{
			_count = bar.AddChild( new Sandbox.UI.Label( "", "sb-field-label" ) );
			System.Action clear = () => { _checked.Clear(); RefreshChecks(); };
			bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clear" ), "ghost", clear ) );
		}
		else _selection = SuperuserText.Clip( bar.AddChild( new Sandbox.UI.Label( "", "sb-field-label" ) ) );
		var buttons = new List<SuperuserButton>();
		foreach ( var pair in _node.Spec.Args[key].Split( ',' ) )
		{
			var parts = pair.Split( ':' );
			var command = _node.Module + "." + parts[1];
			if ( !_preview && SBPageActions.ResolveName( SuperuserMenuSections.Data( this ), _node, command ) is null ) continue;
			System.Action review = () => Review( command, bulk );
			buttons.Add( bar.AddChild( new SuperuserButton( parts[0], "secondary", review ) ) );
		}
		return buttons;
	}

	void Review( string name, bool bulk )
	{
		// The table supplies IDs only. Unrelated draft fields are neither submitted nor validated.
		if ( _preview ) return;
		var root = SuperuserMenuSections.Root( this );
		if ( root is null || !root.IsOpen || !SBPageActions.Current( root.Data, _source ) ) return;
		var command = SBPageActions.ResolveName( root.Data, _node, name );
		if ( command is null || command.Arguments.Count == 0 || command.Arguments[0].Kind != SuperuserArgumentKind.Text ) return;
		var id = bulk ? string.Join( ",", _checked ) : _table.Selected;
		if ( id == "" ) return;
		var form = SuperuserCommandForm.Open( root, command, new List<string> { id }, null, false );
		if ( form is not null ) form.AddChild( new SBPageGuard( root, form, null, _source ) );
	}

	void CheckBox( SuperuserTableRowView slot )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "sb-check" );
		System.Action toggle = () => Toggle( slot.Key );
		var button = SuperuserButton.Checkbox( cell, "", false, toggle );
		_checks.Add( button );
		System.Action<SuperuserTableRow> bind = row => button.SetClass( "checked", row is not null && _checked.Contains( row.Key ) );
		slot.AddCustomCell( cell, bind );
	}

	void Toggle( string id )
	{
		if ( id == "" ) return;
		if ( !_checked.Remove( id ) )
		{
			var length = id.Length;
			foreach ( var item in _checked ) length += item.Length + 1;
			if ( _checked.Count >= SBPanelRules.MaxSelected || length > SuperuserTokenizer.MaximumTokenLength )
			{
				SuperuserToasts.Show( this, "Select up to 32 rows and 512 characters of IDs.", "warn", "", null );
				return;
			}
			_checked.Add( id );
		}
		RefreshChecks();
	}

	void RefreshChecks()
	{
		_count.Text = _checked.Count + " / " + SBPanelRules.MaxSelected + " selected";
		for ( int i = 0; i < _checks.Count; i++ ) _checks[i].SetClass( "checked", _checked.Contains( _table.ViewAt( i ).Key ) );
		foreach ( var button in _bulkActions ) button.SetEnabled( !_preview && _checked.Count != 0, SuperuserLocale.Text( "Select rows" ) );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _search is not null && _query != _search.Text )
		{
			_query = _search.Text;
			_table.Search( _query );
			_table.Select( "" );
		}
		if ( _queryKey == "" || _preview || !IsVisible || _pending || RealTime.Now < _nextRefresh ) return;
		_nextRefresh = RealTime.Now + PollInterval;
		if ( !Current() ) return;
		var hub = SBHub.Find();
		if ( hub is null ) return;
		_pending = true;
		_lastRequest = RealTime.Now;
		var subject = (_page.Target ?? "") + "\u001f" + _activeFilter + "\u001f" + _serverPage;
		System.Action<JsonObject> done = Receive;
		hub.Records.RequestSnapshot( hub, _node.Module, _queryKey, done, subject );
	}
}
