/// <summary>A complete server or rank list, edited locally. Picking an item never issues a server-wide --add or --remove.</summary>
public sealed class SuperuserRanksList : Sandbox.UI.Panel
{
	string _key;
	List<string> _items = new List<string>();
	Sandbox.UI.Panel _chips;
	SuperuserSuggestField _field;
	SuperuserListPicker _picker;
	SuperuserTable _installed;
	SuperuserTextField _search;
	string _filter = "";
	List<string> _values = new List<string>();
	List<string> _titles = new List<string>();
	string _asked;
	string _query;
	Sandbox.UI.Label _problem;

	public string Value => string.Join( ",", _items );

	public SuperuserRanksList( string key, string value )
	{
		_key = key;
		AddClass( "ranks-rule-list" );
		foreach ( var part in value.Split( ',' ) )
			if ( part.Trim() != "" ) _items.Add( part.Trim() );
		var tools = key == "gameplay.tools_allowed" || key == "gameplay.tools_denied" || key == "propprotection.blocked_tools";
		var weapons = key == "gameplay.weapons_allowed" || key == "gameplay.weapons_denied" || key == "gameplay.loadout";
		if ( tools || weapons || SuperuserSettingDefinition.IsBlocklist( key ) ) _picker = SuperuserListPicker.Find( key );
		if ( tools || (weapons && key != "gameplay.loadout") )
			AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "A non-empty allow list excludes everything else. A deny always wins." ) ) ).AddClass( "modal-text" );
		_chips = AddChild<Sandbox.UI.Panel>( "ranks-parents" );
		var example = tools ? "Tool name, e.g. Inflator" : weapons ? "Weapon name, e.g. physgun" : "Item name, path or pattern";
		_field = AddChild( new SuperuserSuggestField( SuperuserLocale.Text( example ) ) );
		_field.Limit( SuperuserSettingDefinition.ItemLimit( key ) );
		_field.EnterPicks = false;
		_field.Empty = SuperuserLocale.Text( "Enter adds the typed value" );
		System.Action<string> entered = text => { FinishEntry(); };
		_field.Entered = entered;
		var browse = _picker is not null && key.StartsWith( "gameplay." );
		if ( _picker is not null && !browse )
		{
			System.Action<string> asked = Ask;
			_field.Asked = asked;
			System.Action<SuperuserSuggestion> picked = item => { AppendItem( item.Key ); };
			_field.Picked = picked;
		}
		var bar = AddChild<Sandbox.UI.Panel>( "ranks-toolbar" );
		var help = browse ? "Click a row to add it · Enter to add typed text" : _field.Asked is null ? "Enter to add an item" : "Click or Tab to pick · Enter to add typed text";
		bar.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( help ) ) ).AddClass( "ranks-heading" );
		System.Action clear = () => { _items.Clear(); _field.Text = ""; Rebuild(); };
		bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Empty list" ), "secondary", clear ) );
		_problem = AddChild( new Sandbox.UI.Label( "" ) );
		_problem.AddClass( "ranks-problem" );
		if ( browse ) Installed( tools );
		Rebuild();
	}

	// The search is separate from the typed entry so saving while filtered never adds a partial name.
	void Installed( bool tools )
	{
		if ( !_picker.RankChoices( _key, "", _values, _titles ) ) return;
		var bar = AddChild<Sandbox.UI.Panel>( "ranks-toolbar" );
		_search = SuperuserRanksUi.Search( bar, SuperuserLocale.Text( tools ? "Search installed tools" : "Search installed weapons" ) );
		_installed = AddChild( new SuperuserTable() );
		_installed.Style.Height = Length.Pixels( 220f );
		_installed.Style.FlexShrink = 0f;
		_installed.Empty = SuperuserLocale.Text( "No matches. Enter a name above to add it manually." );
		_installed.AddColumn( SuperuserLocale.Text( tools ? "Tool" : "Weapon" ), 0f, true, false );
		_installed.AddColumn( SuperuserLocale.Text( "Identifier" ), 0f, true, false );
		_installed.ActivateOnClick = true;
		System.Action<string> pick = id => { AppendItem( id ); };
		_installed.RowActivated = pick;
		var rows = new List<SuperuserTableRow>();
		for ( int i = 0; i < _values.Count && i < SuperuserUiLimits.MostTableRows; i++ )
		{
			var row = new SuperuserTableRow();
			row.Key = _values[i];
			row.Cells.Add( _titles[i] );
			row.Cells.Add( row.Key );
			rows.Add( row );
		}
		_installed.SetRows( rows );
	}

	void Ask( string typed )
	{
		_asked = typed;
		_query = typed.Trim().ToLowerInvariant();
		_values.Clear();
		_titles.Clear();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _installed is not null && _filter != _search.Text )
		{
			_filter = _search.Text;
			_installed.Search( _filter );
		}
		if ( _asked is null ) return;
		if ( !_field.HasFieldFocus || _field.Text.TrimStart() != _asked )
		{
			_asked = null;
			return;
		}
		if ( _picker.RankChoices( _key, _query, _values, _titles ) ) Present();
	}

	void Present()
	{
		var choices = new List<SuperuserSuggestion>();
		for ( var i = 0; i < _values.Count && choices.Count < 8; i++ )
		{
			var choice = new SuperuserSuggestion();
			choice.Key = _values[i];
			choice.Name = _titles[i];
			choice.Sub = choice.Key != choice.Name ? choice.Key : "";
			choices.Add( choice );
		}
		_field.Show( _asked, choices );
		_asked = null;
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
		else if ( item.Length > SuperuserSettingDefinition.ItemLimit( _key ) ) problem = "This item is too long for the list.";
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
		_chips.DeleteChildren( true );
		if ( _items.Count == 0 ) _chips.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Empty" ) ) ).AddClass( "ranks-note" );
		for ( int i = 0; i < _items.Count; i++ )
		{
			var item = _items[i];
			var chip = _chips.AddChild<Sandbox.UI.Panel>( "ranks-parent" );
			SuperuserText.Clip( chip.AddChild( new Sandbox.UI.Label( item ) ) ).AddClass( "ranks-parent-name" );
			System.Action remove = () => { _items.Remove( item ); Rebuild(); };
			chip.AddChild( new SuperuserIconButton( "close", "Remove " + item, "", remove ) );
		}
	}
}
