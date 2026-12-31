/// <summary>Local emoji and GIF library. Only a complete, approved link goes to the media gateway.</summary>
public sealed class SBChatTrayPicker : Sandbox.UI.Panel
{
	SBChatView _view;
	SBChatTray _tray;
	SBChatTrayPrefs _prefs;
	SuperuserSegmented _tabs;
	SuperuserSegmented _collections;
	public bool Gifs => _tabs.Value == "gifs";
	SuperuserTextField _search;
	Sandbox.UI.Panel _compact;
	Sandbox.UI.Panel _list;
	Sandbox.UI.Panel _content;
	List<SBChatTrayTile> _tiles = new List<SBChatTrayTile>();
	int _index;
	int _revision;
	string _text = "";
	string _query = "";

	public SBChatTrayPicker( SBChatView view, SBChatTray tray )
	{
		_view = view;
		_tray = tray;
		_prefs = SBChatTrayPrefs.Read();
		AddClass( "superuser-popover sb-tray" );
		var surface = view.Layout.Surface;
		SBChatPaint.Apply( this, surface, SBChatSurface.Tray );
		if ( surface.Get( "traySide" ) == "Left" ) { Style.Right = null; Style.Left = Sandbox.UI.Length.Pixels( 8 ); AddClass( "tray-left" ); }
		var nav = AddChild<Sandbox.UI.Panel>( "ui-nav sb-tray-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs rubber" );
		_tabs.Add( "", SuperuserLocale.Text( "Emoji" ), "", "" );
		if ( view.Layout.Picker ) _tabs.Add( "gifs", SuperuserLocale.Text( "GIFs" ), "", "" );
		System.Action<string> tab = ChangeTab;
		_tabs.Changed = tab;
		System.Action close = () => { _tray.Cancel(); };
		SuperuserIconButton.Close( nav, close );
		_search = SuperuserSearchInput.Plain( this, "", "", SBMediaPolicy.QueryLimit );
		_search.AllowEmojiReplace = false;
		System.Func<string, bool> key = Key;
		_search.Keys = key;
		System.Action escape = Dismiss;
		_search.AddEventListener( "oncancel", escape );
		_compact = AddChild<Sandbox.UI.Panel>( "sb-tray-compact" );
		_collections = _compact.AddChild( new SuperuserSegmented() );
		_collections.AddClass( "rubber" );
		_collections.Add( "", SuperuserLocale.Text( "All" ), "", "" );
		_collections.Add( "stars", SuperuserLocale.Text( "Favorites" ), "star", "" );
		_collections.Add( "recent", SuperuserLocale.Text( "Recent" ), "", "" );
		System.Action<string> filter = value => { Refresh(); _search.Focus(); };
		_collections.Changed = filter;
		var density = _compact.AddChild<Sandbox.UI.Panel>( "sb-gif-density" );
		var label = density.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Compact GIFs" ), "compact-label" ) );
		var toggle = density.AddChild( new SuperuserToggle() );
		var hint = SuperuserLocale.Text( "Show smaller GIFs in chat and the picker. Show only [GIF] when chat is closed." );
		label.Tooltip = hint;
		toggle.Tooltip = hint;
		System.Action flip = toggle.Flip;
		label.AddEventListener( "onclick", flip );
		toggle.Set( _prefs.Collapse, false );
		System.Action<bool> compact = on =>
		{
			_prefs.SetCollapse( on );
			_view.MediaResized();
			_view.SetClass( "compact-gifs", on );
			_search.Focus();
		};
		toggle.Changed = compact;
		_list = AddChild<Sandbox.UI.Panel>( "superuser-scroll sb-tray-list" );
		_list.CanDragScroll = false;
		// Give the scroll view one stable child so wrapping tiles cannot shift its origin.
		_content = _list.AddChild<Sandbox.UI.Panel>( "sb-tray-content" );
	}

	float _top;
	float _height;
	float _width;

	public void Start( bool gifs )
	{
		_tabs.Set( gifs ? "gifs" : "", false );
		ChangeTab( _tabs.Value );
		Place();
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
		var height = MathF.Min( Gifs ? 456f : 316f, MathF.Max( 0f, flip ? below : above ) );
		var width = MathF.Min( 432f, _view.Box.Rect.Width * scale - 16f );
		var top = ((flip ? bar.Bottom : bar.Top) - _view.Box.Rect.Top) * scale + (flip ? 8f : -height - 8f);
		if ( top == _top && width == _width && height == _height ) return;
		_top = top;
		_width = width;
		_height = height;
		Style.Top = Sandbox.UI.Length.Pixels( top );
		// A docked chat can be just one line tall. Bound the popover by the screen, not the chat.
		Style.Width = Style.MaxWidth = Sandbox.UI.Length.Pixels( width );
		Style.Height = Style.MaxHeight = Sandbox.UI.Length.Pixels( height );
		SetClass( "above", !flip );
		SetClass( "narrow", width < 384f );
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

	void ChangeTab( string tab )
	{
		_search.Text = "";
		_search.MaxLength = Gifs ? Sandbox.Platform.Chat.MaxMessageLength : SBMediaPolicy.QueryLimit;
		_search.Placeholder = SuperuserLocale.Text( Gifs ? "Search GIFs or paste a link" : "Search emoji" );
		_compact.SetClass( "hidden", !Gifs );
		_tray.Selected( Gifs );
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

	void Refresh()
	{
		_revision = _prefs.Revision;
		_text = _search.Text ?? "";
		_query = SBChatText.Clean( _text, _search.MaxLength ?? SBMediaPolicy.QueryLimit ).Trim();
		ClearList();
		if ( Gifs ) Gallery();
		else Emoji();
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
				SuperuserSectionHeader.Add( _content, SuperuserLocale.Text( group ) );
				grid = _content.AddChild<Sandbox.UI.Panel>( "sb-tray-grid" );
			}
			AddTile( grid, name, false, ":" + name + ":" );
		}
		if ( _tiles.Count == 0 ) SuperuserEmptyState.Add( _content, SuperuserLocale.Text( "No matching emoji" ) );
	}

	void Gallery()
	{
		var grid = _content.AddChild<Sandbox.UI.Panel>( "sb-tray-grid sb-gif-grid" );
		if ( _query.StartsWith( "https://", System.StringComparison.OrdinalIgnoreCase ) )
		{
			if ( SBMediaPolicy.Allowed( _query, _view.Layout ) ) AddTile( grid, _query, true, "" );
			else SuperuserEmptyState.Add( _content, SuperuserLocale.Text( "Paste a complete link from an allowed media host." ) );
			return;
		}
		var filter = _collections.Value;
		var query = _query.ToLowerInvariant().Replace( ' ', '-' );
		if ( filter != "recent" ) Pictures( grid, _prefs.Images, query, false );
		if ( filter != "stars" ) Pictures( grid, _view.RecentGifs(), query, filter == "" );
		if ( _tiles.Count != 0 ) return;
		var hint = filter == "stars" ? "Star a GIF in chat to save it here." : "Paste a GIF link above or share one in chat.";
		SuperuserEmptyState.Add( _content, SuperuserLocale.Text( query == "" ? hint : "No matching GIFs" ) );
	}

	void Pictures( Sandbox.UI.Panel grid, List<string> urls, string query, bool skipSaved )
	{
		foreach ( var url in urls )
		{
			if ( skipSaved && _prefs.Starred( url ) ) continue;
			var title = _prefs.Title( url );
			if ( query != "" && !title.ToLowerInvariant().Replace( ' ', '-' ).Contains( query ) && !url.ToLowerInvariant().Contains( query ) ) continue;
			if ( SBMediaPolicy.Allowed( url, _view.Layout ) ) AddTile( grid, url, true, title );
		}
	}

	public override void Tick()
	{
		base.Tick();
		if ( !_view.Typing || _view.Muted || IsDeleting ) return;
		Place();
		if ( _list.Box.Rect.Height > 0f && !HasClass( "placed" ) ) AddClass( "placed" );
		if ( _text != _search.Text || Gifs && _revision != _prefs.Revision ) Refresh();
	}

	public bool VisibleTile( Sandbox.UI.Panel tile )
	{
		var frame = _list.Box.Rect;
		var rect = tile.Box.Rect;
		return rect.Bottom > frame.Top && rect.Top < frame.Bottom;
	}

	public void Pick( string id, bool image )
	{
		if ( image )
		{
			var text = _view.Entry.Text ?? "";
			var at = Math.Clamp( _view.Entry.CaretPosition, 0, text.Length );
			if ( at > 0 && !char.IsWhiteSpace( text[at - 1] ) ) id = " " + id;
			if ( at < text.Length && !char.IsWhiteSpace( text[at] ) ) id += " ";
			if ( text.Length + id.Length > _view.Entry.MaxLength ) { Line( "Not enough space in this message." ); return; }
			_tray.Insert( id );
		}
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
			if ( _view.Layout.Picker ) _tabs.Set( Gifs ? "" : "gifs", true );
			return true;
		}
		if ( key == "enter" || key == "pad_enter" )
		{
			if ( _text != _search.Text ) Refresh();
			else if ( _tiles.Count > 0 ) _tiles[_index].Pick();
			return true;
		}
		if ( _tiles.Count == 0 ) return false;
		// While editing the query, Left/Right move the caret, so Up/Down must visit every match.
		var columns = _prefs.Collapse ? 3 : 2;
		var stride = Gifs && _text == "" && _tiles.Count > columns ? columns : 1;
		var step = key == "down" ? stride : key == "up" ? -stride : 0;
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
