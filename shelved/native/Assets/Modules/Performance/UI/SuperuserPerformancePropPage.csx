/// <summary>One visible host page. NPC classes are a separate bounded, count-ranked sample, not owner data.</summary>
public sealed class SuperuserPerformancePropPage
{
	public SuperuserMenuQuery Query { get; private set; } = new SuperuserMenuQuery();
	public SuperuserMenuPage Page { get; private set; }
	public Sandbox.UI.Panel Table { get; private set; }
	SuperuserPerformanceProps _view;
	string _kind;
	Sandbox.UI.Panel _list;
	Sandbox.UI.Panel _items;
	Sandbox.UI.Panel _header;
	Sandbox.UI.Panel _props;
	Sandbox.UI.Panel _awake;
	Sandbox.UI.Panel _spawns;
	Sandbox.UI.Panel _classList;
	Sandbox.UI.Label _summary;
	SuperuserStatusMark _empty;
	SuperuserPager _pager;
	SuperuserButton _clearProps;
	SuperuserButton _clearNpcs;
	List<SuperuserPerformancePropRow> _rows = new List<SuperuserPerformancePropRow>();
	List<SuperuserPerformancePropRow> _classes = new List<SuperuserPerformancePropRow>();
	JsonArray _types;
	int _shown;
	int _matched;
	int _stamp;
	bool _profiles;
	bool _clean;
	bool _paused;
	string _problem;
	int _nextThumb;
	float _scroll;
	float _height;

	public SuperuserPerformancePropPage( SuperuserPerformanceProps view, Sandbox.UI.Panel body, string kind, string key )
	{
		_view = view;
		_kind = kind;
		var players = kind == "players";
		Query.List = players ? "propprotection.owners" : "propprotection.models";
		Query.Key = key;
		Table = body.AddChild<Sandbox.UI.Panel>( "performance-props superuser-table dense perf-" + kind );
		if ( kind != "detail" ) Table.StyleSheet.Load( SuperuserPerformanceProps.Styles );
		_header = Table.AddChild<Sandbox.UI.Panel>( "table-header" );
		Column( players ? "Player" : "Model / Class", "grow perf-identity", "" );
		_props = Column( players ? "Props" : "Total", "right perf-number", players ? "props" : "count" );
		_awake = Column( "Awake", "right perf-number", players ? "awake" : "" );
		if ( players )
		{
			_spawns = Column( "Spawns/min", "right perf-rate", "spawns" );
			Column( "Top Model", "grow perf-trailing", "" );
		}
		if ( kind == "models" ) Column( "Owners", "grow perf-trailing", "" );
		_list = Table.AddChild<Sandbox.UI.Panel>( "table-body superuser-scroll" );
		_empty = EmptyState.Add( _list, "" );
		_empty.Clip();
		_items = _list.AddChild<Sandbox.UI.Panel>( "perf-rows" );
		if ( kind == "models" ) _classList = _list.AddChild<Sandbox.UI.Panel>( "perf-rows" );
		_pager = Table.AddChild( new SuperuserPager() );
		System.Action<int> turn = Turn;
		_pager.Changed = turn;
		if ( kind != "detail" )
		{
			var footer = Table.AddChild<Sandbox.UI.Panel>( "perf-footprint-footer" );
			_summary = SuperuserText.Clip( footer.AddChild( new Sandbox.UI.Label( "", "perf-footprint-summary" ) ) );
			System.Action props = () => view.Category( "props", "", "props" );
			_clearProps = footer.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clear All Props" ), "ghost destructive hidden", props ) );
			if ( !players )
			{
				System.Action npcs = () => view.Category( "npcs", "", "NPCs" );
				_clearNpcs = footer.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clear NPCs" ), "ghost destructive hidden", npcs ) );
			}
		}
		Reset();
	}

	Sandbox.UI.Panel Column( string title, string classes, string key )
	{
		var cell = _header.AddChild<Sandbox.UI.Panel>( "header-cell " + classes );
		cell.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( title ), "header-title" ) );
		if ( key == "" ) return cell;
		SuperuserIcons.Add( cell, "chevron-down" ).AddClass( "sort-mark" );
		cell.AddClass( "descending" );
		if ( key == "count" ) return cell;
		cell.AddClass( "sortable" );
		System.Action sort = () =>
		{
			if ( _paused || Query.Key == key ) return;
			Query.Key = key;
			Turn( 0 );
		};
		cell.AddEventListener( "onclick", sort );
		return cell;
	}

	void Turn( int page )
	{
		Query.Page = page;
		_view.Changed( this );
	}

	public void Reset()
	{
		_props.SetClass( "sorted", _kind != "players" || Query.Key == "props" );
		_awake.SetClass( "sorted", Query.Key == "awake" );
		if ( _spawns is not null ) _spawns.SetClass( "sorted", Query.Key == "spawns" );
		_list.ScrollOffset = Vector2.Zero;
		Page = null;
		_problem = null;
		Render( "", false, false, null, 0 );
	}

	public bool Current( SuperuserMenuData data ) => Page is not null && !Page.Stale && Page.Stamp == _stamp && Page.State != "failed"
		&& Page.Problem == "" && Query.Same( Page.Query ) && data.Pages().Contains( Page ) && (_paused || RealTime.Now - Page.AnsweredAt <= 6f);

	public JsonObject Find( SuperuserMenuData data, string target, string token )
	{
		if ( !Current( data ) ) return null;
		foreach ( var entry in Page.Items )
		{
			var item = entry as JsonObject;
			if ( _kind == "players" ? item["id"].ToString() == target : item["model"].ToString() == target && item["token"].ToString() == token ) return item;
		}
		return null;
	}

	public void Refresh( SuperuserMenuData data, string reason, bool paused, bool profiles, bool clean, JsonArray classes, int npcCount )
	{
		var page = reason != "" ? null : paused ? Page : data.Page( Query );
		if ( paused && page is not null && !Current( data ) ) page = null;
		if ( !paused && page is not null )
		{
			var age = RealTime.Now - page.AnsweredAt;
			var failed = page.State == "failed" || page.Problem != "";
			if ( page.State != "pending" && age >= 2f )
			{
				page.State = "pending";
				page.Sent = false;
			}
			if ( failed || (page.Stamp > 0 && age > 6f) )
			{
				reason = page.Problem != "" ? page.Problem : SuperuserLocale.Text( "Host not responding" );
				page = null;
			}
			else if ( page.Stamp == 0 ) page = null;
			else if ( Query.Page >= page.Pages ) { Turn( page.Pages - 1 ); return; }
		}
		if ( reason == "" && page is null ) reason = SuperuserLocale.Text( paused ? "Resume live updates to load this page" : "Waiting for host" );
		if ( paused != _paused )
		{
			_paused = paused;
			Table.SetClass( "perf-paused", paused );
		}
		Page = page;
		Render( reason, profiles, clean, classes, npcCount );
	}

	void Render( string reason, bool profiles, bool clean, JsonArray types, int npcCount )
	{
		var stamp = Page is null ? 0 : Page.Stamp;
		var actions = _clean != clean || _profiles != profiles;
		var rows = stamp != _stamp || actions;
		var classes = _kind == "models" && (_types != types || _clean != clean);
		if ( !rows && !classes && _problem == reason ) return;
		_clean = clean;
		_profiles = profiles;
		_stamp = stamp;
		_problem = reason;
		if ( rows )
		{
			var count = Page is null ? 0 : Page.Items.Count;
			for ( int i = 0; i < count; i++ )
			{
				if ( i == _rows.Count ) _rows.Add( _items.AddChild( new SuperuserPerformancePropRow( _view, _kind, i ) ) );
				_rows[i].Show( Page.Items[i] as JsonObject, profiles, clean );
			}
			for ( int i = count; i < _shown; i++ ) _rows[i].Clear();
			_shown = count;
			_nextThumb = 0;
		}
		if ( classes ) BindClasses( types );
		_pager.Set( Query.Page, Page is null ? 1 : Page.Pages );
		var empty = reason;
		if ( empty == "" && _shown == 0 && _matched == 0 )
		{
			if ( Query.Search != "" ) empty = SuperuserLocale.Text( _kind == "players" ? "No matching players" : "No matching models or classes" );
			else empty = SuperuserLocale.Text( _kind == "players" ? "No player-owned props or recent spawns" : "No models or classes" );
		}
		_empty.SetClass( "hidden", empty == "" );
		_empty.Text = empty;
		if ( _summary is null ) return;
		_clearProps.SetClass( "hidden", !clean || Page is null );
		var total = Page is null ? "" : SuperuserLocale.Format( _kind == "players" ? "Players: {0}" : "Models: {0}", Page.Count.ToString(), null, null );
		if ( _clearNpcs is not null )
		{
			_clearNpcs.SetClass( "hidden", !clean || types is null || npcCount == 0 );
			if ( types is not null ) total += (total == "" ? "" : "   ·   ") + SuperuserLocale.Format( "NPCs: {0}  /  Top 20 classes", npcCount.ToString(), null, null );
		}
		if ( _summary.Text != total ) _summary.Text = total;
		_summary.Parent.SetClass( "hidden", total == "" );
	}

	// Only page one carries the class sample. Owner page counts and model cleanup tokens stay host-defined.
	void BindClasses( JsonArray types )
	{
		_types = types;
		var count = 0;
		if ( Query.Page == 0 && types is not null )
		{
			var lower = Query.Search.ToLowerInvariant();
			var all = lower == "" || lower == "npc" || lower == "npcs";
			for ( int i = 0; i < types.Count && i < SuperuserMenuPage.PageSize; i++ )
			{
				var item = types[i] as JsonObject;
				var source = SuperuserMenuHostRows.Text( item, "source" );
				if ( source == "" || (!all && !source.ToLowerInvariant().Contains( lower )) ) continue;
				if ( count == _classes.Count ) _classes.Add( _classList.AddChild( new SuperuserPerformancePropRow( _view, "npc", count ) ) );
				_classes[count].Show( item, false, _clean );
				count++;
			}
		}
		for ( int i = count; i < _matched; i++ ) _classes[i].Clear();
		_matched = count;
		_classList.SetClass( "hidden", count == 0 );
	}

	public bool HasClass( JsonArray types, string source )
	{
		if ( _types != types || source == "" ) return false;
		for ( int i = 0; i < _matched; i++ ) if ( _classes[i].Source == source ) return true;
		return false;
	}

	/// <summary>At most one installed thumbnail starts per frame. Only revisit skipped rows after scrolling or resizing.</summary>
	public Task Reveal()
	{
		if ( _shown == 0 ) return null;
		var visible = _list.Box.Rect;
		var scroll = _list.ScrollOffset.y;
		if ( scroll != _scroll || _height != visible.Height )
		{
			_scroll = scroll;
			_height = visible.Height;
			_nextThumb = 0;
		}
		while ( _nextThumb < _shown && visible.Height > 0f )
		{
			var row = _rows[_nextThumb];
			if ( row.Box.Rect.Height <= 0f ) return null;
			_nextThumb++;
			var loading = row.Reveal( visible );
			if ( loading is not null ) return loading;
		}
		return null;
	}
}
