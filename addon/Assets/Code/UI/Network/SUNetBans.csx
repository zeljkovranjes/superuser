/// <summary>Tab 2: the punishments in force on the network, from the copy on this server.</summary>
public sealed class SUNetBans : Sandbox.UI.Panel
{
	const string List = "network.bans";
	SUNetSection _section;
	SuperuserTextField _search;
	SuperuserSegmented _kind;
	SuperuserTable _table;
	SuperuserPager _pager;
	SuperuserMenuQuery _query = SuperuserRanksRules.Query( List, "", "", 0 );
	SuperuserMenuPage _page;
	List<SuperuserTableRow> _rows = new List<SuperuserTableRow>();
	Dictionary<string, JsonObject> _shown = new Dictionary<string, JsonObject>();
	int _stamp = -1;
	string _typed = "";
	float _typedAt = -1f;

	public SUNetBans( SUNetSection section )
	{
		_section = section;
		AddClass( "net-tab net-table hidden" );
		var bar = AddChild<Sandbox.UI.Panel>( "net-bar" );
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Name, Steam ID, reason, staff or server" ), "", SuperuserMenuQuery.MostSearch );
		_search.AddClass( "ui-page-search" );
		_kind = bar.AddChild( new SuperuserSegmented() );
		_kind.Add( "", SuperuserLocale.Text( "All" ), "", "" );
		_kind.Add( "bans", SuperuserLocale.Text( "Bans" ), "", "" );
		_kind.Add( "gags", SuperuserLocale.Text( "Gags" ), "", "" );
		_kind.Add( "warnings", SuperuserLocale.Text( "Warnings" ), "", "" );
		_kind.Add( "global", SuperuserLocale.Text( "Global Only" ), "", SuperuserLocale.Text( "Counts on every linked server" ) );
		_kind.Add( "local", SuperuserLocale.Text( "Local Only" ), "", SuperuserLocale.Text( "Counts on one server" ) );
		_kind.Set( "", false );
		System.Action<string> change = value => { Ask( 0 ); };
		_kind.Changed = change;
		_table = AddChild( new SuperuserTable() );
		_table.AddClass( "dense" );
		_table.AddPlayerColumn( SuperuserLocale.Text( "Player" ), 0f, false );
		_table.AddCustomColumn( SuperuserLocale.Text( "Type" ), 74f, view => { Badge( view, 1 ); } );
		_table.AddCustomColumn( SuperuserLocale.Text( "Scope" ), 132f, view => { Badge( view, 2 ); } );
		_table.AddColumn( SuperuserLocale.Text( "Origin Server" ), 140f, false, false );
		_table.AddColumn( SuperuserLocale.Text( "Staff Member" ), 118f, false, false );
		_table.AddColumn( SuperuserLocale.Text( "Expires" ), 104f, false, false );
		_table.ActivateOnClick = true;
		System.Action<string> open = Open;
		_table.RowActivated = open;
		_pager = AddChild( new SuperuserPager() );
		System.Action<int> turn = Ask;
		_pager.Changed = turn;
	}

	public static void Badge( SuperuserTableRowView view, int column )
	{
		var cell = new Sandbox.UI.Panel();
		cell.AddClass( "net-badge" );
		var badge = SuperuserStatusBadge.Add( cell, "", "muted" );
		System.Action<SuperuserTableRow> bind = row =>
		{
			if ( row is not null ) badge.Set( row.CellAt( column ), row.ToneAt( column ) );
		};
		view.AddCustomCell( cell, bind );
	}

	void Ask( int page )
	{
		_query.Key = _kind.Value;
		_query.Search = _typed.Trim();
		_query.Page = page;
		_stamp = -1;
		Refresh();
	}

	public override void Tick()
	{
		base.Tick();
		if ( !IsVisible ) return;
		var text = _search.Text ?? "";
		if ( text != _typed )
		{
			_typed = text;
			_typedAt = RealTime.Now;
		}
		if ( _typedAt < 0f || RealTime.Now - _typedAt < 0.25f ) return;
		_typedAt = -1f;
		Ask( 0 );
	}

	public void Refresh()
	{
		_page = _section.Data.Page( _query );
		_table.Loading( _page.State == "pending" );
		if ( _page.Stamp == _stamp ) return;
		_stamp = _page.Stamp;
		_rows.Clear();
		_shown.Clear();
		foreach ( var item in _page.Items )
		{
			if ( item is not JsonObject json ) continue;
			var id = SUNetJson.Text( json, "id" );
			_shown[id] = json;
			var row = new SuperuserTableRow { Key = id };
			var name = SUNetJson.Text( json, "name" );
			var kind = SUNetJson.Text( json, "kind" );
			var global = SUNetJson.Text( json, "scope" ) == "";
			row.Cells.AddRange( new string[] { name == "" ? SUNetJson.Text( json, "steamId" ) : name, SuperuserLocale.Text( kind.ToTitleCase() ),
				global ? SuperuserLocale.Text( "Global" ) : SUNetJson.Text( json, "scopeName" ), SUNetJson.Text( json, "originName" ), Staff( json ), Left( SUNetJson.Long( json, "expires" ) ) } );
			row.SteamIds.Add( SUNetJson.Text( json, "steamId" ) );
			row.Tones.AddRange( new string[] { "", kind == "ban" ? "error" : "warn", global ? "info" : "muted" } );
			row.Tips.AddRange( new string[] { SUNetJson.Text( json, "steamId" ), "", "", "", "", SUNetJson.Long( json, "expires" ) == 0 ? "" : SuperuserLogsTime.Exact( SUNetJson.Long( json, "expires" ) ) } );
			_rows.Add( row );
		}
		_table.Empty = _page.State == "failed" ? _page.Problem : _page.State == "pending" ? SuperuserLocale.Text( "Loading…" )
			: SuperuserLocale.Text( _query.Search != "" || _query.Key != "" ? "Nothing matches these filters." : "Nobody is punished on the network." );
		_table.SetRows( _rows );
		_pager.Set( _query.Page, _page.State == "ok" ? _page.Pages : 1 );
	}

	static string Staff( JsonObject json )
	{
		var name = SUNetJson.Text( json, "actorName" );
		return name != "" ? name : SUNetJson.Text( json, "actorSteamId" ) == "" ? "Console" : SUNetJson.Text( json, "actorSteamId" );
	}

	/// <summary>How long is left, "Permanent" for 0.</summary>
	public static string Left( long ticks )
	{
		if ( ticks == 0 ) return SuperuserLocale.Text( "Permanent" );
		var left = (ticks - DateTime.UtcNow.Ticks) / 10000000L;
		return left <= 0 ? SuperuserLocale.Text( "Expired" ) : SUNetWords.Length( left );
	}

	void Open( string id )
	{
		if ( !_shown.ContainsKey( id ) ) return;
		var json = _shown[id];
		var name = SUNetJson.Text( json, "name" );
		var steamId = SUNetJson.Text( json, "steamId" );
		var kind = SUNetJson.Text( json, "kind" );
		var own = SUNetJson.Flag( json, "own" );
		var modal = SuperuserModal.Open( _section.Body, "md", kind.ToTitleCase() + ": " + (name == "" ? steamId : name), steamId );
		modal.StyleSheet.Load( "/Code/UI/Network/SUNet.scss" );
		Line( modal, "Reason", SUNetJson.Text( json, "reason" ) );
		Line( modal, "Scope", SUNetJson.Text( json, "scope" ) == "" ? SuperuserLocale.Text( "Every linked server" ) : SUNetJson.Text( json, "scopeName" ) );
		Line( modal, "Made on", SUNetJson.Text( json, "originName" ) + ", " + SuperuserLocale.Text( "by" ) + " " + Staff( json ) );
		Line( modal, "Made", SuperuserLogsTime.Exact( SUNetJson.Long( json, "created" ) ) );
		Line( modal, "Expires", Left( SUNetJson.Long( json, "expires" ) ) );
		if ( SUNetJson.Flag( json, "lifted" ) ) Line( modal, "Here", SuperuserLocale.Text( "Lifted on this server only" ) );
		var lift = kind == "ban" ? "unban" : kind == "gag" ? "ungag" : "unwarn";
		var canLift = _section.Data.Has( kind == "ban" ? SuperuserPermissions.Unban : kind == "gag" ? SuperuserPermissions.Ungag : SuperuserPermissions.Unwarn );
		if ( own )
		{
			System.Action revoke = () =>
			{
				if ( _section.Run( lift + " " + steamId + (kind == "warn" ? " " + id : ""), "" ) != 0 ) modal.Close();
			};
			modal.AddAction( SuperuserLocale.Text( "Revoke" ), "destructive", revoke ).SetEnabled( canLift, SuperuserLocale.Text( "Your rank can't lift this." ) );
			return;
		}
		if ( kind != "warn" && !SUNetJson.Flag( json, "lifted" ) )
		{
			System.Action here = () => { if ( _section.Run( lift + " " + steamId, "" ) != 0 ) modal.Close(); };
			modal.AddAction( SuperuserLocale.Text( "Lift on This Server Only" ), "secondary", here ).SetEnabled( canLift, SuperuserLocale.Text( "Your rank can't lift this." ) );
		}
		if ( !_section.Network.IsNetworkOwner ) return;
		System.Action undo = () => { modal.Close(); Undo( id, name == "" ? steamId : name, kind ); };
		modal.AddAction( SuperuserLocale.Text( "Revoke Everywhere" ), "destructive", undo ).SetEnabled( _section.Network.Online, SuperuserLocale.Text( "The network can't be reached." ) );
	}

	void Undo( string id, string name, string kind )
	{
		var modal = SuperuserModal.Open( _section.Body, "md", SuperuserLocale.Text( "Revoke Everywhere" ) + ": " + name, "" );
		modal.StyleSheet.Load( "/Code/UI/Network/SUNet.scss" );
		SUNetWords.Text( modal.Body, "Another server made this one. This undoes it on every server.", "modal-text" );
		var reason = SuperuserSearchInput.Plain( modal.Body, SuperuserLocale.Text( "Reason (optional)" ), "", SuperuserModerationRecord.MaximumReasonLength );
		System.Func<string> line = () => "network undo " + id + ((reason.Text ?? "").Trim() == "" ? "" : " " + SuperuserMenuLines.Quote( reason.Text.Trim() ));
		_section.AskOwner( modal, SuperuserLocale.Text( "Revoke Everywhere" ), "destructive danger", line );
	}

	public static void Line( SuperuserModal modal, string name, string value )
	{
		var row = modal.Body.AddChild<Sandbox.UI.Panel>( "net-line" );
		SUNetWords.Text( row, name, "net-line-name" );
		row.AddChild( new Sandbox.UI.Label( value, "net-line-value" ) );
	}
}
