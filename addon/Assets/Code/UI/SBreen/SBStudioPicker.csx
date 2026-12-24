/// <summary>The modal, search entry and pooled table live for the entire search, including page and host revisions.</summary>
public sealed class SBStudioPicker : Sandbox.UI.Panel
{
	SuperuserModal _modal;
	SuperuserUserPickerField _search;
	SuperuserDropdown _sources;
	SuperuserButton _workshop;
	SuperuserTable _table;
	SuperuserPager _pages;
	SBStudioInventoryClient _inventory;
	SBStudioAssist _assist;
	System.Func<bool> _valid;
	System.Func<string, List<SBStudioChoice>> _choices;
	System.Action<string> _insert;
	string _source;
	string _group;
	string _typed = "";
	float _due;
	float _check;
	bool _pending;
	bool _retried;
	int _page;
	string _shownGroup;
	string _shownQuery;
	int _shownPage;
	List<SuperuserTableRow> _rows = new List<SuperuserTableRow>();
	SoundHandle _sound;
	float _stop;
	public bool Showing => _modal is not null && !_modal.Layer.IsClosing;

	public static SBStudioPicker Open( Sandbox.UI.Panel owner, string source, System.Func<bool> valid,
		System.Func<string, List<SBStudioChoice>> choices, System.Action<string> insert, SBStudioInventoryClient inventory, SBStudioAssist assist )
	{
		var title = source == "effects" ? "Styled text" : "Search names";
		var modal = SuperuserModal.Open( owner, "m", SuperuserLocale.Text( title ), "" );
		modal.StyleSheet.Load( "/Code/UI/SBreen/SBStudioPicker.scss" );
		modal.AddClass( "studio-picker-modal" );
		modal.Body.RemoveClass( "superuser-scroll" );
		var picker = modal.Body.AddChild( new SBStudioPicker() );
		picker._modal = modal;
		picker._source = source;
		picker._group = source == "game.all" ? "game.weapons" : source;
		picker._valid = valid;
		picker._choices = choices;
		picker._insert = insert;
		picker._inventory = inventory;
		picker._assist = assist;
		picker.Build();
		return picker;
	}

	void Build()
	{
		AddClass( "studio-picker" );
		var bar = AddChild<Sandbox.UI.Panel>( "picker-search" );
		System.Action focus = () => { _search.Focus(); };
		System.Func<string, bool> keys = Key;
		_search = SuperuserSearchInput.Compact( bar, SuperuserLocale.Text( "Search" ), SuperuserLocale.Text( "Search" ), focus, keys );
		_search.MaxLength = SBStudioInventoryPage.MaxQuery;
		if ( _source == "game.all" || _source == "game.events" ) Sources( bar );
		if ( _inventory is not null )
		{
			System.Action refresh = () => { _inventory.Clear(); Search( _page, false ); _search.Focus(); };
			_modal.Tools.AddChild( new SuperuserIconButton( "reset", SuperuserLocale.Text( "Refresh" ), "", refresh ) );
			System.Action workshop = Workshop;
			_workshop = _modal.Tools.AddChild( new SuperuserButton( SuperuserLocale.Text( "Workshop" ), "secondary", workshop ) );
		}
		_table = AddChild( new SuperuserTable() );
		_table.ActivateOnClick = true;
		System.Action<string> selected = Choose;
		_table.RowActivated = selected;
		System.Action<SuperuserTableRowView> build = slot =>
		{
			var cell = new SBStudioPickerOption( this );
			System.Action<SuperuserTableRow> bind = cell.Bind;
			slot.AddCustomCell( cell, bind );
		};
		_table.AddCustomColumn( "", 0f, build );
		var showPage = _table.Pager.Changed;
		System.Action<int> turnLocal = page =>
		{
			showPage( page );
			var item = _table.ViewAt( 0 );
			_table.Select( item.Key );
			_table.ScrollBody.ScrollOffset = Vector2.Zero;
			if ( !_pending ) _search.Focus();
		};
		_table.Pager.Changed = turnLocal;
		_pages = AddChild( new SuperuserPager() );
		System.Action<int> turn = page => { Search( page, false ); _search.Focus(); };
		_pages.Changed = turn;
		System.Action closed = Silence;
		_modal.Layer.Closed = closed;
		Search( 0, false );
	}

	static string Caption( string group )
	{
		if ( group == "game.panels" ) return SuperuserLocale.Text( "HUD panels" );
		if ( group == "game.properties" ) return SuperuserLocale.Text( "Properties" );
		if ( group.StartsWith( "local." ) ) group = group.Substring( 6 );
		if ( group == "game.spawn" ) return SuperuserLocale.Text( "Spawn menu" );
		if ( group == "game.context" ) return SuperuserLocale.Text( "Context menu" );
		if ( group == "game.actions" ) return SuperuserLocale.Text( "Input actions" );
		var key = group.StartsWith( "game." ) ? group.Substring( 5 ) : group;
		return key == "" ? "" : SuperuserLocale.Text( key.Substring( 0, 1 ).ToUpperInvariant() + key.Substring( 1 ) );
	}

	void Sources( Sandbox.UI.Panel bar )
	{
		_sources = bar.AddChild( new SuperuserDropdown() );
		if ( _source == "game.all" )
		{
			foreach ( var key in SBStudioInventoryClient.GameSources.Split( ' ' ) ) _sources.Add( "game." + key, Caption( "game." + key ) );
		}
		else
		{
			_sources.Add( "game.events", Caption( "game.events" ) );
			_sources.Add( "hooks", Caption( "hooks" ) );
		}
		_sources.Set( _group, false );
		System.Action<string> choose = group =>
		{
			_group = group;
			Search( 0, false );
		};
		_sources.Changed = choose;
	}

	void Search( int page, bool debounce )
	{
		_typed = _search.Text ?? "";
		_page = page;
		_pending = true;
		_retried = false;
		_due = RealTime.Now + (debounce ? 0.16f : 0f);
		if ( _workshop is not null ) _workshop.SetClass( "hidden", _group != "game.models" );
		_table.Loading( true );
		if ( !debounce ) Results();
	}

	void Results()
	{
		SBStudioInventoryPage page = null;
		var query = _typed.Trim();
		if ( _inventory is not null && SBStudioInventoryClient.Provides( _group ) )
		{
			var needle = _group == "hooks" && query.StartsWith( "hook:" ) ? query.Substring( 5 ) : query;
			var module = _source == "game.all" ? "" : _assist.Module;
			page = _inventory.Read( _group, needle, _page, module );
			if ( page is null ) return;
			if ( !_retried && (page.Error == SBHub.Throttled || page.Error == SBHub.Transferring) )
			{
				_retried = true;
				_due = RealTime.Now + 0.5f;
				return;
			}
		}
		var count = page is null ? 1 : page.Pages( _source );
		if ( page is not null && page.Error != "" )
			count = _shownGroup == _group && _shownQuery == query ? Math.Max( _page + 1, _pages.Count ) : _page + 1;
		else if ( _page >= count ) { _page = 0; return; }
		if ( _assist is not null )
		{
			_assist.InventoryPage = _page;
			_assist.Inventory.Clear();
			if ( page is not null ) _assist.Inventory[_group] = page.Values;
		}
		var choices = _choices( query );
		var rows = new List<SuperuserTableRow>();
		var groups = new Dictionary<string, List<SuperuserTableRow>>();
		foreach ( var choice in choices )
		{
			var kind = choice.Kind ?? "";
			if ( !groups.ContainsKey( kind ) ) groups[kind] = new List<SuperuserTableRow>();
			var sub = choice.Sub ?? "";
			if ( page is not null && page.Help.ContainsKey( choice.Name ) ) sub = page.Help[choice.Name];
			if ( sub == "" || sub == kind + " · current game" ) sub = Caption( _group ) + " · " + (Game.Ident ?? "");
			var row = new SuperuserTableRow { Key = choice.Key };
			row.Cells.Add( choice.Name );
			row.Cells.Add( sub );
			row.Cells.Add( Caption( kind ) );
			row.Cells.Add( _group );
			groups[kind].Add( row );
		}
		foreach ( var items in groups.Values ) rows.AddRange( items );
		var selected = -1;
		if ( _shownGroup == _group && _shownPage == _page && _shownQuery == query && _table.Selected != "" )
			for ( int i = 0; i < rows.Count; i++ )
				if ( rows[i].Key == _table.Selected ) { selected = i; break; }
		var scroll = selected < 0 ? Vector2.Zero : _table.ScrollBody.ScrollOffset;
		_shownGroup = _group;
		_shownQuery = query;
		_shownPage = _page;
		_rows = rows;
		_pages.Set( _page, count );
		_table.Empty = EmptyMessage( page, query );
		selected = Math.Max( 0, selected );
		_table.SetRows( rows );
		_table.Pager.Turn( selected / SuperuserTable.PageSize );
		_table.Loading( false );
		_table.ScrollBody.ScrollOffset = scroll;
		_table.Select( rows.Count > 0 ? rows[selected].Key : "" );
		_pending = false;
		_check = RealTime.Now + 1f;
	}

	string EmptyMessage( SBStudioInventoryPage page, string query )
	{
		if ( page is not null && page.Error != "" ) return page.Error;
		if ( query != "" ) return SuperuserLocale.Text( "No items match your search" );
		if ( page is null ) return SuperuserLocale.Text( "No names declared here yet." );
		return Caption( _group ) + " · " + SuperuserLocale.Text( "Not available in this game." );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !Showing ) return;
		if ( !_valid() ) { ClosePicker(); return; }
		if ( _stop > 0f && RealTime.Now >= _stop ) Silence();
		// Focus() can return true before the opening transition drops keyboard focus.
		// There is just one text field. Never steal input from a dropdown or asset picker above us.
		if ( !_search.HasFocus && _search.IsVisible && (_sources is null || !_sources.IsOpen) && TopLayer() ) _search.Focus();
		if ( _typed != (_search.Text ?? "") ) Search( 0, true );
		if ( _pending )
		{
			if ( RealTime.Now >= _due ) Results();
			return;
		}
		if ( _inventory is null || RealTime.Now < _check ) return;
		_check = RealTime.Now + 1f;
		if ( SBStudioInventoryClient.Provides( _group ) && _inventory.Stale( _group ) ) Search( _page, false );
	}

	bool TopLayer()
	{
		SuperuserLayer top = null;
		foreach ( var child in _modal.Layer.Parent.Children )
			if ( child is SuperuserLayer layer && !layer.IsClosing ) top = layer;
		return top == _modal.Layer;
	}

	bool Key( string key )
	{
		if ( key == "escape" || key == "onescape" ) { SuperuserEscape.Take(); ClosePicker(); return true; }
		if ( key == "enter" || key == "pad_enter" || key == "tab" ) { Choose( _table.Selected ); return true; }
		if ( key != "up" && key != "down" && key != "pageup" && key != "pagedown" ) return false;
		if ( _pending ) return true;
		var step = key == "up" || key == "pageup" ? -1 : 1;
		if ( _rows.Count == 0 )
		{
			if ( _page + step >= 0 && _page + step < _pages.Count ) _pages.Turn( _page + step );
			return true;
		}
		var first = _table.Pager.Page * SuperuserTable.PageSize;
		var at = first;
		while ( at < _rows.Count && _rows[at].Key != _table.Selected ) at++;
		if ( key == "pageup" || key == "pagedown" ) at = first + step * SuperuserTable.PageSize;
		else at += step;
		if ( at < 0 || at >= _rows.Count )
		{
			if ( _page + step >= 0 && _page + step < _pages.Count ) { _pages.Turn( _page + step ); return true; }
			at = at < 0 ? _rows.Count - 1 : 0;
		}
		_table.Pager.Turn( at / SuperuserTable.PageSize );
		_table.Select( _rows[at].Key );
		_table.ScrollBody.ScrollIntoView( _table.ViewAt( at % SuperuserTable.PageSize ).Box.Rect );
		return true;
	}

	void Choose( string value )
	{
		if ( !Showing || _pending || _typed != (_search.Text ?? "") || string.IsNullOrEmpty( value ) || !_valid() ) return;
		ClosePicker();
		_insert( value );
	}

	void Workshop()
	{
		if ( !Showing || _group != "game.models" || !_valid() ) return;
		var setting = new SuperuserMenuSetting { Title = "Models", Catalog = "models", ListUI = "asset_picker", Kind = "list" };
		System.Action<string> selected = value =>
		{
			if ( value == "" || !Showing || !_valid() ) return;
			SuperuserLayer.CloseTop( SuperuserLayer.Host( this ) );
			ClosePicker();
			_insert( _assist.Replacement( value ) );
		};
		var picker = SuperuserListPicker.Catalog( setting.Catalog ) ?? new SuperuserListPicker();
		picker.OpenDraft( this, setting, selected );
	}

	void Silence()
	{
		if ( _sound.IsValid() ) _sound.Stop();
		_stop = 0f;
	}

	public void PreviewPanel( string name )
	{
		if ( !Showing || !_valid() ) return;
		var hub = SBHub.Find();
		if ( hub is not null && !hub.Menus.Inventory.Highlight( hub.Scene, name ) )
			SuperuserToasts.Show( this, SuperuserLocale.Text( "Panel is not currently visible." ), "warn", "", null );
		_search.Focus();
	}

	public void PreviewSound( string path )
	{
		if ( !Showing || !_valid() || !SBStudioInventoryAssets.SoundPath( path ) ) return;
		Silence();
		_sound = Sound.Play( path );
		if ( _sound.IsValid() ) { _sound.Volume = MathF.Min( _sound.Volume, 0.5f ); _stop = RealTime.Now + 5f; }
		_search.Focus();
	}

	public void ClosePicker()
	{
		if ( _sources is not null ) _sources.Close();
		_modal.Close();
	}

	public override void OnDeleted()
	{
		Silence();
		base.OnDeleted();
	}
}
