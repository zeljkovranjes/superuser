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
	bool _audited;
	bool _summary;
	bool _feed;
	Dictionary<string, Sandbox.UI.Label> _counts;
	List<Sandbox.UI.Label> _ages;
	List<long> _times;
	Sandbox.UI.Panel _openRow;
	int Access() => _audited ? _root.Data.LogAccessVersion : _root.Data.ViewerVersion;

	string Option( string key ) => _node.Arg( key, -1, "" );
	// The meter contents are rebuilt on refresh; the page's source badge must survive it.
	public Sandbox.UI.Panel SourceRow()
	{
		var row = AddChild<Sandbox.UI.Panel>( "live-tools sb-source-tools" );
		SetChildIndex( row, 0 );
		var tools = _browser is null ? _head : _head.Parent;
		tools.Parent = row;
		return row;
	}

	public SBRecordTable( SBViewWire source, SBViewWire node, bool preview, string subject )
	{
		_source = source;
		_node = node;
		_subject = subject ?? "";
		_preview = preview;
		StyleSheet.Load( "/Code/UI/SBreen/SBRecordTable.scss" );
		AddClass( "sb-live-table sb-stack" );
		var layout = Option( "layout" );
		var inspector = Option( "archive" ) != "" && layout == "inspector";
		_summary = layout == "summary";
		_feed = layout == "feed";
		_audited = Option( "archive" ) != "" || _feed && Option( "journal" ) != "";
		if ( _summary ) AddClass( "live-summary" );
		if ( _feed )
		{
			AddClass( "live-feed" );
			_counts = new Dictionary<string, Sandbox.UI.Label>();
			_ages = new List<Sandbox.UI.Label>();
			_times = new List<long>();
		}
		_head = AddChild<Sandbox.UI.Panel>( "live-tools hidden" );
		if ( _summary ) _head.AddClass( "live-strip" );
		_bar = AddChild<Sandbox.UI.Panel>( "live-tools hidden" );
		var placeholder = Option( "placeholder" );
		if ( inspector || _subject == "" && (!_summary && !_feed || placeholder != "") )
		{
			_search = SuperuserSearchInput.Plain( inspector ? _head : _bar, placeholder == "" ? "Search" : placeholder, "", 128 );
			_search.AddClass( "ui-page-search" );
			if ( inspector )
			{
				_head.AddClass( "file-tools" );
				_head = _head.AddChild<Sandbox.UI.Panel>( "live-tools file-usage" );
			}
		}
		foreach ( var key in Option( "filters" ).Split( ',' ) )
		{
			if ( key == "" || _chips.ContainsKey( key ) || _chips.Count == 8 ) continue;
			var value = key;
			System.Action pick = () => { _filter = value == "All" || _filter == value ? "" : value; Show( 0 ); };
			_chips[key] = SuperuserFilterChip.Add( _bar, key, "", pick );
			if ( _feed ) _counts[key] = _chips[key].AddChild( new Sandbox.UI.Label( "", "live-count" ) );
		}
		if ( Option( "add" ) != "" || Option( "bulk" ) != "" ) _actions = _bar.AddChild<Sandbox.UI.Panel>( "live-actions" );
		if ( inspector ) _browser = AddChild( new SBRecordBrowser( this, node, _subject ) );
		else _rows = AddChild<Sandbox.UI.Panel>( "live-rows ui-scroll-column hidden" );
		_empty = SuperuserEmptyState.Add( this, preview ? "Host data is available on the installed page." : "" );
		var icon = Option( "emptyIcon" );
		if ( SuperuserIcons.Glyph( icon ) != "" )
		{
			var glyph = SuperuserIcons.Add( _empty, icon );
			glyph.AddClass( "live-empty-extra" );
			_empty.SetChildIndex( glyph, 0 );
		}
		var hint = Option( "emptyHint" );
		if ( hint != "" ) _empty.AddChild( new Sandbox.UI.Label( hint, "live-empty-extra ui-empty-hint" ) ).Tokenize = false;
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
			_emptyAction = SuperuserEmptyState.Action( _empty, tab[0], open );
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
			&& (!_audited || _root.Data.Has( SuperuserPermissions.AuditRead ) && (_items is null || _access == Access())) && SBPageActions.Current( _root.Data, _source );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _preview ) return;
		// Changes to another subject's visibility invalidate the selection too, even on an inactive tab.
		if ( _audited && _items is not null && _access != Access() ) { Clear( "" ); _next = 0; }
		if ( !IsVisible ) return;
		if ( _search is not null && _items is not null && _query != _search.Text ) { _query = _search.Text ?? ""; Show( 0 ); }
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

	void ResetRows()
	{
		_rows.DeleteChildren( true );
		_openRow = null;
		_ages?.Clear();
		_times?.Clear();
	}

	void Clear( string notice )
	{
		_snapshot = null;
		_items = null;
		_selected.Clear();
		_head.DeleteChildren( true );
		if ( _browser is not null ) { _head.Parent.AddClass( "hidden" ); _browser.Clear(); }
		else { ResetRows(); _head.AddClass( "hidden" ); }
		_empty.RemoveClass( "live-empty" );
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
		if ( _audited && _requestedAccess != Access() ) { _next = 0; return; }
		var error = Read( reply, "error" );
		if ( error != "" ) { Clear( error ); return; }
		var snapshot = reply.ToJsonString();
		if ( snapshot == _snapshot && _access == Access() )
		{
			_browser?.RefreshTimes();
			if ( _feed ) for ( int i = 0; i < _ages.Count; i++ ) _ages[i].Text = SuperuserMenuTime.Ago( _times[i] );
			return;
		}
		_snapshot = snapshot;
		_access = Access();
		_items = reply["rows"] as JsonArray;
		var metrics = Json.Deserialize<Dictionary<string, string>>( reply["metrics"].ToJsonString() );
		_head.DeleteChildren( true );
		if ( SuperuserMenuHostRows.Bool( reply, "truncated" ) )
			SuperuserStatusBadge.Add( _head, "Showing the first 128 records", "warning" );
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
			if ( tone != "success" && tone != "warning" && tone != "danger" && tone != "muted" ) tone = "info";
			var line = _summary ? _head.AddChild<Sandbox.UI.Panel>( "live-level" ) : _head;
			var value = Read( meter, "value" );
			if ( _summary ) Pill( line, Read( meter, "label" ), tone );
			else SuperuserStatusBadge.Add( line, Read( meter, "label" ) + "  " + value, tone );
			var track = line.AddChild<Sandbox.UI.Panel>( "live-meter" );
			var fill = track.AddChild<Sandbox.UI.Panel>( "live-fill" );
			fill.AddClass( tone );
			fill.Style.Width = Sandbox.UI.Length.Percent( Math.Clamp( meter["percent"].GetValue<int>(), 0, 100 ) );
			if ( _summary )
			{
				var maximum = Read( meter, "maximum" );
				if ( maximum != "" ) value += " / " + maximum;
				if ( Option( "unit" ) != "" ) value += " " + Option( "unit" );
				Caption( line, value, "live-amount" );
			}
		}
		var tools = Option( "toolbar" );
		SuperuserMetricStrip strip = null;
		foreach ( var pair in metrics )
		{
			var text = pair.Value;
			if ( tools.Contains( text + ":" ) || tools.Contains( pair.Key + ":" ) ) continue;
			if ( _summary )
			{
				strip ??= _head.AddChild( new SuperuserMetricStrip() );
				var value = new Sandbox.UI.Label( text );
				value.Tokenize = false;
				strip.AddMetric( pair.Key, value );
			}
			else SuperuserStatusBadge.Add( _head, pair.Key + "  " + text, "muted" );
		}
		Buttons( _head, tools, "", "", metrics );
		_head.SetClass( "hidden", _head.ChildrenCount == 0 );
		if ( _browser is not null ) _head.Parent.RemoveClass( "hidden" );
		var onlyMetrics = _browser is null && !_feed && _items.Count == 0 && (_summary ? _head.ChildrenCount > 0 : metrics.Count > 0 && Option( "actions" ) == "" && Option( "placeholder" ) == "");
		_bar.SetClass( "hidden", onlyMetrics || _bar.ChildrenCount == 0 || _subject != "" && !_feed );
		_empty.Loading( false );
		if ( onlyMetrics ) { ResetRows(); _rows.AddClass( "hidden" ); _empty.AddClass( "hidden" ); _pager.AddClass( "hidden" ); return; }
		if ( _feed ) CountGroups();
		for ( int i = _selected.Count - 1; i >= 0; i-- )
		{
			var found = false;
			foreach ( var item in _items ) if ( Read( item as JsonObject, "id" ) == _selected[i] ) { found = true; break; }
			if ( !found ) _selected.RemoveAt( i );
		}
		Show( _page );
	}

	static string Read( JsonObject item, string key ) => item[key] is null ? "" : item[key].GetValue<string>();

	static Sandbox.UI.Label Caption( Sandbox.UI.Panel parent, string text, string style )
	{
		var label = SuperuserText.Clip( parent.AddChild( new Sandbox.UI.Label( text, style ) ) );
		label.Tokenize = false;
		return label;
	}

	static void Pill( Sandbox.UI.Panel parent, string text, string tone )
	{
		var pill = SuperuserStatusBadge.AddCell( parent );
		pill.AddClass( SBPageActions.Tone( tone ) );
		pill.Tokenize = false;
		pill.Text = text;
	}

	void CountGroups()
	{
		if ( _counts.Count == 0 ) return;
		var totals = new Dictionary<string, int>();
		foreach ( var key in _counts.Keys ) totals[key] = 0;
		foreach ( var item in _items )
		{
			var group = Read( item as JsonObject, "group" );
			if ( totals.ContainsKey( group ) ) totals[group]++;
		}
		foreach ( var key in _counts.Keys ) _counts[key].Text = (key == "All" ? _items.Count : totals[key]).ToString();
	}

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
		var arguments = command.Arguments;
		if ( confirmed && arguments.Count == args.Count + 1 && arguments[args.Count].Kind == SuperuserArgumentKind.Boolean ) args.Add( "true" );
		// Summary shortcuts use the declared defaults. Required trailing arguments still open the command form.
		var ready = args.Count == arguments.Count || _summary && args.Count < arguments.Count && arguments[args.Count].IsOptional;
		System.Action<string, List<string>> sent = (name, values) => { _next = RealTime.Now + 0.35f; _selected.Clear(); };
		var form = SuperuserCommandForm.Open( this, command, args, sent, ready );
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

	bool CanSpectate( string id )
	{
		if ( !_summary || id != _subject || !_root.Allowed( "players" ) || id == _root.Data.SteamId() ) return false;
		var player = SuperuserLogActions.Online( _root.Data, id );
		return player is not null && player.Actions.Contains( "spectate" );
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
			if ( local == "@spectate" )
			{
				if ( !CanSpectate( id ) ) continue;
				System.Action watch = () => { if ( Current() && CanSpectate( id ) ) SuperuserPlayerMenu.Spectate( this, id ); };
				if ( SuperuserSpectateHud.Watching( id ) ) label = SuperuserLocale.Text( "Stop spectating" );
				parent.AddChild( new SuperuserButton( label, "secondary", watch ) );
				continue;
			}
			var command = Command( local );
			if ( command is null ) continue;
			if ( id != "" )
			{
				var arguments = command.Arguments;
				if ( arguments.Count > 0 && arguments[0].Kind == SuperuserArgumentKind.Player )
				{
					var player = SuperuserLogActions.Online( _root.Data, id );
					if ( player is null || !string.IsNullOrEmpty( SuperuserCommandField.Refusal( arguments[0], _root.Data, id, player ) ) ) continue;
				}
			}
			System.Action run = () => { Run( label, local, id, false ); };
			if ( format == "danger" )
			{
				// Only offer the menu if at least one declared action is currently available.
				System.Action open = () =>
				{
					if ( !Current() ) return;
					var menu = SuperuserContextMenu.OpenAt( this, Mouse.Position );
					Buttons( menu, declared, id, permitted, null, "menu" );
					if ( menu.ChildrenCount == 0 ) menu.Close();
					else menu.AddChild( new SBPageGuard( _root, null, menu, _source ) );
				};
				parent.AddChild( new SuperuserButton( Option( "dangerMenu" ), "destructive", open ) );
				return;
			}
			if ( parent is SuperuserContextMenu context ) context.Add( "", label, "/" + command.Name, true, "", run ).AddClass( "destructive" );
			else if ( format != "" ) _browser.AddAction( parent, local, label, run, format == "icons" );
			else if ( _summary ) parent.AddChild( new SuperuserButton( label, "secondary", run ) );
			else if ( metrics is null ) parent.AddChild( new SuperuserButton( label, "ghost live-action", run ) );
			else
			{
				var chip = SuperuserFilterChip.Add( parent, label, "", run );
				foreach ( var pairValue in metrics )
				{
					var value = pairValue.Value;
					if ( value == label || pairValue.Key == label && (value == "On" || value == "true") ) SuperuserFilterChip.SetActive( chip, true );
				}
			}
		}
	}

	void Show( int page )
	{
		if ( _items is null || !Current() ) return;
		foreach ( var key in _chips.Keys ) SuperuserFilterChip.SetActive( _chips[key], key == _filter || _filter == "" && key == "All" );
		if ( _actions is not null )
		{
			_actions.DeleteChildren( true );
			Buttons( _actions, Option( "add" ), "", "", null );
			if ( _selected.Count > 0 ) Buttons( _actions, Option( "bulk" ), string.Join( ",", _selected ), "", null );
		}
		List<JsonObject> visible = null;
		if ( _browser is not null ) visible = new List<JsonObject>();
		else ResetRows();
		var query = _query.Trim().ToLowerInvariant();
		int count = 0;
		foreach ( var item in _items )
		{
			var row = item as JsonObject;
			if ( _filter != "" && Read( row, "group" ) != _filter ) continue;
			if ( query != "" && !Matches( row, query ) ) continue;
			if ( count++ / 10 != page ) continue;
			if ( _summary ) SummaryRow( row );
			else if ( _feed ) FeedRow( row );
			else if ( visible is null ) Row( row );
			else visible.Add( row );
		}
		if ( page > 0 && count <= page * 10 ) { Show( 0 ); return; }
		if ( _page != page && _rows is not null ) _rows.ScrollOffset = Vector2.Zero;
		_page = page;
		_browser?.ShowRows( visible );
		_pager.Set( page, Math.Max( 1, (count + 9) / 10 ) );
		_pager.SetClass( "hidden", count <= 10 );
		if ( _rows is not null ) _rows.SetClass( "hidden", _rows.ChildrenCount == 0 );
		_empty.SetClass( "hidden", count > 0 );
		_empty.SetClass( "live-empty", _items.Count == 0 && (Option( "emptyIcon" ) != "" || Option( "emptyHint" ) != "") );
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

	void SummaryRow( JsonObject item )
	{
		var id = Read( item, "id" );
		var permitted = Read( item, "actions" );
		var readOnly = _subject != "" && (id != _subject || id == _root.Data.SteamId());
		var text = Read( item, "label" );
		if ( text != "" )
		{
			var banner = _rows.AddChild<Sandbox.UI.Panel>( "live-banner" );
			banner.AddChild( new Sandbox.UI.Label( text, "live-message" ) ).Tokenize = false;
			if ( !readOnly ) Buttons( banner, Option( "bannerAction" ), id, permitted, null );
		}
		if ( readOnly ) return;
		var actions = _rows.AddChild<Sandbox.UI.Panel>( "live-quick" );
		Buttons( actions, Option( "actions" ), id, permitted, null );
		if ( Option( "dangerMenu" ) != "" ) Buttons( actions, Option( "dangerActions" ), id, permitted, null, "danger" );
		if ( actions.ChildrenCount == 0 ) actions.Delete( true );
	}

	void FeedRow( JsonObject item )
	{
		var id = Read( item, "id" );
		var entry = _rows.AddChild<Sandbox.UI.Panel>( "superuser-section live-entry" );
		var header = entry.AddChild<Sandbox.UI.Panel>( "live-header" );
		System.Action toggle = () =>
		{
			if ( !Current() ) return;
			if ( _openRow is not null ) _openRow.RemoveClass( "open" );
			if ( _expanded == id ) { _expanded = ""; _openRow = null; }
			else Expand( entry, item );
		};
		var button = header.AddChild( new SuperuserButton( "", "ghost ui-content-row live-trigger", toggle ) );
		SuperuserIcons.Add( button, "chevron-right" ).AddClass( "section-chevron" );
		if ( item["at"] is not null )
		{
			var ticks = item["at"].GetValue<long>();
			var age = Caption( button, SuperuserMenuTime.Ago( ticks ), "live-time" );
			age.Tooltip = SuperuserLogsTime.Exact( ticks );
			_times.Add( ticks );
			_ages.Add( age );
		}
		var badge = Read( item, "badge" );
		if ( badge != "" ) Pill( button.AddChild<Sandbox.UI.Panel>( "live-pill" ), badge, Read( item, "tone" ) );
		Caption( button, Read( item, "label" ), "live-amount" );
		Caption( button, Read( item, "subtitle" ), "live-result" );

		var clip = Read( item, "archiveId" );
		var play = Read( item, "archiveCommand" );
		if ( SBArchiveEntry.ValidId( clip ) && SuperuserLogActions.Playback( this, play ) is not null )
		{
			System.Action watch = () => { if ( Current() ) SuperuserLogActions.Play( this, play, clip ); };
			var link = header.AddChild( new SuperuserButton( _node.Arg( "events", -1, "Watch" ), "ghost live-watch ui-compact", watch ) );
			link.LeadingIcon( "play" );
		}
		if ( _expanded == id ) Expand( entry, item );
	}

	void Expand( Sandbox.UI.Panel entry, JsonObject item )
	{
		_openRow = entry;
		_expanded = Read( item, "id" );
		entry.AddClass( "open" );
		if ( entry.ChildrenCount > 1 ) return;
		var body = entry.AddChild<Sandbox.UI.Panel>( "section-rows" );
		body.AddChild( new Sandbox.UI.Label( Read( item, "detail" ), "live-details" ) ).Tokenize = false;
		if ( Option( "review" ) == "" || _subject == _root.Data.SteamId() ) return;
		var actions = body.AddChild<Sandbox.UI.Panel>( "live-quick" );
		Buttons( actions, Option( "review" ), _expanded, "", null );
		if ( actions.ChildrenCount == 0 ) actions.Delete( true );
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
			SuperuserFilterChip.SetActive( SuperuserFilterChip.Add( row, _selected.Contains( id ) ? "Selected" : "Select", "", pick ), _selected.Contains( id ) );
		}
		if ( SuperuserSteamId.IsValid( user ) )
		{
			var avatar = row.AddChild( new SuperuserAvatar() );
			avatar.Show( user );
			var player = SuperuserLogActions.Online( _root.Data, user );
			if ( player is not null && player.RankTitle != "" && _subject == "" && !journal ) SuperuserStatusBadge.Add( row, player.RankTitle, SuperuserPlayersText.RankTone( player.Rank ) );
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
			System.Action copy = () => { SuperuserPlayerMenu.Copy( this, title, subtitle ); };
			text.AddEventListener( "onclick", copy );
		}
		var badge = Read( item, "badge" );
		if ( badge != "" ) SuperuserStatusBadge.Add( row, badge, journal ? "warning" : "info" );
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
