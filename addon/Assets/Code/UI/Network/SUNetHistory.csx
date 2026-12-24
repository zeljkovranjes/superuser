/// <summary>A player's punishments on every linked server, newest first, each with the server it was made on.</summary>
public sealed class SUNetHistory : Sandbox.UI.Panel
{
	const string List = "network.history";
	SuperuserMenuData _data;
	Sandbox.UI.Panel _rows;
	SuperuserStatusMark _empty;
	Sandbox.UI.Label _partial;
	SuperuserPager _pager;
	SuperuserMenuQuery _query = SuperuserRanksRules.Query( List, "", "", 0 );
	int _version = -1;
	int _stamp = -1;

	public SUNetHistory()
	{
		StyleSheet.Load( "/Code/UI/Network/SUNetHistory.scss" );
		AddClass( "player-mod-block net-history hidden" );
		var heading = SuperuserSectionHeader.Add( this, SuperuserLocale.Text( "On all linked servers" ) );
		_partial = heading.AddChild( new Sandbox.UI.Label( "", "net-history-partial" ) );
		_rows = AddChild<Sandbox.UI.Panel>( "net-history-rows" );
		_empty = SuperuserEmptyState.Add( this, "" );
		_pager = AddChild( new SuperuserPager() );
		System.Action<int> turn = page => { _query.Page = page; _version = -1; };
		_pager.Changed = turn;
	}

	public void Show( string steamId )
	{
		_query.Key = steamId ?? "";
		_query.Page = 0;
		_version = -1;
		_stamp = -1;
		_rows.DeleteChildren( true );
	}

	public override void Tick()
	{
		base.Tick();
		_data ??= SuperuserMenuSections.Local( this );
		if ( _version == _data.Version() ) return;
		_version = _data.Version();
		var shown = _query.Key != "" && _data.Network.IsLinked && _data.Has( SuperuserPermissions.History );
		SetClass( "hidden", !shown );
		if ( !shown ) return;
		var page = _data.Page( _query );
		if ( page is null || page.Stamp == _stamp && page.State != "pending" ) return;
		_stamp = page.Stamp;
		_rows.DeleteChildren( true );
		foreach ( var item in page.Items )
			if ( item is JsonObject json ) Row( json );
		var none = page.Items.Count == 0;
		_empty.SetClass( "hidden", !none );
		_empty.Loading( page.State == "pending" || page.Loading );
		_empty.Text = page.State == "failed" ? page.Problem : page.State == "pending" || page.Loading ? SuperuserLocale.Text( "Asking the network" ) : SuperuserLocale.Text( "No punishments on any linked server." );
		_partial.Text = _data.Network.Online ? "" : SuperuserLocale.Text( "offline: only what is still in force" );
		_pager.Set( _query.Page, page.Pages );
	}

	void Row( JsonObject json )
	{
		var row = _rows.AddChild<Sandbox.UI.Panel>( "net-history-row" );
		var kind = SUNetJson.Text( json, "kind" );
		var state = SUNetJson.Text( json, "state" );
		SuperuserStatusBadge.Add( row, SuperuserLocale.Text( kind.ToTitleCase() ), state != "active" ? "muted" : kind == "ban" ? "error" : "warn" );
		var words = row.AddChild<Sandbox.UI.Panel>( "net-history-words" );
		SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( SUNetJson.Text( json, "reason" ), "net-history-reason" ) ) );
		var by = SUNetJson.Text( json, "actorName" );
		var length = SUNetJson.Long( json, "expires" );
		var detail = SuperuserLogsTime.Exact( SUNetJson.Long( json, "created" ) ) + "  ·  " + (by == "" ? "Console" : by);
		if ( kind != "warn" ) detail += "  ·  " + (state == "revoked" ? SuperuserLocale.Text( "Revoked" ) : SUNetBans.Left( length ));
		else if ( state == "revoked" ) detail += "  ·  " + SuperuserLocale.Text( "Revoked" );
		SuperuserText.Clip( words.AddChild( new Sandbox.UI.Label( detail, "net-history-detail" ) ) );
		var origin = SuperuserStatusBadge.Add( row, SUNetJson.Text( json, "originName" ), "info" );
		origin.Tooltip = SUNetJson.Text( json, "scope" ) == "" ? SuperuserLocale.Text( "Made there, counts on every linked server" ) : SuperuserLocale.Text( "Counts on that server only" );
	}
}
