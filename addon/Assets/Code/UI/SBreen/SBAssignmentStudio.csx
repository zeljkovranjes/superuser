/// <summary>Reusable rank, player and preset source editor. Only the module's declared command can save.</summary>
public sealed class SBAssignmentStudio : Sandbox.UI.Panel
{
	SBViewWire _page;
	SBViewWire _node;
	SuperuserHost _host;
	SuperuserMenuRoot _root;
	Sandbox.UI.Panel _roles;
	Sandbox.UI.Panel _overrides;
	Sandbox.UI.Panel _presets;
	Sandbox.UI.Panel _workspace;
	SuperuserDropdown _person;
	SuperuserSegmented _mode;
	Sandbox.UI.Label _title;
	Sandbox.UI.Label _detail;
	Sandbox.UI.Label _notice;
	Sandbox.UI.Label _chatName;
	Sandbox.UI.Label _boardName;
	Sandbox.UI.Label _count;
	SBStyledText _chat;
	SBStyledText _board;
	SBStyleInput _input;
	SBWorkbenchFooter _foot;
	SuperuserButton _save;
	SuperuserButton _reset;
	SuperuserButton _preset;
	Dictionary<string, SBAssignmentItem> _items = new Dictionary<string, SBAssignmentItem>();
	SBAssignmentItem _current;
	int _menuVersion = -1;
	int _seen = -1;
	int _request;
	bool _allowed;
	bool _loading;
	bool _preview;
	bool _failed;
	string _savedId;
	string _submitted;
	string _original;

	public SBAssignmentStudio( SBViewWire page, SBViewWire node, bool preview )
	{
		_page = page;
		_node = node;
		_preview = preview;
		StyleSheet.Load( "/Code/UI/SBreen/SBAssignmentStudio.scss" );
		AddClass( "sb-assignment-studio" );
		var columns = AddChild<Sandbox.UI.Panel>( "assignment-columns" );
		var list = columns.AddChild<Sandbox.UI.Panel>( "ui-card studio-panel assignment-library superuser-scroll" );
		list.CanDragScroll = false;
		var heading = SuperuserSectionHeader.Add( list, SuperuserLocale.Text( "Roles" ) );
		System.Action reload = () => { _seen = -1; _failed = false; };
		heading.AddChild( new SuperuserIconButton( "reset", SuperuserLocale.Text( "Refresh" ), "", reload ) );
		_roles = list.AddChild<Sandbox.UI.Panel>( "assignment-group" );
		SuperuserSectionHeader.Add( list, SuperuserLocale.Text( "Player overrides" ) );
		_person = list.AddChild( new SuperuserDropdown() );
		_person.SearchById = true;
		System.Action<string> choose = id => { if ( id != "" && _items.ContainsKey( "player:" + id ) ) Pick( _items["player:" + id] ); };
		_person.Changed = choose;
		_overrides = list.AddChild<Sandbox.UI.Panel>( "assignment-group" );
		SuperuserSectionHeader.Add( list, SuperuserLocale.Text( "Presets" ) );
		_presets = list.AddChild<Sandbox.UI.Panel>( "assignment-group" );
		_workspace = columns.AddChild<Sandbox.UI.Panel>( "assignment-workspace ui-scroll-column" );
		_notice = SBAssignmentItem.Caption( _workspace, "", "assignment-notice hidden" );
		var headingBar = _workspace.AddChild<Sandbox.UI.Panel>( "assignment-heading" );
		var identity = headingBar.AddChild<Sandbox.UI.Panel>( "assignment-identity" );
		_title = SBAssignmentItem.Caption( identity, "", "assignment-title" );
		_detail = SBAssignmentItem.Caption( identity, "", "assignment-detail" );
		_mode = headingBar.AddChild<Sandbox.UI.Panel>( "ui-nav" ).AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_mode.AddClass( "tabs" );
		_mode.Add( "rank", SuperuserLocale.Text( "Rank default" ), "", "" );
		_mode.Add( "custom", SuperuserLocale.Text( "Custom" ), "", "" );
		System.Action<string> change = mode => SelectScope( mode );
		_mode.Changed = change;
		var previews = _workspace.AddChild<Sandbox.UI.Panel>( "assignment-previews" );
		var chat = Tile( previews, "message", "Chat" );
		_chat = chat.AddChild( new SBStyledText() );
		_chatName = SBAssignmentItem.Caption( chat, "", "assignment-author" );
		SBAssignmentItem.Caption( chat.Parent, SuperuserLocale.Text( "Ready when you are!" ), "assignment-message" );
		var board = Tile( previews, "grid", "Scoreboard / Tag" );
		_board = board.AddChild( new SBStyledText() );
		_boardName = SBAssignmentItem.Caption( board, "", "assignment-author" );
		var editor = _workspace.AddChild<Sandbox.UI.Panel>( "ui-card studio-panel assignment-editor" );
		var caption = SuperuserSectionHeader.Add( editor, SuperuserLocale.Text( "Styled text" ) );
		_count = SBAssignmentItem.Caption( caption, "", "assignment-count" );
		System.Action search = SearchEffects;
		caption.AddChild( new SuperuserIconButton( "search", SuperuserLocale.Text( "Search effects" ), "", search ) ).AddClass( "assignment-search" );
		_input = editor.AddChild( new SBStyleInput() );
		System.Action<string> changed = value =>
		{
			if ( _current is null ) return;
			_mode.Set( "custom", false );
			_current.Draft = value;
			Preview();
		};
		_input.Changed = changed;
		_foot = AddChild( new SBWorkbenchFooter() );
		System.Action preset = SavePreset;
		_preset = _foot.Button( "Save as Preset", false, preset );
		_preset.LeadingIcon( "star" );
		System.Action reset = Reset;
		_reset = _foot.Button( "Reset", false, reset );
		System.Action save = () => { if ( _current is not null ) Send( _current.Scope, _current.Key, Value() ); };
		_save = _foot.Button( "Save", true, save );
		Busy();
		if ( !preview )
		{
			SuperuserLatticeLoader.SetBusy( _workspace, true );
			return;
		}
		AddClass( "sb-passive" );
		var example = new SBAssignmentItem { Scope = "rank", Key = "moderator", Rank = "moderator", Title = "Moderator", Source = "", Color = "#91c9ff", Inherited = "Moderator" };
		_items[example.Id] = example;
		example.Add( _roles, this );
		_person.Add( "", SuperuserLocale.Text( "Choose a player" ) );
		Pick( example );
	}

	static Sandbox.UI.Panel Tile( Sandbox.UI.Panel parent, string icon, string title )
	{
		var tile = parent.AddChild<Sandbox.UI.Panel>( "ui-card studio-panel assignment-tile" );
		var bar = SuperuserSectionHeader.Add( tile, SuperuserLocale.Text( title ) );
		bar.SetChildIndex( SuperuserIcons.Add( bar, icon ), 0 );
		return tile.AddChild<Sandbox.UI.Panel>( "assignment-sample" );
	}

	bool Current()
	{
		if ( _preview || IsDeleting || Parent is null || !IsValid ) return false;
		_root ??= SuperuserMenuSections.Root( this );
		if ( _root is null || !_root.IsOpen ) return false;
		var data = _root.Data;
		if ( _menuVersion != data.Version() )
		{
			_menuVersion = data.Version();
			_allowed = data.Has( _node.Arg( "perm", -1, "" ) ) && SBPageActions.Current( data, _page );
		}
		return _allowed;
	}

	public override void Tick()
	{
		base.Tick();
		var width = Box.Rect.Width * ScaleFromScreen;
		SetClass( "narrow", width > 0 && width < 650f );
		if ( !Current() || !IsVisible || _loading ) return;
		if ( _request != 0 )
		{
			var result = _root.Data.Result( _request );
			if ( result is not null && result.State == "pending" ) return;
			_request = 0;
			if ( result is not null && result.State == "ok" ) _seen = -1;
			else _savedId = null;
			Busy();
		}
		if ( _host is null || !_host.IsValid() ) _host = SuperuserHost.Find( Game.ActiveScene );
		if ( _host is null || _seen == _host.LabelVersion ) return;
		var hub = SBHub.Find();
		if ( hub is null ) return;
		_seen = _host.LabelVersion;
		_loading = true;
		Busy();
		System.Action<JsonObject> receive = reply =>
		{
			_loading = false;
			if ( !Current() ) { _seen = -1; return; }
			var error = SuperuserMenuHostRows.Text( reply, "error" );
			_failed = error != "";
			SuperuserLatticeLoader.SetBusy( _workspace, false );
			_notice.Text = error;
			_notice.SetClass( "hidden", !_failed );
			if ( !_failed ) Populate( reply["rows"] as JsonArray );
			Busy();
		};
		hub.Records.RequestSnapshot( hub, _node.Module, "", receive );
	}

	void Populate( JsonArray rows )
	{
		var previous = _items;
		_items = new Dictionary<string, SBAssignmentItem>();
		_roles.DeleteChildren( true );
		_presets.DeleteChildren( true );
		_overrides.DeleteChildren( true );
		_person.ClearChoices();
		_person.Add( "", SuperuserLocale.Text( "Choose a player" ) );
		SBAssignmentItem first = null;
		for ( int i = 0; i < rows.Count; i++ )
		{
			var item = SBAssignmentItem.Read( rows[i] as JsonObject );
			var id = item.Id;
			_items[id] = item;
			if ( previous.ContainsKey( id ) ) item.Draft = previous[id].Draft;
			if ( id == _savedId && item.Source == _submitted && item.Draft == _original ) item.Draft = null;
			if ( item.Scope == "rank" )
			{
				first ??= item;
				item.Inherited = SBTextEffects.Escape( item.Title );
				item.Add( _roles, this );
			}
			else if ( item.Scope == "player" )
			{
				var role = _items["rank:" + item.Rank];
				item.Inherited = role.Saved;
				_person.AddWithHint( item.Key, item.Title, role.Title );
				if ( item.Source != "" ) item.Add( _overrides, this );
			}
			else item.Add( _presets, this );
		}
		if ( _presets.ChildrenCount == 0 ) SuperuserEmptyState.Add( _presets, SuperuserLocale.Text( "No saved presets" ) );
		_savedId = null;
		var selected = _current is not null && _items.ContainsKey( _current.Id ) ? _items[_current.Id] : first;
		var keep = _current is not null && selected.Id == _current.Id && selected.Draft is not null;
		_current = null;
		Select( selected, keep );
	}

	public void Pick( SBAssignmentItem item )
	{
		if ( !item.Preset ) { if ( item != _current ) Select( item, false ); return; }
		if ( _current is null ) return;
		_current.Draft = item.Source;
		_mode.Set( "custom", false );
		_input.Set( item.Source );
		_input.FocusField();
		Preview();
	}

	void Select( SBAssignmentItem item, bool keep )
	{
		if ( _current is not null && _current.Button is not null ) _current.Button.RemoveClass( "selected" );
		_current = item;
		if ( item.Button is not null ) item.Button.AddClass( "selected" );
		var player = item.Scope == "player";
		_person.Set( player ? item.Key : "", false );
		_title.Text = item.Title;
		_detail.Text = player ? _items["rank:" + item.Rank].Title + " / " + item.Key : SuperuserLocale.Text( "Role" ) + " / " + item.Key;
		var who = player ? item.Title : SBChatText.Clean( Connection.Local?.DisplayName ?? "Player", 48 );
		_chatName.Text = who + ":";
		_boardName.Text = who;
		_input.RankColor = item.Color;
		if ( !keep )
		{
			_mode.Set( item.Draft is null && item.Source == "" ? "rank" : "custom", false );
			_input.Set( item.Draft ?? item.Saved );
		}
		foreach ( var preset in _items.Values ) if ( preset.Preset ) preset.Mini.Show( preset.Source, item.Color );
		Preview();
	}

	void SearchEffects()
	{
		if ( !Current() || _current is null || _loading ) return;
		_input.HideHints();
		var id = _current.Id;
		System.Func<bool> valid = () => Current() && _current is not null && _current.Id == id;
		System.Action<string> apply = value => _input.Insert( value );
		System.Func<string, List<SBStudioChoice>> choices = Effects;
		SBStudioPicker.Open( this, "effects", valid, choices, apply, null, null );
	}

	List<SBStudioChoice> Effects( string query )
	{
		var rows = new List<SBStudioChoice>();
		foreach ( var name in SBTextEffects.Names() )
		{
			var effect = SBTextEffects.Find( name );
			var text = name + " " + effect.Category + " " + effect.Description;
			if ( query != "" && text.IndexOf( query, System.StringComparison.OrdinalIgnoreCase ) < 0 ) continue;
			var args = effect.Parameters;
			var space = args == "" || args.StartsWith( ":" ) || args.StartsWith( "=" ) ? "" : " ";
			var tag = "[" + name + space + args + "]";
			if ( effect.Name != "reset" && effect.Name != "hr" && effect.Name != "divider" && effect.Name != "line" && effect.Name != "dots" && effect.Name != "stars" ) tag += "[/]";
			rows.Add( new SBStudioChoice { Name = name, Kind = effect.Category, Key = tag, Sub = effect.Description } );
		}
		return rows;
	}

	void SelectScope( string mode )
	{
		if ( _current is null ) return;
		if ( mode == "custom" )
		{
			_input.Set( _current.Draft ?? _current.Saved );
			_input.FocusField();
		}
		else _input.Set( _current.Inherited );
		Preview();
	}

	string Value() => _mode.Value == "rank" ? "" : _input.Value;

	void Preview()
	{
		var source = _input.Value;
		_chat.Show( source, _current.Color );
		_board.Show( source, _current.Color );
		_count.Text = source.Length + " / " + SBStyleBook.Limit;
		Busy();
	}

	void Busy()
	{
		var available = !_preview && !_loading && !_failed && _request == 0 && _current is not null;
		var valid = !string.IsNullOrWhiteSpace( _input.Value );
		var dirty = _current is not null && Value() != _current.Source;
		var waiting = _request != 0 || _loading || _current is null;
		_foot.ShowStatus( _failed ? "Error" : _preview ? "Preview only" : _request != 0 ? "Saving" : waiting ? "Loading" : dirty ? "Unsaved" : "Saved",
			_failed ? "error" : waiting ? "pending" : dirty || _preview ? "warn" : "ok",
			_current is null ? "" : _current.Title );
		_save.SetEnabled( available && valid && dirty, SuperuserLocale.Text( "Change the source or choose rank default." ) );
		_reset.SetEnabled( available && (_current.Source != "" || _mode.Value == "custom"), SuperuserLocale.Text( "Already using the rank default." ) );
		_preset.SetEnabled( available && valid, SuperuserLocale.Text( "Enter styled text first." ) );
	}

	void Reset()
	{
		if ( _current.Source == "" )
		{
			_current.Draft = null;
			_mode.Set( "rank", true );
			return;
		}
		Send( _current.Scope, _current.Key, "" );
	}

	bool Send( string scope, string key, string source )
	{
		if ( !Current() || _loading || _request != 0 || _failed || !SBStyleBook.Valid( scope, key, source ) ) return false;
		var line = SuperuserTokenizer.Join( new List<string> { _node.Command, scope, key, source }, 0 );
		var done = source != "" ? "Saved" : scope == "preset" ? "Preset removed" : "Using rank default";
		_request = SuperuserMenuSections.Change( this, line, SuperuserLocale.Text( done ), "" );
		if ( _request == 0 ) return false;
		_savedId = scope + ":" + key;
		_submitted = source;
		_original = _current.Draft;
		Busy();
		return true;
	}

	void SavePreset()
	{
		if ( !Current() ) return;
		var source = _input.Value;
		var modal = SuperuserModal.Open( this, "sm", SuperuserLocale.Text( "Save as Preset" ), _current.Title );
		modal.Body.AddChild( new SBStyledText() ).Show( source, _current.Color );
		var field = SuperuserSearchInput.Plain( modal.Body, SuperuserLocale.Text( "Preset name" ), "", 40 );
		var error = modal.Body.AddChild( new Sandbox.UI.Label( "", "modal-text" ) );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action save = () =>
		{
			var key = (field.Text ?? "").Trim();
			if ( !SBStyleBook.Valid( "preset", key, source ) ) error.Text = SuperuserLocale.Text( "Enter a preset name." );
			else if ( _items.ContainsKey( "preset:" + key ) || _items.ContainsKey( "example:" + key ) ) error.Text = SuperuserLocale.Text( "That preset name is already in use." );
			else if ( Send( "preset", key, source ) ) modal.Close();
		};
		modal.AddAction( SuperuserLocale.Text( "Save" ), "primary", save );
		System.Func<string,bool> keys = key => { if ( key != "enter" ) return false; save(); return true; };
		field.Keys = keys;
		field.Focus();
	}

	public void DeletePreset( SBAssignmentItem preset )
	{
		if ( !Current() || _request != 0 ) return;
		System.Action remove = () => { Send( "preset", preset.Key, "" ); };
		SuperuserModal.Confirm( this, SuperuserLocale.Text( "Delete preset" ), preset.Title, SuperuserLocale.Text( "Delete" ), remove );
	}
}
