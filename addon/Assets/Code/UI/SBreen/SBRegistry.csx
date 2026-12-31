/// <summary>Fetch the selected bundle for source and capability checks, and local files only for a diff.</summary>
public sealed class SBRegistry : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _list;
	Sandbox.UI.Panel _warnings;
	Sandbox.UI.Panel _bar;
	Sandbox.UI.Panel _ban;
	Sandbox.UI.Label _banText;
	SuperuserButton _checkAccess;
	bool _offline;
	double _retryAt;
	SuperuserButton _shield;
	SuperuserContextMenu _menu;
	SBRegistryModeration _moderation;
	SBRegistryAction _form;
	System.Action<JsonObject> _modReply;
	bool _changing;
	bool _unlisted;
	string _role = "";
	public bool Staff => _role == "admin" || _role == "moderator";
	public bool Admin => _role == "admin";
	public bool CanApprove { get; private set; }
	public bool PublicCatalog { get; private set; }
	public bool DialogOpen => _form is not null;
	public bool Pending => _op != "";
	SuperuserTextField _search;
	SuperuserButton _verified;
	SuperuserButton _favorites;
	SuperuserButton _signIn;
	SBSteamAccount _steam;
	int _accountRevision;
	Sandbox.UI.Label _favoriteIcon;
	SuperuserButton _clear;
	SuperuserDropdown _categories;
	SuperuserRowFill _fill = new SuperuserRowFill();
	Sandbox.UI.Panel _body;
	SuperuserStatusMark _empty;
	SuperuserButton _retry;
	SuperuserPager _pager;
	List<SBRegistryRow> _rows = new List<SBRegistryRow>();
	Dictionary<string, JsonObject> _index = new Dictionary<string, JsonObject>();
	List<string> _features;
	List<string> _pins;
	public SBRegistryEntry Listing { get; private set; }
	public JsonObject Stats;
	bool _visit;
	Sandbox.UI.Panel _drawer;
	SBRegistryDetail _detail;
	string _typed = "";
	string _category = "";
	Sandbox.UI.Panel _profile;
	Sandbox.UI.Label _author;
	SuperuserChip _trust;
	string _publisher = "";
	string _previousSearch;
	string _previousCategory;
	bool _previousVerified;
	bool _previousFavorites;
	int _previousPage;
	string _target = "";
	bool _onlyVerified;
	bool _onlyFavorites;
	int _page;
	float _due;
	bool _open;
	bool _indexed;
	string _query = "";
	string _op = "";
	string _payload = "";
	bool _busy;
	int _ticket;

	public SBRegistry()
	{
		AddClass( "sb-registry" );
		StyleSheet.Load( "/Code/UI/SBreen/SBRegistry.scss" );
		StyleSheet.Load( SBRegistryModeration.Sheet );
		var list = AddChild<Sandbox.UI.Panel>( "players-list modules-list registry-list" );
		_list = list;
		_profile = list.AddChild<Sandbox.UI.Panel>( "registry-profile hidden" );
		System.Action back = BackToRegistry;
		var previous = _profile.AddChild( new SuperuserButton( SuperuserLocale.Text( "Back" ), "ghost module-link ui-compact", back ) );
		previous.LeadingIcon( "arrow-left" );
		SuperuserIcons.Add( _profile, "person" );
		_author = SuperuserText.Clip( SBRegistryRow.Plain( _profile, "registry-profile-title", "" ) );
		_trust = SuperuserStatusBadge.Add( _profile, "", "" );
		var bar = list.AddChild<Sandbox.UI.Panel>( "players-bar" );
		_bar = bar;
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Search modules or authors" ), "", 64 );
		_search.AddClass( "ui-page-search" );
		System.Func<string, bool> enter = key =>
		{
			if ( key != "enter" && key != "pad_enter" ) return false;
			Ask( 0 );
			return true;
		};
		_search.Keys = enter;
		_categories = bar.AddChild( new SuperuserDropdown() );
		_categories.AddClass( "ui-page-filter" );
		_categories.Add( "", SuperuserLocale.Text( "All categories" ) );
		_categories.Add( "moderation", SuperuserLocale.Text( "Moderation" ) );
		_categories.Add( "gameplay", SuperuserLocale.Text( "Gameplay" ) );
		_categories.Add( "utility", SuperuserLocale.Text( "Utility" ) );
		_categories.Add( "ui", SuperuserLocale.Text( "UI" ) );
		System.Action<string> narrow = category => { _category = category; Ask( 0 ); };
		_categories.Changed = narrow;
		System.Action verify = () => { _onlyVerified = !_onlyVerified; Ask( 0 ); };
		_verified = SuperuserFilterChip.Add( bar, SuperuserLocale.Text( "Verified" ), "", verify );
		System.Action favorites = () => { _onlyFavorites = !_onlyFavorites; SuperuserMotion.Pulse( _favorites, _onlyFavorites ); Ask( 0 ); };
		_favorites = SuperuserFilterChip.Add( bar, SuperuserLocale.Text( "Favorites" ), "", favorites );
		_favorites.AddClass( "registry-favorites" );
		_favoriteIcon = _favorites.LeadingIcon( "star" );
		_signIn = SBSteamAccount.Button( bar );
		System.Action clear = Clear;
		_clear = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clear filters" ), "ghost hidden", clear ) );
		System.Action refresh = () =>
		{
			if ( _op != "" || _drawer is not null ) return;
			_indexed = false;
			Retry();
		};
		SuperuserModulesParts.Link( bar, SuperuserLocale.Text( "Refresh" ), "reset", refresh ).RemoveClass( "ui-compact" );
		_warnings = list.AddChild<Sandbox.UI.Panel>( "registry-warnings superuser-scroll hidden" );
		_warnings.CanDragScroll = false;
		var table = list.AddChild<Sandbox.UI.Panel>( "superuser-table dense modules-table registry-table" );
		var header = table.AddChild<Sandbox.UI.Panel>( "table-header" );
		Header( header, "Module", "modules-named" );
		Header( header, "Category / Author", "modules-origin" );
		Header( header, "Publisher", "registry-trust" );
		Header( header, "Rating", "registry-rating" );
		Header( header, "Version status", "registry-state" );
		_body = table.AddChild<Sandbox.UI.Panel>( "table-body superuser-scroll" );
		_empty = SuperuserEmptyState.Add( _body, "" );
		SBRegistryRow.SetPlain( _empty.GetChild( 0, false ) as Sandbox.UI.Label, "" );
		System.Action again = Retry;
		_retry = SuperuserEmptyState.Action( _empty, SuperuserLocale.Text( "Retry" ), again );
		_pager = table.AddChild( new SuperuserPager() );
		System.Action<int> turn = Ask;
		_pager.Changed = turn;
	}

	static void Header( Sandbox.UI.Panel parent, string name, string kind )
	{
		parent.AddChild<Sandbox.UI.Panel>( "header-cell " + kind ).AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( name ), "header-title" ) );
	}

	void Account( SBSteamAccount steam )
	{
		_steam = steam;
		_accountRevision = steam is null ? 0 : steam.Revision;
		PublicCatalog = steam is null || steam.PublicHost && !steam.SignedIn;
		_signIn.SetClass( "hidden", steam is null || !PublicCatalog );
		_favorites.SetClass( "hidden", PublicCatalog );
		if ( steam is not null && PublicCatalog ) { _onlyFavorites = false; _previousFavorites = false; }
	}

	public void Open( string id )
	{
		if ( !SBClient.Allowed( this ) ) { Close(); return; }
		if ( _open && string.IsNullOrEmpty( id ) ) return;
		_open = true;
		Account( null );
		RemoveClass( "hidden" );
		ClearViews();
		Access( "" );
		_target = SuperuserKey.IsValid( id ) ? id : "";
		if ( _target != "" )
		{
			_search.Text = _target;
			_publisher = "";
			_page = 0;
			_onlyVerified = false;
			_onlyFavorites = false;
			_category = "";
		}
		_indexed = false;
		Retry();
	}

	public void Close()
	{
		_open = false;
		Account( null );
		AddClass( "hidden" );
		ClearViews();
		ClearBan();
		Access( "" );
		_index.Clear();
		Warnings();
		_indexed = false;
		_query = "";
		_due = 0;
	}

	public bool Back()
	{
		if ( _form is not null ) { if ( !_changing ) _form.Close(); return true; }
		if ( _moderation is not null )
		{
			if ( !_moderation.Back() ) Browse();
			return true;
		}
		if ( _ban is not null ) return false;
		if ( _drawer is not null ) { Dismiss(); return true; }
		if ( _publisher != "" ) { BackToRegistry(); return true; }
		if ( !Filtered() ) return false;
		Clear();
		return true;
	}

	public void Profile( SBRegistryEntry entry )
	{
		if ( !_open || Writing() || entry.Publisher == "" || !SBClient.Allowed( this ) ) return;
		if ( _drawer is not null ) Dismiss();
		if ( _publisher == entry.Publisher ) return;
		if ( _publisher == "" )
		{
			_previousSearch = _search.Text ?? "";
			_previousCategory = _category;
			_previousVerified = _onlyVerified;
			_previousFavorites = _onlyFavorites;
			_previousPage = _page;
		}
		_target = "";
		_search.Blur();
		_search.Text = "";
		_category = "";
		_onlyVerified = false;
		_onlyFavorites = false;
		_publisher = entry.Publisher;
		_author.Text = SuperuserLocale.Text( "Modules by" ) + " " + (entry.Author == "" ? entry.Publisher : entry.Author);
		_trust.Set( SuperuserLocale.Text( entry.Verified ? "Verified" : "Community" ), entry.Verified ? "ok" : "muted" );
		Ask( 0 );
	}

	void BackToRegistry()
	{
		if ( _publisher == "" || _drawer is not null ) return;
		_publisher = "";
		_search.Text = _previousSearch;
		_category = _previousCategory;
		_onlyVerified = _previousVerified;
		_onlyFavorites = _previousFavorites;
		Ask( _previousPage );
	}

	bool Filtered() => _publisher != "" || _onlyVerified || _onlyFavorites || _category != "" || !string.IsNullOrWhiteSpace( _search.Text );

	void Clear()
	{
		_target = "";
		_publisher = "";
		_search.Text = "";
		_category = "";
		_onlyVerified = false;
		_onlyFavorites = false;
		Ask( 0 );
	}

	void Retry()
	{
		_query = "";
		if ( _offline ) ClearBan();
		if ( _ban is not null ) _checkAccess.SetEnabled( false, "" );
		if ( !_indexed )
		{
			Empty( "Loading…", true, false );
			Queue( "projects", "{\"index\":true}" );
		}
		Ask( _page );
	}

	void Ask( int page )
	{
		_due = 0;
		_typed = _search.Text ?? "";
		_page = page;
		_profile.SetClass( "hidden", _publisher == "" );
		SuperuserFilterChip.SetActive( _verified, _onlyVerified );
		SuperuserFilterChip.SetActive( _favorites, _onlyFavorites );
		SuperuserIcons.Set( _favoriteIcon, _onlyFavorites ? "star-filled" : "star" );
		if ( _categories.Value != _category ) _categories.Set( _category, false );
		_clear.SetClass( "hidden", !Filtered() );
		if ( !_indexed || !_open ) return;
		var query = new JsonObject();
		query["search"] = JsonValue.Create( _typed.Trim() );
		query["verified"] = JsonValue.Create( _onlyVerified );
		if ( _onlyFavorites ) query["favorites"] = JsonValue.Create( true );
		query["category"] = JsonValue.Create( _category );
		if ( _publisher != "" ) query["publisher"] = JsonValue.Create( _publisher );
		query["page"] = JsonValue.Create( page );
		var json = query.ToJsonString();
		if ( _query == json ) return;
		_query = json;
		Empty( "Loading…", true, false );
		Queue( "registry.list", json );
	}

	void Empty( string text, bool loading, bool failed )
	{
		foreach ( var row in _rows ) row.AddClass( "hidden" );
		_pager.AddClass( "hidden" );
		_empty.RemoveClass( "hidden" );
		_empty.Loading( loading );
		_empty.SetClass( "error", failed );
		_empty.Text = failed ? text : SuperuserLocale.Text( text );
		_retry.SetClass( "hidden", !failed );
	}

	void ClearBan()
	{
		if ( _ban is null ) return;
		_ban.Delete( true );
		_ban = null;
		_offline = false;
		_retryAt = 0;
		_banText = null;
		_checkAccess = null;
		_list.RemoveClass( "hidden" );
	}

	void Show( JsonObject reply )
	{
		ClearBan();
		Access( SuperuserMenuHostRows.Text( reply, "role" ), SuperuserMenuHostRows.Bool( reply, "canApprove" ) );
		var count = reply["count"].GetValue<int>();
		var pages = Math.Max( 1, (count + SBRegistryWire.PageSize - 1) / SBRegistryWire.PageSize );
		if ( _page >= pages ) { Ask( pages - 1 ); return; }
		var items = SuperuserJson.Array( reply, "items", SBRegistryWire.PageSize, "registry" );
		if ( items.Count == 0 ) { Empty( Filtered() ? "No matching modules" : "No modules published yet", false, false ); return; }
		_empty.Loading( false );
		_empty.AddClass( "hidden" );
		_body.ScrollOffset = Vector2.Zero;
		_pager.Set( _page, pages );
		_pager.SetClass( "hidden", pages <= 1 );
		SBRegistryEntry selected = null;
		for ( var i = 0; i < items.Count; i++ )
		{
			var entry = new SBRegistryEntry( SuperuserJson.Item( items, i, "registry" ) );
			if ( i == _rows.Count ) _rows.Add( _body.AddChild( new SBRegistryRow( this, i ) ) );
			_rows[i].Bind( entry, Installed( entry.Id ) );
			if ( entry.Id == _target ) selected = entry;
		}
		_target = "";
		if ( selected is not null ) Inspect( selected );
	}

	JsonObject Installed( string id ) => _index.ContainsKey( id ) ? _index[id] : null;

 	public string Problem( SBProgram program )
 	{
 		if ( _features is null || _pins is null ) return "";
 		return SBRequirements.Problem( program, _features, _pins, false );
	}

	public void UpdateAccount( JsonObject item )
	{
		if ( item.ContainsKey( "vote" ) )
		{
			Listing.UpdateRating( item );
			foreach ( var row in _rows ) if ( row.Entry == Listing ) row.ShowRating();
		}
		if ( item.ContainsKey( "mine" ) ) Listing.UpdateSubscription( item );
 		if ( !Listing.Analytics ) Stats = null;
	}

	bool Writing() => _changing || _op == "registry.install" || _op == "registry.rate" || _op == "registry.subscribe" || _op == "registry.review" || _op == "registry.helpful";

	void Access( string role, bool canApprove = false )
	{
		_role = role;
		CanApprove = Admin && canApprove;
		if ( Staff && _shield is null )
		{
			System.Action open = Moderate;
			_shield = _bar.AddChild( new SuperuserButton( "Moderation", "secondary registry-shield", open ) );
			_shield.LeadingIcon( "moderation" );
		}
		if ( !Staff && _shield is not null ) { _shield.Delete( true ); _shield = null; }
	}

	void ClosePopups()
	{
		_categories.Close();
		if ( _menu is not null && _menu.IsValid() ) _menu.Close();
		_menu = null;
		if ( _form is not null ) _form.Close();
		_form = null;
	}

	void ClearViews()
	{
		Cancel();
		ClosePopups();
		_search.Blur();
		_due = 0;
		RemoveDrawer( true );
		if ( _moderation is not null )
		{
			SuperuserMenuSections.ReleaseKeys( _moderation );
			_moderation.Delete( true );
			_moderation = null;
		}
		_list.SetClass( "hidden", _ban is not null );
	}

	public override void OnDeleted()
	{
		ClosePopups();
		base.OnDeleted();
	}

	bool Blocked( JsonObject reply )
	{
		var offline = SBClient.Unavailable( reply );
		if ( !offline && !SuperuserMenuHostRows.Bool( reply, "banned" ) ) return false;
		if ( _offline != offline ) ClearBan();
		_offline = offline;
		if ( offline ) _retryAt = RealTime.NowDouble + reply["retryAfter"].GetValue<int>();
		ClearViews();
		Access( "" );
		_list.AddClass( "hidden" );
		_target = "";
		if ( _ban is null )
		{
			_ban = AddChild<Sandbox.UI.Panel>( "registry-blocked superuser-scroll" );
			SuperuserIcons.Add( _ban, offline ? "reset" : "ban" );
			SBRegistryRow.Plain( _ban, "mod-title", offline ? "Registry offline" : "Registry access restricted" );
			_banText = SBRegistryRow.Plain( _ban, "mod-copy", "" );
			System.Action check = Retry;
			_checkAccess = SuperuserEmptyState.Action( _ban, offline ? "Retry" : "Check access", check );
		}
		_banText.Text = SuperuserMenuHostRows.Text( reply, "error" );
		_checkAccess.SetEnabled( !offline, offline ? "Waiting for the connection to recover" : "" );
		return true;
	}

	public void Moderate()
	{
		if ( !_open || !Staff || _drawer is not null || _moderation is not null || !SBClient.Allowed( this ) ) return;
		Cancel();
		_search.Blur();
		_due = 0;
		_list.AddClass( "hidden" );
		_moderation = AddChild( new SBRegistryModeration( this ) );
		_moderation.Select( "queue" );
	}

	public void Browse()
	{
		if ( !_open || Writing() || _ban is not null ) return;
		ClearViews();
		Retry();
	}

	public void RefreshInstalled()
	{
		_indexed = false;
		Browse();
	}

	void Warnings()
	{
		_warnings.DeleteChildren( true );
		var any = false;
		foreach ( var project in _index.Values )
		{
			if ( !SBRegistryRow.Security( project ) ) continue;
			SBRegistryTrust.SecurityNotice( _warnings, this, project, SuperuserMenuHostRows.Text( project, "reason" ) );
			any = true;
		}
		_warnings.SetClass( "hidden", !any );
	}

	public bool CanModerate( JsonObject input )
	{
		if ( PublicCatalog ) return false;
		var own = Listing is not null && Listing.Mine && Listing.Id == SuperuserMenuHostRows.Text( input, "target" )
			&& SBRegistryWire.Digest( SuperuserMenuHostRows.Text( input, "hash" ) );
		return SBRegistryWire.CanModerate( SuperuserMenuHostRows.Text( input, "action" ), _role, own, CanApprove );
	}

	// All reads and writes share the registry ticket. A newer query supersedes a read, never a write.
	public void ModRequest( JsonObject input, bool write, System.Action<JsonObject> receive )
	{
		if ( !_open || _ban is not null || Writing() || !SBClient.Allowed( this ) ) return;
		if ( !CanModerate( input ) ) return;
		Cancel();
		Queue( "registry.mod", input.ToJsonString() );
		_modReply = receive;
		_changing = write;
	}

	public void CancelRead()
	{
		if ( _op == "registry.mod" && !_changing ) Cancel();
	}

	void ModResult( JsonObject reply, System.Action<JsonObject> receive )
	{
		if ( reply.ContainsKey( "role" ) && SuperuserMenuHostRows.Text( reply, "role" ) != _role )
		{
			Access( SuperuserMenuHostRows.Text( reply, "role" ) );
			var error = SuperuserMenuHostRows.Text( reply, "error" );
			if ( error != "" ) SuperuserToasts.Show( this, error, "error", "", null );
			Browse();
			return;
		}
		receive( reply );
	}

	public void Change( string action, string target, string caption )
	{
		Prompt( SBRegistryAction.Request( action, target ), caption );
	}

	public void Prompt( JsonObject input, string caption )
	{
		if ( !_open || _form is not null || Writing() || _ban is not null || !SBClient.Allowed( this ) ) return;
		if ( !CanModerate( input ) ) return;
		System.Action closed = () => { _form = null; CancelRead(); };
		_form = new SBRegistryAction( this, input, caption, closed );
	}

	public void Changed( string action )
	{
		var message = action == "report" ? "Report sent to registry staff." : "Registry updated.";
		if ( action == "approve" ) message = "First release published.";
		if ( action == "reject" ) message = "Submission rejected.";
		if ( action == "withdraw" ) message = "Release withdrawn. Exact pins remain available.";
		if ( action == "security" || action == "purge" ) message = "Removed for security. Installed copies were not disabled.";
		SuperuserToasts.Show( this, message, "ok", "", null );
		if ( _moderation is not null ) { _moderation.Refresh(); return; }
		if ( action == "report" ) return;
		if ( action == "unlist" || action == "relist" )
		{
			_unlisted = action == "unlist";
			_detail.Listed( !_unlisted );
			return;
		}
		if ( action == "verify" || action == "unverify" ) _target = Listing.Id;
		Browse();
	}

	public void HeroActions( Sandbox.UI.Panel parent )
	{
		if ( !Staff )
		{
			System.Action report = () => Change( "report", Listing.Id, Listing.Title );
			parent.AddChild( new SuperuserIconButton( "flag", "Report module", "", report ) ).AddClass( "registry-report" );
			return;
		}
		SuperuserButton button = null;
		System.Action show = () =>
		{
			if ( !Staff || _detail is null || Writing() ) return;
			var rect = button.Box.Rect;
			_menu = SuperuserContextMenu.OpenAt( this, new Vector2( rect.Left, rect.Bottom ) );
			var listing = Listing;
			System.Action toggle = () => Change( _unlisted ? "relist" : "unlist", listing.Id, listing.Title );
			_menu.Add( _unlisted ? "eye" : "eye-off", _unlisted ? "Relist Module" : "Unlist Module", "", true, "", toggle );
			if ( Admin )
			{
				System.Action verify = () => Change( listing.Verified ? "unverify" : "verify", listing.Id, listing.Title );
				_menu.Add( "check", listing.Verified ? "Unverify" : "Verify", "", true, "", verify );
			}
			_menu.AddSeparator();
			System.Action delete = () => Change( "delete", listing.Id, listing.Title );
			_menu.Add( "delete", "Delete Module", "", true, "", delete );
			System.Action ban = () => Change( "ban", listing.Publisher, listing.Author );
			_menu.Add( "ban", "Ban Author…", "", listing.Publisher != "", "No publisher on record.", ban );
		};
		button = parent.AddChild( new SuperuserButton( "Mod Actions", "registry-mod-actions destructive ui-compact", show ) );
		SuperuserIcons.Add( button, "chevron-down" );
	}

	public bool Unlisted => _unlisted;

	public void Inspect( SBRegistryEntry entry )
	{
		if ( !_open || _drawer is not null || _ban is not null || _moderation is not null || !SBClient.Allowed( this ) ) return;
		_search.Blur();
		Listing = entry;
		_visit = !PublicCatalog;
		_drawer = AddChild<Sandbox.UI.Panel>( "players-drawer" );
		System.Action dismiss = Dismiss;
		_drawer.AddChild<Sandbox.UI.Panel>( "drawer-shade" ).AddEventListener( "onclick", dismiss );
		_detail = _drawer.AddChild( new SBRegistryDetail( this, entry, Installed( entry.Id ) ) );
	}

 	public void SelectRelease( SBRegistryEntry release, bool source )
	{
		if ( !_open || _drawer is null || Writing() || !SBClient.Allowed( this ) ) return;
		Cancel();
		_detail.Delete( true );
		_detail = _drawer.AddChild( new SBRegistryDetail( this, release, Installed( release.Id ) ) );
 		if ( source ) _detail.OpenSource();
	}

	public void Dismiss()
	{
		if ( Writing() || _drawer is null ) return;
		if ( _unlisted ) { Browse(); return; }
		ClosePopups();
		var removed = _onlyFavorites && !Listing.Favorite;
		var entry = Listing;
		RemoveDrawer( false );
		Cancel();
		if ( !removed ) return;
		if ( !_pager.HasClass( "hidden" ) ) { Retry(); return; }
		var remaining = 0;
		foreach ( var row in _rows )
		{
			if ( row.HasClass( "hidden" ) ) continue;
			if ( row.Entry == entry ) row.AddClass( "hidden" );
			else remaining++;
		}
		if ( remaining == 0 ) Empty( "No matching modules", false, false );
	}

	void RemoveDrawer( bool immediate )
	{
		if ( _drawer is not null )
		{
			SuperuserMenuSections.ReleaseKeys( _drawer );
			_drawer.Delete( immediate );
		}
		_drawer = null;
		_detail = null;
		_unlisted = false;
		Listing = null;
		Stats = null;
		_visit = false;
	}

	void Cancel()
	{
		_ticket++;
		_op = "";
		_payload = "";
		_modReply = null;
		_changing = false;
	}

	public void Queue( string op, string payload )
	{
		if ( !_open || Writing() || _op == op && _payload == payload ) return;
		_ticket++;
		_op = op;
		_payload = payload;
	}

	void Visit()
	{
		_visit = false;
		_busy = true;
		var drawer = _drawer;
		var query = new JsonObject();
		query["id"] = JsonValue.Create( Listing.Id );
		System.Action<string> visited = text =>
		{
			_busy = false;
			if ( !_open || drawer != _drawer || IsDeleting || Parent is null || !SBClient.Allowed( this ) ) return;
			var result = SuperuserJson.Parse( text );
			if ( Blocked( result ) ) return;
 			if ( !SuperuserMenuHostRows.Bool( result, "ok" ) ) return;
 			var mine = Listing.Mine;
 			var subscribed = Listing.Subscribed;
 			UpdateAccount( result );
 			if ( !Listing.Analytics && _op == "registry.stats" ) Cancel();
 			_detail.Visited( mine != Listing.Mine, subscribed != Listing.Subscribed );
		};
		SBClient.Send( "registry.visit", query.ToJsonString(), visited );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_open ) return;
		if ( !SBClient.Allowed( this ) ) { Close(); return; }
		if ( _steam is not null && _accountRevision != _steam.Revision )
		{
			var expired = !PublicCatalog && _steam.PublicHost && !_steam.SignedIn;
			ClearViews();
			ClearBan();
			Access( "" );
			if ( !_steam.Indexed ) _indexed = false;
			Account( _indexed ? _steam : null );
			if ( expired ) SuperuserToasts.Show( this, "Sign in with Steam again to use your Registry account.", "info", "", null );
			Retry();
		}
		if ( _retryAt > 0 && RealTime.NowDouble >= _retryAt )
		{
			_retryAt = 0;
			_checkAccess.SetEnabled( true, "" );
		}
		_fill.Tick( _body, _body.Box.Rect.Height, SBRegistryWire.PageSize, false );
		if ( _form is not null ) _form.Update();
		if ( _drawer is null && _moderation is null && _ban is null )
		{
			var current = _search.Text ?? "";
			if ( current != _typed ) { _typed = current; _target = ""; _due = RealTime.Now + 0.32f; }
			if ( _due > 0 && RealTime.Now >= _due ) Ask( 0 );
		}
		if ( _busy || !_visit && _op == "" || SBClient.Busy() ) return;
		if ( _visit && _op == "" ) { Visit(); return; }
		var ticket = _ticket;
		_busy = true;
		System.Action<string> received = text =>
		{
			_busy = false;
			if ( !_open || ticket != _ticket || IsDeleting || Parent is null || !SBClient.Allowed( this ) ) return;
			var op = _op;
			var receive = _modReply;
			Cancel();
			var result = SuperuserJson.Parse( text );
			if ( Blocked( result ) ) return;
			if ( op == "registry.mod" ) ModResult( result, receive );
			else Receive( op, result );
		};
		SBClient.Send( _op, _payload, received );
	}

	void Receive( string op, JsonObject reply )
	{
		if ( !SuperuserMenuHostRows.Bool( reply, "ok" ) )
		{
			var error = SuperuserMenuHostRows.Text( reply, "error" );
			if ( op == "registry.list" ) Access( "" );
			if ( _ban is not null ) { _checkAccess.SetEnabled( true, "" ); SuperuserToasts.Show( this, error, "error", "", null ); }
			else if ( _detail is not null ) _detail.Failed( error );
			else Empty( error, false, true );
			return;
		}
		if ( op == "registry.list" )
		{
			if ( PublicCatalog ) reply.Remove( "role" );
			Show( reply );
			return;
		}
		if ( op == "projects" && _detail is null )
		{
			var hub = SBHub.Find();
			if ( hub is null ) { Close(); return; }
			hub.Client.Steam.Use( reply );
			Account( hub.Client.Steam );
			_index.Clear();
			_features = reply["features"] is JsonArray ? SuperuserJson.Texts( reply, "features", 512, 256, "projects" ) : null;
			_pins = reply["pins"] is JsonArray ? SuperuserJson.Texts( reply, "pins", 512, 160, "projects" ) : null;
			var projects = reply["projects"] as JsonArray;
			for ( var i = 0; i < projects.Count; i++ )
			{
				var project = projects[i] as JsonObject;
				_index[SuperuserMenuHostRows.Text( project, "id" )] = project;
			}
			Warnings();
			_indexed = true;
			Ask( _page );
			return;
		}
 		if ( op == "registry.install" || op == "registry.subscribe" || op == "registry.rate" || op == "registry.review" ) Stats = null;
		if ( reply["approval"] is not null && (op == "registry.install" || op == "registry.subscribe") ) { _detail.ReviewPlan( op, reply ); return; }
		if ( reply["changed"] is JsonArray changed )
		{
			for ( int i = 0; i < changed.Count && i < SBReleasePlan.Limit; i++ )
			{
				var project = changed[i] as JsonObject;
				var id = SuperuserMenuHostRows.Text( project, "id" );
				_index[id] = project;
				foreach ( var row in _rows ) if ( !row.HasClass( "hidden" ) && row.Entry.Id == id ) row.Bind( row.Entry, project );
			}
		}
		if ( op == "registry.install" || op == "registry.subscribe" && reply["project"] is JsonObject )
		{
			var project = op == "registry.install" ? reply : reply["project"] as JsonObject;
			var id = SuperuserMenuHostRows.Text( project, "id" );
			project["registry"] = JsonValue.Create( true );
			_index[id] = project;
			Warnings();
			foreach ( var row in _rows ) if ( !row.HasClass( "hidden" ) && row.Entry.Id == id ) row.Bind( row.Entry, project );
		}
		_detail.Receive( op, reply );
	}
}
