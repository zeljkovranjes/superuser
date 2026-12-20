/// <summary>Server: the current session stays above both pages. Only the Maps page browses packages and reveals cards.</summary>
public sealed class SuperuserMapsSection : SuperuserMenuSection
{
	public const string StyleSheetPath = "/Modules/Maps/UI/SuperuserMaps.scss";
	const float TypingSeconds = 0.35f;
	const float AskSeconds = 3f;
	const float FindSeconds = 1f;
	const float RefusalSeconds = 10f;
	const int MostRevealsAFrame = 2;

	Sandbox.UI.Panel _body;
	SuperuserMapsCurrent _current;
	SuperuserMapsSession _session;
	SuperuserSegmented _tabs;
	Sandbox.UI.Panel _maps;
	SuperuserTextField _search;
	Dictionary<string, SuperuserButton> _chips = new Dictionary<string, SuperuserButton>();
	Sandbox.UI.Panel _list;
	Sandbox.UI.Panel _state;
	SuperuserStatusMark _stateText;
	SuperuserButton _retry;
	SuperuserButton _clear;
	SuperuserPager _pager;
	SuperuserMapsConfirm _confirm;
	List<SuperuserMapsRow> _rows = new List<SuperuserMapsRow>();
	List<string> _matches = new List<string>();
	SuperuserMapsBrowser _browser = new SuperuserMapsBrowser();
	SuperuserMapsLookup _lookup = new SuperuserMapsLookup();
	SuperuserMapsNet _net;
	float _foundAt = -100f;
	float _askedAt = -100f;
	string _filter = "popular";
	string _typed = "";
	string _query = "";
	float _typedAt;
	bool _typing;
	string _countdown = "0";
	int _localPage;
	int _shownBrowser = -1;
	int _shownSeen = -1;
	int _shownLookup = -1;
	bool _mayCount;
	bool _mayFavourite;
	int _shownRefusals;
	SuperuserMapsSeen _refusalsOf;
	string _refusal = "";
	float _refusedAt;
	bool _revealing;
	bool _visible;
	int _shown;
	int _columns;
	float _gridWidth;

	public override string Id() => "server";
	public override string Title() => SuperuserLocale.Text( "Server" );
	public override string Icon() => "frame";
	public override int Order() => 45;
	public override string Permission() => SuperuserMapsModule.ChangePermission;
	public override string Module() => "maps";
	public override float PopWidth() => 880f;
	public override float PopHeight() => 640f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.AddClass( "maps" );
		body.StyleSheet.Load( StyleSheetPath );
		var nav = body.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Add( "maps", SuperuserLocale.Text( "Maps" ), "", "" );
		_tabs.Add( "session", SuperuserLocale.Text( "Session & World" ), "", "" );
		_tabs.Set( "maps", false );
		System.Action<string> tab = value => { Tab( value ); };
		_tabs.Changed = tab;
		System.Action restart = () => { Restart(); };
		System.Action cancel = () => { Cancel(); };
		_current = body.AddChild( new SuperuserMapsCurrent( restart, cancel ) );
		_maps = body.AddChild<Sandbox.UI.Panel>( "maps-main" );
		BuildBrowser();
		_session = body.AddChild( new SuperuserMapsSession() );
		_session.Build( _current, restart );
		_session.SetClass( "hidden", true );
	}

	void BuildBrowser()
	{
		var tools = _maps.AddChild<Sandbox.UI.Panel>( "maps-tools" );
		_search = SearchInput.Plain( tools, SuperuserLocale.Text( "Search maps…" ), "", 64 );
		_search.AddClass( "maps-search" );
		System.Func<string, bool> keys = key => SearchKey( key );
		_search.Keys = keys;
		Chip( tools, "favourites", "Favorites" );
		Chip( tools, "recent", "Recent" );
		Chip( tools, "popular", "Popular" );
		Chip( tools, "newest", "Newest" );
		Chip( tools, "trending", "Trending" );
		_list = _maps.AddChild<Sandbox.UI.Panel>( "maps-list superuser-scroll" );
		_list.CanDragScroll = false;
		var grid = _list.AddChild<Sandbox.UI.Panel>( "maps-grid" );
		System.Action<SuperuserMapsInfo> open = map => { Preview( map ); };
		System.Action<SuperuserMapsInfo> favourite = map => { ToggleFavourite( map ); };
		for ( int i = 0; i < SuperuserMapsBrowser.PageSize; i++ )
		{
			var index = i;
			System.Func<string, bool> move = key => Move( index, key );
			_rows.Add( grid.AddChild( new SuperuserMapsRow( open, favourite, move ) ) );
		}
		_state = _maps.AddChild<Sandbox.UI.Panel>( "maps-state hidden" );
		_stateText = EmptyState.Add( _state, "" );
		System.Action retry = () => { _browser.Retry(); };
		_retry = EmptyState.Action( _state, SuperuserLocale.Text( "Retry" ), retry );
		System.Action clear = () => { Back(); };
		_clear = EmptyState.Action( _state, SuperuserLocale.Text( "Clear Search" ), clear );
		_pager = _maps.AddChild( new SuperuserPager() );
		System.Action<int> turned = page => { Turned( page ); };
		_pager.Changed = turned;
	}

	void Chip( Sandbox.UI.Panel tools, string key, string label )
	{
		System.Action click = () => { Filter( key ); };
		var chip = FilterChip.Add( tools, SuperuserLocale.Text( label ), "", click );
		_chips[key] = chip;
		FilterChip.SetActive( chip, _filter == key );
	}

	public override void Shown()
	{
		_visible = true;
		_shownBrowser = -1;
		_shownSeen = -1;
		_shownLookup = -1;
		_askedAt = -100f;
	}

	public override void Hidden()
	{
		_visible = false;
		if ( _confirm is not null ) _confirm.Modal.Close();
		_browser.Drop();
		_lookup.Drop();
		_matches.Clear();
		for ( int i = 0; i < _rows.Count; i++ )
		{
			_rows[i].Show( null, null, false );
			_rows[i].Detail.Forget();
		}
		if ( _current is not null ) _current.Forget();
		_refusalsOf = null;
		_refusal = "";
	}

	public override void Update()
	{
		if ( !_visible || !_body.IsVisible ) return;
		var data = SuperuserMenuSections.Data( _body );
		if ( !data.Has( SuperuserMapsModule.ChangePermission ) )
		{
			if ( _confirm is not null ) _confirm.Modal.Close();
			return;
		}
		var net = Net();
		var seen = net is null ? null : net.Seen;
		var mayCount = data.Has( SuperuserMapsModule.CountdownPermission );
		var mayFavourite = data.Has( SuperuserMapsModule.FavouritesPermission );
		var changed = seen != _refusalsOf || (seen is null ? -1 : seen.Version) != _shownSeen || mayCount != _mayCount || mayFavourite != _mayFavourite;
		if ( mayCount != _mayCount || seen != _refusalsOf ) _askedAt = -100f;
		_mayCount = mayCount;
		_mayFavourite = mayFavourite;
		Ask( net, seen );
		_session.Pulse( data );
		var maps = _tabs.Value == "maps";
		if ( maps )
		{
			LayoutGrid();
			Typing();
			if ( Browsing() )
			{
				if ( _browser.State == "idle" && !_typing ) Browse();
				_browser.Update();
			}
			if ( Input.Keyboard.Pressed( "f" ) && (Input.Keyboard.Down( "ctrl" ) || Input.Keyboard.Down( "lctrl" ) || Input.Keyboard.Down( "rctrl" )) ) FocusSearch();
		}
		_lookup.Update();
		var lookupChanged = _shownLookup != _lookup.Version;
		if ( changed || lookupChanged )
		{
			_shownSeen = seen is null ? -1 : seen.Version;
			_shownLookup = _lookup.Version;
			Refused( seen );
			_current.Show( seen is null || seen.Map == "" ? null : _lookup.Get( seen.Map ) );
			if ( _confirm is not null ) RefreshPreview( seen );
		}
		if ( _refusal != "" && RealTime.Now - _refusedAt > RefusalSeconds )
		{
			_refusal = "";
			changed = true;
		}
		_current.Status( seen, _refusal, changed || lookupChanged );
		if ( !maps ) return;
		if ( changed || _browser.Version != _shownBrowser || (lookupChanged && !Browsing()) )
		{
			_shownBrowser = _browser.Version;
			Fill( seen );
		}
		if ( _revealing ) Reveal();
	}

	SuperuserMapsNet Net()
	{
		if ( _net is not null && _net.IsValid() && !_net.GameObject.IsDestroyed ) return _net;
		_net = null;
		if ( RealTime.Now - _foundAt < FindSeconds ) return null;
		_foundAt = RealTime.Now;
		_net = SuperuserMapsNet.Find( Game.ActiveScene );
		return _net;
	}

	void Ask( SuperuserMapsNet net, SuperuserMapsSeen seen )
	{
		if ( net is null || RealTime.Now - _askedAt < AskSeconds || (seen.Heard && _askedAt > 0f) ) return;
		_askedAt = RealTime.Now;
		net.AskState();
	}

	void Tab( string tab )
	{
		_maps.SetClass( "hidden", tab != "maps" );
		_session.SetClass( "hidden", tab == "maps" );
		_shownBrowser = -1;
	}

	bool Browsing() => _filter != "favourites" && _filter != "recent";

	void Filter( string key )
	{
		if ( _filter == key ) return;
		FilterChip.SetActive( _chips[_filter], false );
		_filter = key;
		FilterChip.SetActive( _chips[key], true );
		ApplySearch();
	}

	void Typing()
	{
		var text = _search.Text ?? "";
		if ( text != _typed )
		{
			_typed = text;
			_typedAt = RealTime.Now;
			_typing = true;
		}
		if ( _typing && RealTime.Now - _typedAt >= TypingSeconds ) ApplySearch();
	}

	void ApplySearch()
	{
		_typing = false;
		_typed = _search.Text ?? "";
		_query = _typed.Trim();
		_localPage = 0;
		_list.ScrollOffset = Vector2.Zero;
		_shownBrowser = -1;
		if ( Browsing() ) Browse();
	}

	void Browse()
	{
		var query = SuperuserMapsBrowser.QueryFor( _query, _filter );
		_browser.Show( query, _browser.Query == query ? _browser.Page : 0 );
	}

	void Turned( int page )
	{
		_list.ScrollOffset = Vector2.Zero;
		if ( Browsing() ) _browser.Show( _browser.Query, page );
		else _localPage = page;
		_shownBrowser = -1;
	}

	void FocusSearch()
	{
		var root = SuperuserMenuSections.Root( _body );
		if ( root is not null && root.IsOpen && (root.Current == Id() || _body.HasHovered) && !SuperuserLayer.AnyOpen( root ) ) _search.Focus();
	}

	bool SearchKey( string key )
	{
		if ( key == "down" && _shown > 0 ) return FocusCard( 0 );
		if ( key != "enter" && key != "pad_enter" ) return false;
		if ( _typing || (_search.Text ?? "") != _typed ) ApplySearch();
		else if ( _shown > 0 ) FocusCard( 0 );
		return true;
	}

	bool Move( int index, string key )
	{
		if ( key == "up" && index < _columns ) { _search.Focus(); return true; }
		if ( key == "up" ) return FocusCard( index - _columns );
		if ( key == "down" ) return FocusCard( index + _columns );
		if ( key == "left" ) return FocusCard( index - 1 );
		if ( key == "right" ) return FocusCard( index + 1 );
		if ( key == "home" ) return FocusCard( 0 );
		if ( key == "end" ) return FocusCard( _shown - 1 );
		if ( key == "pageup" || key == "pagedown" ) return _pager.Key( key == "pageup" ? "left" : "right" );
		return false;
	}

	bool FocusCard( int index )
	{
		if ( index < 0 || index >= _shown ) return false;
		_rows[index].Focus();
		_list.ScrollIntoView( _rows[index].Box.Rect );
		return true;
	}

	// Compute exact 16:9 heights only on resize. The gap is the grid's $s-2.
	void LayoutGrid()
	{
		var width = _maps.Box.Rect.Width * _maps.ScaleFromScreen;
		if ( width <= 0f || width == _gridWidth ) return;
		_gridWidth = width;
		_columns = width >= 840f ? 4 : 3;
		// Flex gaps round up to physical pixels at fractional HUD scales. Round each card down
		// on the same pixel grid or the last card wraps and keyboard navigation skips a row.
		var scale = _maps.ScaleFromScreen;
		var gap = MathF.Ceiling( 8f / scale );
		var pixels = MathF.Floor( (_maps.Box.Rect.Width - (_columns - 1) * gap) / _columns );
		// Keep the inverse scale conversion inside the intended pixel, not on its rounding boundary.
		var card = (pixels - 0.5f) * scale;
		for ( int i = 0; i < _rows.Count; i++ )
		{
			_rows[i].Style.Width = Sandbox.UI.Length.Pixels( card );
			_rows[i].Detail.SizeThumbnail( card );
		}
	}

	void Fill( SuperuserMapsSeen seen )
	{
		var browse = Browsing();
		var pending = !browse && LocalMatches( seen );
		var total = browse ? _browser.Total : _matches.Count;
		var pages = (total + SuperuserMapsBrowser.PageSize - 1) / SuperuserMapsBrowser.PageSize;
		_localPage = Math.Min( _localPage, Math.Max( 0, pages - 1 ) );
		var first = _localPage * SuperuserMapsBrowser.PageSize;
		_shown = browse ? _browser.Shown().Count : Math.Min( total - first, SuperuserMapsBrowser.PageSize );
		for ( int i = 0; i < _rows.Count; i++ )
		{
			SuperuserMapsInfo map = null;
			if ( i < _shown )
			{
				map = browse ? _browser.Shown()[i] : _lookup.Get( _matches[first + i] );
				if ( browse ) _lookup.Keep( map );
			}
			_rows[i].Show( map, seen, _mayFavourite );
		}
		_revealing = _shown > 0;
		_pager.Set( browse ? _browser.Page : _localPage, browse && _browser.State != "ready" ? 0 : pages );
		foreach ( var child in _pager.Children ) if ( child is SuperuserIconButton arrow ) arrow.Tooltip = "";
		ShowState( seen, pending );
	}

	// Without a search, only the current page needs metadata. A title search checks the bounded server list,
	// with the same four-at-a-time lookup queue as the active map and the cards.
	bool LocalMatches( SuperuserMapsSeen seen )
	{
		_matches.Clear();
		if ( seen is null ) return false;
		var list = _filter == "favourites" ? seen.Favourites() : seen.Recent();
		var pending = false;
		for ( int i = 0; i < list.Count; i++ )
		{
			var ident = list[i];
			if ( _query != "" && ident.IndexOf( _query, System.StringComparison.OrdinalIgnoreCase ) < 0 )
			{
				var info = _lookup.Get( ident );
				if ( !info.Known ) pending = true;
				if ( info.Title.IndexOf( _query, System.StringComparison.OrdinalIgnoreCase ) < 0 ) continue;
			}
			_matches.Add( ident );
		}
		return pending;
	}

	void ShowState( SuperuserMapsSeen seen, bool pending )
	{
		_list.SetClass( "hidden", _shown == 0 );
		_state.SetClass( "hidden", _shown != 0 );
		if ( _shown != 0 ) return;
		var failed = Browsing() && _browser.State == "failed";
		var loading = Browsing() ? _browser.State == "loading" || _browser.State == "idle" : pending || (seen is not null && !seen.Heard);
		var offline = !Browsing() && seen is null;
		_stateText.Text = failed ? SuperuserLocale.Text( "Couldn't reach sbox.game. Check the connection, then try again." )
			: loading ? SuperuserLocale.Text( "Loading maps" )
			: offline ? SuperuserLocale.Text( "Maps isn't running on the server." )
			: Browsing() || _query != "" ? SuperuserLocale.Text( "No maps match." )
			: SuperuserLocale.Text( _filter == "favourites" ? "No favorite maps yet." : "No maps loaded yet." );
		_stateText.Loading( loading );
		_retry.SetClass( "hidden", !failed );
		_clear.SetClass( "hidden", loading || offline || failed || _query == "" );
	}

	void Reveal()
	{
		var view = _list.Box.Rect;
		var waiting = false;
		var revealed = 0;
		for ( int i = 0; i < _shown; i++ )
		{
			var row = _rows[i];
			if ( !row.Detail.Waiting ) continue;
			var box = row.Box.Rect;
			if ( revealed < MostRevealsAFrame && box.Height > 0f && box.Bottom > view.Top && box.Top < view.Bottom )
			{
				row.Detail.Reveal();
				revealed++;
			}
			else waiting = true;
		}
		_revealing = waiting;
	}

	void Refused( SuperuserMapsSeen seen )
	{
		if ( seen != _refusalsOf )
		{
			_refusalsOf = seen;
			_shownRefusals = seen is null ? 0 : seen.Refusals;
			_refusal = "";
			return;
		}
		if ( seen is null || seen.Refusals == _shownRefusals ) return;
		_shownRefusals = seen.Refusals;
		_refusal = seen.Refusal;
		_refusedAt = RealTime.Now;
		if ( _refusal != "" ) SuperuserToasts.ShowReplacing( _body, "maps", _refusal, "error", "", null );
	}

	// Recheck the live slot, not just a button's last rendered state, before any host action.
	bool Allowed()
	{
		var root = SuperuserMenuSections.Root( _body );
		if ( !_visible || root is null || !root.IsOpen ) return false;
		foreach ( var slot in root.Slots )
			if ( slot.Id == Id() ) return slot.Showing && slot.Allowed && SuperuserMenuDiscovery.Allowed( slot, root.Data );
		return false;
	}

	void Restart()
	{
		var net = Net();
		if ( !Allowed() || net is null || net.Seen != _refusalsOf || !net.Seen.Heard || net.Seen.Stage != "" || !SuperuserPlayerCommandsMapTarget.CanRestart( net.Seen.Map ) ) return;
		Preview( _lookup.Get( net.Seen.Map ) );
	}

	void Preview( SuperuserMapsInfo map )
	{
		if ( map is null || !Allowed() || _confirm is not null ) return;
		var net = Net();
		var seen = net is null ? null : net.Seen;
		var current = seen is not null && seen.Map == map.Ident;
		if ( current ? !SuperuserPlayerCommandsMapTarget.CanRestart( map.Ident ) : !SuperuserMapsLists.IsIdent( map.Ident ) ) return;
		var data = SuperuserMenuSections.Data( _body );
		var countdowns = seen is not null && seen.Countdown && data.Has( SuperuserMapsModule.CountdownPermission );
		System.Action<SuperuserMapsInfo> favourite = info => { ToggleFavourite( info ); };
		System.Action<string> confirmed = picked => { Confirm( picked ); };
		_confirm = new SuperuserMapsConfirm( _body, map, seen, countdowns, _countdown, favourite, confirmed );
		System.Action closed = () => { _confirm = null; };
		_confirm.Modal.Layer.Closed = closed;
		_confirm.Show( map, data.Has( SuperuserMapsModule.FavouritesPermission ) );
	}

	void RefreshPreview( SuperuserMapsSeen seen )
	{
		if ( _confirm.Server != seen || _confirm.Restart != (seen is not null && seen.Map == _confirm.Ident)
			|| _confirm.Countdowns != (seen is not null && seen.Countdown && _mayCount) )
		{
			_confirm.Modal.Close();
			return;
		}
		_confirm.Show( _lookup.Get( _confirm.Ident ), _mayFavourite );
	}

	void Confirm( string picked )
	{
		var dialog = _confirm;
		if ( dialog is null ) return;
		dialog.Modal.Close();
		var net = Net();
		if ( !Allowed() || net is null || net.Seen != dialog.Server || !net.Seen.Heard || net.Seen.Stage != "" ) return;
		if ( dialog.Restart != (net.Seen.Map == dialog.Ident) ) return;
		if ( picked != "0" && (!net.Seen.Countdown || !SuperuserMenuSections.Data( _body ).Has( SuperuserMapsModule.CountdownPermission )) ) return;
		_countdown = picked;
		_refusal = "";
		var seconds = picked == "60" ? 60 : picked == "30" ? 30 : picked == "10" ? 10 : 0;
		net.AskChange( dialog.Restart ? "" : dialog.Ident, seconds );
	}

	void Cancel()
	{
		var net = Net();
		if ( !Allowed() || net is null || net.Seen != _refusalsOf || !net.Seen.Countdown || !SuperuserMenuSections.Data( _body ).Has( SuperuserMapsModule.CountdownPermission ) ) return;
		if ( net.Seen.Stage == "checking" || net.Seen.Stage == "counting" ) net.AskCancel();
	}

	void ToggleFavourite( SuperuserMapsInfo map )
	{
		if ( map is null || !SuperuserMapsLists.IsIdent( map.Ident ) || !Allowed() || !SuperuserMenuSections.Data( _body ).Has( SuperuserMapsModule.FavouritesPermission ) ) return;
		var net = Net();
		if ( net is null || !net.Seen.Heard || net.Seen != _refusalsOf ) return;
		var off = net.Seen.Favourites().Contains( map.Ident );
		var line = (off ? "unfavouritemap " : "favouritemap ") + map.Ident;
		var undo = (off ? "favouritemap " : "unfavouritemap ") + map.Ident;
		SuperuserMenuSections.Change( _body, line, off ? $"Took {map.Title} off the favourites" : $"Added {map.Title} to the favourites", undo );
	}

	public override bool Back()
	{
		if ( !_visible || _search is null || _tabs.Value != "maps" || (_search.Text ?? "") == "" ) return false;
		_search.Text = "";
		ApplySearch();
		return true;
	}
}
