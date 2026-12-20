/// <summary>One local catalog and two opt-in provider searches. Replies are scoped to the visible provider and query.</summary>
public sealed class SBChatTrayPicker : Sandbox.UI.Panel
{
	SBChatView _view;
	SBChatTray _tray;
	SBChatTrayPrefs _prefs;
	SuperuserSegmented _tabs;
	SuperuserTextField _search;
	SuperuserIconButton _favorites;
	Sandbox.UI.Panel _compact;
	Sandbox.UI.Panel _list;
	Sandbox.UI.Panel _content;
	List<SBChatTrayTile> _tiles = new List<SBChatTrayTile>();
	int _index;
	int _revision;
	bool _stars;
	string _text = "";
	string _query = "";
	float _due;
	float _timeout;
	float _next;
	bool _pending;
	bool _awaiting;

	public SBChatTrayPicker( SBChatView view, SBChatTray tray )
	{
		_view = view;
		_tray = tray;
		_prefs = SBChatTrayPrefs.Read();
		AddClass( "sb-tray" );
		var nav = AddChild<Sandbox.UI.Panel>( "ui-nav sb-tray-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_tabs.Add( "", SuperuserLocale.Text( "Emoji" ), "", "" );
		if ( view.Layout.Media )
		{
			_tabs.Add( "tenor", "Tenor", "", "" );
			_tabs.Add( "giphy", "GIPHY", "", "" );
		}
		System.Action<string> tab = ChangeTab;
		_tabs.Changed = tab;
		System.Action stars = () => { Favorites( !_stars ); Refresh(); _search.Focus(); };
		_favorites = nav.AddChild( new SuperuserIconButton( "star", SuperuserLocale.Text( "Favorite GIFs" ), "", stars ) );
		System.Action close = () => { _tray.Cancel(); };
		nav.AddChild( new SuperuserIconButton( "close", SuperuserLocale.Text( "Close" ), "Esc", close ) );
		var tools = AddChild<Sandbox.UI.Panel>( "sb-tray-search" );
		_search = SearchInput.Plain( tools, "", "", SBMediaPolicy.QueryLimit );
		_search.AllowEmojiReplace = false;
		System.Func<string, bool> key = Key;
		_search.Keys = key;
		System.Action escape = Dismiss;
		_search.AddEventListener( "oncancel", escape );
		_compact = tools.AddChild<Sandbox.UI.Panel>( "sb-tray-compact" );
		_compact.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Compact GIFs" ) ) );
		var toggle = _compact.AddChild( new SuperuserToggle() );
		toggle.Set( _prefs.Collapse, false );
		System.Action<bool> collapse = on => { _prefs.SetCollapse( on ); _search.Focus(); };
		toggle.Changed = collapse;
		_list = AddChild<Sandbox.UI.Panel>( "superuser-scroll sb-tray-list" );
		_list.CanDragScroll = false;
		// Give the scroll view one stable child so wrapping tiles cannot shift its origin.
		_content = _list.AddChild<Sandbox.UI.Panel>( "sb-tray-content" );
	}

	float _top;
	float _height;
	float _width;

	public void Start()
	{
		Place();
		ChangeTab( "" );
	}

	// Anchor to the input, not the history viewport. Flip only when a short, top-docked
	// chat leaves too little space for the picker toolbar and one row above it.
	void Place()
	{
		var bar = _view.Entry.Parent.Box.Rect;
		var screen = _view.Parent.Box.Rect;
		var scale = _view.ScaleFromScreen;
		var above = (bar.Top - screen.Top) * scale - 12f;
		var below = (screen.Bottom - bar.Bottom) * scale - 12f;
		var flip = above < 186f && below > above;
		var height = MathF.Min( 264f, MathF.Max( 0f, flip ? below : above ) );
		var width = MathF.Min( 416f, bar.Width * scale );
		var top = ((flip ? bar.Bottom : bar.Top) - _view.Box.Rect.Top) * scale + (flip ? 6f : -height - 6f);
		if ( top == _top && width == _width && height == _height ) return;
		_top = top;
		_width = width;
		_height = height;
		Style.Top = Sandbox.UI.Length.Pixels( top );
		Style.Width = Sandbox.UI.Length.Pixels( width );
		Style.Height = Sandbox.UI.Length.Pixels( height );
		SetClass( "below", flip );
	}

	public void FocusSearch() => _search.Focus();

	public bool ContainsFocus()
	{
		if ( _search.HasFocus || HasHovered || _tabs.HasFocus ) return true;
		foreach ( var panel in Descendants ) if ( panel.HasFocus ) return true;
		return false;
	}

	void Dismiss()
	{
		SuperuserEscape.Take();
		_view.CancelInput();
	}

	protected override void OnEscape( Sandbox.UI.PanelEvent e )
	{
		e.StopPropagation();
		Dismiss();
	}

	void Favorites( bool on )
	{
		_stars = on;
		_favorites.SetIcon( on ? "star-filled" : "star" );
		_favorites.Active = on;
	}

	void ChangeTab( string provider )
	{
		Favorites( false );
		_favorites.SetClass( "hidden", provider == "" );
		_favorites.AcceptsFocus = provider != "";
		_search.Text = "";
		_search.Placeholder = SuperuserLocale.Text( provider == "" ? "Search emoji" : "Search GIFs" );
		_compact.SetClass( "hidden", provider == "" );
		Refresh();
		_search.Focus();
	}

	void ClearList()
	{
		_content.DeleteChildren( true );
		_list.ScrollOffset = Vector2.Zero;
		_tiles.Clear();
		_index = 0;
	}

	void Line( string text, bool loading = false )
	{
		var label = _content.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( text ), "sb-tray-section" ) );
		if ( loading ) label.AddClass( "sb-tray-wait" );
		label.IsRich = false;
		label.Tokenize = false;
	}

	void Refresh()
	{
		_pending = false;
		_awaiting = false;
		_revision = _prefs.Revision;
		_text = _search.Text ?? "";
		_query = SBChatText.Clean( _text, SBMediaPolicy.QueryLimit ).Trim();
		ClearList();
		if ( _tabs.Value == "" ) Emoji();
		else if ( _stars ) Saved();
		else
		{
			Line( _query == "" ? "Loading trending GIFs" : "Searching GIFs", true );
			_pending = true;
			_due = MathF.Max( _next, RealTime.Now + (_query == "" ? 0.1f : 0.4f) );
		}
	}

	void AddTile( Sandbox.UI.Panel grid, string id, bool image, string title )
	{
		var tile = grid.AddChild( new SBChatTrayTile( _view, this, id, image ) );
		if ( title != "" ) tile.Tooltip = title;
		if ( image ) tile.Caption = title;
		if ( _tiles.Count == 0 ) tile.AddClass( "selected" );
		_tiles.Add( tile );
	}

	void Emoji()
	{
		var query = _query.Replace( ":", "" ).Replace( " ", "_" ).ToLowerInvariant();
		var matched = SBEmotes.Name( query );
		var section = "";
		Sandbox.UI.Panel grid = null;
		foreach ( var name in SBEmotes.All().Keys )
		{
			var group = SBEmotes.Category( name );
			if ( group == "" ) continue;
			if ( query != "" && matched != name && !name.Contains( query ) && !group.ToLowerInvariant().Replace( " ", "_" ).Contains( query ) ) continue;
			if ( group != section )
			{
				section = group;
				Line( group );
				grid = _content.AddChild<Sandbox.UI.Panel>( "sb-tray-grid" );
			}
			AddTile( grid, name, false, ":" + name + ":" );
		}
		if ( _tiles.Count == 0 ) Line( "No matching emoji" );
	}

	void Saved()
	{
		Line( "Favorite GIFs" );
		var grid = _content.AddChild<Sandbox.UI.Panel>( "sb-tray-grid" );
		var query = _query.ToLowerInvariant();
		foreach ( var url in _prefs.Images )
		{
			var title = _prefs.Title( url );
			if ( query != "" && !title.ToLowerInvariant().Contains( query ) && !url.ToLowerInvariant().Contains( query ) ) continue;
			if ( SBMediaClient.Allowed( url, _view.Layout ) ) AddTile( grid, url, true, title );
		}
		if ( _tiles.Count == 0 ) Line( query == "" ? "Star a GIF to save it here." : "No matching GIFs" );
	}

	public void Reply( string json )
	{
		if ( !_awaiting || _stars || _tabs.Value == "" || _text != _search.Text ) return;
		try
		{
			var root = SuperuserJson.Parse( json );
			if ( SuperuserJson.Text( root, "provider", 16, "GIF" ) != _tabs.Value || SuperuserJson.Text( root, "query", SBMediaPolicy.QueryLimit, "GIF" ) != _query ) return;
			_awaiting = false;
			ClearList();
			var error = SuperuserJson.Text( root, "error", 256, "GIF" );
			if ( error != "" )
			{
				Line( error == "Search is busy. Try again in a moment." ? error : "GIF search is unavailable. You can still paste an allowed image link." );
				return;
			}
			var items = SuperuserJson.Array( root, "items", SBMediaPolicy.Results, "GIF" );
			Line( _query == "" ? "Trending" : "Results" );
			var grid = _content.AddChild<Sandbox.UI.Panel>( "sb-tray-grid" );
			for ( int i = 0; i < items.Count; i++ )
			{
				var item = SuperuserJson.Item( items, i, "GIF" );
				var url = SuperuserJson.Text( item, "url", SBMediaPolicy.MaxUrl, "GIF" );
				if ( !SBMediaClient.Allowed( url, _view.Layout ) ) continue;
				var title = SBChatText.Clean( SuperuserJson.Text( item, "title", 96, "GIF" ), 64 );
				AddTile( grid, url, true, title );
			}
			if ( _tiles.Count == 0 ) Line( "No matching GIFs" );
		}
		catch ( Exception )
		{
			_awaiting = false;
			ClearList();
			Line( "Could not read GIF results." );
		}
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_view.Typing || _view.Muted || IsDeleting ) return;
		Place();
		if ( _list.Box.Rect.Height > 0f && !HasClass( "shown" ) ) AddClass( "shown" );
		if ( _text != _search.Text || _stars && _revision != _prefs.Revision ) Refresh();
		if ( _pending && RealTime.Now >= _due )
		{
			_pending = false;
			_awaiting = true;
			_timeout = RealTime.Now + 15f;
			_next = RealTime.Now + 1f;
			SBMediaClient.Search( _tabs.Value, _query );
		}
		if ( _awaiting && RealTime.Now >= _timeout )
		{
			_awaiting = false;
			ClearList();
			Line( "GIF search timed out." );
		}
	}

	public bool VisibleTile( Sandbox.UI.Panel tile )
	{
		var frame = _list.Box.Rect;
		var rect = tile.Box.Rect;
		return rect.Bottom > frame.Top && rect.Top < frame.Bottom;
	}

	public void Pick( string id, bool image )
	{
		if ( image ) _tray.Insert( id );
		else
		{
			SBChatTray.Used( id );
			_tray.Insert( SBEmotes.Glyph( id ) );
		}
	}

	bool Key( string key )
	{
		if ( key == "escape" ) { Dismiss(); return true; }
		if ( key == "tab" )
		{
			if ( _view.Layout.Media ) _tabs.Set( _tabs.Value == "" ? "tenor" : _tabs.Value == "tenor" ? "giphy" : "", true );
			return true;
		}
		if ( key == "enter" || key == "pad_enter" )
		{
			if ( _text != _search.Text ) Refresh();
			else if ( _tiles.Count > 0 ) _tiles[_index].Pick();
			return true;
		}
		if ( _tiles.Count == 0 ) return false;
		var step = key == "down" ? 1 : key == "up" ? -1 : 0;
		if ( step == 0 && _text == "" ) step = key == "right" ? 1 : key == "left" ? -1 : 0;
		if ( step == 0 ) return false;
		_tiles[_index].RemoveClass( "selected" );
		_index = (_index + step + _tiles.Count) % _tiles.Count;
		var next = _tiles[_index];
		next.AddClass( "selected" );
		var rect = next.Box.Rect;
		var frame = _list.Box.Rect;
		var dy = rect.Top < frame.Top ? rect.Top - frame.Top : MathF.Max( 0f, rect.Bottom - frame.Bottom );
		if ( dy != 0f ) _list.ScrollOffset = new Vector2( 0f, _list.ScrollOffset.y + dy );
		return true;
	}
}
