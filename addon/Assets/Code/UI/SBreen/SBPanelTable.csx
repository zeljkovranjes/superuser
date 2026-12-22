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
	string _bind;
	bool _preview;

	public void Build( SBPage page, SBViewWire source, SBViewWire node, bool preview )
	{
		_page = page;
		_source = source;
		_node = node;
		_preview = preview;
		_bind = node.Arg( "bind", -1, "" );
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
		var labels = node.Arg( "columns", 0, "" ).Split( ',' );
		var count = Math.Min( labels.Length, SuperuserUiLimits.MostColumns );
		var bulk = node.Spec.Args.ContainsKey( "bulk" );
		_table.Style.MinWidth = Sandbox.UI.Length.Pixels( 96f * count + (bulk ? 52f : 0f) );
		for ( int c = 0; c < count; c++ ) _table.AddColumn( labels[c], 0f, true, false );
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
		var rows = Rows( node.Arg( "rows", 1, "" ), count, keyed );
		_table.SetRows( rows );
		_table.Style.Height = Sandbox.UI.Length.Pixels( 84f + 32f * Math.Clamp( rows.Count, 1, 7 ) );
		if ( node.Spec.Args.ContainsKey( "sort" ) ) _table.SortBy( (int)node.Number( "sort", -1, 0f, 0f, count - 1 ), node.Arg( "descending", -1, "" ) == "true" );
		if ( keyed )
		{
			System.Action<string> select = Selected;
			_table.SelectionChanged = select;
			Selected( "" );
		}
		if ( _checked is not null ) RefreshChecks();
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
		if ( _search is null || _query == _search.Text ) return;
		_query = _search.Text;
		_table.Search( _query );
		_table.Select( "" );
	}
}
