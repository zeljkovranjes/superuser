/// <summary>
/// One inspector for the Players drawer and standalone windows. The identity and tabs stay in view as the
/// selected tab scrolls. Overview and Anticheat use host-filtered log pages; clips are fetched only on Watch.
/// </summary>
public sealed class SuperuserPlayerProfile : Sandbox.UI.Panel
{
	const string StyleSheetPath = "/Code/UI/Players/SuperuserPlayers.scss";
	const float TickSeconds = 30f;
	const string FlagsList = "canticheat.flags";
	const string FlagsPermission = "canticheat.view";

	bool _windowed;
	SuperuserMenuData _data;
	SuperuserMenuQuery _query = new SuperuserMenuQuery();
	SuperuserMenuProfile _head;
	List<string> _states = new List<string>();
	List<JsonObject> _recentFlags = new List<JsonObject>();
	int _version = -1;
	int _stamp = -1;
	int _access = -1;
	bool _flagsShown;
	bool _graphsDirty;
	bool _checksDirty;
	float _tickedAt = -100f;
	string _tab = "overview";

	SuperuserAvatar _avatar;
	Sandbox.UI.Label _name;
	Sandbox.UI.Panel _presence;
	SuperuserChip _rank;
	SuperuserPlayerStates _statesStrip;
	SuperuserButton _viewLogs;
	Sandbox.UI.Label _id;
	Sandbox.UI.Panel _family;
	SuperuserPlayerActions _actions;
	SuperuserChip _prefix;
	Sandbox.UI.Panel _badges;
	Sandbox.UI.Panel _moduleGrid;
	int _viewVersion = -1;
	int _labelVersion = -1;
	SuperuserIconButton _previous;
	SuperuserIconButton _next;
	Sandbox.UI.Panel _utilities;
	SuperuserIconButton _spectate;
	float _watchCheck;
	SuperuserIconButton _go;
	SuperuserIconButton _bring;
	SuperuserIconButton _freeze;
	Sandbox.UI.Panel _refusedBar;
	Sandbox.UI.Label _refusedText;
	SuperuserStatusMark _loading;

	Sandbox.UI.Panel _body;
	Sandbox.UI.Panel _scroll;
	Sandbox.UI.Panel _nav;
	SuperuserSegmented _tabs;
	SuperuserDropdown _more;
	List<SBViewWire> _extensions = new List<SBViewWire>();
	List<SBViewWire> _incoming = new List<SBViewWire>();
	int _inline;
	string _inspect = "";
	SBViewWire _active;
	SBPage _page;
	Sandbox.UI.Panel _acTabBtn;
	Sandbox.UI.Panel _linkedTabBtn;
	SuperuserChip _linkedCount;
	SuperuserChip _acCount;
	SuperuserPlayerDetections _detections;

	Sandbox.UI.Panel _overviewPane;
	Sandbox.UI.Panel _activeRestrictions;
	SuperuserPlayerActivity _recent;
	Sandbox.UI.Panel _kpis;
	Sandbox.UI.Panel _incidentCard;
	Sandbox.UI.Panel _overviewRisk;
	Sandbox.UI.Panel _activityCard;

	SuperuserPlayerModeration _moderation;

	Sandbox.UI.Panel _flagsPane;
	SuperuserPlayerActivity _clips;
	Sandbox.UI.Panel _flagsChart;
	SuperuserPlayerList _flags;

	Sandbox.UI.Panel _linkedPane;
	Sandbox.UI.Panel _evasion;
	Sandbox.UI.Panel _linkedRisk;
	SuperuserPlayerList _evidence;
	SuperuserPlayerList _linked;

	Sandbox.UI.Panel _connPane;
	Sandbox.UI.Panel _connFacts;
	SuperuserPlayerList _addresses;

	/// <summary>Tells views apart (script objects can't be compared).</summary>
	public int Key { get; private set; }

	/// <summary>The player shown ("" for none).</summary>
	public string SteamId => _query.Key;

	/// <summary>Return to the roster or move this inspector into its own window.</summary>
	public System.Action BackTo { get; set; }
	public System.Action PopOutTo { get; set; }

	/// <summary>Told a Steam ID to show (a linked account, the family-share lender).</summary>
	public System.Action<string> OpenOther { get; set; }
	public System.Action<int> StepPlayer { get; set; }

	public SuperuserPlayerProfile( bool windowed )
	{
		_windowed = windowed;
		_query.List = "profile";
		Key = System.Guid.NewGuid().GetHashCode();
		StyleSheet.Load( StyleSheetPath );
		AddClass( "player-profile" );
		SetClass( "windowed", windowed );
		BuildHeader();
		_loading = SuperuserEmptyState.Add( this, SuperuserLocale.Text( "Loading player" ) );
		_loading.AddClass( "player-loading" );
		BuildBody();
	}

	void BuildHeader()
	{
		var header = AddChild<Sandbox.UI.Panel>( "player-header" );
		var portrait = header.AddChild<Sandbox.UI.Panel>( "profile-portrait" );
		_avatar = portrait.AddChild( new SuperuserAvatar() );
		_avatar.AddClass( "large" );
		_presence = portrait.AddChild<Sandbox.UI.Panel>( "player-presence hidden" );
		var words = header.AddChild<Sandbox.UI.Panel>( "player-words" );
		var title = words.AddChild<Sandbox.UI.Panel>( "player-line player-title" );
		_name = SuperuserText.Clip( title.AddChild( new Sandbox.UI.Label( "" ) ) );
		_name.AddClass( "profile-name" );
		_rank = SuperuserStatusBadge.Add( title, "", "" );
		_rank.AddClass( "player-rank" );
		_rank.TooltipClass = "superuser-tooltip";
		System.Action rank = () => { SuperuserPlayerAssignment.Open( this, _data, _head, true ); };
		_rank.AddEventListener( "onclick", rank );
		_prefix = SuperuserStatusBadge.Add( title, "", "muted" );
		_prefix.AddClass( "player-prefix hidden" );
		_prefix.TooltipClass = "superuser-tooltip";
		System.Action prefix = () => { SuperuserPlayerAssignment.Open( this, _data, _head, false ); };
		_prefix.AddEventListener( "onclick", prefix );
		var idRow = words.AddChild<Sandbox.UI.Panel>( "player-line" );
		_id = idRow.AddChild( new Sandbox.UI.Label( "" ) );
		_id.AddClass( "player-id" );
		System.Action copy = () => { if ( _query.Key != "" ) SuperuserPlayerMenu.Copy( this, SuperuserLocale.Text( "Steam ID" ), _query.Key ); };
		_id.AddEventListener( "onclick", copy );
		idRow.AddChild( new SuperuserIconButton( "copy", "", "", copy ) ).AddClass( "player-copy ui-compact" );
		System.Action logs = ViewLogs;
		_viewLogs = idRow.AddChild( new SuperuserButton( SuperuserLocale.Text( "View in Logs" ), "ghost", logs ) );
		_viewLogs.AddClass( "profile-logs hidden" );
		SuperuserIcons.Add( _viewLogs, "chevron-right" );
		_statesStrip = words.AddChild( new SuperuserPlayerStates( false ) );
		_badges = words.AddChild<Sandbox.UI.Panel>( "player-badges superuser-scroll hidden" );
		var tools = header.AddChild<Sandbox.UI.Panel>( "player-header-tools ui-compact-actions" );
		System.Action watch = () =>
		{
			if ( _head is not null && _head.Online && !_head.RankProtected && _head.SteamId != _data.SteamId() && _head.Actions.Contains( "spectate" ) )
				SuperuserPlayerMenu.Spectate( this, _head.SteamId );
		};
		_spectate = tools.AddChild( new SuperuserIconButton( "eye", SuperuserPlayersText.ActionName( "spectate" ), "", watch ) );
		_spectate.AddClass( "hidden" );
		if ( !_windowed )
		{
			System.Action pop = () => { var fn = PopOutTo; if ( fn is not null ) fn.Invoke(); };
			tools.AddChild( new SuperuserIconButton( "pop-out", SuperuserLocale.Text( "Open in its own window" ), "", pop ) );
			System.Action previous = () => { Step( -1 ); };
			System.Action next = () => { Step( 1 ); };
			_previous = tools.AddChild( new SuperuserIconButton( "chevron-left", SuperuserLocale.Text( "Previous player" ), "↑", previous ) );
			_next = tools.AddChild( new SuperuserIconButton( "chevron-right", SuperuserLocale.Text( "Next player" ), "↓", next ) );
			System.Action back = () => { var fn = BackTo; if ( fn is not null ) fn.Invoke(); };
			SuperuserIconButton.Close( tools, back ).Rename( SuperuserLocale.Text( "Back to players" ) );
		}
	}

	public void Neighbours( bool previous, bool next )
	{
		_previous.SetEnabled( previous, "" );
		_next.SetEnabled( next, "" );
	}

	void Step( int direction )
	{
		var step = StepPlayer;
		if ( step is not null && Parent is not null && !Parent.IsDeleting && !SuperuserLayer.AnyOpen( SuperuserLayer.Host( this ) ) ) step( direction );
	}

	// Focusable buttons receive UI keys instead of the game's Input.Keyboard events.
	public override void OnButtonEvent( Sandbox.UI.ButtonEvent e )
	{
		if ( !_windowed && e.Pressed )
		{
			var button = e.Button.ToLowerInvariant();
			if ( button == "up" || button == "down" )
			{
				foreach ( var child in Descendants )
					if ( child.HasFocus && child is Sandbox.UI.TextEntry ) { base.OnButtonEvent( e ); return; }
				e.StopPropagation = true;
				Step( button == "up" ? -1 : 1 );
				return;
			}
		}
		base.OnButtonEvent( e );
	}

	SuperuserIconButton Shortcut( string action )
	{
		System.Action run = () =>
		{
			if ( _head is null || !_head.Online || _head.RankProtected || _head.SteamId == _data.SteamId() ) return;
			_actions.Arm( action == "freeze" && _head.Frozen ? "unfreeze" : action );
		};
		return _utilities.AddChild( new SuperuserIconButton( SuperuserPlayersText.ActionIcon( action ), SuperuserPlayersText.ActionName( action ), "", run ) );
	}

	void Shortcuts( SuperuserMenuProfile head )
	{
		var actions = head.Actions;
		var freeze = head.Frozen ? "unfreeze" : "freeze";
		var canTarget = head.Online && !head.RankProtected && head.SteamId != _data.SteamId();
		_spectate.SetClass( "hidden", !canTarget || !actions.Contains( "spectate" ) );
		var shown = canTarget && (actions.Contains( "goto" ) || actions.Contains( "bring" ) || actions.Contains( freeze ));
		_utilities.SetClass( "hidden", !shown );
		if ( !shown ) return;
		_go.SetClass( "hidden", !actions.Contains( "goto" ) );
		_bring.SetClass( "hidden", !actions.Contains( "bring" ) );
		_freeze.SetClass( "hidden", !actions.Contains( freeze ) );
		_freeze.Active = head.Frozen;
		_freeze.SetIcon( SuperuserPlayersText.ActionIcon( freeze ) );
		_freeze.Rename( SuperuserPlayersText.ActionName( freeze ) );
	}

	bool CanViewLogs() => _data is not null && (_data.Has( SuperuserPermissions.AuditRead ) || _data.Has( SuperuserPermissions.ResultsOwn ))
		&& SuperuserMenuSections.Root( this ).Allowed( "logs" );

	void ViewLogs()
	{
		if ( CanViewLogs() && _query.Key != "" ) SuperuserMenuSections.Go( this, "logs", "player/" + _query.Key + "/" );
	}

	void BuildModeration()
	{
		_moderation.Parent = _scroll;
		_moderation.AddClass( "hidden" );
		_actions = _moderation.AddChild( new SuperuserPlayerActions() );
		_moderation.SetChildIndex( _actions, 0 );
		var modules = _moderation.AddChild<Sandbox.UI.Panel>( "player-action-group hidden" );
		SuperuserSectionHeader.Add( modules, SuperuserLocale.Text( "Modules" ) );
		_moduleGrid = modules.AddChild<Sandbox.UI.Panel>( "player-action-grid" );
		_moderation.SetChildIndex( modules, 1 );
		_refusedBar = _moderation.AddChild<Sandbox.UI.Panel>( "player-refused-bar hidden" );
		_moderation.SetChildIndex( _refusedBar, 0 );
		SuperuserIcons.Add( _refusedBar, "lock" );
		_refusedText = _refusedBar.AddChild( new Sandbox.UI.Label( "" ) );
		_refusedText.AddClass( "player-refused" );
	}

	void BuildBody()
	{
		_body = AddChild<Sandbox.UI.Panel>( "player-body hidden" );
		_utilities = _body.AddChild<Sandbox.UI.Panel>( "profile-utilities hidden" );
		_go = Shortcut( "goto" );
		_bring = Shortcut( "bring" );
		_freeze = Shortcut( "freeze" );
		_nav = _body.AddChild<Sandbox.UI.Panel>( "ui-nav profile-nav" );
		BuildTabs();
		_scroll = _body.AddChild<Sandbox.UI.Panel>( "player-tab-scroll superuser-scroll" );
		_moderation = new SuperuserPlayerModeration();
		BuildOverview( _scroll );
		BuildModeration();
		System.Action onHist = () => { _graphsDirty = true; };
		_moderation.HistoryLoaded = onHist;
		BuildFlags( _scroll );
		BuildLinked( _scroll );
		BuildConnection( _linkedPane );
	}

	// Keep the first contribution beside Evasion even in the small standalone window.
	int InlineCount()
	{
		if ( _extensions.Count <= 1 ) return _extensions.Count;
		var width = _nav.Box.Rect.Width * ScaleFromScreen;
		var available = width - (_flagsShown ? 400f : 308f);
		if ( _extensions.Count <= 4 && _extensions.Count * 116f <= available ) return _extensions.Count;
		return Math.Clamp( (int)((available - 132f) / 116f), 1, 4 );
	}

	void BuildTabs()
	{
		// Keep the live counts when resizing moves an extension into or out of More.
		var previous = _tabs;
		if ( _more is not null )
		{
			_more.Close();
			_more.Delete( true );
			_more = null;
		}
		_tabs = _nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "player-tabs tabs" );
		System.Action<string> picked = SwitchTab;
		_tabs.Changed = picked;
		var labels = new SBLabels();
		_tabs.Add( "overview", labels.Take( SuperuserLocale.Text( "Overview" ) ), "", "" );
		_tabs.Add( "moderation", labels.Take( SuperuserLocale.Text( "Moderation" ) ), "", "" );
		_linkedTabBtn = _tabs.Add( "linked", labels.Take( SuperuserLocale.Text( "Evasion" ) ), "", "" );
		var flags = labels.Take( SuperuserLocale.Text( "Flags" ) );
		_inline = InlineCount();
		if ( _extensions.Count > _inline )
		{
			_more = _nav.AddChild( new SuperuserDropdown() );
			_more.SearchById = true;
			_more.Changed = picked;
			_more.Placeholder = labels.Take( SuperuserLocale.Text( "More" ) );
		}
		for ( int i = 0; i < _extensions.Count; i++ )
		{
			var view = _extensions[i];
			var title = labels.Take( view.Title );
			var addon = SuperuserAddonMark.Of( _data, view.Module );
			if ( i >= _inline ) _more.AddWithHint( view.Id, title, addon is not null ? SuperuserAddonMark.Package( addon.Workshop ) : view.Module );
			else
			{
				var tab = _tabs.Add( view.Id, title, "", "" );
				if ( addon is not null ) SuperuserAddonMark.Icon( tab, addon.Workshop );
			}
		}
		_acTabBtn = _tabs.Add( "anticheat", flags, "", "" );
		foreach ( var cell in _tabs.Children )
			if ( cell.HasClass( "cell" ) ) cell.AddChild<Sandbox.UI.Panel>( "tab-hover" );
		if ( previous is null )
		{
			_linkedCount = SuperuserStatusBadge.Add( _linkedTabBtn, "", "" );
			_linkedCount.AddClass( "hidden" );
			_linkedCount.Tooltip = SuperuserLocale.Text( "Linked accounts" );
			_acCount = SuperuserStatusBadge.Add( _acTabBtn, "", "" );
			_acCount.AddClass( "hidden" );
			_acCount.Tooltip = flags;
		}
		else
		{
			_linkedCount.Parent = _linkedTabBtn;
			_acCount.Parent = _acTabBtn;
			previous.Parent.Delete( true );
		}
	}

	static float TabOrder( SBViewWire view ) => view.Number( "order", -1, 100f, 0f, float.MaxValue );

	void SyncTabs()
	{
		// Insert after equal priorities so modules with no order keep their host order.
		foreach ( var view in _data.Views )
		{
			if ( view.Kind != "ui.profileTab" || !SBPageActions.Current( _data, view ) ) continue;
			var at = _incoming.Count;
			var order = TabOrder( view );
			while ( at > 0 && TabOrder( _incoming[at - 1] ) > order ) at--;
			_incoming.Insert( at, view );
		}
		var changed = _extensions.Count != _incoming.Count;
		for ( int i = 0; !changed && i < _incoming.Count; i++ )
			changed = _extensions[i].Id != _incoming[i].Id || _extensions[i].Title != _incoming[i].Title;
		var previous = _extensions;
		_extensions = _incoming;
		_incoming = previous;
		_incoming.Clear();
		if ( changed ) BuildTabs();
	}

	void BuildOverview( Sandbox.UI.Panel into )
	{
		_overviewPane = into.AddChild<Sandbox.UI.Panel>( "player-pane player-overview" );
		_activeRestrictions = _overviewPane.AddChild<Sandbox.UI.Panel>( "player-active-box hidden" );
		_kpis = _overviewPane.AddChild<Sandbox.UI.Panel>( "profile-kpi-row ui-card" );
		_moderation.BuildPreview( _overviewPane );
		_recent = _overviewPane.AddChild( new SuperuserPlayerActivity( false ) );
		var grid = _overviewPane.AddChild<Sandbox.UI.Panel>( "profile-graphs-row" );
		_incidentCard = grid.AddChild<Sandbox.UI.Panel>( "profile-card ui-card" );
		var right = grid.AddChild<Sandbox.UI.Panel>( "profile-right-col" );
		_overviewRisk = right.AddChild<Sandbox.UI.Panel>( "profile-card ui-card hidden" );
		_activityCard = right.AddChild<Sandbox.UI.Panel>( "profile-card ui-card" );
	}

	void BuildFlags( Sandbox.UI.Panel into )
	{
		_flagsPane = into.AddChild<Sandbox.UI.Panel>( "player-pane hidden" );
		_detections = _flagsPane.AddChild( new SuperuserPlayerDetections() );
		_clips = _flagsPane.AddChild( new SuperuserPlayerActivity( true ) );
		_flagsChart = _flagsPane.AddChild<Sandbox.UI.Panel>( "profile-card ui-card hidden" );
		_flags = _flagsPane.AddChild( new SuperuserPlayerList( FlagsList, SuperuserLocale.Text( "No flags." ) ) );
		_flags.KeyPrefix = "player:";
		// The pager is a sibling of the viewport: it never covers the last detection.
		_flags.Pager.Parent = _body;
		_flags.Pager.AddClass( "profile-flag-pager hidden" );
		System.Action changed = () =>
		{
			_scroll.ScrollVelocity = Vector2.Zero;
			_scroll.ScrollOffset = Vector2.Zero;
			_version = -1;
		};
		_flags.PageChanged = changed;
		System.Action<SuperuserMenuPage> filled = Flags;
		_flags.Filled = filled;
	}

	void BuildLinked( Sandbox.UI.Panel into )
	{
		_linkedPane = into.AddChild<Sandbox.UI.Panel>( "player-pane hidden" );
		_evasion = _linkedPane.AddChild<Sandbox.UI.Panel>( "player-pane hidden" );
		_linkedRisk = _evasion.AddChild<Sandbox.UI.Panel>( "profile-card ui-card profile-risk hidden" );
		_family = _evasion.AddChild<Sandbox.UI.Panel>( "player-family hidden" );
		SuperuserSectionHeader.Add( _evasion, SuperuserLocale.Text( "Signals" ) );
		_evidence = _evasion.AddChild( new SuperuserPlayerList( "evidence", SuperuserLocale.Text( "No signals recorded." ) ) );
		System.Action<SuperuserMenuPage> ev = Evidence;
		_evidence.Filled = ev;
		SuperuserSectionHeader.Add( _evasion, SuperuserLocale.Text( "Linked accounts" ) );
		_linked = _evasion.AddChild( new SuperuserPlayerList( "linked", SuperuserLocale.Text( "No linked accounts." ) ) );
		System.Action<SuperuserMenuPage> ln = Linked;
		_linked.Filled = ln;
	}

	void BuildConnection( Sandbox.UI.Panel into )
	{
		_connPane = into.AddChild<Sandbox.UI.Panel>( "player-pane hidden" );
		_connFacts = _connPane.AddChild<Sandbox.UI.Panel>( "profile-card ui-card" );
		SuperuserSectionHeader.Add( _connPane, SuperuserLocale.Text( "Network addresses" ) );
		_addresses = _connPane.AddChild( new SuperuserPlayerList( "addresses", SuperuserLocale.Text( "No address known." ) ) );
		System.Action<SuperuserMenuPage> addr = Addresses;
		_addresses.Filled = addr;
	}

	public void ShowHistory() => SwitchTab( "moderation" );
	public void InspectTab( string tab ) => _inspect = tab;

	void ClosePage()
	{
		if ( _page is null ) return;
		_page.CloseWindow();
		_page.Delete( true );
		_page = null;
		_active = null;
	}

	public override void OnDeleted()
	{
		if ( _more is not null ) _more.Close();
		if ( _page is not null ) _page.CloseWindow();
		base.OnDeleted();
	}

	void SwitchTab( string tab )
	{
		// The drawer can step to another player before their permitted profile has arrived.
		if ( _head is null ) { _tab = tab; return; }
		var index = -1;
		if ( tab != "overview" && tab != "moderation" && tab != "linked" && tab != "anticheat" )
		{
			for ( int i = 0; i < _extensions.Count; i++ )
				if ( _extensions[i].Id == tab && SBPageActions.Current( _data, _extensions[i] ) ) { index = i; break; }
			if ( index < 0 ) tab = "overview";
		}
		if ( _tab != tab )
		{
			_scroll.ScrollVelocity = Vector2.Zero;
			_scroll.ScrollOffset = Vector2.Zero;
			_version = -1;
		}
		_tab = tab;
		_tabs.Set( tab, false );
		if ( _more is not null ) _more.Set( index >= _inline ? tab : "", false );
		_overviewPane.SetClass( "hidden", _tab != "overview" );
		_moderation.SetClass( "hidden", _tab != "moderation" );
		_flagsPane.SetClass( "hidden", _tab != "anticheat" );
		_flags.Pager.SetClass( "hidden", _tab != "anticheat" );
		_linkedPane.SetClass( "hidden", _tab != "linked" );
		if ( index < 0 ) { ClosePage(); return; }
		var view = _extensions[index];
		if ( _active is not null && _active.Id == view.Id && _active.Snapshot == view.Snapshot ) return;
		if ( _page is null ) _page = _scroll.AddChild( new SBPage( false ) );
		_active = view;
		_page.Target = _head.SteamId;
		_page.Show( view, "" );
	}

	/// <summary>Shows player <paramref name="steamId"/> ("" empties the view).</summary>
	public void Show( string steamId )
	{
		steamId = steamId ?? "";
		if ( steamId == _query.Key && _head is not null ) return;
		var tab = _tab;
		ResetProfile( steamId );
		// Keep the investigation view across players. UpdateTabs rechecks access on the new profile.
		if ( !_windowed && steamId != "" ) _tab = tab;
	}

	void ResetProfile( string steamId )
	{
		// A detached inspector can be reopened with an armed command or history link before its first tick.
		if ( _data is not null ) _access = _data.LogAccessVersion;
		_query.Key = steamId;
		_head = null;
		_inspect = "";
		if ( _more is not null ) _more.Close();
		ClosePage();
		_viewVersion = -1;
		_stamp = -1;
		_version = -1;
		_recentFlags.Clear();
		_avatar.Show( steamId );
		_name.Text = steamId;
		_presence.AddClass( "hidden" );
		_rank.AddClass( "hidden" );
		_statesStrip.Present( "", "" );
		_viewLogs.AddClass( "hidden" );
		_acCount.AddClass( "hidden" );
		_linkedCount.AddClass( "hidden" );
		_detections.Clear();
		_id.Text = steamId;
		_family.DeleteChildren( true );
		_actions.Clear( steamId );
		_moduleGrid.DeleteChildren( true );
		_moduleGrid.Parent.AddClass( "hidden" );
		_prefix.AddClass( "hidden" );
		_badges.DeleteChildren( true );
		_badges.AddClass( "hidden" );
		_utilities.AddClass( "hidden" );
		_spectate.AddClass( "hidden" );
		_refusedBar.AddClass( "hidden" );
		_loading.Text = SuperuserLocale.Text( "Loading player" );
		_loading.SetClass( "hidden", steamId == "" );
		_loading.Loading( steamId != "" );
		_body.SetClass( "hidden", true );
		_tab = "overview";
		_scroll.ScrollVelocity = Vector2.Zero;
		_scroll.ScrollOffset = Vector2.Zero;
		_recent.Clear();
		_clips.Clear();
		_flagsChart.AddClass( "hidden" );
		_checksDirty = false;
		_moderation.Show( steamId );
		_evidence.Show( steamId );
		_linked.Show( steamId );
		_flags.Show( steamId );
		_addresses.Show( steamId );
		Title( steamId );
	}

	public override void Tick()
	{
		base.Tick();
		if ( _query.Key == "" || Parent is null || Parent.IsDeleting ) return;
		// Standalone profiles don't have the menu section's responsive classes.
		if ( _windowed ) SetClass( "compact", Box.Rect.Width * ScaleFromScreen < 740f );
		if ( _data is null )
		{
			if ( SuperuserMenuSections.Root( this ) is null ) return;
			_data = SuperuserMenuSections.Data( this );
			_access = _data.LogAccessVersion;
		}
		// Don't retain a previous rank's actions, addresses, history or recordings while fresh pages are pending.
		if ( _access != _data.LogAccessVersion ) ResetProfile( _query.Key );
		var version = _data.Version();
		if ( version != _version )
		{
			_version = version;
			Refresh();
		}
		if ( _head is not null && (_viewVersion != _data.ViewVersion || _labelVersion != (SuperuserHost.Find( Game.ActiveScene )?.LabelVersion ?? 0)) )
			ModuleViews( _head );
		if ( _head is not null && _inline != InlineCount() )
		{
			BuildTabs();
			UpdateTabs( _head );
		}
		if ( _head is not null && _inspect != "" )
		{
			foreach ( var view in _extensions )
				if ( view.Module + "/" + view.Title == _inspect ) { SwitchTab( view.Id ); break; }
			_inspect = "";
		}
		if ( RealTime.Now >= _watchCheck && _head is not null && !_spectate.HasClass( "hidden" ) )
		{
			_watchCheck = RealTime.Now + 0.25f;
			var stop = SuperuserSpectateHud.Watching( _head.SteamId );
			if ( _spectate.Active != stop )
			{
				_spectate.Active = stop;
				_spectate.SetIcon( stop ? "eye-off" : "eye" );
				_spectate.Rename( stop ? SuperuserLocale.Text( "Stop spectating" ) : SuperuserPlayersText.ActionName( "spectate" ) );
			}
		}
		if ( RealTime.Now - _tickedAt >= TickSeconds ) State();
	}

	void Refresh()
	{
		var page = _data.Page( _query );
		if ( page is null ) return;
		var flagged = FlagsShown();
		if ( _flagsShown != flagged )
		{
			_flagsShown = flagged;
			_graphsDirty = true;
			if ( !flagged )
			{
				_clips.Clear();
				_detections.Clear();
				_acCount.AddClass( "hidden" );
				_flags.Show( _query.Key );
				_flagsChart.AddClass( "hidden" );
				_recentFlags.Clear();
			}
			if ( _head is not null ) UpdateTabs( _head );
		}
		if ( page.Stamp != _stamp && page.State != "pending" )
		{
			var head = page.Items.Count > 0 ? page.Items[0] as SuperuserMenuProfile : null;
			if ( head is null )
			{
				if ( _head is not null ) ResetProfile( _query.Key );
				Failed( page.Problem );
			}
			else Fill( head );
			_stamp = page.Stamp;
		}
		if ( _head is null ) return;
		var editRank = SuperuserPlayerAssignment.Allowed( _data, _head, true );
		var editPrefix = SuperuserPlayerAssignment.Allowed( _data, _head, false );
		_rank.SetClass( "editable", editRank );
		var rankTip = editRank ? SuperuserLocale.Text( "Change rank" ) : "";
		if ( _head.RankEndsTicks > 0 ) rankTip += (editRank ? "\n" : "") + SuperuserPlayersText.RankTip( _head.RankEndsTicks );
		_rank.Tooltip = rankTip;
		_prefix.SetClass( "editable", editPrefix );
		_prefix.SetClass( "hidden", !editPrefix && _head.Prefix == "" );
		_prefix.Tooltip = editPrefix ? SuperuserLocale.Text( "Change prefix" ) : "";
		var overview = _tab == "overview";
		var checks = flagged && _tab == "anticheat";
		var hasHist = _head.HistoryCount >= 0;
		_viewLogs.SetClass( "hidden", !CanViewLogs() );
		_moderation.Refresh( _data, hasHist && (overview || _tab == "moderation"), hasHist && (_tab == "moderation" || (overview && _head.NotesCount > 0)) );
		_flags.Refresh( _data, flagged && (overview || checks) );
		if ( overview ) _recent.Refresh( _data, _query.Key );
		if ( checks ) _clips.Refresh( _data, _query.Key );
		// Cached history and flags can both arrive in this pass. Build each visible chart only once.
		if ( overview && _graphsDirty )
		{
			_graphsDirty = false;
			SuperuserPlayerGraphs.FillIncidentCard( _incidentCard, hasHist ? _moderation.RecentHistory : null, _recentFlags, flagged );
		}
		if ( checks && _checksDirty )
		{
			_checksDirty = false;
			SuperuserPlayerGraphs.FillCheckBreakdown( _flagsChart, _recentFlags );
		}
		var linkedOpen = _tab == "linked";
		_evidence.Refresh( _data, linkedOpen && _head.EvasionScore >= 0 );
		_linked.Refresh( _data, linkedOpen && _head.LinkedCount >= 0 );
		_addresses.Refresh( _data, linkedOpen && _head.AddressCount >= 0 && _data.Has( SuperuserPermissions.Ip ) );
	}

	void Failed( string problem )
	{
		_loading.Loading( false );
		_loading.Text = problem != "" ? problem : "The server couldn't send this player.";
	}

	void Fill( SuperuserMenuProfile head )
	{
		_head = head;
		_loading.Loading( false );
		_loading.AddClass( "hidden" );
		_body.RemoveClass( "hidden" );
		_name.Text = head.Name != "" ? head.Name : SuperuserLocale.Text( "Unknown player" );
		_presence.SetClass( "online", head.Online );
		_presence.Tooltip = SuperuserLocale.Text( head.Online ? "Online" : "Offline" );
		_presence.RemoveClass( "hidden" );
		var rank = SuperuserPlayersText.Rank( "", head.RankTitle, head.RankEndsTicks, System.DateTime.UtcNow.Ticks );
		_rank.Set( rank == "" ? SuperuserLocale.Text( "No rank" ) : rank, SuperuserPlayersText.RankTone( head.Rank ) );
		_rank.RemoveClass( "hidden" );
		_prefix.Set( head.Prefix == "" ? SuperuserLocale.Text( "Add prefix" ) : head.Prefix, head.Prefix == "" ? "muted" : "info" );
		Shortcuts( head );
		State();
		Family( head );
		var refusal = _actions.Set( head.SteamId, head.Name, head.Actions, head.Refused, head.Restrictions, head.NotesCount );
		_refusedText.Text = head.SteamId == _data.SteamId() ? SuperuserLocale.Text( "Viewing your own profile. Moderation actions are disabled." )
			: head.RankProtected ? SuperuserLocale.Text( "Protected by rank immunity. You cannot moderate this player." )
			: refusal == "" ? "" : SuperuserLocale.Text( "No moderation actions available" );
		ModuleViews( head );
		_moderation.Fill( head );
		FillOverview( head );
		FillConnectionFacts( head );
		Title( head.Name != "" ? head.Name : head.SteamId );
	}

	void ModuleViews( SuperuserMenuProfile head )
	{
		if ( _viewVersion != _data.ViewVersion ) SyncTabs();
		UpdateTabs( head );
		_viewVersion = _data.ViewVersion;
		_labelVersion = SuperuserHost.Find( Game.ActiveScene )?.LabelVersion ?? 0;
		_badges.DeleteChildren( true );
		foreach ( var module in head.Badges.Keys )
		{
			var badge = SuperuserStatusBadge.Add( _badges, head.Badges[module], "muted" );
			badge.Tooltip = module;
		}
		_moduleGrid.DeleteChildren( true );
		SBPageActions.Profile( this, _data, head, _badges, _moduleGrid );
		_moduleGrid.Parent.SetClass( "hidden", _moduleGrid.ChildrenCount == 0 );
		_refusedBar.SetClass( "hidden", _refusedText.Text == "" );
		_badges.SetClass( "hidden", _badges.ChildrenCount == 0 );
	}

	// The segmented control's arrow-key navigation skips disabled cells, not just visually hidden ones.
	static void TabVisible( Sandbox.UI.Panel cell, bool visible )
	{
		cell.SetClass( "hidden", !visible );
		cell.SetClass( "disabled", !visible );
	}

	void UpdateTabs( SuperuserMenuProfile head )
	{
		var linked = _data.Has( SuperuserPermissions.EvasionReview ) && (head.LinkedCount >= 0 || head.EvasionScore >= 0);
		var conn = head.AddressCount >= 0 && _data.Has( SuperuserPermissions.Ip );
		TabVisible( _acTabBtn, _flagsShown );
		TabVisible( _linkedTabBtn, linked || conn );
		_evasion.SetClass( "hidden", !linked );
		_connPane.SetClass( "hidden", !conn );
		_linkedCount.SetClass( "hidden", !linked || head.LinkedCount <= 0 );
		if ( linked && head.LinkedCount > 0 ) _linkedCount.Set( head.LinkedCount.ToString(), head.EvasionScore >= AlertScore( head ) ? "error" : "warn" );
		var unavailable = (_tab == "anticheat" && !_flagsShown) || (_tab == "linked" && !linked && !conn);
		SwitchTab( unavailable ? "overview" : _tab );
	}

	void FillOverview( SuperuserMenuProfile head )
	{
		SuperuserPlayerGraphs.FillKpis( _kpis, head );
		var hasActive = head.Restrictions.Count > 0;
		_activeRestrictions.SetClass( "hidden", !hasActive );
		if ( hasActive ) SuperuserPlayerModeration.FillRestrictions( _activeRestrictions, head, head.SteamId, head.Name != "" ? head.Name : head.SteamId );
		var alert = AlertScore( head );
		var scored = head.EvasionScore >= 0;
		_overviewRisk.SetClass( "hidden", !scored );
		_linkedRisk.SetClass( "hidden", !scored );
		if ( scored )
		{
			SuperuserPlayerGraphs.FillRiskMeter( _overviewRisk, head.EvasionScore, alert );
			SuperuserPlayerGraphs.FillRiskMeter( _linkedRisk, head.EvasionScore, alert );
		}
		Activity( _activityCard, head );
		_graphsDirty = true;
	}

	void FillConnectionFacts( SuperuserMenuProfile head )
	{
		_connFacts.DeleteChildren( true );
		SuperuserSectionHeader.Add( _connFacts, SuperuserLocale.Text( "Session" ) );
		var status = head.Online ? SuperuserLocale.Text( "Online" ) + " (" + head.Ping + " ms)" : SuperuserLocale.Text( "Offline" );
		var lbl = Line( _connFacts, SuperuserLocale.Text( "Status" ), status );
		if ( head.Online ) lbl.AddClass( "ok" );
		if ( head.FamilyOwner != "" )
		{
			var lender = head.FamilyOwnerName != "" ? head.FamilyOwnerName + " (" + head.FamilyOwner + ")" : head.FamilyOwner;
			Line( _connFacts, SuperuserLocale.Text( "Family share" ), lender );
		}
	}

	void Title( string text )
	{
		if ( !_windowed ) return;
		var at = Parent;
		for ( int level = 0; at is not null && level < SuperuserUiLimits.MostDepth; level++ )
		{
			if ( at is SuperuserWindow window )
			{
				window.Title = text != "" ? text : SuperuserLocale.Text( "Player" );
				return;
			}
			at = at.Parent;
		}
	}

	void State()
	{
		_tickedAt = RealTime.Now;
		var head = _head;
		if ( head is null ) return;
		var now = System.DateTime.UtcNow.Ticks;
		var player = new SuperuserMenuPlayer();
		for ( int i = 0; i < head.Restrictions.Count; i++ )
		{
			var record = head.Restrictions[i];
			if ( record.Kind == "ban" )
			{
				player.Banned = true;
				player.BanEndsTicks = record.ExpiresTicks;
				player.BanBy = record.ActorName;
			}
			if ( record.Kind != "gag" ) continue;
			player.Gagged = true;
			player.GagEndsTicks = record.ExpiresTicks;
			player.GagBy = record.ActorName;
		}
		player.Flag = head.EvasionScore >= AlertScore( head ) ? "Ban-evasion score " + head.EvasionScore : "";
		if ( head.Online && player.Flag == "" )
		{
			foreach ( var live in _data.Players() )
				if ( live.SteamId == head.SteamId ) { player.Flag = live.Flag; break; }
		}
		SuperuserPlayersText.States( _states, player, false, now );
		_statesStrip.Present( head.Frozen ? _states[0] + " frozen" : _states[0], _states[2] );
	}

	void Family( SuperuserMenuProfile head )
	{
		_family.DeleteChildren( true );
		_family.SetClass( "hidden", head.FamilyOwner == "" );
		if ( head.FamilyOwner == "" ) return;
		_family.AddChild( new Sandbox.UI.Label( SuperuserLocale.Text( "Game lent by" ) ) ).AddClass( "player-family-words" );
		var lender = _family.AddChild<Sandbox.UI.Panel>( "player-link" );
		lender.AddChild( new SuperuserAvatar() ).Show( head.FamilyOwner );
		var who = head.FamilyOwnerName != "" ? head.FamilyOwnerName : head.FamilyOwner;
		SuperuserText.Clip( lender.AddChild( new Sandbox.UI.Label( who ) ) ).AddClass( "player-link-name" );
		lender.Tooltip = "Family sharing: their Steam account lent this player the game\n" + head.FamilyOwner;
		var owner = head.FamilyOwner;
		System.Action open = () => { Other( owner ); };
		lender.AddEventListener( "onclick", open );
	}

	void Other( string steamId )
	{
		var open = OpenOther;
		if ( open is not null ) open.Invoke( steamId );
	}

	int AlertScore( SuperuserMenuProfile head )
	{
		const int DefaultThreshold = 50;
		if ( head.EvasionThreshold > 0 ) return head.EvasionThreshold;
		var settings = _data is null ? null : _data.Settings();
		for ( int i = 0; settings is not null && i < settings.Count; i++ )
		{
			if ( settings[i].Key != SuperuserCoreSettings.EvasionThreshold ) continue;
			var value = 0;
			var text = settings[i].Value ?? "";
			for ( int c = 0; c < text.Length && c < 4 && text[c] >= '0' && text[c] <= '9'; c++ ) value = value * 10 + (text[c] - '0');
			return value > 0 ? value : DefaultThreshold;
		}
		return DefaultThreshold;
	}

	void Evidence( SuperuserMenuPage page )
	{
		var into = _evidence.Rows;
		into.DeleteChildren( true );
		for ( int i = 0; i < page.Items.Count && i < SuperuserMenuPage.PageSize; i++ )
		{
			var evidence = page.Items[i] as SuperuserMenuEvidence;
			if ( evidence is null ) continue;
			var row = into.AddChild<Sandbox.UI.Panel>( "player-evidence" );
			row.AddChild( new Sandbox.UI.Label( "+" + evidence.Points ) ).AddClass( "player-evidence-points" );
			var words = row.AddChild<Sandbox.UI.Panel>( "player-evidence-words" );
			SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( evidence.Signal ) ) ).AddClass( "player-evidence-signal" );
			SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( evidence.Detail ) ) ).AddClass( "player-evidence-detail" );
		}
	}

	void Linked( SuperuserMenuPage page )
	{
		var into = _linked.Rows;
		into.DeleteChildren( true );
		for ( int i = 0; i < page.Items.Count && i < SuperuserMenuPage.PageSize; i++ )
		{
			var linked = page.Items[i] as SuperuserMenuLinked;
			if ( linked is not null ) LinkedRow( into, linked );
		}
	}

	void LinkedRow( Sandbox.UI.Panel into, SuperuserMenuLinked linked )
	{
		var row = into.AddChild<Sandbox.UI.Panel>( "player-linked" );
		row.AddChild( new SuperuserAvatar() ).Show( linked.SteamId );
		SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( linked.Name != "" ? linked.Name : linked.SteamId ) ) ).AddClass( "player-linked-name" );
		var id = linked.SteamId;
		System.Action copy = () => { SuperuserPlayerMenu.Copy( this, SuperuserLocale.Text( "Steam ID" ), id ); };
		var steam = row.AddChild( new SuperuserButton( id, "ghost", copy ) );
		steam.AddClass( "player-id" );
		var why = row.AddChild<Sandbox.UI.Panel>( "player-linked-why" );
		if ( linked.Why != "" )
		{
			var tag = SuperuserStatusBadge.Add( why, SuperuserLocale.Text( linked.Why ), "muted" );
			tag.Tooltip = linked.Why;
		}
		SuperuserStatusBadge.Add( row, SuperuserLocale.Text( linked.Banned ? "Banned" : "Not banned" ), linked.Banned ? "error" : "muted" );
		row.Tooltip = SuperuserLocale.Format( "Open {0}", linked.SteamId, null, null );
		System.Action open = () => { Other( id ); };
		row.AddEventListener( "onclick", open );
	}

	bool FlagsShown()
	{
		if ( _data is null || !_data.Has( FlagsPermission ) ) return false;
		var modules = _data.Modules();
		for ( int i = 0; i < modules.Count; i++ )
			if ( modules[i].Id == "canticheat" ) return modules[i].Running;
		return false;
	}

	void Flags( SuperuserMenuPage page )
	{
		_detections.Fill( page, _flags.Rows );
		_acCount.SetClass( "hidden", page.Count <= 0 );
		if ( page.Count > 0 ) _acCount.Set( page.Count.ToString(), "warn" );
		if ( page.Query.Page != 0 ) return;
		_recentFlags.Clear();
		for ( int i = 0; i < page.Items.Count && i < SuperuserMenuPage.PageSize; i++ )
			if ( page.Items[i] is JsonObject flag ) _recentFlags.Add( flag );
		_checksDirty = true;
		_graphsDirty = true;
	}

	void Addresses( SuperuserMenuPage page )
	{
		var into = _addresses.Rows;
		into.DeleteChildren( true );
		for ( int i = 0; i < page.Items.Count && i < SuperuserMenuPage.PageSize; i++ )
		{
			var item = page.Items[i];
			if ( item is null ) continue;
			Line( into, SuperuserLocale.Text( i == 0 && page.Query.Page == 0 ? "Last known" : "Earlier" ), item.ToString() );
		}
	}

	static void Activity( Sandbox.UI.Panel into, SuperuserMenuProfile head )
	{
		into.DeleteChildren( true );
		SuperuserSectionHeader.Add( into, SuperuserLocale.Text( "Activity" ) );
		if ( head.FirstSeenTicks == 0 && head.Sessions == 0 )
		{
			Quiet( into, "Never seen on this server. You can still ban, warn or add a note by Steam ID." );
			return;
		}
		Line( into, SuperuserLocale.Text( "First seen" ), SuperuserMenuTime.Ago( head.FirstSeenTicks ) ).Tooltip = SuperuserPlayersText.Utc( head.FirstSeenTicks );
		Line( into, SuperuserLocale.Text( "Last seen" ), head.Online ? SuperuserLocale.Text( "Now" ) : SuperuserMenuTime.Ago( head.LastSeenTicks ) ).Tooltip = SuperuserPlayersText.Utc( head.LastSeenTicks );
		Line( into, SuperuserLocale.Text( "Sessions" ), head.Sessions.ToString() );
		Line( into, SuperuserLocale.Text( "Playtime" ), SuperuserPlayersText.Span( head.PlaytimeMinutes ) );
		if ( head.Names.Count == 0 ) return;
		var title = SuperuserLocale.Text( "Earlier names" );
		var preview = Line( into, title, head.Names[0] );
		var row = preview.Parent;
		row.AddClass( "profile-aliases" );
		if ( head.Names.Count > 1 ) SuperuserStatusBadge.Add( row, "+" + (head.Names.Count - 1), "muted" );
		SuperuserIcons.Add( row, "chevron-right" );
		System.Action more = () => { SuperuserEarlierNames.Open( into, head ); };
		row.AddEventListener( "onclick", more );
	}

	/// <summary>A fact: its name and its value (returned, to colour or give a tooltip).</summary>
	public static Sandbox.UI.Label Line( Sandbox.UI.Panel into, string name, string value )
	{
		var row = into.AddChild<Sandbox.UI.Panel>( "player-fact" );
		row.AddChild( new Sandbox.UI.Label( name ) ).AddClass( "player-fact-name" );
		var label = SuperuserText.Clip( row.AddChild( new Sandbox.UI.Label( value ?? "" ) ) );
		label.AddClass( "player-fact-value" );
		return label;
	}

	/// <summary>A quiet line saying there is nothing (secondary text).</summary>
	public static void Quiet( Sandbox.UI.Panel into, string text )
	{
		SuperuserEmptyState.Add( into, text ).AddClass( "player-quiet" );
	}
}
