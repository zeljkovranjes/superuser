/// <summary>One host-paged ledger. The list and the inspector follow different queries, never a row index.</summary>
public sealed class SuperuserBansSection : SuperuserMenuSection
{
	const string KindMemory = "bans/kind";
	const string List = "restrictions";
	Sandbox.UI.Panel _body;
	Sandbox.UI.Panel _list;
	SuperuserMenuData _data;
	SuperuserSegmented _tabs;
	Sandbox.UI.Panel _expired;
	Sandbox.UI.Panel _revoked;
	Sandbox.UI.Label _count;
	SuperuserIconButton _add;
	SuperuserTextField _search;
	SuperuserSegmented _kind;
	SuperuserButton _permanent;
	SuperuserButton _temporary;
	SuperuserButton _anticheat;
	SuperuserButton _evasion;
	SuperuserButton _clear;
	SuperuserButton _emptyClear;
	SuperuserTable _table;
	SuperuserPager _pager;
	SuperuserBansProblem _problem;
	Sandbox.UI.Panel _drawer;
	SuperuserBansDetail _detail;
	SuperuserMenuQuery _query = SuperuserRanksRules.Query( List, "", "", 0 );
	SuperuserMenuQuery _next = new SuperuserMenuQuery();
	SuperuserMenuPage _page;
	List<SuperuserTableRow> _rows = new List<SuperuserTableRow>();
	List<SuperuserBanTools> _tools = new List<SuperuserBanTools>();
	Dictionary<string, SuperuserMenuRestriction> _shown = new Dictionary<string, SuperuserMenuRestriction>();
	string _typed = "";
	string _duration = "";
	string _source = "";
	float _typedAt = -1f;
	float _liveAt;
	float _waitingSince = -1f;
	int _version = -1;
	int _stamp = -1;
	int _expiryStamp = -1;
	int _access = -1;
	bool _pinned;

	public override string Id() => "bans";
	public override string Title() => SuperuserLocale.Text( "Bans" );
	public override string Icon() => "ban";
	public override int Order() => 20;
	public override string Permission() => SuperuserPermissions.Ban + "|" + SuperuserPermissions.Unban + "|" + SuperuserPermissions.UnbanOwn + "|"
		+ SuperuserPermissions.Gag + "|" + SuperuserPermissions.Ungag + "|" + SuperuserPermissions.History;
	public override float PopWidth() => 980f;
	public override float PopHeight() => 590f;

	public override void Build( Sandbox.UI.Panel body )
	{
		_body = body;
		body.StyleSheet.Load( "/Code/UI/Players/SuperuserPlayers.scss" );
		body.StyleSheet.Load( "/Code/UI/Bans/SuperuserBans.scss" );
		body.AddClass( "bans" );
		_list = body.AddChild<Sandbox.UI.Panel>( "bans-list" );
		var nav = _list.AddChild<Sandbox.UI.Panel>( "ui-nav" );
		_tabs = nav.AddChild<Sandbox.UI.Panel>( "ui-tabs" ).AddChild( new SuperuserSegmented() );
		_tabs.AddClass( "tabs" );
		_count = _tabs.Add( "active", SuperuserLocale.Text( "Active" ), "", "" ).AddChild( new Sandbox.UI.Label( "", "players-count" ) );
		_expired = _tabs.Add( "expired", SuperuserLocale.Text( "Expired" ), "", "" );
		_revoked = _tabs.Add( "revoked", SuperuserLocale.Text( "Revoked" ), "", "" );
		_tabs.Set( "active", false );
		System.Action<string> change = value => { Apply(); };
		_tabs.Changed = change;
		System.Action add = AddBan;
		_add = SuperuserIconButton.Plus( nav, add );
		SUNetGate.Over( _add, SuperuserMenuSections.Data( body ), "ban" );
		_list.AddChild( new SBExtensionTabs( "bans", nav ) );

		var bar = _list.AddChild<Sandbox.UI.Panel>( "players-bar" );
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Name, Steam ID, reason or issuer" ), "", SuperuserMenuQuery.MostSearch );
		_search.AddClass( "players-search" );
		System.Func<string, bool> key = Key;
		_search.Keys = key;
		_kind = bar.AddChild( new SuperuserSegmented() );
		_kind.AddClass( "bans-kind" );
		_kind.Add( "", SuperuserLocale.Text( "All" ), "", "" );
		_kind.Add( "ban", SuperuserLocale.Text( "Bans" ), "", "" );
		_kind.Add( "gag", SuperuserLocale.Text( "Gags" ), "", "" );
		_kind.Set( SuperuserUiMemory.Get( KindMemory, "" ), false );
		System.Action<string> kind = value => { SuperuserUiMemory.Set( KindMemory, value ); Apply(); };
		_kind.Changed = kind;
		_permanent = Chip( bar, "Permanent", "permanent", true );
		_temporary = Chip( bar, "Temporary", "temporary", true );
		_anticheat = Chip( bar, "Anticheat", "anticheat", false );
		_evasion = Chip( bar, "Evasion", "evasion", false );
		System.Action reset = Clear;
		_clear = bar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Clear filters" ), "ghost hidden", reset ) );

		_table = _list.AddChild( new SuperuserTable() );
		_table.AddClass( "dense responsive host-page" );
		_table.SearchNames( _search, null, null );
		_table.AddPlayerColumn( SuperuserLocale.Text( "Player" ), 0f, false );
		System.Action<SuperuserTableRowView> copy = view => { SuperuserBanTools.Steam( view ); };
		System.Action<SuperuserTableRowView> status = view => { SuperuserBanTools.Status( view ); };
		System.Action<SuperuserTableRowView> reason = view => { SuperuserBanTools.Reason( view ); };
		_table.AddCustomColumn( SuperuserLocale.Text( "Steam ID" ), 0f, copy );
		_table.AddCustomColumn( SuperuserLocale.Text( "Type" ), 0f, status );
		_table.AddColumn( SuperuserLocale.Text( "Time left" ), 0f, false, false );
		_table.AddCustomColumn( SuperuserLocale.Text( "Reason" ), 0f, reason );
		_table.AddColumn( SuperuserLocale.Text( "Issued by" ), 0f, false, false );
		_table.AddColumn( SuperuserLocale.Text( "Date" ), 0f, false, true );
		_table.SetQuiet( 3 );
		_table.ActivateOnClick = true;
		System.Action<string> select = id => { Inspect( id, false ); };
		_table.RowActivated = select;
		System.Action<string> menu = OpenMenu;
		_table.RowMenu = menu;
		_emptyClear = SuperuserEmptyState.Action( _table.ScrollBody, SuperuserLocale.Text( "Clear filters" ), reset );
		_emptyClear.AddClass( "hidden" );
		_pager = _list.AddChild( new SuperuserPager() );
		_pager.AddClass( "bans-pager" );
		System.Action<int> turn = Turn;
		_pager.Changed = turn;
		_problem = _list.AddChild( new SuperuserBansProblem() );
		System.Action retry = Retry;
		_problem.Retry = retry;
	}

	SuperuserButton Chip( Sandbox.UI.Panel bar, string title, string key, bool duration )
	{
		System.Action press = () =>
		{
			if ( duration ) _duration = _duration == key ? "" : key;
			else _source = _source == key ? "" : key;
			Apply();
		};
		return SuperuserFilterChip.Add( bar, SuperuserLocale.Text( title ), "", press );
	}

	void Apply()
	{
		_typed = _search.Text ?? "";
		_typedAt = -1f;
		_query.Search = _typed.Trim();
		if ( _kind.Value == "gag" ) _source = "";
		_query.Key = _tabs.Value + ":" + _kind.Value + ":" + _duration + ":" + _source;
		SuperuserFilterChip.SetActive( _permanent, _duration == "permanent" );
		SuperuserFilterChip.SetActive( _temporary, _duration == "temporary" );
		SuperuserFilterChip.SetActive( _anticheat, _source == "anticheat" );
		SuperuserFilterChip.SetActive( _evasion, _source == "evasion" );
		Turn( 0 );
	}

	bool Filtered() => _query.Search != "" || _kind.Value != "" || _duration != "" || _source != "";

	void Clear()
	{
		_search.Text = "";
		_kind.Set( "", false );
		SuperuserUiMemory.Set( KindMemory, "" );
		_duration = "";
		_source = "";
		Apply();
	}

	void Turn( int page )
	{
		_query.Page = page;
		_table.ScrollBody.ScrollOffset = Vector2.Zero;
		_table.Select( "" );
		_waitingSince = -1f;
		_version = -1;
		_stamp = -1;
	}

	bool Key( string key )
	{
		if ( key == "up" || key == "down" ) return _table.Key( key );
		if ( key != "enter" ) return false;
		if ( _typedAt >= 0f || _typed != _search.Text ) Apply();
		else if ( _table.Selected != "" ) Inspect( _table.Selected, false );
		return true;
	}

	public override void Shown()
	{
		_data = SuperuserMenuSections.Data( _body );
		_query.Key = _tabs.Value + ":" + _kind.Value + ":" + _duration + ":" + _source;
		_stamp = -1;
		_version = -1;
	}

	public override void Hidden()
	{
		Close();
		if ( _data is not null ) _data.ForgetPages( List );
		_page = null;
		_waitingSince = -1f;
	}

	public override void Update()
	{
		if ( _body is null || _data is null ) return;
		var pinned = !SuperuserMenuSections.MenuOpen( _body );
		if ( pinned != _pinned || _access != _data.LogAccessVersion )
		{
			Close();
			_pinned = pinned;
			_body.SetClass( "pinned", pinned );
			_access = _data.LogAccessVersion;
			_version = -1;
			_stamp = -1;
		}
		if ( !_pinned && _drawer is null )
		{
			var text = _search.Text ?? "";
			if ( text != _typed ) { _typed = text; _typedAt = RealTime.Now; }
			if ( _typedAt >= 0f && RealTime.Now - _typedAt >= 0.25f ) Apply();
			if ( !_search.HasFocus && !SuperuserLayer.AnyOpen( SuperuserLayer.Host( _body ) ) && Input.Keyboard.Down( "ctrl" ) && Input.Keyboard.Pressed( "f" ) ) _search.Focus();
		}
		if ( _waitingSince >= 0f && RealTime.Now - _waitingSince > 5f )
		{
			_waitingSince = -1f;
			_problem.Show( SuperuserLocale.Text( "No answer from the server yet." ) );
		}
		var tick = RealTime.Now >= _liveAt;
		if ( !tick && _version == _data.Version() ) return;
		if ( tick ) _liveAt = RealTime.Now + 0.5f;
		if ( _version != _data.Version() || (_page is not null && _page.State == "failed") )
		{
			Access();
			_version = _data.Version();
			Ask();
		}
		if ( _detail is not null ) _detail.Refresh();
		if ( tick && _page is not null && _page.State == "ok" ) Live();
	}

	void Access()
	{
		var history = _data.Has( SuperuserPermissions.History );
		var bans = history || _data.Has( SuperuserPermissions.Ban ) || _data.Has( SuperuserPermissions.Unban ) || _data.Has( SuperuserPermissions.UnbanOwn );
		var gags = history || _data.Has( SuperuserPermissions.Gag ) || _data.Has( SuperuserPermissions.Ungag );
		var audit = bans && _data.Has( SuperuserPermissions.AuditRead );
		var flags = audit && _data.Has( "canticheat.view" ) && _data.LogKinds().Contains( "anticheat" );
		var evasion = audit && _data.Has( SuperuserPermissions.EvasionReview );
		_expired.SetClass( "hidden", !history );
		_revoked.SetClass( "hidden", !history );
		_add.SetClass( "hidden", !_data.Has( SuperuserPermissions.Ban ) );
		_kind.SetClass( "hidden", !bans || !gags );
		if ( !history && _tabs.Value != "active" ) _tabs.Set( "active", false );
		if ( !bans || !gags ) _kind.Set( "", false );
		_anticheat.SetClass( "hidden", !flags || _kind.Value == "gag" );
		_evasion.SetClass( "hidden", !evasion || _kind.Value == "gag" );
		if ( (_source == "anticheat" && !flags) || (_source == "evasion" && !evasion) ) _source = "";
		if ( _query.Key != _tabs.Value + ":" + _kind.Value + ":" + _duration + ":" + _source ) Apply();
	}

	void Retry()
	{
		_problem.Hide();
		_data.ForgetPages( List );
		_stamp = -1;
	}

	void Ask()
	{
		_page = _data.Page( _query );
		var pending = _page.State == "pending";
		_table.Loading( pending );
		if ( pending )
		{
			if ( _waitingSince < 0f ) _waitingSince = RealTime.Now;
			if ( _stamp < 0 )
			{
				_rows.Clear();
				_shown.Clear();
				_table.Empty = SuperuserLocale.Text( "Loading…" );
				_table.SetRows( _rows );
				_emptyClear.AddClass( "hidden" );
			}
			return;
		}
		_waitingSince = -1f;
		if ( _page.Stamp == _stamp ) return;
		_stamp = _page.Stamp;
		if ( _page.State == "failed" ) _problem.Show( _page.Problem );
		else _problem.Hide();
		Show();
		if ( _page.State != "ok" || _pinned || _query.Page + 1 >= _page.Pages ) return;
		_next.CopyFrom( _query );
		_next.Page = _query.Page + 1;
		_data.Page( _next );
	}

	public long Now() => _page is null || _page.ServerTicks <= 0 ? System.DateTime.UtcNow.Ticks
		: _page.ServerTicks + (long)((RealTime.Now - _page.AnsweredAt) * 10000000.0);

	void Show()
	{
		_shown.Clear();
		var count = 0;
		var now = Now();
		var ok = _page.State == "ok";
		_count.Text = ok ? _page.ActiveRestrictions.ToString() : "";
		if ( ok )
		{
			_query.Page = Math.Min( _query.Page, _page.Pages - 1 );
			foreach ( var item in _page.Items )
			{
				if ( _pinned && count == 5 ) break;
				if ( item is not SuperuserMenuRestriction record ) continue;
				_shown[record.Id] = record;
				if ( count == _rows.Count ) _rows.Add( new SuperuserTableRow() );
				var row = _rows[count++];
				row.Key = record.Id;
				row.Cells.Clear();
				row.SteamIds.Clear();
				row.Cells.Add( record.Player );
				row.SteamIds.Add( record.SteamId );
				row.Cells.Add( record.SteamId );
				row.Cells.Add( record.TypeName );
				row.Cells.Add( record.Status( now ) );
				row.Cells.Add( record.Reason );
				row.Cells.Add( record.Issuer );
				row.Cells.Add( SuperuserLogsTime.Exact( record.CreatedTicks ).Substring( 0, 10 ) );
				row.Cells.Add( record.Origin != "" || record.Anticheat || record.Policy ? record.Source : record.BlockedTicks > 0 ? SuperuserLocale.Text( "Evasion" ) : "" );
				row.Tones.Clear();
				row.Tones.Add( "" );
				row.Tones.Add( "" );
				row.Tones.Add( record.Tone );
			}
		}
		while ( _rows.Count > count ) _rows.RemoveAt( _rows.Count - 1 );
		var empty = _tabs.Value == "active" ? "No active restrictions." : _tabs.Value == "expired" ? "No expired restrictions." : "No revoked restrictions.";
		_table.Empty = !ok ? "" : SuperuserLocale.Text( Filtered() ? "No restrictions match these filters." : empty );
		_table.SetRows( _rows );
		while ( _tools.Count < count ) _tools.Add( new SuperuserBanTools( _table.ViewAt( _tools.Count ), this ) );
		for ( int i = 0; i < count; i++ ) _tools[i].Bind( Find( _table.ViewAt( i ).Key ) );
		_pager.Set( _query.Page, ok ? _page.Pages : 1 );
		_clear.SetClass( "hidden", !Filtered() || count == 0 );
		_emptyClear.SetClass( "hidden", !ok || !Filtered() || count != 0 );
	}

	void Live()
	{
		var now = Now();
		if ( _page.NextExpiryTicks > 0 && now >= _page.NextExpiryTicks && _expiryStamp != _page.Stamp )
		{
			_expiryStamp = _page.Stamp;
			_data.ListChanged( List );
		}
		for ( int i = 0; i < _rows.Count; i++ ) _tools[i].Time( now );
	}

	public SuperuserMenuRestriction Find( string id ) => _shown.ContainsKey( id ) ? _shown[id] : null;
	public bool Profiles() => SuperuserMenuSections.Root( _body ).Allowed( "players" );

	public bool CanChange( SuperuserMenuRestriction record, bool edit )
	{
		if ( record is null || record.State != "active" || _pinned || _access != _data.LogAccessVersion ) return false;
		foreach ( var request in _data.Requests() )
		{
			if ( request.State != "pending" ) continue;
			if ( request.Command.StartsWith( "amend " + record.Id + " " ) || request.Command.StartsWith( (record.Kind == "ban" ? "unban " : "ungag ") + record.SteamId ) ) return false;
		}
		if ( record.ExpiresTicks != 0 && record.ExpiresTicks <= Now() ) return false;
		var ban = record.Kind == "ban";
		if ( edit && _data.Remote is not null ) return false;
		if ( !edit ) return record.CanLift && SuperuserModerationMenu.LiftRefusal( ban, _data.Has( ban ? SuperuserPermissions.Unban : SuperuserPermissions.Ungag ),
			_data.Has( SuperuserPermissions.UnbanOwn ), record.Policy, record.ActorSteamId, _data.SteamId() ) == "";
		return record.CanEdit && SuperuserModerationMenu.AmendRefusal( ban, _data.Has( SuperuserPermissions.Amend ), _data.Has( SuperuserPermissions.AmendOwn ),
			_data.Has( ban ? SuperuserPermissions.Ban : SuperuserPermissions.Gag ), record.Policy, record.ActorSteamId, _data.SteamId(), record.Edits.Count ) == "";
	}

	void AddBan()
	{
		System.Func<bool> allowed = () => _body.IsValid() && !_pinned && _data.Has( SuperuserPermissions.Ban );
		if ( allowed() ) SuperuserPlayerActions.OpenForm( _body, "", "", "ban", allowed, null );
	}

	public void Inspect( string id, bool edit )
	{
		var record = Find( id );
		if ( record is null || _pinned || (edit && !CanChange( record, true )) ) return;
		Close();
		_search.Blur();
		_table.Select( id );
		_drawer = _body.AddChild<Sandbox.UI.Panel>( "players-drawer" );
		System.Action back = Close;
		_drawer.AddChild<Sandbox.UI.Panel>( "drawer-shade" ).AddEventListener( "onclick", back );
		_detail = _drawer.AddChild( new SuperuserBansDetail() );
		_detail.Build( this, record, back, edit );
	}

	void Close()
	{
		if ( _drawer is null ) return;
		_drawer.Delete( false );
		_drawer = null;
		_detail = null;
		_table.Select( "" );
	}

	public void Profile( string steamId )
	{
		if ( Profiles() ) SuperuserMenuSections.Go( _body, "players", steamId );
	}

	public void Confirm( SuperuserMenuRestriction record )
	{
		if ( !CanChange( record, false ) ) return;
		var ban = record.Kind == "ban";
		var title = SuperuserLocale.Text( ban ? "Unban Player" : "Ungag Player" );
		var modal = SuperuserModal.Open( _body, "sm", title, record.Player + " / " + record.SteamId );
		var reason = SuperuserSearchInput.Plain( modal.Body, SuperuserLocale.Text( "Reason (optional)" ), "", SuperuserModerationRecord.MaximumReasonLength );
		System.Action cancel = modal.Close;
		modal.AddAction( SuperuserLocale.Text( "Cancel" ), "ghost", cancel );
		System.Action submit = () =>
		{
			var current = _detail is not null && _detail.Record.Id == record.Id ? _detail.Record : Find( record.Id );
			if ( !CanChange( current, false ) || modal.Layer.IsClosing ) { modal.Close(); return; }
			var line = SuperuserBansLines.Lift( current, reason.Text );
			var undo = SuperuserBansLines.Restore( current, Now() );
			var done = SuperuserLocale.Text( ban ? "Unbanned" : "Ungagged" ) + " " + current.Player;
			if ( SuperuserMenuSections.Change( _body, line, done, undo ) != 0 ) modal.Close();
		};
		modal.AddAction( title, "primary", submit );
		System.Func<string, bool> keys = key => { if ( key != "enter" ) return false; submit(); return true; };
		reason.Keys = keys;
		reason.Focus();
	}

	void OpenMenu( string id )
	{
		var record = Find( id );
		if ( record is null || _pinned ) return;
		var menu = SuperuserContextMenu.OpenAt( _body, Mouse.Position );
		menu.AddPlayerHeading( record.SteamId, record.Player );
		System.Action player = () => { Profile( record.SteamId ); };
		if ( Profiles() ) menu.Add( "person", SuperuserLocale.Text( "Open profile" ), "", true, "", player );
		System.Action logs = () => { SuperuserMenuSections.Go( _body, "logs", "player/" + record.SteamId + "/" ); };
		if ( SuperuserMenuSections.Root( _body ).Allowed( "logs" ) ) menu.Add( "search", SuperuserLocale.Text( "Show in Logs" ), "", true, "", logs );
		System.Action amend = () => { Inspect( id, true ); };
		if ( CanChange( record, true ) ) menu.Add( "edit", SuperuserLocale.Text( "Edit" ), "", true, "", amend );
		System.Action lift = () => { Confirm( Find( id ) ); };
		var why = _data.WhyNot( record.Kind == "ban" ? "unban" : "ungag" );
		if ( CanChange( record, false ) ) menu.Add( "unlock", SuperuserLocale.Text( record.Kind == "ban" ? "Unban" : "Ungag" ), "", why == "", SuperuserLocale.Text( why ), lift );
		SBPageActions.Context( menu, _body, "bans", id );
	}

	public override bool Back()
	{
		if ( _drawer is not null ) { Close(); return true; }
		if ( _search is null || (!Filtered() && string.IsNullOrEmpty( _search.Text )) ) return false;
		Clear();
		return true;
	}

	public override void Open( string key )
	{
		if ( _search is null || !SuperuserSteamId.IsValid( key ) || key.Length != 17 ) return;
		Close();
		_tabs.Set( "active", false );
		_kind.Set( "", false );
		_duration = "";
		_source = "";
		_search.Text = key;
		Apply();
	}
}

/// <summary>Pooled cells and hover controls resolve actions against the current record, not an old page.</summary>
public sealed class SuperuserBanTools
{
	SuperuserTableRowView _view;
	SuperuserBansSection _section;
	SuperuserIconButton _edit;
	SuperuserIconButton _lift;
	SuperuserIconButton _profile;
	Sandbox.UI.Label _remaining;
	SuperuserMenuRestriction _record;
	long _minute;

	public SuperuserBanTools( SuperuserTableRowView view, SuperuserBansSection section )
	{
		_view = view;
		_section = section;
		_remaining = view.GetChild( 3, false ) as Sandbox.UI.Label;
		var bar = view.AddChild<Sandbox.UI.Panel>( "player-tools" );
		System.Action edit = () => { section.Inspect( view.Key, true ); };
		System.Action lift = () => { section.Confirm( section.Find( view.Key ) ); };
		System.Action profile = () =>
		{
			var record = section.Find( view.Key );
			if ( record is not null ) section.Profile( record.SteamId );
		};
		_edit = bar.AddChild( new SuperuserIconButton( "edit", SuperuserLocale.Text( "Edit" ), "", edit ) );
		_lift = bar.AddChild( new SuperuserIconButton( "unlock", SuperuserLocale.Text( "Lift restriction" ), "", lift ) );
		SUNetGate.Over( _lift, SuperuserMenuSections.Data( view ), "unban" );
		_profile = bar.AddChild( new SuperuserIconButton( "person", SuperuserLocale.Text( "Open profile" ), "", profile ) );
	}

	public void Bind( SuperuserMenuRestriction record )
	{
		_record = record;
		_minute = -1;
		var active = record.State == "active";
		_view.SetClass( "ban-automatic", active && record.Anticheat );
		_view.SetClass( "ban-permanent", active && !record.Anticheat && record.ExpiresTicks == 0 );
		_view.SetClass( "ban-temporary", active && !record.Anticheat && record.ExpiresTicks != 0 );
		_edit.SetClass( "hidden", !_section.CanChange( record, true ) );
		_lift.SetClass( "hidden", !_section.CanChange( record, false ) );
		_profile.SetClass( "hidden", !_section.Profiles() );
	}

	public void Time( long now )
	{
		if ( _record.State != "active" || _record.ExpiresTicks == 0 ) return;
		var minute = Math.Max( 0L, (_record.ExpiresTicks - now + 599999999L) / 600000000L );
		if ( minute == _minute ) return;
		_minute = minute;
		_remaining.Text = _record.Status( now );
	}

	public static void Steam( SuperuserTableRowView view )
	{
		var button = SuperuserPlayerTools.SteamButton();
		System.Action<SuperuserTableRow> bind = row => { if ( row is not null ) button.Text = row.CellAt( 1 ); };
		view.AddCustomCell( button, bind );
	}

	public static void Status( SuperuserTableRowView view )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "ban-status" );
		var badge = SuperuserStatusBadge.Add( cell, "", "" );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is not null ) badge.Set( row.CellAt( 2 ), row.ToneAt( 2 ) );
		};
		view.AddCustomCell( cell, bind );
	}

	public static void Reason( SuperuserTableRowView view )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "ban-reason" );
		var source = SuperuserStatusBadge.Add( cell, "", "" );
		var preview = SuperuserText.Clip( cell.AddChild( new Sandbox.UI.Label( "", "ban-preview" ) ) );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is null ) return;
			var text = row.CellAt( 7 );
			source.SetClass( "hidden", text == "" );
			if ( text != "" ) source.Set( text, text == "CAnticheat" ? "permissions" : "muted" );
			preview.Text = row.CellAt( 4 );
		};
		view.AddCustomCell( cell, bind );
	}
}
