/// <summary>A complete server or rank list, edited locally. Picking an item never issues a server-wide --add or --remove.</summary>
public sealed class SuperuserRanksList : Sandbox.UI.Panel
{
	string _key;
	int _limit;
	List<string> _items = new List<string>();
	Sandbox.UI.Panel _chips;
	SuperuserSuggestField _field;
	SuperuserListPicker _picker;
	SuperuserTable _installed;
	SuperuserTextField _search;
	string _filter = "";
	SuperuserListSuggestions _suggestions;
	Sandbox.UI.Label _problem;

	public string Value => string.Join( ",", _items );

	public SuperuserRanksList( SuperuserMenuSetting setting, string value )
	{
		var key = setting.Key;
		_key = key;
		_limit = SuperuserSettingDefinition.ItemLimit( setting.ListUI, setting.Catalog );
		AddClass( "ranks-rule-list" );
		var parts = SuperuserSettingDefinition.RuleList( setting.ListUI ) ? value.Split( ',', ';', '\n' ) : value.Split( ',' );
		foreach ( var part in parts )
			if ( part.Trim() != "" ) _items.Add( part.Trim() );
		var tools = key == "gameplay.tools_allowed" || key == "gameplay.tools_denied" || setting.Catalog == "tools" || setting.Catalog == "registered_tools";
		var weapons = key == "gameplay.weapons_allowed" || key == "gameplay.weapons_denied" || key == "gameplay.loadout";
		_picker = SuperuserMenuSettingRow.Catalog( setting );
		if ( _picker is null && (tools || weapons) ) _picker = SuperuserListPicker.Find( key );
		if ( (tools || weapons) && key.StartsWith( "gameplay." ) && key != "gameplay.loadout" )
			AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "A non-empty allow list excludes everything else. A deny always wins." ) ) ).AddClass( "modal-text" );
		_chips = AddChild<Sandbox.UI.Panel>( "rule-list-items superuser-scroll" );
		_chips.CanDragScroll = false;
		var example = tools ? "Tool name, e.g. Inflator" : weapons ? "Weapon name, e.g. physgun" : "Item name, path or pattern";
		_field = AddChild( new SuperuserSuggestField( SuperuserLocale.Text( example ) ) );
		_field.Limit( _limit );
		_field.EnterPicks = false;
		_field.Empty = SuperuserLocale.Text( "Enter adds the typed value" );
		System.Action<string> entered = text => { FinishEntry(); };
		_field.Entered = entered;
		var browse = _picker is not null && key.StartsWith( "gameplay." );
		if ( _picker is not null && !browse )
		{
			System.Func<string> current = () => Value;
			_suggestions = new SuperuserListSuggestions( _picker, _field, key, current );
			System.Action<SuperuserSuggestion> picked = item => { AppendItem( item.Key ); };
			_field.Picked = picked;
		}
		var bar = AddChild<Sandbox.UI.Panel>( "ranks-toolbar" );
		var help = browse ? "Click a row to add it or press Enter to add typed text" : _field.Asked is null ? "Enter to add an item" : "Click or Tab to pick, Enter to add typed text";
		bar.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( help ), "rule-list-help" ) );
		System.Action clear = () => { _items.Clear(); _field.Text = ""; Rebuild(); };
		bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Empty list" ), "secondary", clear ) );
		_problem = AddChild( new Sandbox.UI.Label( "" ) );
		_problem.AddClass( "ranks-problem hidden" );
		if ( browse ) Installed( tools );
		Rebuild();
	}

	// The search is separate from the typed entry so saving while filtered never adds a partial name.
	void Installed( bool tools )
	{
		var choices = new List<SuperuserSuggestion>();
		_picker.Begin( _key, "" );
		if ( !_picker.Choices( _key, "", choices ) ) return;
		_search = SuperuserSearchInput.Plain( this, SuperuserLocale.Text( tools ? "Search installed tools" : "Search installed weapons" ), "", SuperuserMenuQuery.MostSearch );
		_installed = AddChild( new SuperuserTable() );
		_installed.AddClass( "dense rule-list-installed" );
		_installed.Empty = SuperuserLocale.Text( "No matches. Enter a name above to add it manually." );
		_installed.AddColumn( SuperuserLocale.Text( tools ? "Tool" : "Weapon" ), 0f, true, false );
		_installed.AddColumn( SuperuserLocale.Text( "Identifier" ), 0f, true, false );
		_installed.ActivateOnClick = true;
		System.Action<string> pick = id => { AppendItem( id ); };
		_installed.RowActivated = pick;
		var rows = new List<SuperuserTableRow>();
		for ( int i = 0; i < choices.Count && i < SuperuserUiLimits.MostTableRows; i++ )
		{
			var row = new SuperuserTableRow();
			row.Key = choices[i].Key;
			row.Cells.Add( choices[i].Name );
			row.Cells.Add( row.Key );
			rows.Add( row );
		}
		_installed.SetRows( rows );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _installed is not null && _filter != _search.Text )
		{
			_filter = _search.Text;
			_installed.Search( _filter );
		}
		if ( _suggestions is not null ) _suggestions.Update();
	}

	public bool FinishEntry()
	{
		var item = _field.Text.Trim();
		return item == "" || AppendItem( item );
	}

	bool AppendItem( string item )
	{
		var problem = "";
		if ( item.Contains( ',' ) || item.Contains( ';' ) ) problem = "Add one item at a time.";
		else if ( item.Length > _limit ) problem = "This item is too long for the list.";
		else if ( _items.Count >= SuperuserSettingDefinition.MaximumListItems ) problem = "The list is full.";
		else
		{
			var folded = item.ToLowerInvariant();
			foreach ( var entry in _items )
				if ( entry.ToLowerInvariant() == folded ) problem = "Already in the list.";
		}
		if ( problem != "" )
		{
			_problem.Text = SuperuserLocale.Text( problem );
			_problem.RemoveClass( "hidden" );
			return false;
		}
		_items.Add( item );
		_field.Text = "";
		Rebuild();
		return true;
	}

	void Rebuild()
	{
		_problem.Text = "";
		_problem.AddClass( "hidden" );
		_chips.DeleteChildren( true );
		if ( _items.Count == 0 ) _chips.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Empty" ) ) ).AddClass( "ranks-note" );
		for ( int i = 0; i < _items.Count; i++ )
		{
			var item = _items[i];
			System.Action remove = () => { _items.Remove( item ); Rebuild(); };
			var chip = SuperuserTagPill.Add( _chips, item, "", remove );
			SuperuserIcons.Add( chip, "close" );
		}
	}
}
