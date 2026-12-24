/// <summary>Collect the bounded hierarchy in host order. Never mix pages from different revisions.</summary>
public sealed class SuperuserRanksView : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	Sandbox.UI.Panel _list;
	SuperuserButton _create;
	SuperuserTextField _search;
	string _typed = "";
	SuperuserRanksDetail _detail;
	SuperuserStatusMark _status;
	SuperuserMenuQuery _query = SuperuserRanksRules.Query( "ranks", "", "", 0 );
	List<SuperuserMenuPage> _pages = new List<SuperuserMenuPage>();
	Dictionary<string, SuperuserButton> _buttons = new Dictionary<string, SuperuserButton>();
	SuperuserButton _reveal;
	string _selected = "";
	string _wanted = "";
	int _version = -1;
	int _latest = -1;
	int _access = -1;

	public SuperuserRanksView( SuperuserRanksContext context )
	{
		_context = context;
		AddClass( "ranks-view" );
		var rail = AddChild<Sandbox.UI.Panel>( "ranks-side" );
		System.Action create = () => SuperuserRanksNew.Open( this, _context, "" );
		_create = rail.AddChild( new SuperuserButton( SuperuserLocale.Text( "New Rank" ), "secondary", create ) );
		_create.AddClass( "rank-create hidden" );
		_create.LeadingIcon( "add" );
		SUNetGate.Over( _create, context.Data, "group" );
		_search = SuperuserSearchInput.Plain( rail, SuperuserLocale.Text( "Find rank by name or ID" ), "", SuperuserKey.MaximumLength );
		_search.AddClass( "role-filter" );
		var labels = rail.AddChild<Sandbox.UI.Panel>( "rank-column-labels" );
		SuperuserSectionHeader.Add( labels, SuperuserLocale.Text( "Ranks" ) );
		SuperuserSectionHeader.Add( labels, SuperuserLocale.Text( "Level" ) );
		SuperuserSectionHeader.Add( labels, SuperuserLocale.Text( "Users" ) );
		_status = SuperuserEmptyState.Add( rail, "" );
		_status.Loading( true );
		_list = rail.AddChild<Sandbox.UI.Panel>( "rank-hierarchy superuser-scroll" );
		_list.CanDragScroll = false;
		_detail = AddChild( new SuperuserRanksDetail( context ) );
		_detail.AddClass( "hidden" );
	}

	void Refresh()
	{
		var data = _context.Data;
		if ( _access != data.ViewerVersion )
		{
			_access = data.ViewerVersion;
			_latest = -1;
			_detail.TakeIn( null );
			_create.AddClass( "hidden" );
			_list.AddClass( "hidden" );
		}
		_pages.Clear();
		var stamp = 0;
		var count = 1;
		for ( int i = 0; i < count && i * SuperuserMenuPage.PageSize < SuperuserRanksRules.MostRanks; i++ )
		{
			_query.Page = i;
			var page = data.Page( _query );
			if ( page.State == "failed" )
			{
				_status.Loading( false );
				_status.Text = page.Problem;
				_status.RemoveClass( "hidden" );
				return;
			}
			if ( page.State != "ok" || (i > 0 && page.Version != _pages[0].Version) ) return;
			_pages.Add( page );
			stamp = Math.Max( stamp, page.Stamp );
			count = page.Pages;
		}
		if ( stamp == _latest ) return;
		_reveal = null;
		_latest = stamp;
		var ranks = _context.Ranks;
		var countBefore = ranks.Count;
		var rebuild = countBefore != _buttons.Count;
		var index = 0;
		foreach ( var page in _pages )
			foreach ( var item in page.Items )
			{
				if ( item is not SuperuserMenuRank rank ) continue;
				if ( index == ranks.Count ) { ranks.Add( rank ); rebuild = true; }
				else
				{
					var previous = ranks[index];
					if ( previous.Id != rank.Id || previous.Title != rank.Title || previous.DisplayName != rank.DisplayName
						|| previous.Immunity != rank.Immunity || previous.ColorHex != rank.ColorHex || previous.Members != rank.Members ) rebuild = true;
					ranks[index] = rank;
				}
				index++;
			}
		if ( index < countBefore ) { ranks.RemoveRange( index, countBefore - index ); rebuild = true; }
		_status.Loading( false );
		_status.Text = SuperuserLocale.Text( "No matching ranks" );
		_create.SetClass( "hidden", !SuperuserRanksRules.MayEdit( data ) );
		_create.SetEnabled( _context.Ranks.Count < SuperuserRanksRules.MostRanks, "" );
		_list.RemoveClass( "hidden" );
		if ( !rebuild && _wanted == "" && _buttons.ContainsKey( _selected ) )
		{
			_detail.TakeIn( _context.Find( _selected ) );
			return;
		}
		_buttons.Clear();
		_list.DeleteChildren( true );
		var first = "";
		foreach ( var rank in _context.Ranks )
		{
			if ( first == "" && rank.Id != SuperuserRanksRules.Owner && SuperuserRanksRules.AssignRefusal( data, rank ) == "" ) first = rank.Id;
			AddRole( rank );
		}
		if ( first == "" && _context.Ranks.Count > 0 ) first = _context.Ranks[0].Id;
		var id = _buttons.ContainsKey( _wanted ) ? _wanted : _buttons.ContainsKey( _selected ) ? _selected : first;
		if ( id != "" ) Select( id );
		else _detail.TakeIn( null );
		Filter();
	}

	void AddRole( SuperuserMenuRank rank )
	{
		System.Action choose = () => Pick( rank.Id );
		var button = _list.AddChild( new SuperuserButton( SuperuserRanksRules.Title( rank ), "role-entry", choose ) );
		button.GetChild( 0, false ).AddClass( "role-name superuser-clip" );
		System.Action context = () => { SBPageActions.Context( null, this, "ranks", rank.Id ); };
		button.AddEventListener( "onrightclick", context );
		var swatch = button.AddChild<Sandbox.UI.Panel>( "rank-swatch" );
		SuperuserRanksRules.Swatch( swatch, rank );
		button.SetChildIndex( swatch, 0 );
		button.AddChild( new Sandbox.UI.Label( rank.Immunity.ToString(), "role-level" ) );
		button.AddChild( new Sandbox.UI.Label( rank.Members.ToString(), "role-count" ) );
		_buttons[rank.Id] = button;
	}

	void Filter()
	{
		_typed = _search.Text ?? "";
		var query = _typed.Trim().ToLowerInvariant();
		var matches = 0;
		foreach ( var rank in _context.Ranks )
		{
			var show = query == "" || rank.Id.Contains( query ) || SuperuserRanksRules.Title( rank ).ToLowerInvariant().Contains( query );
			_buttons[rank.Id].SetClass( "hidden", !show );
			if ( show ) matches++;
		}
		_status.SetClass( "hidden", matches != 0 );
		if ( query == "" && _buttons.ContainsKey( _selected ) ) _reveal = _buttons[_selected];
		else { _reveal = null; _list.ScrollOffset = Vector2.Zero; }
	}

	public void Pick( string id )
	{
		if ( !_buttons.ContainsKey( id ) ) { _wanted = id; return; }
		if ( _buttons[id].HasClass( "hidden" ) )
		{
			_search.Text = "";
			Filter();
		}
		Select( id );
	}

	void Select( string id )
	{
		_wanted = "";
		if ( _buttons.ContainsKey( _selected ) ) _buttons[_selected].RemoveClass( "active" );
		if ( _selected != id ) _reveal = _buttons[id];
		_selected = id;
		_buttons[id].AddClass( "active" );
		_detail.TakeIn( _context.Find( id ) );
	}

	public void Pulse()
	{
		var data = _context.Data;
		if ( _version != data.Version() )
		{
			_version = data.Version();
			Refresh();
			if ( _context.Created != "" && _buttons.ContainsKey( _context.Created ) )
			{
				Pick( _context.Created );
				_context.Created = "";
			}
		}
		if ( _typed != (_search.Text ?? "") && _latest >= 0 ) Filter();
		if ( _reveal is not null && _reveal.Box.Rect.Height > 0f )
		{
			_list.ScrollIntoView( _reveal.Box.Rect );
			_reveal = null;
		}
		_detail.Pulse();
	}

	public bool Back()
	{
		if ( _detail.Back() ) return true;
		if ( _typed == "" ) return false;
		_search.Text = "";
		Filter();
		return true;
	}
}
