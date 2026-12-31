/// <summary>Only the authenticated registry role opens this view. One query and one selection per visible page.</summary>
public sealed class SBRegistryModeration : Sandbox.UI.Panel
{
	public const string Sheet = "/Code/UI/SBreen/SBRegistryModeration.scss";
	SBRegistry _owner;
	SuperuserSegmented _tabs;
	Sandbox.UI.Panel _tools;
	Sandbox.UI.Panel _content;
	SuperuserTextField _search;
	Dictionary<string, SuperuserButton> _filters = new Dictionary<string, SuperuserButton>();
	SuperuserPager _pager;
	SBRegistryReview _review;
	string _view = "";
	string _typed = "";
	string _filter = "all";
	float _due;
	int _page;
	List<string> _auditCursors = new List<string>();
	bool _narrow;

	public SBRegistryModeration( SBRegistry owner )
	{
		_owner = owner;
		AddClass( "registry-moderation" );
		var nav = AddChild<Sandbox.UI.Panel>( "ui-nav" );
		System.Action back = owner.Browse;
		nav.AddChild( new SuperuserIconButton( "arrow-left", "Back to Registry", "Esc", back ) );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Add( "queue", "Queue", "", "" );
		if ( owner.CanApprove ) _tabs.Add( "submissions", "Submissions", "", "" );
		_tabs.Add( "modules", "Modules", "", "" );
		_tabs.Add( "users", "Users & Bans", "", "" );
		_tabs.Add( "audit", owner.Admin ? "Audit Log & Staff" : "Audit Log", "", "" );
		System.Action<string> choose = Select;
		_tabs.Changed = choose;
		SuperuserStatusBadge.Add( nav, owner.Admin ? "Admin" : "Moderator", "muted" ).AddClass( "mod-viewer" );
		System.Action reload = Refresh;
		nav.AddChild( new SuperuserIconButton( "reset", "Refresh", "", reload ) );
		_tools = AddChild<Sandbox.UI.Panel>( "mod-tools" );
		_content = AddChild<Sandbox.UI.Panel>( "mod-column" );
		_pager = AddChild( new SuperuserPager() );
		System.Action<int> turn = Load;
		_pager.Changed = turn;
	}

	public void Select( string view )
	{
		if ( _owner.DialogOpen || !_owner.Staff || view == "staff" && !_owner.Admin || view == "submissions" && !_owner.CanApprove ) return;
		if ( _search is not null ) _search.Blur();
		_search = null;
		_view = view;
		_tabs.Set( view == "staff" ? "audit" : view, false );
		_tools.DeleteChildren( true );
		_filters.Clear();
		_filter = "all";
		_typed = "";
		if ( view == "queue" ) SuperuserSectionHeader.Add( _tools, "Reports & automatic flags" );
		if ( view == "submissions" ) SuperuserSectionHeader.Add( _tools, "First releases awaiting approval" );
		if ( view == "modules" )
		{
			Search( "Search modules or authors" );
			Filter( "all", "All" );
			Filter( "active", "Active" );
			Filter( "unlisted", "Unlisted" );
			Filter( "deleted", "Deleted" );
			Filter( "verified", "Verified" );
		}
		if ( view == "users" )
		{
			Search( "Username or SteamID64" );
			Filter( "all", "All" );
			Filter( "publish", "Publish Banned" );
			Filter( "full", "Full Banned" );
			System.Action restrict = () => _owner.Change( "ban", "", "" );
			AddButton( "Restrict User", restrict );
		}
		if ( view == "audit" || view == "staff" )
		{
			if ( _owner.Admin )
			{
				System.Action audit = () => Select( "audit" );
				System.Action staff = () => Select( "staff" );
				SuperuserFilterChip.SetActive( SuperuserFilterChip.Add( _tools, "Audit Log", "", audit ), view == "audit" );
				SuperuserFilterChip.SetActive( SuperuserFilterChip.Add( _tools, "Registry Staff", "", staff ), view == "staff" );
			}
			if ( view == "audit" ) Search( "Search actor, action, target or reason" );
			else
			{
				System.Action grant = () => _owner.Change( "role", "", "" );
				AddButton( "Add Staff", grant );
			}
		}
		Load( 0 );
	}

	void AddButton( string label, System.Action click )
	{
		var add = _tools.AddChild( new SuperuserButton( label, "secondary mod-add", click ) );
		add.LeadingIcon( "add" );
	}

	void Filter( string key, string label )
	{
		System.Action select = () =>
		{
			if ( key == _filter ) return;
			SuperuserFilterChip.SetActive( _filters[_filter], false );
			_filter = key;
			SuperuserFilterChip.SetActive( _filters[key], true );
			Load( 0 );
		};
		_filters[key] = SuperuserFilterChip.Add( _tools, label, "", select );
		SuperuserFilterChip.SetActive( _filters[key], key == _filter );
	}

	void Search( string hint )
	{
		_search = SuperuserSearchInput.Plain( _tools, hint, "", 64 );
		_search.AddClass( "ui-page-search" );
		System.Func<string, bool> enter = key =>
		{
			if ( key != "enter" && key != "pad_enter" ) return false;
			Load( 0 );
			return true;
		};
		_search.Keys = enter;
	}

	public bool Back()
	{
		if ( _review is not null && _review.Back() ) return true;
		if ( _view == "staff" ) { Select( "audit" ); return true; }
		return false;
	}

	public void Refresh() => Load( _page );

	void ClearPage()
	{
		_owner.CancelRead();
		if ( _review is not null ) SuperuserMenuSections.ReleaseKeys( _review );
		_review = null;
		_content.DeleteChildren( true );
		_pager.AddClass( "hidden" );
	}

	public void Load( int page )
	{
		if ( _owner.DialogOpen || !_owner.Staff ) return;
		ClearPage();
		_page = page;
		_due = 0;
		var query = SBRegistryAction.Request( _view, "" );
		if ( page == 0 ) _auditCursors.Clear();
		if ( _view == "audit" && page > 0 && page <= _auditCursors.Count ) query["cursor"] = JsonValue.Create( _auditCursors[page - 1] );
		else query["page"] = JsonValue.Create( page );
		if ( _search is not null )
		{
			_typed = _search.Text ?? "";
			query["search"] = JsonValue.Create( _typed.Trim() );
		}
		if ( _filters.Count > 0 ) query["filter"] = JsonValue.Create( _filter );
		SuperuserEmptyState.Add( _content, "Loading…" ).Loading( true );
		System.Action<JsonObject> reply = Display;
		_owner.ModRequest( query, false, reply );
	}

	string Empty()
	{
		if ( _view == "queue" ) return "No reports or automatic flags to review.";
		if ( _view == "submissions" ) return "No first releases awaiting approval.";
		if ( _view == "users" ) return _typed.Trim() == "" ? "No active restrictions." : "No matching users.";
		if ( _view == "staff" ) return "No registry staff found.";
		return _view == "modules" ? "No matching modules." : "No matching audit entries.";
	}

	public static void Error( Sandbox.UI.Panel parent, JsonObject reply, System.Action retry )
	{
		SBRegistryRow.Plain( parent, "mod-copy mod-error", SuperuserMenuHostRows.Text( reply, "error" ) );
		SuperuserEmptyState.Action( parent, "Retry", retry );
	}

	void Display( JsonObject reply )
	{
		_content.DeleteChildren( true );
		if ( !SuperuserMenuHostRows.Bool( reply, "ok" ) )
		{
			System.Action retry = Refresh;
			Error( _content, reply, retry );
			return;
		}
		var rows = reply["rows"] as JsonArray;
		if ( rows.Count == 0 )
		{
			if ( _page > 0 ) { Load( 0 ); return; }
			SuperuserEmptyState.Add( _content, Empty() );
			return;
		}
		var more = SuperuserMenuHostRows.Bool( reply, "more" );
		if ( _view == "audit" )
		{
			while ( _auditCursors.Count > _page ) _auditCursors.RemoveAt( _auditCursors.Count - 1 );
			var cursor = SuperuserMenuHostRows.Text( reply, "cursor" );
			if ( cursor != "" && _page == _auditCursors.Count ) _auditCursors.Add( cursor );
		}
		_pager.Set( _page, _page + (more ? 2 : 1) );
		_pager.SetClass( "hidden", _page == 0 && !more );
		if ( _view == "modules" || _view == "queue" || _view == "submissions" )
			_review = _content.AddChild( new SBRegistryReview( _owner, rows, _view ) );
		else _content.AddChild( new SBRegistryAccounts( _owner, rows, _view, _typed.Trim() != "" ) );
	}

	public override void Tick()
	{
		base.Tick();
		var narrow = Box.Rect.Width * ScaleFromScreen < 720f;
		if ( _narrow != narrow ) { _narrow = narrow; SetClass( "mod-narrow", narrow ); }
		if ( _search is null || _owner.DialogOpen ) return;
		var current = _search.Text ?? "";
		if ( current != _typed )
		{
			if ( _due == 0 ) ClearPage();
			_typed = current;
			_due = RealTime.Now + 0.32f;
		}
		if ( _due > 0 && RealTime.Now >= _due ) Load( 0 );
	}

	public static Sandbox.UI.Panel Row( Sandbox.UI.Panel body, int index, System.Action click )
	{
		var row = body.AddChild<Sandbox.UI.Panel>( "table-row" );
		row.SetClass( "alt", index % 2 == 1 );
		row.AddEventListener( "onclick", click );
		return row;
	}

	public static void Words( Sandbox.UI.Panel parent, string name, string detail )
	{
		var words = parent.AddChild<Sandbox.UI.Panel>( "mod-words" );
		SuperuserText.Clip( SBRegistryRow.Plain( words, "mod-name", name ) );
		SuperuserText.Clip( SBRegistryRow.Plain( words, "mod-sub", detail ) );
	}

	public static void Header( Sandbox.UI.Panel row, string kind, string text )
	{
		SBRegistryRow.Plain( row.AddChild<Sandbox.UI.Panel>( "header-cell " + kind ), "header-title", text );
	}
}
