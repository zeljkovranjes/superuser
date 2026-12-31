/// <summary>Native editors retain their focus and in-progress input across unchanged renders.</summary>
public sealed class SBWorkbenchField : Sandbox.UI.Panel
{
	SBGuiView _view;
	SBGuiNode _node;
	string _kind, _caption, _hint, _value, _part;
	string[] _choices;
	double _low, _high;
	bool _valid;
	SuperuserDropdown _choice;
	SuperuserSegmented _tabs;
	SuperuserToggle _toggle;
	SuperuserSlider _slider;
	SuperuserTextField _entry;
	SuperuserColourSwatch _swatch;
	SuperuserColourPanel _picker;
	SuperuserModal _dialog, _review;
	List<SuperuserAction> _icons;
	List<string> _keys;
	SBWorkbenchLayer _layer;
	SBWorkbenchChoices _directory;
	Sandbox.UI.Label _warning;
	Dictionary<string, string> _players;
	SuperuserHost _host;
	SuperuserUserPicker _offline;
	SuperuserMenuPage _search, _identity;
	string _query;
	Dictionary<string, string> _stats;
	double _nextChoices;
	Sandbox.UI.Label _statWarning;
	SuperuserDropdown _insert;
	int _caret = -1;

	public bool Active() => _valid && IsValid && !IsDeleting && IsVisible && _view.Interactive && _view.Mount.Active
		&& !_view.Mount.Run.Closed && _view.Mount.Run.Tree.Nodes.ContainsKey( _node.Id ) && _view.Mount.Run.Tree.Nodes[_node.Id] == _node;

	public bool Matches( SBGuiNode node )
	{
		if ( node.Field != _kind || node.Caption != _caption || node.Hint != _hint || node.Low != _low || node.High != _high ) return false;
		if ( _view.Mount.Run.Tree.Nodes[node.Parent].Text != _part ) return false;
		if ( (_kind == "icon" || _kind == "action" || _kind == "note" || _kind == "confirm" || _kind == "symbol") && node.Text != _value ) return false;
		if ( node.Choices != _choices )
		{
			if ( node.Choices is null || _choices is null || node.Choices.Length != _choices.Length ) return false;
			for ( int i = 0; i < _choices.Length; i++ ) if ( _choices[i] != node.Choices[i] ) return false;
		}
		return _value == node.Text || _valid == SBWorkbenchRules.Valid( node );
	}

	public void Build( SBGuiWidget widget, SBGuiView view )
	{
		_view = view;
		_node = widget.Node;
		_kind = _node.Field;
		_caption = _node.Caption;
		_hint = _node.Hint;
		_choices = _node.Choices;
		_low = _node.Low;
		_high = _node.High;
		_valid = SBWorkbenchRules.Valid( _node );
		_part = view.Mount.Run.Tree.Nodes[_node.Parent].Text;
		var line = _part == "section" || _part == "inspector" || _part == "layers";
		var selector = SBWorkbenchChoices.Selector( _kind ) || _kind == "requiredRole" || _kind == "person" || _kind == "team";
		widget.SetClass( "wb-picker", _kind == "choice" || _kind == "targetChoice" || _kind == "designs" || _kind == "liveDesigns" || selector );
		widget.SetClass( "wb-wide", _kind == "text" || _kind == "tabs" || _kind == "layer" );
		AddClass( "wb-line" );
		if ( !_valid )
		{
			AddClass( "wb-disabled" );
			Label( SBWorkbenchRules.Text( _caption, SBWorkbenchRules.TextLimit, false ) ? _caption : SuperuserLocale.Text( "Unavailable" ), "wb-key" );
			Tooltip = SuperuserLocale.Text( "Invalid studio field" );
			return;
		}
		if ( _hint != "" ) Tooltip = _hint;
		if ( _kind == "layer" )
		{
			_layer = AddChild( new SBWorkbenchLayer( this, _view, _node ) );
			return;
		}
		if ( _kind == "note" )
		{
			SBWorkbenchControl.Literal( AddChild( new Sandbox.UI.Label( "", "wb-note" ) ) ).Text = _node.Text;
			return;
		}
		if ( _kind == "action" || _kind == "icon" || _kind == "import" || _kind == "export" || _kind == "confirm" || _kind == "prompt" )
		{
			System.Action press = Press;
			if ( _kind == "action" || _kind == "confirm" && (_node.Text == "" || _node.Text == "primary") || _kind == "prompt" && _choices is null )
			{
				var button = AddChild( new SuperuserButton( "", _node.Text == "primary" ? "primary" : "secondary", press ) );
				SBWorkbenchControl.Literal( button.Caption ).Text = _caption;
				return;
			}
			if ( _kind == "import" || _kind == "export" )
			{
				SBWorkbenchTransfer.Add( this, _kind == "export", press, _caption );
				return;
			}
			var icon = _kind == "prompt" ? _choices[0] : _node.Text;
			SBWorkbenchIcon.Add( this, icon, _caption, press );
			return;
		}
		var stacked = selector || _kind == "stat" || _kind == "template" || _kind == "automatic" || _kind == "optionalColor" || _kind == "multiline"
			|| _kind == "icons" || _kind == "tabs" || _part == "layers" && (_kind == "text" || _kind == "choice") || line && _caption.Length > 16 && _kind != "toggle";
		if ( stacked ) AddClass( "wb-vertical" );
		if ( line && !stacked && _caption != "" ) AddClass( "wb-property" );
		if ( _caption != "" && (line || _kind == "toggle" || stacked) ) Label( _caption, "wb-key" ).Tooltip = _caption;
		switch ( _kind )
		{
			case "text": case "number": case "color": case "optionalColor": case "automatic": case "multiline": Input(); break;
			case "toggle":
				_toggle = AddChild( new SuperuserToggle() );
				System.Action<bool> flip = on => Change( on ? "true" : "false" );
				_toggle.Changed = flip;
				break;
			case "slider":
				_slider = AddChild( new SuperuserSlider { Min = (float)_low, Max = (float)_high, Default = (float)SuperuserArgumentParser.ReadNumber( _node.Text ), Decimals = 3 } );
				System.Action<float> slide = n => Change( SuperuserArgumentParser.Format( Math.Clamp( Math.Round( (double)n, 3 ), _low, _high ) ) );
				_slider.Changed = slide;
				break;
			case "symbol":
				System.Action symbols = Symbols;
				SBWorkbenchIcon.Add( this, SuperuserIcons.Glyph( _node.Text ) == "" ? "help" : _node.Text, SuperuserLocale.Text( "Choose an icon" ), symbols );
				break;
			case "stat": case "template":
				if ( _kind == "template" )
				{
					Input();
					_insert = AddChild( new SuperuserDropdown { SearchById = true, Placeholder = SuperuserLocale.Text( "Insert value" ) } );
					System.Action<string> insert = Insert;
					_insert.Changed = insert;
				}
				else
				{
					_choice = AddChild( new SuperuserDropdown { SearchById = true, Placeholder = _caption } );
					System.Action<string> choose = Change;
					_choice.Changed = choose;
				}
				_statWarning = SBWorkbenchControl.Literal( AddChild( new Sandbox.UI.Label( "", "wb-note wb-unavailable" ) ) );
				Stats();
				break;
			case "role": case "requiredRole": case "target": case "permission": case "player": case "person": case "team":
				_choice = AddChild( new SuperuserDropdown { SearchById = true, Placeholder = SuperuserLocale.Format( "Choose {0}", _caption.ToLowerInvariant() ) } );
				foreach ( var child in _choice.Descendants ) if ( child is Sandbox.UI.Label label ) SBWorkbenchControl.Literal( label );
				System.Action<string> select = SelectKey;
				_choice.Changed = select;
				_warning = Label( "", "wb-warning" );
				if ( _kind == "player" || _kind == "target" || _kind == "person" || _kind == "team" )
				{
					_players = new Dictionary<string, string>();
					_host = SuperuserHost.Find( view.Mount.App.Hub.Scene );
				}
				if ( _kind == "person" ) Offline();
				if ( _kind == "team" ) Input();
				RefreshChoices();
				break;
			case "designs": case "liveDesigns": case "targetChoice": case "choice": case "tabs": case "icons": Options(); break;
		}
	}

	Sandbox.UI.Label Label( string text, string style )
	{
		var label = SBWorkbenchControl.Literal( SuperuserText.Clip( AddChild( new Sandbox.UI.Label( "", style ) ) ) );
		label.Text = text;
		return label;
	}

	void Options()
	{
		System.Action<string> select = Change;
		Sandbox.UI.Panel buttons = null;
		if ( _kind == "choice" || _kind == "targetChoice" || _kind == "designs" || _kind == "liveDesigns" )
		{
			_choice = AddChild( new SuperuserDropdown { Placeholder = _caption } );
			if ( _kind == "targetChoice" )
			{
				_players = new Dictionary<string, string>();
				_host = SuperuserHost.Find( _view.Mount.App.Hub.Scene );
			}
			foreach ( var child in _choice.Descendants ) if ( child is Sandbox.UI.Label label ) SBWorkbenchControl.Literal( label );
			_choice.Changed = select;
			if ( _kind == "targetChoice" ) { RefreshChoices(); return; }
			if ( _kind == "designs" || _kind == "liveDesigns" )
			{
				System.Action<string> choose = LoadDesign;
				_choice.Changed = choose;
			}
			if ( _kind == "designs" )
			{
				var presets = "," + _view.Mount.Run.Designs?.Info( "presets" ) + ",";
				for ( int i = 0; i < 2; i++ )
				{
					_choice.AddGroup( i == 0 ? SuperuserLocale.Text( "Built-in presets" ) : SuperuserLocale.Text( "Saved designs" ) );
					foreach ( var item in _choices )
					{
						var key = SBWorkbenchRules.Key( item );
						if ( presets.Contains( "," + key + "," ) == (i == 0) ) _choice.Add( key, SBWorkbenchRules.Label( item ) );
					}
				}
				return;
			}
		}
		else if ( _kind == "tabs" )
		{
			_tabs = AddChild<Sandbox.UI.Panel>( "ui-nav" ).AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
			_tabs.AddClass( "tabs" );
			_tabs.Changed = select;
		}
		else
		{
			buttons = AddChild<Sandbox.UI.Panel>( _choices.Length == 9 ? "wb-icons wb-nine" : "wb-icons" );
			_icons = new List<SuperuserAction>();
			_keys = new List<string>();
		}
		foreach ( var item in _choices )
		{
			var key = SBWorkbenchRules.Key( item );
			var label = SBWorkbenchRules.Label( item );
			if ( _choice is not null ) _choice.Add( key, label );
			else if ( _tabs is not null )
			{
				var cell = (SuperuserButton)_tabs.Add( key, label, "", label );
				SBWorkbenchControl.Literal( cell.Caption );
			}
			else IconOption( buttons, key, label );
		}
	}

	string TargetLabel( string id )
	{
		if ( id == "-" ) return SuperuserLocale.Text( "Empty" );
		if ( _directory is not null )
		{
			var role = _directory.Roles.IndexOf( id );
			if ( role >= 0 ) return _directory.Titles[role];
		}
		if ( _players.ContainsKey( id ) ) return SBChatText.Clean( _players[id], 64 );
		return id;
	}

	bool RosterChanged()
	{
		if ( _players is null || _host is null || !_host.IsValid() ) return false;
		var count = 0;
		foreach ( var player in Connection.All )
		{
			if ( _host.Vanish.IsOnlineVanished( player ) ) continue;
			var id = SuperuserHostState.PlayerId( player );
			if ( id is null ) continue;
			count++;
			if ( !_players.ContainsKey( id ) || _players[id] != PlayerValue( player, id ) ) return true;
		}
		return count != _players.Count;
	}

	string PlayerValue( Connection player, string id ) => _kind == "team" ? _view.Mount.App.Reader.Value( id, "team" ) : player.DisplayName;

	void SelectKey( string value )
	{
		if ( !Active() ) return;
		if ( _directory != _view.Mount.Run.Designs?.Choices || RosterChanged() ) { RefreshChoices(); return; }
		Change( value );
	}

	void RefreshChoices()
	{
		_directory = _view.Mount.Run.Designs?.Choices;
		_choice.ClearChoices();
		if ( _kind == "role" || _kind == "permission" ) _choice.Add( "", SuperuserLocale.Text( "Everyone" ) );
		else if ( _kind == "player" || _kind == "target" ) _choice.Add( "", SuperuserLocale.Text( "None" ) );
		if ( _directory is not null && _kind == "permission" )
		{
			foreach ( var key in _directory.Permissions ) _choice.Add( key, key );
		}
		if ( _directory is not null && (_kind == "role" || _kind == "requiredRole" || _kind == "target") )
		{
			if ( _kind == "target" ) _choice.AddGroup( SuperuserLocale.Text( "Roles" ) );
			for ( int i = 0; i < _directory.Roles.Count; i++ ) _choice.Add( _directory.Roles[i], _directory.Titles[i] );
		}
		if ( _players is not null )
		{
			_players.Clear();
			if ( _kind == "player" || _kind == "target" || _kind == "person" ) _choice.AddGroup( SuperuserLocale.Text( "Online players" ) );
			var teams = _kind == "team" ? new HashSet<string>() : null;
			if ( _host is not null && _host.IsValid() ) foreach ( var player in Connection.All )
			{
				if ( _host.Vanish.IsOnlineVanished( player ) ) continue;
				var id = SuperuserHostState.PlayerId( player );
				if ( id is null ) continue;
				var value = PlayerValue( player, id );
				_players[id] = value;
				if ( teams is not null )
				{
					if ( value != "" && SBWorkbenchRules.Text( value, 64, false ) && teams.Add( value ) ) _choice.Add( value, value );
				}
				else if ( _kind == "person" ) _choice.Add( id, SBChatText.Clean( value, 64 ) );
				else if ( _kind != "targetChoice" ) _choice.AddWithHint( id, SBChatText.Clean( value, 64 ), id );
			}
			if ( _kind == "targetChoice" )
			{
				foreach ( var item in _choices ) _choice.Add( SBWorkbenchRules.Key( item ), TargetLabel( SBWorkbenchRules.Label( item ) ) );
				return;
			}
			if ( teams is not null ) _choice.SetClass( "wb-hidden", teams.Count == 0 );
		}
		CheckSelection();
	}

	void CheckSelection()
	{
		var id = _node.Text;
		var warning = "";
		if ( _kind == "team" ) warning = _choice.HasClass( "wb-hidden" ) ? "No teams are visible. Enter a team name." : "";
		else if ( _kind == "person" )
		{
			_identity = null;
			if ( id != "" && !_players.ContainsKey( id ) )
			{
				warning = "Offline";
				if ( SuperuserSteamId.IsValid( id ) ) _identity = Seen( id );
			}
		}
		else if ( _directory is null && _kind != "player" ) warning = "Loading server choices…";
		else if ( id != "" && _kind == "permission" && !_directory.Permissions.Contains( id ) ) warning = "Unknown permission. Choose a registered key.";
		else if ( id != "" && _kind != "permission" && (_players is null || !_players.ContainsKey( id )) && (_kind == "player" || !_directory.Roles.Contains( id )) )
			warning = SuperuserSteamId.IsValid( id ) ? "Player unavailable." : "Role no longer exists.";
		_warning.Text = SuperuserLocale.Text( warning );
		_warning.SetClass( "wb-hidden", warning == "" );
		ShowChoice();
	}

	public override void Tick()
	{
		base.Tick();
		if ( !IsVisible ) return;
		if ( _insert is not null && _entry.HasFocus ) _caret = _entry.CaretPosition;
		if ( _offline is not null ) OfflineReply();
		if ( _statWarning is not null || _kind == "team" )
		{
			if ( RealTime.NowDouble < _nextChoices ) return;
			_nextChoices = RealTime.NowDouble + 0.5;
			if ( _statWarning is not null ) { Stats(); return; }
		}
		if ( _warning is null && _kind != "targetChoice" ) return;
		if ( _directory != _view.Mount.Run.Designs?.Choices || RosterChanged() ) RefreshChoices();
	}

	void LoadDesign( string name )
	{
		if ( !Active() ) return;
		_choice.Set( _node.Text, false );
		if ( _view.Mount.Run.Designs?.Info( "unsaved" ) != "true" ) { Change( name ); return; }
		System.Action replace = () => Change( name );
		_dialog = SuperuserModal.Confirm( this, SuperuserLocale.Text( "Replace draft?" ), SuperuserLocale.Format( "Replace your unsaved edits with “{0}”? You can undo this.", name ), SuperuserLocale.Text( "Replace" ), replace );
	}

	void Prompt()
	{
		var designs = _view.Mount.Run.Designs;
		var modal = SuperuserModal.Open( this, "sm", _caption, "" );
		if ( _hint != "" ) SBWorkbenchControl.Literal( modal.Body.AddChild( new Sandbox.UI.Label( "", "modal-text" ) ) ).Text = _hint;
		_dialog = modal;
		var field = SuperuserSearchInput.Plain( modal.Body, SuperuserLocale.Text( "Design name" ), "", 40 );
		field.Text = _node.Text;
		var error = SBWorkbenchControl.Literal( modal.Body.AddChild( new Sandbox.UI.Label( "", "modal-text" ) ) );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "secondary", cancel );
		System.Action submit = () =>
		{
			if ( !Active() || modal.Layer.IsClosing || designs != _view.Mount.Run.Designs ) return;
			var name = (field.Text ?? "").Trim();
			if ( !SBDesignSchema.ValidName( name ) ) { error.Text = SuperuserLocale.Text( "Use 1 to 40 letters, digits, spaces, apostrophes or hyphens." ); return; }
			if ( designs is not null )
			{
				var existing = "," + designs.Info( "saved" ) + ",";
				var presets = "," + designs.Info( "presets" ) + ",";
				if ( presets.Contains( "," + name + "," ) || existing.Contains( "," + name + "," ) && (name != designs.Info( "name" ) || name != _node.Text) )
				{
					error.Text = SuperuserLocale.Text( "Choose a different name. That design already exists." );
					return;
				}
			}
			Change( name );
			modal.Close();
		};
		SBWorkbenchControl.Literal( modal.AddAction( _caption, "primary", submit ).Caption );
		LiteralTitles( modal );
		System.Func<string, bool> key = button => { if ( button != "enter" && button != "pad_enter" ) return false; submit(); return true; };
		field.Keys = key;
		field.Focus();
	}

	static void LiteralTitles( SuperuserModal modal )
	{
		foreach ( var child in modal.Descendants ) if ( child is Sandbox.UI.Label label ) SBWorkbenchControl.Literal( label );
	}

	void Symbols()
	{
		if ( !Active() ) return;
		System.Action<string> choose = Change;
		_dialog = SBWorkbenchIcon.Pick( this, _node.Text, choose );
	}

	void Offline()
	{
		_offline = AddChild( new SuperuserUserPicker( SuperuserLocale.Text( "Offline name or Steam ID" ) ) );
		System.Action<string> lookup = text =>
		{
			if ( !Active() ) return;
			_query = text;
			_search = Seen( text );
			if ( _search is null ) _offline.Show( text, null, SuperuserLocale.Text( "Offline names need access to Players. Enter a Steam ID." ) );
		};
		System.Action<string> resolved = id =>
		{
			if ( !Active() || !SuperuserSteamId.IsValid( id ) ) return;
			_search = null;
			_offline.Text = "";
			Change( id );
		};
		System.Action<SuperuserUserSuggestion> picked = user =>
		{
			if ( !Active() ) return;
			_view.Mount.App.Reader.Remember( SuperuserMenuSections.Root( this ), user.SteamId, user.Name );
			resolved.Invoke( user.SteamId );
		};
		_offline.Asked = lookup;
		_offline.Resolved = resolved;
		_offline.Picked = picked;
	}

	SuperuserMenuPage Seen( string text )
	{
		var root = SuperuserMenuSections.Root( this );
		if ( root is null || !root.IsOpen || !root.Allowed( "players" ) ) return null;
		return root.Data.Page( new SuperuserMenuQuery { List = "seen", Search = text } );
	}

	void OfflineReply()
	{
		if ( _identity is not null && _identity.State != "pending" )
		{
			if ( _identity.State == "ok" && !_identity.Stale && Active() )
				foreach ( var item in _identity.Items )
					if ( item is SuperuserMenuPlayer player && player.SteamId == _node.Text && player.Name != "" )
					{
						var reader = _view.Mount.App.Reader;
						reader.Remember( SuperuserMenuSections.Root( this ), player.SteamId, player.Name );
						var display = reader.Title( "player", player.SteamId );
						if ( display != "" ) _warning.Text = display + " (offline)";
					}
			_identity = null;
		}
		if ( _search is null || _search.State == "pending" ) return;
		var reply = _search;
		_search = null;
		if ( !Active() || !_offline.IsOpen ) return;
		var found = new List<SuperuserUserSuggestion>();
		if ( reply.State == "ok" && !reply.Stale )
			foreach ( var item in reply.Items )
				if ( item is SuperuserMenuPlayer player ) found.Add( new SuperuserUserSuggestion { Name = player.Name, SteamId = player.SteamId } );
		_offline.Show( _query, found, reply.Problem );
	}

	void Stats()
	{
		var stats = SBPublicCatalog.Choices( _view.Mount.App.Reader );
		if ( _stats == stats || _stats is not null && _stats.Count == 0 && stats.Count == 0 ) return;
		_stats = stats;
		var list = _insert ?? _choice;
		list.ClearChoices();
		if ( _insert is not null )
		{
			list.Add( "value", SuperuserLocale.Text( "Selected stat" ) );
			list.Add( "max", SuperuserLocale.Text( "Maximum" ) );
		}
		list.Add( "distance", SuperuserLocale.Text( "Distance" ) );
		list.Add( "aimed", SuperuserLocale.Text( "Looking at player" ) );
		list.Add( "clear", SuperuserLocale.Text( "In clear view" ) );
		foreach ( var key in stats.Keys ) list.Add( key, stats[key] );
		StatWarning();
	}

	void StatWarning()
	{
		var key = _node.Text;
		var missing = _kind == "stat" && key != "" && key != "distance" && key != "aimed" && key != "clear" && !_stats.ContainsKey( key );
		_statWarning.Text = missing ? SuperuserLocale.Text( "This stat is unavailable. Check Settings > Shared game stats." ) : "";
		_statWarning.SetClass( "wb-hidden", !missing );
		if ( _kind == "stat" ) ShowChoice();
	}

	void Insert( string key )
	{
		if ( !Active() ) return;
		_insert.Set( "", false );
		var token = "{" + key + "}";
		var text = _entry.Text;
		if ( text.Length + token.Length > Math.Min( SBWorkbenchRules.TextLimit, _high ) )
		{
			_statWarning.Text = SuperuserLocale.Text( "Make room in the text before inserting another value." );
			_statWarning.RemoveClass( "wb-hidden" );
			return;
		}
		var caret = _caret < 0 ? _entry.TextLength : Math.Min( _caret, _entry.TextLength );
		var offset = caret;
		if ( _entry.TextLength != text.Length )
		{
			var measure = SBWorkbenchControl.Literal( AddChild( new Sandbox.UI.Label() ) );
			measure.Style.Display = DisplayMode.None;
			measure.Text = text;
			measure.RemoveText( caret, _entry.TextLength - caret );
			offset = measure.Text.Length;
			measure.Delete( true );
		}
		var next = text.Insert( offset, token );
		_entry.Text = next;
		_entry.Focus();
		_entry.CaretPosition = caret + token.Length;
		Change( next );
	}

	void IconOption( Sandbox.UI.Panel buttons, string key, string icon )
	{
		System.Action choose = () => Change( key );
		_keys.Add( key );
		var title = icon.Contains( '|' ) ? SBWorkbenchRules.Label( icon ) : key.Replace( '-', ' ' );
		_icons.Add( SBWorkbenchIcon.Add( buttons, SBWorkbenchRules.Key( icon ), title, choose ) );
	}

	void Input()
	{
		Sandbox.UI.Panel parent = this;
		if ( _kind == "automatic" )
		{
			parent = AddChild<Sandbox.UI.Panel>( "record-line" );
			_toggle = parent.AddChild( new SuperuserToggle() );
			System.Action<bool> auto = on => Change( SuperuserArgumentParser.Format( on ? _low : Math.Min( _low + 1, _high ) ) );
			_toggle.Changed = auto;
			parent.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Automatic" ), "wb-key" ) );
		}
		if ( _kind == "color" || _kind == "optionalColor" )
		{
			parent = AddChild<Sandbox.UI.Panel>( "record-line wb-color" );
			_swatch = parent.AddChild( new SuperuserColourSwatch() );
			System.Action pick = PickColor;
			_swatch.Clicked = pick;
		}
		var multi = _kind == "multiline";
		var placeholder = _kind == "optionalColor" ? SuperuserLocale.Text( "Not set" ) : _hint == "" ? _caption : _hint;
		var limit = _kind == "team" ? 64 : (_kind == "text" || _kind == "template") && _high >= 1 && _high < SBWorkbenchRules.TextLimit ? (int)_high : SBWorkbenchRules.TextLimit;
		_entry = SuperuserSearchInput.Plain( parent, placeholder, _hint, multi ? SBWorkbenchRules.MultilineLimit : limit );
		if ( _kind == "optionalColor" )
		{
			System.Action clear = () => Change( "" );
			SBWorkbenchIcon.Add( parent, "reset", SuperuserLocale.Text( "Clear color" ), clear );
		}
		_entry.Multiline = multi;
		_entry.AllowEmojiReplace = false;
		if ( multi ) _entry.AddClass( "studio-multiline" );
		foreach ( var child in _entry.Children ) if ( child is Sandbox.UI.Label label ) SBWorkbenchControl.Literal( label );
		System.Func<string, bool> keys = EntryKey;
		_entry.Keys = keys;
		System.Action commit = Commit;
		_entry.AddEventListener( "onblur", commit );
	}

	bool EntryKey( string key )
	{
		if ( key == "escape" ) { SuperuserEscape.Take(); _entry.Text = _node.Text; }
		else if ( _kind == "multiline" || key != "enter" && key != "pad_enter" ) return false;
		_entry.Blur();
		return true;
	}

	void Commit()
	{
		if ( !Active() || _entry.Text == _node.Text ) return;
		var text = _entry.Text;
		var multi = _kind == "multiline";
		if ( !SBWorkbenchRules.Text( text, multi ? SBWorkbenchRules.MultilineLimit : SBWorkbenchRules.TextLimit, multi )
			|| (_kind == "number" || _kind == "automatic") && !SBWorkbenchRules.Number( _node, text )
			|| (_kind == "color" || _kind == "optionalColor" && text != "") && SuperuserPrefixColor.ParseHex( text ) < 0 )
		{
			_entry.Text = _node.Text;
			return;
		}
		Change( text );
	}

	void PickColor()
	{
		if ( !Active() ) return;
		System.Action<string> preview = value => { if ( Active() ) _swatch.Show( value ); };
		System.Action<string> commit = value =>
		{
			if ( !Active() ) return;
			if ( _node.Text.Length == 9 ) value += _node.Text.Substring( 7 );
			_entry.Text = value;
			Change( value );
		};
		_picker = SuperuserColourPanel.OpenBelow( _swatch, _swatch.Hex, preview, commit );
	}

	// A drop-down displays its raw key when no choice exists. Keep the field's
	// warning and offline name, but don't expose IDs or unavailable stat keys.
	void ShowChoice()
	{
		if ( _choice is null ) return;
		var value = _node.Text;
		if ( _kind == "person" && !_players.ContainsKey( value )
			|| _kind == "requiredRole" && (_directory is null || !_directory.Roles.Contains( value ))
			|| _kind == "stat" && _statWarning.Text != "" ) value = "";
		if ( _choice.Value != value ) _choice.Set( value, false );
	}

	public void ShowValue()
	{
		if ( _warning is not null && _value != _node.Text ) CheckSelection();
		if ( _statWarning is not null && _value != _node.Text ) StatWarning();
		_value = _node.Text;
		if ( !_valid ) return;
		ShowChoice();
		if ( _tabs is not null ) _tabs.Set( _value, false );
		if ( _toggle is not null )
		{
			var on = _kind == "automatic" ? SuperuserArgumentParser.ReadNumber( _value ) == _low : _value == "true";
			if ( _toggle.Value != on ) _toggle.Set( on, false );
			if ( _kind == "automatic" ) _entry.SetClass( "wb-hidden", on );
		}
		if ( _layer is not null ) _layer.SetClass( "selected", _value == "true" );
		if ( _icons is not null ) for ( int i = 0; i < _icons.Count; i++ ) _icons[i].SetClass( "active", _keys[i] == _value );
		if ( _entry is not null && !_entry.HasFocus && _entry.Text != _value ) { _entry.Text = _value; _caret = -1; }
		if ( _swatch is not null && !_entry.HasFocus )
		{
			_swatch.SetClass( "wb-clear", _value == "" );
			_swatch.Show( _value == "" ? "#858d9c" : _value );
		}
		if ( _slider is not null && !_slider.IsDragging )
		{
			var number = (float)SuperuserArgumentParser.ReadNumber( _value );
			if ( _slider.Value != number || _slider.Value == 0f ) _slider.Set( number, false );
		}
	}

	void Change( string value )
	{
		if ( Active() ) _view.Mount.Event( "gui.change", _node.Id, value );
	}

	void Press()
	{
		if ( !Active() ) return;
		if ( _kind == "action" || _kind == "icon" ) { _view.Mount.Event( "gui.click", _node.Id, "" ); return; }
		if ( _kind == "prompt" ) { Prompt(); return; }
		if ( _kind == "confirm" )
		{
			System.Action yes = () => { if ( Active() ) _view.Mount.Event( "gui.click", _node.Id, "" ); };
			_dialog = SuperuserModal.Confirm( this, _caption + "?", _hint, _caption, yes );
			LiteralTitles( _dialog );
			return;
		}
		var export = _kind == "export";
		var designs = _view.Mount.Run.Designs;
		var data = export && designs is not null ? designs.Export() : _node.Text;
		var modal = SuperuserModal.Open( this, "l", export ? SuperuserLocale.Text( "Export layout" ) : SuperuserLocale.Text( "Import layout" ), export ? SuperuserLocale.Text( "Press Ctrl+C to copy the selected text." ) : SuperuserLocale.Text( "Paste a complete layout. Import changes only the draft." ) );
		_dialog = modal;
		System.Action close = modal.Close;
		modal.AddAction( export ? SuperuserLocale.Text( "Done" ) : SuperuserLocale.Text( "Cancel" ), "secondary", close );
		var message = SBWorkbenchControl.Literal( modal.Body.AddChild( new Sandbox.UI.Label( "", "modal-text" ) ) );
		if ( !SBWorkbenchRules.Transfer( data, designs is not null ) ) { message.Text = SuperuserLocale.Text( "The layout contains invalid text or exceeds the transfer limit." ); return; }
		var editor = modal.Body.AddChild( new SuperuserCodeEditor( designs is null ? SBWorkbenchRules.TransferLimit : SBWorkbenchRules.DocumentLimit ) );
		editor.SetComments( false );
		editor.Code.ReadOnly = export;
		editor.Load( data );
		if ( export )
		{
			editor.Code.SelectRange( 0, editor.Text.Length );
			if ( designs is not null && !string.IsNullOrEmpty( designs.Recovery ) )
			{
				if ( SBWorkbenchRules.Transfer( designs.Recovery, true ) ) ExportChoices( modal, editor, designs, data );
				else message.Text = SuperuserLocale.Text( "The previous draft contains invalid text or exceeds the transfer limit." );
			}
			return;
		}
		System.Action import = () =>
		{
			if ( !Active() || modal.Layer.IsClosing || designs != _view.Mount.Run.Designs ) return;
			if ( _review is not null && _review.IsValid() && !_review.Layer.IsClosing ) return;
			var text = editor.Text;
			if ( !SBWorkbenchRules.Transfer( text, designs is not null ) || string.IsNullOrWhiteSpace( text ) ) { message.Text = SuperuserLocale.Text( "Paste a complete layout within the transfer limit." ); return; }
			if ( designs is not null )
			{
				var changes = designs.PreviewImport( text );
				if ( changes != "" )
				{
					ReviewImport( modal, editor, message, designs, text, changes );
					return;
				}
				var live = designs.Info( "liveUsage" ) != "";
				if ( live || designs.Info( "unsaved" ) == "true" )
				{
					var draft = designs.Draft;
					System.Action replace = () =>
					{
						if ( !Active() || modal.Layer.IsClosing || designs != _view.Mount.Run.Designs || draft != designs.Draft || text != editor.Text ) return;
						var problem = designs.Import( text );
						if ( problem != "" ) { message.Text = problem; return; }
						Change( "imported" );
						modal.Close();
					};
					_review = SuperuserModal.Confirm( this, SuperuserLocale.Text( "Replace draft?" ), live ? SuperuserLocale.Format( "Replace the draft for “{0}” with this import? Players keep seeing the live version until you publish.", designs.Info( "name" ) ) : SuperuserLocale.Text( "Replace your unsaved edits with the imported design? You can undo this." ), SuperuserLocale.Text( "Replace" ), replace );
					return;
				}
				var error = designs.Import( text );
				if ( error != "" ) { message.Text = error; return; }
				text = "imported";
			}
			Change( text );
			modal.Close();
		};
		modal.AddAction( SuperuserLocale.Text( "Import layout" ), "primary", import );
	}

	void ExportChoices( SuperuserModal modal, SuperuserCodeEditor editor, SBDesignSession designs, string current )
	{
		var previous = designs.Recovery;
		var tabs = modal.Tools.AddChild( new SuperuserSegmented() );
		tabs.Add( "current", SuperuserLocale.Text( "Current draft" ), "", "" );
		tabs.Add( "previous", SuperuserLocale.Text( "Previous draft" ), "", SuperuserLocale.Text( "Copy the draft that could not be migrated." ) );
		tabs.Set( "current", false );
		System.Action<string> choose = key =>
		{
			if ( !Active() || modal.Layer.IsClosing ) return;
			if ( designs != _view.Mount.Run.Designs || previous != designs.Recovery ) { modal.Close(); return; }
			editor.Load( key == "previous" ? previous : current );
			editor.Code.SelectRange( 0, editor.Text.Length );
		};
		tabs.Changed = choose;
	}

	void ReviewImport( SuperuserModal modal, SuperuserCodeEditor editor, Sandbox.UI.Label message, SBDesignSession designs, string text, string changes )
	{
		var review = SuperuserModal.Open( this, "m", _hint == "" ? SuperuserLocale.Text( "This import also changes these settings:" ) : _hint, designs.Info( "liveUsage" ) == "" ? SuperuserLocale.Text( "Review the changes before replacing your draft." ) : SuperuserLocale.Format( "Review changes to “{0}”. Players keep seeing the live version until you publish.", designs.Info( "name" ) ) );
		_review = review;
		LiteralTitles( review );
		review.Style.Height = Length.Pixels( 480 );
		var list = review.Body.AddChild( new SuperuserCodeEditor( SuperuserUiLimits.MostCodeLength ) );
		list.SetComments( false );
		list.Code.ReadOnly = true;
		list.Load( changes.Replace( ',', '\n' ) );
		System.Action back = review.Close;
		review.AddAction( SuperuserLocale.Text( "Back" ), "secondary", back );
		System.Action confirm = () =>
		{
			if ( !Active() || review.Layer.IsClosing || !modal.IsValid() || modal.Layer.IsClosing ) return;
			review.Close();
			if ( designs != _view.Mount.Run.Designs || editor.Text != text )
			{
				message.Text = SuperuserLocale.Text( "The draft or input changed. Review the import again." );
				return;
			}
			var error = designs.ConfirmImport( text );
			if ( error != "" ) { message.Text = error; return; }
			Change( "imported" );
			modal.Close();
		};
		review.AddAction( SuperuserLocale.Text( "Import with changes" ), "primary", confirm );
	}

	public void CloseDialogs()
	{
		if ( _layer is not null && _layer.IsValid() ) _layer.Cancel();
		if ( _choice is not null && _choice.IsOpen ) _choice.Close();
		if ( _insert is not null && _insert.IsOpen ) _insert.Close();
		if ( _offline is not null ) _offline.Close();
		if ( _picker is not null && _picker.IsValid() && _picker.Parent is SuperuserPopover popover ) popover.Close();
		if ( _review is not null && _review.IsValid() ) _review.Close();
		if ( _dialog is not null && _dialog.IsValid() ) _dialog.Close();
	}

	public override void OnDeleted()
	{
		_valid = false;
		CloseDialogs();
		base.OnDeleted();
	}
}
