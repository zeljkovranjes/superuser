/// <summary>One tab's saved items and optional catalog. The owner supplies the filtered set of tabs.</summary>
public sealed class SuperuserRuleListTab
{
	public string Id;
	public string Label;
	public string Description;
	public string Placeholder;
	public string Items;
	public string Default;
	public int Limit;
	// Suggestions supplies only the list's equality rules. Null Autocomplete means free text.
	public SuperuserListPicker Suggestions;
	public List<SuperuserSuggestion> Autocomplete;
	public List<string> Entries = new List<string>();
	public Sandbox.UI.Label Caption;

	public void Read( string items )
	{
		Items = items ?? "";
		Entries.Clear();
		foreach ( var part in Items.Split( ',', ';', '\n' ) )
		{
			var entry = part.Trim();
			if ( entry != "" ) Entries.Add( entry );
		}
		if ( Caption is not null ) Caption.Text = Title();
	}

	public string Title() => Label + " (" + Entries.Count + ")";
}

/// <summary>Inline rules. The host publishes the new list after an edit, including edits made by other staff.</summary>
public sealed class SuperuserRuleListEditor : Sandbox.UI.Panel
{
	List<SuperuserRuleListTab> _tabs = new List<SuperuserRuleListTab>();
	SuperuserRuleListTab _active;
	Sandbox.UI.Panel _nav;
	SuperuserSegmented _bar;
	SuperuserButton _reset;
	Sandbox.UI.Label _help;
	SuperuserSuggestField _input;
	SuperuserButton _add;
	HashSet<string> _keys = new HashSet<string>();
	List<SuperuserSuggestion> _available = new List<SuperuserSuggestion>();
	List<SuperuserSuggestion> _added = new List<SuperuserSuggestion>();
	List<SuperuserSuggestion> _source;
	SuperuserSuggestion _firstChoice;
	bool _busy;
	SuperuserTextField _filter;
	Sandbox.UI.Panel _grid;
	SuperuserStatusMark _empty;
	string _query = "";
	string _invalid;

	public System.Action<string, string, bool> Edit;
	public System.Action<string> Reset;

	public SuperuserRuleListEditor( Sandbox.UI.Panel header )
	{
		AddClass( "rule-lists superuser-list-editor" );
		System.Action reset = () => { Reset( _active.Id ); };
		_reset = header.AddChild( new SuperuserButton( SuperuserLocale.Text( "Reset to Defaults" ), "ghost rule-reset ui-compact", reset ) );
		_nav = AddChild<Sandbox.UI.Panel>( "ui-nav" ).AddChild<Sandbox.UI.Panel>( "ui-tabs" );
		_help = AddChild( new Sandbox.UI.Label( "", "rule-hint" ) );
		var controls = AddChild<Sandbox.UI.Panel>( "rule-controls" );
		_input = controls.AddChild( new SuperuserSuggestField( "" ) );
		_input.PassOutsideClicks = true;
		System.Action<string> submit = AddEntry;
		_input.Entered = submit;
		System.Action<SuperuserSuggestion> pick = choice => { AddEntry( choice.Key ); };
		_input.Picked = pick;
		System.Action add = () => { AddEntry( _input.Text ); };
		_add = controls.AddChild( new SuperuserButton( SuperuserLocale.Text( "Add" ), "secondary rule-add", add ) );
		_filter = SuperuserSearchInput.Plain( controls, SuperuserLocale.Text( "Filter..." ), "", SuperuserSettingDefinition.MaximumBlocklistItemLength );
		_filter.AddClass( "rule-filter" );
		_grid = AddChild<Sandbox.UI.Panel>( "list-items" );
		_empty = SuperuserEmptyState.Add( this, "" );
	}

	public void SetTabs( List<SuperuserRuleListTab> tabs )
	{
		var same = _tabs.Count == tabs.Count;
		for ( int i = 0; same && i < tabs.Count; i++ ) same = tabs[i] == _tabs[i];
		if ( same ) return;
		foreach ( var tab in _tabs ) tab.Caption = null;
		_tabs = tabs;
		_nav.DeleteChildren( true );
		_bar = _nav.AddChild( new SuperuserSegmented() );
		_bar.AddClass( "tabs" );
		foreach ( var tab in tabs )
		{
			var cell = _bar.Add( tab.Id, tab.Title(), "", "" );
			tab.Caption = cell.GetChild( 0, false ) as Sandbox.UI.Label;
		}
		System.Action<string> select = Select;
		_bar.Changed = select;
		Select( tabs.Contains( _active ) ? _active.Id : tabs[0].Id );
	}

	public void Select( string id )
	{
		foreach ( var tab in _tabs )
		{
			if ( tab.Id != id ) continue;
			_bar.Set( id, false );
			if ( _active == tab ) return;
			_active = tab;
			_input.Close();
			_input.BlurField();
			_input.Text = "";
			_input.Limit( tab.Limit );
			_input.Placeholder = tab.Placeholder;
			_help.Text = tab.Description;
			_invalid = null;
			_input.RemoveClass( "invalid" );
			_filter.Text = "";
			_query = "";
			Display();
			return;
		}
	}

	public void Refresh( SuperuserRuleListTab tab, string value )
	{
		if ( tab.Items == value ) return;
		tab.Read( value );
		if ( tab != _active ) return;
		if ( _invalid is not null ) ClearWarning();
		Display();
	}

	string EntryKey( string value )
	{
		if ( _active.Suggestions is not null ) return _active.Suggestions.EntryKey( _active.Id, value );
		return _active.Autocomplete is null ? value : value.ToLowerInvariant();
	}

	void AddEntry( string text )
	{
		if ( _busy ) return;
		var value = text.Trim();
		if ( value == "" ) return;
		if ( value.Contains( ',' ) || value.Contains( ';' ) || value.Contains( '\n' ) || value.Contains( '\r' ) )
		{
			Warn( "Enter one item at a time." );
			return;
		}
		if ( _keys.Contains( EntryKey( value ) ) )
		{
			Warn( "Already in this list." );
			return;
		}
		_input.Text = "";
		_input.FocusField();
		Edit( _active.Id, value, true );
	}

	void ClearWarning()
	{
		_invalid = null;
		_input.RemoveClass( "invalid" );
		_help.Text = _active.Description;
	}

	void Warn( string reason )
	{
		_invalid = _input.Text;
		_input.AddClass( "invalid" );
		_help.Text = SuperuserLocale.Text( reason );
	}

	/// <summary>Block competing writes while saving, without taking the keyboard away from the next entry.</summary>
	public void SetBusy( bool busy )
	{
		if ( _busy == busy ) return;
		_busy = busy;
		UpdateButtons();
	}

	void UpdateButtons()
	{
		var reason = _busy ? SuperuserLocale.Text( "Saving..." ) : "";
		_add.SetEnabled( !_busy, reason );
		_reset.SetEnabled( !_busy && _active is not null && _active.Default is not null && _active.Items != _active.Default, reason );
		foreach ( var panel in _grid.Descendants )
			if ( panel is SuperuserIconButton button ) button.SetEnabled( !_busy, reason );
	}

	// The host can refill a shared catalog in place, independently of the saved list. A refill
	// replaces the records, so a same-sized update is visible without walking every item each tick.
	bool CatalogChanged()
	{
		var source = _active.Autocomplete;
		return source != _source || (source is not null && (source.Count != _available.Count + _added.Count ||
			(source.Count > 0 && source[0] != _firstChoice)));
	}

	void UpdateChoices()
	{
		_available.Clear();
		_added.Clear();
		_source = _active.Autocomplete;
		_firstChoice = _source is not null && _source.Count > 0 ? _source[0] : null;
		_input.SetClass( "raw", _source is null );
		if ( _source is null )
		{
			_input.SetRuleChoices( null, null );
			return;
		}
		foreach ( var choice in _source )
		{
			if ( _keys.Contains( EntryKey( choice.Key ) ) ) _added.Add( choice );
			else _available.Add( choice );
		}
		_available.Sort( ( a, b ) => Compare( a, b ) );
		_added.Sort( ( a, b ) => Compare( a, b ) );
		_input.SetRuleChoices( _available, _added );
	}

	static int Compare( SuperuserSuggestion a, SuperuserSuggestion b )
	{
		var order = string.Compare( a.Name, b.Name, System.StringComparison.OrdinalIgnoreCase );
		return order != 0 ? order : string.CompareOrdinal( a.Key, b.Key );
	}

	void Display()
	{
		_grid.DeleteChildren( true );
		_keys.Clear();
		var id = _active.Id;
		foreach ( var item in _active.Entries )
		{
			_keys.Add( EntryKey( item ) );
			System.Action remove = () => { Edit( id, item, false ); };
			SuperuserListEditor.Pill( _grid, item, remove );
		}
		UpdateButtons();
		UpdateChoices();
		Filter();
	}

	void Filter()
	{
		var query = _query.Trim().ToLowerInvariant();
		var found = false;
		for ( int i = 0; i < _active.Entries.Count; i++ )
		{
			var match = query == "" || _active.Entries[i].ToLowerInvariant().Contains( query );
			_grid.GetChild( i, false ).SetClass( "hidden", !match );
			if ( match ) found = true;
		}
		_grid.SetClass( "hidden", !found );
		_empty.SetClass( "hidden", found );
		if ( !found ) _empty.Text = SuperuserLocale.Text( _active.Entries.Count == 0 ? "No entries yet" : "No matching entries" );
	}

	// The popover lives on the UI root, outside a section that may be collapsed or filtered out.
	void Dismiss()
	{
		if ( _input.IsValid() )
		{
			_input.Close();
			_input.BlurField();
		}
		if ( _filter.IsValid() && _filter.HasFocus ) _filter.Blur();
	}

	protected override void OnVisibilityChanged()
	{
		base.OnVisibilityChanged();
		if ( !IsVisible ) Dismiss();
	}

	public override void OnDeleted()
	{
		Dismiss();
		base.OnDeleted();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _active is not null && (_input.HasFieldFocus || _input.IsOpen) && CatalogChanged() ) UpdateChoices();
		if ( _invalid is not null && _input.Text != _invalid ) ClearWarning();
		if ( _filter.Text == _query ) return;
		_query = _filter.Text ?? "";
		Filter();
	}
}
