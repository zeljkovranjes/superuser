/// <summary>Read-only host projections. Actions are names of local commands, never command lines supplied by rows.</summary>
public sealed class SBRecordTable : Sandbox.UI.Panel
{
	SBViewWire _source;
	SBViewWire _node;
	string _subject;
	SuperuserMenuRoot _root;
	Sandbox.UI.Panel _head;
	Sandbox.UI.Panel _bar;
	Sandbox.UI.Panel _actions;
	Sandbox.UI.Panel _rows;
	SBRecordBrowser _browser;
	SuperuserButton _emptyAction;
	SuperuserTextField _search;
	SuperuserStatusMark _empty;
	SuperuserPager _pager;
	List<string> _selected = new List<string>();
	Dictionary<string, SuperuserButton> _chips = new Dictionary<string, SuperuserButton>();
	JsonArray _items;
	string _snapshot;
	string _filter = "";
	string _query = "";
	string _expanded = "";
	bool _pending;
	bool _preview;
	float _next;
	int _page;
	int _access = -1;
	int _requestedAccess;
	bool _archive;
	int Access() => _archive ? _root.Data.LogAccessVersion : _root.Data.ViewerVersion;

	string Option( string key ) => _node.Arg( key, -1, "" );
	public SBRecordTable( SBViewWire source, SBViewWire node, bool preview, string subject )
	{
		_source = source;
		_node = node;
		_subject = subject ?? "";
		_preview = preview;
		StyleSheet.Load( "/Code/UI/SBreen/SBRecordTable.scss" );
		AddClass( "sb-live-table sb-stack" );
		_archive = Option( "archive" ) != "";
		var inspector = _archive && Option( "layout" ) == "inspector";
		var tools = AddChild<Sandbox.UI.Panel>( "live-tools hidden" );
		_bar = AddChild<Sandbox.UI.Panel>( "live-tools hidden" );
		var placeholder = Option( "placeholder" );
		var search = (inspector ? tools : _bar).AddChild<Sandbox.UI.Panel>( "superuser-search-field live-search" );
		if ( inspector )
		{
			AddClass( "live-browser" );
			tools.AddClass( "file-tools" );
			SuperuserIcons.Add( search, "search" );
			_head = tools.AddChild<Sandbox.UI.Panel>( "live-tools file-usage" );
		}
		else _head = tools;
		_search = SearchInput.Plain( search, placeholder == "" ? "Search" : placeholder, "", 128 );
		_search.RemoveClass( "superuser-field" );
		_search.AddClass( "superuser-search" );
		foreach ( var key in Option( "filters" ).Split( ',' ) )
		{
			if ( key == "" || _chips.ContainsKey( key ) || _chips.Count == 8 ) continue;
			var value = key;
			System.Action pick = () => { _filter = value == "All" || _filter == value ? "" : value; Show( 0 ); };
			_chips[key] = FilterChip.Add( _bar, key, "", pick );
		}
		_actions = _bar.AddChild<Sandbox.UI.Panel>( "live-actions" );
		if ( inspector ) _browser = AddChild( new SBRecordBrowser( this, node, _subject ) );
		else _rows = AddChild<Sandbox.UI.Panel>( "live-rows" );
		_empty = EmptyState.Add( this, preview ? "Host data is available on the installed page." : "" );
		_empty.Loading( !preview );
		var tab = Option( "emptyTab" ).Split( ':' );
		if ( !preview && tab.Length == 2 )
		{
			System.Action open = () =>
			{
				if ( !Current() ) return;
				for ( var panel = Parent; panel is not null; panel = panel.Parent )
					if ( panel is SBPageTabs tabs ) { tabs.SelectTab( tab[1] ); return; }
			};
			_emptyAction = EmptyState.Action( this, tab[0], open );
			_emptyAction.AddClass( "hidden" );
		}
		_pager = AddChild( new SuperuserPager() );
		_pager.AddClass( "hidden" );
		System.Action<int> turn = Show;
		_pager.Changed = turn;
	}

	public bool Current()
	{
		if ( !IsValid || IsDeleting || Parent is null || _preview ) return false;
		_root ??= SuperuserMenuSections.Root( this );
		return _root is not null && _root.IsOpen && _root.Data.Has( Option( "perm" ) )
			&& (!_archive || _root.Data.Has( SuperuserPermissions.AuditRead ) && (_items is null || _access == Access())) && SBPageActions.Current( _root.Data, _source );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _preview ) return;
		// Changes to another subject's visibility invalidate the selection too, even on an inactive tab.
		if ( _archive && _items is not null && _access != Access() ) { Clear( "" ); _next = 0; }
		if ( !IsVisible ) return;
		if ( _items is not null && _query != _search.Text ) { _query = _search.Text ?? ""; Show( 0 ); }
		if ( _pending || RealTime.Now < _next ) return;
		_next = RealTime.Now + 4f;
		if ( !Current() ) { Clear( "" ); return; }
		var hub = SBHub.Find();
		if ( hub is null ) { Clear( "Host disconnected." ); return; }
		_pending = true;
		_requestedAccess = Access();
		System.Action<JsonObject> done = Receive;
		hub.Records.RequestSnapshot( hub, _node.Module, _node.Arg( "key", 0, "" ), done, _subject );
	}

	void Clear( string notice )
	{
		_snapshot = null;
		_items = null;
		_selected.Clear();
		_head.DeleteChildren( true );
		if ( _browser is not null ) { _head.Parent.AddClass( "hidden" ); _browser.Clear(); }
		else _rows.DeleteChildren( true );
		_emptyAction?.AddClass( "hidden" );
		_bar.AddClass( "hidden" );
		_pager.AddClass( "hidden" );
		_empty.Loading( false );
		_empty.Text = notice;
		_empty.SetClass( "hidden", notice == "" );
	}

	void Receive( JsonObject reply )
	{
		_pending = false;
		if ( !Current() ) return;
		if ( _archive && _requestedAccess != Access() ) { _next = 0; return; }
		var error = Read( reply, "error" );
		if ( error != "" ) { Clear( error ); return; }
		var snapshot = reply.ToJsonString();
		if ( snapshot == _snapshot && _access == Access() ) { _browser?.RefreshTimes(); return; }
		_snapshot = snapshot;
		_access = Access();
		_items = reply["rows"] as JsonArray;
		var metrics = Json.Deserialize<Dictionary<string, string>>( reply["metrics"].ToJsonString() );
		_head.DeleteChildren( true );
		if ( SuperuserMenuHostRows.Bool( reply, "truncated" ) )
			StatusBadge.Add( _head, "Showing the first 128 records", "warning" );
		if ( reply["capacity"] is not null )
		{
			var used = reply["used"].GetValue<int>();
			var capacity = reply["capacity"].GetValue<int>();
			var storage = _head.AddChild<Sandbox.UI.Panel>( "file-capacity" );
			var text = Option( "storage" ) + "   " + SuperuserLogsTime.Size( used ) + " / " + SuperuserLogsTime.Size( capacity );
			SuperuserText.Clip( storage.AddChild( new Sandbox.UI.Label( text, "live-note" ) ) );
			var fill = storage.AddChild<Sandbox.UI.Panel>( "live-meter" ).AddChild<Sandbox.UI.Panel>( "live-fill" );
			fill.Style.Width = Sandbox.UI.Length.Percent( 100f * used / capacity );
		}
		if ( reply["meter"] is JsonObject meter )
		{
			var tone = Read( meter, "tone" );
			if ( tone != "success" && tone != "warning" && tone != "danger" ) tone = "info";
			StatusBadge.Add( _head, Read( meter, "label" ) + "  " + Read( meter, "value" ), tone );
			var track = _head.AddChild<Sandbox.UI.Panel>( "live-meter" );
			var fill = track.AddChild<Sandbox.UI.Panel>( "live-fill" );
			fill.AddClass( tone );
			fill.Style.Width = Sandbox.UI.Length.Percent( Math.Clamp( meter["percent"].GetValue<int>(), 0, 100 ) );
		}
		var tools = Option( "toolbar" );
		foreach ( var pair in metrics )
		{
			var text = pair.Value;
			if ( tools.Contains( text + ":" ) || tools.Contains( pair.Key + ":" ) ) continue;
			StatusBadge.Add( _head, pair.Key + "  " + text, "muted" );
		}
		Buttons( _head, tools, "", "", metrics );
		_head.SetClass( "hidden", _head.ChildrenCount == 0 );
		if ( _browser is not null ) _head.Parent.RemoveClass( "hidden" );
		var summary = _browser is null && _items.Count == 0 && metrics.Count > 0 && Option( "actions" ) == "" && Option( "placeholder" ) == "";
		_bar.SetClass( "hidden", summary || _subject != "" );
		_empty.Loading( false );
		if ( summary ) { _rows.DeleteChildren( true ); _empty.AddClass( "hidden" ); _pager.AddClass( "hidden" ); return; }
		for ( int i = _selected.Count - 1; i >= 0; i-- )
		{
			var found = false;
			foreach ( var item in _items ) if ( Read( item as JsonObject, "id" ) == _selected[i] ) { found = true; break; }
			if ( !found ) _selected.RemoveAt( i );
		}
		Show( _page );
	}

	static string Read( JsonObject item, string key ) => item[key] is null ? "" : item[key].GetValue<string>();

	SuperuserCommandDescriptor Command( string local )
	{
		var name = _node.Module + "." + local;
		var data = _root.Data;
		foreach ( var command in data.Commands() )
			if ( command.Name == name && data.CommandInfo( name ).Module == _node.Module && SuperuserMenuCommandPages.Allowed( data, command ) ) return command;
		return null;
	}

	void Run( string label, string local, string id, bool confirmed, string value = "" )
	{
		if ( !Current() ) return;
		var command = Command( local );
		if ( command is null ) return;
		if ( !confirmed )
		{
			foreach ( var warning in Option( "confirm" ).Split( ';' ) )
			{
				if ( !warning.StartsWith( local + ":" ) ) continue;
				System.Action accept = () => { Run( label, local, id, true, value ); };
				SuperuserModal.Confirm( this, label, warning.Substring( local.Length + 1 ), label, accept );
				return;
			}
		}
		var args = new List<string>();
		if ( id != "" ) args.Add( id );
		if ( value != "" ) args.Add( value );
		if ( confirmed && command.Arguments.Count == args.Count + 1 && command.Arguments[args.Count].Kind == SuperuserArgumentKind.Boolean ) args.Add( "true" );
		System.Action<string, List<string>> sent = (name, values) => { _next = RealTime.Now + 0.35f; _selected.Clear(); };
		var form = SuperuserCommandForm.Open( this, command, args, sent, args.Count == command.Arguments.Count );
		if ( form is not null ) form.AddChild( new SBPageGuard( _root, form, null, _source ) );
	}

	public void InspectorActions( Sandbox.UI.Panel parent, string id, bool icons )
	{
		Buttons( parent, Option( "actions" ), id, "", null, icons ? "icons" : "detail" );
	}

	public bool CanJump() => Option( "jump" ) != "" && Command( Option( "jump" ) ) is not null;

	public void Jump( string id, double offset )
	{
		Run( Option( "events" ), Option( "jump" ), id, false, SuperuserArgumentParser.Format( offset ) );
	}

	void Buttons( Sandbox.UI.Panel parent, string declared, string id, string permitted, Dictionary<string, string> metrics, string format = "" )
	{
		if ( declared == "" ) return;
		foreach ( var pair in declared.Split( ',' ) )
		{
			if ( permitted != "" && !("," + permitted + ",").Contains( "," + pair + "," ) ) continue;
			var parts = pair.Split( ':' );
			if ( parts.Length != 2 ) continue;
			var local = parts[1];
			var label = parts[0];
			var command = Command( local );
			if ( command is null ) continue;
			if ( id != "" && command.Arguments.Count > 0 && command.Arguments[0].Kind == SuperuserArgumentKind.Player )
			{
				var player = SuperuserLogActions.Online( _root.Data, id );
				if ( player is null || !string.IsNullOrEmpty( SuperuserCommandField.Refusal( command.Arguments[0], _root.Data, id, player ) ) ) continue;
			}
			System.Action run = () => { Run( label, local, id, false ); };
			if ( format != "" ) _browser.AddAction( parent, local, label, run, format == "icons" );
			else if ( metrics is null ) parent.AddChild( new SuperuserButton( label, "ghost live-action", run ) );
			else
			{
				var chip = FilterChip.Add( parent, label, "", run );
				foreach ( var pairValue in metrics )
				{
					var value = pairValue.Value;
					if ( value == label || pairValue.Key == label && (value == "On" || value == "true") ) FilterChip.SetActive( chip, true );
				}
			}
		}
	}

	void Show( int page )
	{
		if ( _items is null || !Current() ) return;
		foreach ( var key in _chips.Keys ) FilterChip.SetActive( _chips[key], key == _filter || _filter == "" && key == "All" );
		_actions.DeleteChildren( true );
		Buttons( _actions, Option( "add" ), "", "", null );
		if ( _selected.Count > 0 ) Buttons( _actions, Option( "bulk" ), string.Join( ",", _selected ), "", null );
		List<JsonObject> visible = null;
		if ( _browser is not null ) visible = new List<JsonObject>();
		else _rows.DeleteChildren( true );
		var query = _query.Trim().ToLowerInvariant();
		int count = 0;
		foreach ( var item in _items )
		{
			var row = item as JsonObject;
			if ( _filter != "" && Read( row, "group" ) != _filter ) continue;
			if ( query != "" && !Matches( row, query ) ) continue;
			if ( count++ / 10 != page ) continue;
			if ( visible is null ) Row( row );
			else visible.Add( row );
		}
		if ( page > 0 && count <= page * 10 ) { Show( 0 ); return; }
		_page = page;
		_browser?.ShowRows( visible );
		_pager.Set( page, Math.Max( 1, (count + 9) / 10 ) );
		_pager.SetClass( "hidden", count <= 10 );
		_empty.SetClass( "hidden", count > 0 );
		_empty.Text = _items.Count == 0 ? _node.Arg( "empty", -1, "Nothing here yet" ) : "No matching entries";
		_emptyAction?.SetClass( "hidden", _items.Count != 0 );
	}

	static bool Matches( JsonObject row, string query )
	{
		if ( (Read( row, "label" ) + " " + Read( row, "subtitle" ) + " " + Read( row, "detail" ) + " " + Read( row, "badge" ) + " " + Read( row, "id" ) + " " + Read( row, "group" )).ToLowerInvariant().Contains( query ) ) return true;
		if ( row["fields"] is JsonArray fields )
			foreach ( var value in fields ) if ( value.GetValue<string>().ToLowerInvariant().Contains( query ) ) return true;
		return false;
	}

	void Select( string id )
	{
		if ( !_selected.Remove( id ) )
		{
			if ( string.Join( ",", _selected ).Length + id.Length + 1 > 240 ) { SuperuserToasts.Show( _root, "Submit this selection before adding more.", "error", "", null ); return; }
			_selected.Add( id );
		}
		Show( _page );
	}

	void Row( JsonObject item )
	{
		var id = Read( item, "id" );
		var user = Read( item, "avatar" );
		var journal = item["at"] is not null;
		var row = _rows.AddChild<Sandbox.UI.Panel>( "live-line" );
		if ( Option( "bulk" ) != "" )
		{
			System.Action pick = () => { Select( id ); };
			FilterChip.SetActive( FilterChip.Add( row, _selected.Contains( id ) ? "Selected" : "Select", "", pick ), _selected.Contains( id ) );
		}
		if ( SuperuserSteamId.IsValid( user ) )
		{
			var avatar = row.AddChild( new SuperuserAvatar() );
			avatar.Show( user );
			var player = SuperuserLogActions.Online( _root.Data, user );
			if ( player is not null && player.RankTitle != "" && _subject == "" && !journal ) StatusBadge.Add( row, player.RankTitle, SuperuserPlayersText.RankTone( player.Rank ) );
		}
		var image = SBAppearanceInfo.Image( Read( item, "thumbnail" ) );
		if ( image != "" ) row.AddChild<Sandbox.UI.Panel>( "live-thumbnail" ).Style.SetBackgroundImage( image );
		var body = row.AddChild<Sandbox.UI.Panel>( "live-caption" );
		var title = Read( item, "label" );
		var detail = Read( item, "detail" );
		var field = SuperuserText.Clip( body.AddChild( new Sandbox.UI.Label( title, "live-title" ) ) );
		field.Tokenize = false;
		var subtitle = Read( item, "subtitle" );
		if ( subtitle != "" )
		{
			var text = SuperuserText.Clip( body.AddChild( new Sandbox.UI.Label( subtitle, "live-path" ) ) );
			text.Tokenize = false;
			text.Tooltip = subtitle;
			System.Action copy = () => { SuperuserPlayerMenu.Copy( this, title, subtitle ); };
			text.AddEventListener( "onclick", copy );
		}
		var badge = Read( item, "badge" );
		if ( badge != "" ) StatusBadge.Add( row, badge, journal ? "warning" : "info" );
		if ( journal )
		{
			row.AddChild( new Sandbox.UI.Label( new DateTime( item["at"].GetValue<long>() ).ToString( "HH:mm:ss" ), "live-time" ) );
			System.Action toggle = () => { _expanded = _expanded == id ? "" : id; Show( _page ); };
			row.AddChild( new SuperuserButton( _expanded == id ? "Hide" : "Details", "ghost", toggle ) );
			var play = Read( item, "archiveCommand" );
			var clip = Read( item, "archiveId" );
			if ( clip != "" && SuperuserLogActions.Playback( this, play ) is not null )
			{
				System.Action watch = () => SuperuserLogActions.Play( this, play, clip );
				row.AddChild( new SuperuserButton( "Watch Replay", "ghost", watch ) );
			}
			if ( _expanded == id )
			{
				_rows.AddChild( new Sandbox.UI.Label( detail, "live-details" ) ).Tokenize = false;
				if ( Option( "review" ) != "" ) Buttons( _rows.AddChild<Sandbox.UI.Panel>( "live-actions" ), Option( "review" ), id, "", null );
			}
		}
		else if ( detail != "" ) SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( detail, "live-note" ) ) ).Tokenize = false;
		var tab = Option( "inspect" );
		if ( tab != "" && _root.Allowed( "players" ) && SuperuserSteamId.IsValid( user ) )
		{
			System.Action open = () => { SuperuserMenuSections.PlayerWindow( this, user, _node.Module + "/" + tab ); };
			row.AddChild( new SuperuserButton( "Inspect Profile", "ghost", open ) );
		}
		Buttons( row, Option( "actions" ), journal ? user : id, Read( item, "actions" ), null );
	}
}
