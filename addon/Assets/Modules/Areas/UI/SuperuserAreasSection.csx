/// <summary>
/// Server: the Area Manager, for staff with areas.manage while the module runs. A search over this map's areas (and the
/// older ones every map shares), 20 a page: each row ticks for picking several, shows the outline colour, the name and
/// what it restricts at a glance, and opens the area's own window on a click (<see cref="SuperuserAreasWindow"/>).
/// Picked areas can be switched on or off, given another area's rules, or removed at once. New area asks a name and
/// starts the in-world builder. Every change is an /area command the host checks, saves and audits.
/// </summary>
public sealed class SuperuserAreasSection : SuperuserMenuSection
{
	public const string StyleSheetPath = "Modules/Areas/UI/SuperuserAreas.scss";
	const int PageSize = 20;

	Sandbox.UI.Panel _body;
	SuperuserTextField _search;
	SuperuserTextField _newName;
	Sandbox.UI.Label _count;
	Sandbox.UI.Panel _picked;
	Sandbox.UI.Label _pickedCount;
	SuperuserDropdown _copy;
	Sandbox.UI.Panel _list;
	Sandbox.UI.Label _empty;
	SuperuserPager _pager;
	List<SuperuserAreasRow> _rows = new List<SuperuserAreasRow>();
	HashSet<string> _chosen = new HashSet<string>();
	SuperuserMenuQuery _query = new SuperuserMenuQuery();
	SuperuserMenuQuery _names = new SuperuserMenuQuery();
	int _version = -1;
	string _typed = "";

	public override string Id() => "areas";
	public override string Title() => SuperuserLocale.Text( "Area Manager" );
	public override string Icon() => "frame";
	public override int Order() => 76;
	public override string Permission() => SuperuserAreasModule.Manage;
	public override string Module() => "areas";
	public override float PopWidth() => 820f;
	public override float PopHeight() => 560f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.AddClass( "areas" );
		body.StyleSheet.Load( StyleSheetPath );
		_query.List = SuperuserAreas.ListName;
		_names.List = SuperuserAreasPages.ChoiceList;
		_names.Key = "areas";
		BuildBar( body );
		BuildPicked( body );
		_list = body.AddChild<Sandbox.UI.Panel>( "areas-list" );
		for ( int i = 0; i < PageSize; i++ ) _rows.Add( _list.AddChild( new SuperuserAreasRow( this ) ) );
		_empty = _list.AddChild( new Sandbox.UI.Label( "" ) );
		_empty.AddClass( "areas-empty" );
		_pager = body.AddChild( new SuperuserPager() );
		System.Action<int> turn = page => { _query.Page = page; _version = -1; };
		_pager.Changed = turn;
	}

	void BuildBar( Sandbox.UI.Panel body )
	{
		var bar = body.AddChild<Sandbox.UI.Panel>( "areas-bar" );
		var well = bar.AddChild<Sandbox.UI.Panel>( "superuser-search-field areas-search" );
		SuperuserIcons.Add( well, "search" );
		_search = well.AddChild( new SuperuserTextField() );
		_search.AddClass( "superuser-search" );
		_search.MaxLength = 64;
		_search.Placeholder = SuperuserLocale.Text( "Search areas or rules" );
		_count = SuperuserText.Clip( bar.AddChild( new Sandbox.UI.Label( "" ) ) );
		_count.AddClass( "areas-count" );
		_newName = bar.AddChild( new SuperuserTextField() );
		_newName.AddClass( "superuser-field" );
		_newName.Style.Width = Sandbox.UI.Length.Pixels( 140f );
		_newName.MaxLength = SuperuserAreaVolume.MaxName;
		_newName.Placeholder = SuperuserLocale.Text( "New area name" );
		System.Action create = Create;
		var draw = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "New area" ), "primary", create ) );
		draw.Tooltip = SuperuserLocale.Text( "Draws the area in the world: the menu steps aside until you save or cancel." );
	}

	void BuildPicked( Sandbox.UI.Panel body )
	{
		_picked = body.AddChild<Sandbox.UI.Panel>( "areas-picked hidden" );
		_pickedCount = _picked.AddChild( new Sandbox.UI.Label( "" ) );
		_pickedCount.AddClass( "areas-picked-count" );
		System.Action enable = () => { Bulk( "enable", "disable", "Enabled " ); };
		System.Action disable = () => { Bulk( "disable", "enable", "Disabled " ); };
		_picked.AddChild( new SuperuserButton( SuperuserLocale.Text( "Turn on" ), "secondary", enable ) );
		_picked.AddChild( new SuperuserButton( SuperuserLocale.Text( "Turn off" ), "secondary", disable ) );
		_copy = _picked.AddChild( new SuperuserDropdown() );
		_copy.AddClass( "areas-copy" );
		_copy.Tooltip = SuperuserLocale.Text( "Give the picked areas the rules of another area." );
		System.Action<string> copy = CopyRules;
		_copy.Changed = copy;
		System.Action remove = () => { Bulk( "remove", "", "Removed " ); };
		_picked.AddChild( new SuperuserButton( SuperuserLocale.Text( "Remove" ), "destructive", remove ) );
		System.Action clear = () => { _chosen.Clear(); _version = -1; };
		_picked.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clear" ), "ghost", clear ) );
	}

	void Create()
	{
		var name = (_newName.Text ?? "").Trim().ToLowerInvariant();
		if ( name == "" ) return;
		SuperuserMenuSections.Change( _body, "area edit " + name, "", "" );
		_newName.Text = "";
	}

	void Bulk( string action, string undo, string done )
	{
		if ( _chosen.Count == 0 ) return;
		var names = string.Join( " ", _chosen.OrderBy( name => name ) );
		SuperuserMenuSections.Change( _body, "area " + action + " " + names, done + _chosen.Count + " areas", undo == "" ? "" : "area " + undo + " " + names );
		if ( action == "remove" ) _chosen.Clear();
		_version = -1;
	}

	void CopyRules( string from )
	{
		if ( from == "" || _chosen.Count == 0 ) return;
		var names = string.Join( ",", _chosen.Where( name => name != from ).OrderBy( name => name ) );
		if ( names != "" ) SuperuserMenuSections.Change( _body, "area copy " + from + " " + names, "Copied the rules of " + from, "" );
		_copy.Set( "", false );
	}

	/// <summary>A row's tick was clicked: the area is picked or let go.</summary>
	public void Pick( string name )
	{
		if ( !_chosen.Remove( name ) ) _chosen.Add( name );
		_version = -1;
	}

	public bool IsPicked( string name ) => _chosen.Contains( name );

	/// <summary>A row was clicked: the area's window opens (or comes to the front).</summary>
	public void OpenArea( string name )
	{
		if ( _body is not null && name != "" ) SuperuserAreasWindow.Open( _body, name );
	}

	public override void Open( string key )
	{
		OpenArea( key ?? "" );
	}

	public override void Shown()
	{
		_version = -1;
	}

	public override bool Back()
	{
		if ( (_search.Text ?? "") == "" ) return false;
		_search.Text = "";
		return true;
	}

	public override void Update()
	{
		if ( _body is null ) return;
		var typed = (_search.Text ?? "").Trim();
		if ( typed != _typed )
		{
			_typed = typed;
			_query.Search = typed;
			_query.Page = 0;
			_version = -1;
		}
		var data = SuperuserMenuSections.Data( _body );
		if ( data.Version() == _version ) return;
		_version = data.Version();
		Show( data.Page( _query ) );
		Names( data.Page( _names ) );
	}

	void Show( SuperuserMenuPage page )
	{
		var shown = 0;
		for ( int i = 0; i < _rows.Count; i++ )
		{
			var item = page is null || i >= page.Items.Count ? null : page.Items[i] as JsonObject;
			_rows[i].Show( item, i % 2 == 1 );
			if ( item is not null ) shown++;
		}
		var count = page is null ? 0 : page.Count;
		_count.Text = page is null || page.State == "pending" ? SuperuserLocale.Text( "Loading..." ) : count + " " + SuperuserLocale.Text( count == 1 ? "area" : "areas" );
		_empty.Text = page is null || page.State == "pending" ? "" : _typed != "" ? SuperuserLocale.Text( "No matching areas." )
			: SuperuserLocale.Text( "No areas on this map. Give a name and choose New area to draw one." );
		_empty.SetClass( "hidden", shown > 0 );
		_pager.Set( _query.Page, Math.Max( 1, (count + PageSize - 1) / PageSize ) );
		_picked.SetClass( "hidden", _chosen.Count == 0 );
		_pickedCount.Text = _chosen.Count + " " + SuperuserLocale.Text( "picked" );
	}

	void Names( SuperuserMenuPage page )
	{
		_copy.ClearChoices();
		_copy.Add( "", SuperuserLocale.Text( "Copy rules from..." ) );
		for ( int i = 0; page is not null && i < page.Items.Count; i++ )
		{
			var item = page.Items[i] as JsonObject;
			var id = SuperuserMenuHostRows.Text( item, "id" );
			if ( id != "" ) _copy.Add( id, id );
		}
		_copy.Set( "", false );
	}
}
