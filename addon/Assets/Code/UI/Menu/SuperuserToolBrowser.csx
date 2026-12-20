/// <summary>A searchable directory in the menu's normal modal. Only navigation and local favorites, never live switches.</summary>
public sealed class SuperuserToolBrowser : Sandbox.UI.Panel
{
	// Enough for the 552px modal even before its chrome and filters, plus overscan above and below.
	const int PoolSize = 20;
	const int RowHeight = 40;
	Sandbox.UI.Panel _before;
	Sandbox.UI.Panel _after;
	int _first;
	SuperuserModal _modal;
	SuperuserMenuRail _rail;
	SuperuserUserPickerField _field;
	SuperuserSegmented _filter;
	Sandbox.UI.Panel _list;
	Sandbox.UI.Label _empty;
	Sandbox.UI.Label _count;
	List<SuperuserMenuTool> _matches = new List<SuperuserMenuTool>();
	List<SuperuserToolChoice> _rows = new List<SuperuserToolChoice>();
	string _typed = "";
	int _revision;
	int _shown;
	int _index;
	int _action;

	public static void Open( SuperuserMenuRoot root, string query )
	{
		var modal = SuperuserModal.Open( root, "m", SuperuserLocale.Text( "All tools" ), "" );
		modal.AddClass( "tool-browser" );
		var browser = modal.Body.AddChild( new SuperuserToolBrowser( modal, root.Rail, query ) );
		browser._field.Focus();
	}

	public SuperuserToolBrowser( SuperuserModal modal, SuperuserMenuRail rail, string query )
	{
		_modal = modal;
		_rail = rail;
		AddClass( "tool-directory" );
		var search = AddChild<Sandbox.UI.Panel>( "superuser-search-field" );
		SuperuserIcons.Add( search, "search" );
		_field = search.AddChild( new SuperuserUserPickerField() );
		_field.AddClass( "superuser-search" );
		_field.Placeholder = SuperuserLocale.Text( "Search tools and modules" );
		_field.MaxLength = 256;
		_field.Text = query;
		_field.CaretPosition = query.Length;
		System.Func<string, bool> key = Key;
		_field.Keys = key;
		_filter = AddChild( new SuperuserSegmented() );
		_filter.Add( "all", SuperuserLocale.Text( "All" ), "", "" );
		_filter.Add( "modules", SuperuserLocale.Text( "Modules" ), "", "" );
		_filter.Add( "favorites", SuperuserLocale.Text( "Favorites" ), "", "" );
		_filter.Add( "recent", SuperuserLocale.Text( "Recent" ), "", "" );
		_filter.Set( "all", false );
		System.Action<string> changed = value => { Refresh( true ); _field.Focus(); };
		_filter.Changed = changed;
		_list = AddChild<Sandbox.UI.Panel>( "tool-results superuser-scroll" );
		_empty = _list.AddChild( new Sandbox.UI.Label( "" ) );
		_empty.AddClass( "tool-empty" );
		_before = _list.AddChild<Sandbox.UI.Panel>( "tool-spacer" );
		_after = _list.AddChild<Sandbox.UI.Panel>( "tool-spacer" );
		var hint = modal.Footer.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "↑ ↓ to choose, Tab for actions, Enter to pick" ) ) );
		SuperuserText.Clip( hint ).AddClass( "tool-help" );
		_count = modal.Footer.AddChild( new Sandbox.UI.Label( "" ) );
		_count.AddClass( "tool-count" );
		System.Action closed = () => { _field.Blur(); };
		modal.Layer.Closed = closed;
		Refresh( true );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _modal.Layer.IsClosing ) return;
		if ( _rail.Revision != _revision || _typed != _field.Text ) Refresh( true );
		if ( _shown > PoolSize && FirstRow() != _first ) BindRows();
	}

	// Reuse the directory's rows even while typing. A data refresh only reaches here if the destinations changed.
	void Refresh( bool reset )
	{
		_typed = _field.Text ?? "";
		var query = _typed.Trim().ToLowerInvariant();
		_rail.Find( query, _matches );
		_revision = _rail.Revision;
		var mode = _filter.Value;
		_shown = 0;
		for ( int i = 0; i < _matches.Count; i++ )
		{
			var tool = _matches[i];
			if ( mode == "modules" && tool.Module == "" ) continue;
			if ( mode == "favorites" && !tool.Favorite ) continue;
			if ( mode == "recent" && tool.Recent < 0 ) continue;
			_matches[_shown] = tool;
			_shown++;
		}
		_empty.SetClass( "hidden", _shown != 0 );
		_empty.Text = SuperuserLocale.Text( mode == "favorites" && query == "" ? "Use Add to favorites beside a tool to keep it here." : "Nothing matches" );
		_count.Text = SuperuserLocale.Format( _shown == 1 ? "{0} tool" : "{0} tools", _shown.ToString(), null, null );
		if ( reset ) _list.ScrollOffset = Vector2.Zero;
		_index = reset ? 0 : Math.Min( _index, Math.Max( 0, _shown - 1 ) );
		_action = 0;
		BindRows();
	}

	// Move the pool in four-row steps. The two spacers keep the full scroll range and scrollbar thumb stable.
	int FirstRow()
	{
		if ( _shown <= PoolSize ) return 0;
		var top = (int)(_list.ScrollOffset.y * ScaleFromScreen / RowHeight);
		return Math.Clamp( top / 4 * 4 - 4, 0, _shown - PoolSize );
	}

	void BindRows()
	{
		_first = FirstRow();
		var count = Math.Min( _shown, PoolSize );
		_before.Style.Height = Sandbox.UI.Length.Pixels( _first * RowHeight );
		_after.Style.Height = Sandbox.UI.Length.Pixels( (_shown - _first - count) * RowHeight );
		for ( int i = 0; i < count; i++ )
		{
			if ( i == _rows.Count )
			{
				var row = _list.AddChild( new SuperuserToolChoice( this ) );
				row.Style.Height = Sandbox.UI.Length.Pixels( RowHeight );
				_list.SetChildIndex( row, i + 2 );
				_rows.Add( row );
			}
			var tool = _matches[_first + i];
			_rows[i].Show( tool, tool.Id == _rail.Selected, _rail.HasModules && tool.Module != "" && !tool.Detail );
		}
		for ( int i = count; i < _rows.Count; i++ ) _rows[i].AddClass( "hidden" );
		if ( _index >= _first && _index < _first + count ) _rows[_index - _first].Highlight( _action );
	}

	void Reveal()
	{
		var offset = _list.ScrollOffset;
		var top = _index * RowHeight / ScaleFromScreen;
		var bottom = top + RowHeight / ScaleFromScreen;
		var height = _list.Box.Rect.Height;
		if ( top < offset.y ) offset.y = top;
		else if ( height > 0f && bottom > offset.y + height ) offset.y = bottom - height;
		_list.ScrollOffset = offset;
		if ( FirstRow() != _first ) BindRows();
	}

	bool Key( string button )
	{
		if ( button == "escape" ) { _modal.Close(); return true; }
		if ( (button == "left" || button == "right") && (_field.Text ?? "") == "" )
		{
			var mode = _filter.Value;
			var next = button == "right";
			if ( mode == "all" ) _filter.Set( next ? "modules" : "recent", true );
			else if ( mode == "modules" ) _filter.Set( next ? "favorites" : "all", true );
			else if ( mode == "favorites" ) _filter.Set( next ? "recent" : "modules", true );
			else _filter.Set( next ? "all" : "favorites", true );
			return true;
		}
		if ( button != "down" && button != "up" && button != "enter" && button != "tab" ) return false;
		if ( _typed != _field.Text || _revision != _rail.Revision ) Refresh( true );
		if ( _shown == 0 ) return true;
		Reveal();
		var row = _rows[_index - _first];
		if ( button == "enter" )
		{
			row.Pick( _action );
			return true;
		}
		row.Highlight( -1 );
		if ( button == "tab" ) _action = (_action + 1) % (row.CanManage ? 3 : 2);
		else
		{
			_index = Math.Clamp( _index + (button == "down" ? 1 : -1), 0, _shown - 1 );
			_action = 0;
			Reveal();
		}
		_rows[_index - _first].Highlight( _action );
		return true;
	}

	public void Pick( SuperuserToolChoice row, SuperuserMenuTool tool, int action )
	{
		if ( _modal.Layer.IsClosing || !tool.Slot.Allowed || _rail.Revision != _revision ) return;
		if ( action == 1 )
		{
			tool.ToggleFavorite();
			_rail.LayoutEntries();
			// Favoriting a tool deep in a list must not jump the list back to the keyboard cursor.
			if ( _filter.Value == "favorites" )
			{
				_index = _first + _rows.IndexOf( row );
				Refresh( false );
			}
			else
			{
				_revision = _rail.Revision;
				row.MarkFavorite();
				SuperuserMotion.Pulse( row, tool.Favorite );
			}
			_field.Focus();
			return;
		}
		_modal.Close();
		if ( action == 2 ) SuperuserMenuSections.Go( _rail, "modules", tool.Module );
		else _rail.Visit( tool );
	}
}
