/// <summary>
/// One rule in an area's window: its switch and a line on what it does; while on, whom it applies to (everyone,
/// everyone but, or only the listed ranks and teams, each removable), its list for props, tools and weapons (all,
/// only the listed ones, or all but them; names, prefixes ending in *, or a game mount), and its own options. Every
/// change is an /area rule command; the block shows what the host saved.
/// </summary>
public sealed class SuperuserAreasRuleBlock : Sandbox.UI.Panel
{
	SuperuserAreasWindow _window;
	string _kind;
	SuperuserToggle _on;
	SuperuserSegmented _who;
	Sandbox.UI.Panel _whoChips;
	SuperuserDropdown _whoAdd;
	SuperuserSegmented _list;
	Sandbox.UI.Panel _listLine;
	Sandbox.UI.Panel _items;
	SuperuserTextField _item;

	/// <summary>Its add-entry field (props, tools, weapons), or null: typing there may scroll the window.</summary>
	public SuperuserTextField Entry { get; private set; }
	SuperuserDropdown _mounts;
	SuperuserSegmented _mode;
	SuperuserStepper _amount;
	List<SuperuserToggle> _flags = new List<SuperuserToggle>();
	List<string> _flagNames = new List<string>();
	string _shownWho = "";
	string _shownItems = "";

	public SuperuserAreasRuleBlock( SuperuserAreasWindow window, string kind )
	{
		_window = window;
		_kind = kind;
		AddClass( "area-rule" );
		AddClass( "off" );
		var top = AddChild<Sandbox.UI.Panel>( "area-rule-top" );
		_on = top.AddChild( new SuperuserToggle() );
		System.Action<bool> flip = on => { Send( on ? "on" : "off", "", on ? "off" : "on" ); };
		_on.Changed = flip;
		top.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( SuperuserAreasText.RuleTitle( kind ) ) ) ).AddClass( "area-rule-name" );
		SuperuserText.Clip( top.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( SuperuserAreasText.RuleHint( kind ) ) ) ) ).AddClass( "area-rule-hint" );
		var body = AddChild<Sandbox.UI.Panel>( "area-rule-body" );
		BuildWho( body );
		if ( kind == "props" || kind == "tools" || kind == "weapons" ) BuildList( body );
		BuildOptions( body );
	}

	void BuildWho( Sandbox.UI.Panel body )
	{
		var line = body.AddChild<Sandbox.UI.Panel>( "area-line" );
		line.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Applies to" ) ) ).AddClass( "area-label" );
		_who = line.AddChild( new SuperuserSegmented() );
		_who.Add( "everyone", SuperuserLocale.Text( "Everyone" ), "", SuperuserLocale.Text( "All ranks. Owners and players with areas.bypass can ignore restrictions." ) );
		_who.Add( "except", SuperuserLocale.Text( "All but" ), "", SuperuserLocale.Text( "Everyone except the ranks and teams listed." ) );
		_who.Add( "only", SuperuserLocale.Text( "Only" ), "", SuperuserLocale.Text( "Only the ranks and teams listed." ) );
		System.Action<string> who = value => { Send( "who", value, "" ); };
		_who.Changed = who;
		var chips = body.AddChild<Sandbox.UI.Panel>( "area-line" );
		_whoChips = chips.AddChild<Sandbox.UI.Panel>( "area-chips area-grow" );
		_whoAdd = chips.AddChild( new SuperuserDropdown() );
		_whoAdd.AddClass( "area-dropdown" );
		System.Action<string> add = value => { if ( value != "" ) Send( "who-add", value, "who-remove " + value ); };
		_whoAdd.Changed = add;
	}

	void BuildList( Sandbox.UI.Panel body )
	{
		_listLine = body.AddChild<Sandbox.UI.Panel>( "area-line" );
		_listLine.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Which" ) ) ).AddClass( "area-label" );
		_list = _listLine.AddChild( new SuperuserSegmented() );
		_list.Add( "all", SuperuserLocale.Text( "All" ), "", SuperuserLocale.Text( "Every one of them." ) );
		_list.Add( "block", SuperuserLocale.Text( "Listed" ), "", SuperuserLocale.Text( "Only the ones listed (a blacklist)." ) );
		_list.Add( "allow", SuperuserLocale.Text( "All but listed" ), "", SuperuserLocale.Text( "Everything except the ones listed (a whitelist)." ) );
		System.Action<string> list = value => { Send( "list", value, "" ); };
		_list.Changed = list;
		_items = body.AddChild<Sandbox.UI.Panel>( "area-chips" );
		var add = body.AddChild<Sandbox.UI.Panel>( "area-line" );
		_item = add.AddChild( new SuperuserTextField() );
		Entry = _item;
		_item.AddClass( "superuser-field" );
		_item.AddClass( "area-grow" );
		_item.MaxLength = SuperuserAreaRule.MaxItem;
		_item.Placeholder = SuperuserLocale.Text( _kind == "props" ? "Model path, or prefix*" : "Name, or prefix*" );
		System.Action typed = AddTyped;
		add.AddChild( new SuperuserButton( SuperuserLocale.Text( "Add" ), "secondary", typed ) );
		_mounts = add.AddChild( new SuperuserDropdown() );
		_mounts.AddClass( "area-dropdown" );
		System.Action<string> mount = value => { if ( value != "" ) Send( "item-add", value, "item-remove " + value ); };
		_mounts.Changed = mount;
	}

	void AddTyped()
	{
		var value = (_item.Text ?? "").Trim();
		if ( value == "" ) return;
		Send( "item-add", value, "item-remove " + value );
		_item.Text = "";
	}

	void BuildOptions( Sandbox.UI.Panel body )
	{
		if ( _kind == "safe" )
		{
			_mode = body.AddChild( new SuperuserSegmented() );
			_mode.Add( "pvp", SuperuserLocale.Text( "Players can't hurt players" ), "", "" );
			_mode.Add( "all", SuperuserLocale.Text( "No damage at all" ), "", "" );
			System.Action<string> mode = value => { Send( "mode", value, "" ); };
			_mode.Changed = mode;
		}
		if ( _kind == "damage" )
		{
			var line = body.AddChild<Sandbox.UI.Panel>( "area-line" );
			line.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Per second" ) ) ).AddClass( "area-label" );
			_amount = line.AddChild( new SuperuserStepper() );
			_amount.Min = 1;
			_amount.Max = SuperuserAreaRule.MaxDamage;
			System.Action<long> amount = value => { Send( "amount", value.ToString(), "" ); };
			_amount.Changed = amount;
		}
		if ( _kind == "entry" ) Flag( body, "carry", "Players held by a physgun may be brought in" );
		if ( _kind == "props" ) Flag( body, "clear", "Move props already inside out" );
		if ( _kind == "weapons" ) Flag( body, "use", "No firing inside; hits from or into the area don't count" );
		if ( _kind == "weapons" ) Flag( body, "spawn", "No weapon spawns or pickups (keeps spawn loadouts)" );
		if ( _kind == "vehicles" ) Flag( body, "spawn", "No spawning vehicles" );
		if ( _kind == "vehicles" ) Flag( body, "enter", "No coming in while in or on a vehicle" );
	}

	void Flag( Sandbox.UI.Panel body, string name, string text )
	{
		var line = body.AddChild<Sandbox.UI.Panel>( "area-line" );
		var toggle = line.AddChild( new SuperuserToggle() );
		SuperuserText.Clip( line.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( text ) ) ) ).AddClass( "area-rule-hint" );
		System.Action<bool> flip = on => { Send( name, on ? "on" : "off", name + (on ? " off" : " on") ); };
		toggle.Changed = flip;
		_flags.Add( toggle );
		_flagNames.Add( name );
	}

	void Send( string field, string value, string undo )
	{
		var line = (field + " " + value).Trim();
		_window.Rule( _kind, line, undo );
	}

	/// <summary>The host's rule (null: the area has none yet, so it is off with the defaults).</summary>
	public void Take( JsonObject rule, List<string> whoChoices, List<string> mounts )
	{
		var on = rule is not null && rule["on"] is not null && rule["on"].GetValue<bool>();
		_on.Set( on, false );
		SetClass( "off", !on );
		var who = Text( rule, "who", "everyone" );
		_who.Set( who, false );
		_whoChips.Parent.Style.Display = who == "everyone" ? Sandbox.UI.DisplayMode.None : Sandbox.UI.DisplayMode.Flex;
		var ranks = Texts( rule, "ranks" );
		if ( string.Join( ",", ranks ) != _shownWho )
		{
			_shownWho = string.Join( ",", ranks );
			Chips( _whoChips, ranks, "who-remove", "who-add" );
		}
		Fill( _whoAdd, "Add rank or team...", whoChoices, ranks );
		if ( _list is not null ) TakeList( rule, mounts );
		if ( _mode is not null ) _mode.Set( Text( rule, "mode", "pvp" ), false );
		if ( _amount is not null ) _amount.Set( rule is null || rule["amount"] is null ? 5L : rule["amount"].GetValue<long>(), false );
		for ( int i = 0; i < _flags.Count; i++ ) _flags[i].Set( IsSet( rule, _flagNames[i] ), false );
	}

	void TakeList( JsonObject rule, List<string> mounts )
	{
		var mode = Text( rule, "list", "all" );
		_list.Set( mode, false );
		var items = Texts( rule, "items" );
		if ( string.Join( ",", items ) != _shownItems )
		{
			_shownItems = string.Join( ",", items );
			Chips( _items, items, "item-remove", "item-add" );
		}
		_items.SetClass( "hidden", mode == "all" );
		_mounts.Parent.Style.Display = mode == "all" ? Sandbox.UI.DisplayMode.None : Sandbox.UI.DisplayMode.Flex;
		Fill( _mounts, _kind == "tools" ? "Add a tool..." : _kind == "weapons" ? "Add a weapon..." : "Add a game...", mounts, items );
	}

	// "use" and "spawn" and "enter" are on unless saved off; "carry" and "clear" are off unless saved on
	static bool IsSet( JsonObject rule, string name )
	{
		if ( rule is null || rule[name] is null ) return name == "use" || name == "spawn" || name == "enter";
		return rule[name].GetValue<bool>();
	}

	void Chips( Sandbox.UI.Panel parent, List<string> values, string remove, string add )
	{
		parent.DeleteChildren( true );
		for ( int i = 0; i < values.Count && i < SuperuserAreaRule.MaxItems; i++ )
		{
			var value = values[i];
			var chip = parent.AddChild<Sandbox.UI.Panel>( "area-entry" );
			SuperuserText.Clip( chip.AddChild( new Sandbox.UI.Label( value ) ) ).AddClass( "area-entry-text" );
			System.Action drop = () => { Send( remove, value, add + " " + value ); };
			chip.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Take off" ), "", drop ) );
		}
	}

	static void Fill( SuperuserDropdown dropdown, string prompt, List<string> choices, List<string> taken )
	{
		dropdown.ClearChoices();
		dropdown.Add( "", SuperuserLocale.Text( prompt ) );
		for ( int i = 0; i < choices.Count; i++ )
			if ( !taken.Contains( choices[i] ) ) dropdown.Add( choices[i], choices[i] );
		dropdown.Set( "", false );
	}

	static string Text( JsonObject json, string name, string fallback )
	{
		var value = SuperuserMenuHostRows.Text( json, name );
		return value == "" ? fallback : value;
	}

	static List<string> Texts( JsonObject json, string name )
	{
		var values = new List<string>();
		var array = json is null ? null : json[name] as JsonArray;
		for ( int i = 0; array is not null && i < array.Count && i < SuperuserAreaRule.MaxItems; i++ ) values.Add( array[i].GetValue<string>() );
		return values;
	}
}
