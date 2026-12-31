/// <summary>Tab 3: who holds a network rank and where. Changed on the main server, or by the network owner anywhere.</summary>
public sealed class SUNetStaffTab : Sandbox.UI.Panel
{
	const string List = "network.staff";
	SUNetSection _section;
	Sandbox.UI.Panel _ask;
	Sandbox.UI.Label _where;
	SuperuserButton _add;
	SuperuserTextField _search;
	SuperuserTable _table;
	SuperuserPager _pager;
	SuperuserMenuQuery _query = SuperuserRanksRules.Query( List, "", "", 0 );
	SuperuserMenuQuery _ranks = SuperuserRanksRules.Query( "ranks", "", "", 0 );
	SuperuserMenuPage _page;
	List<SuperuserTableRow> _rows = new List<SuperuserTableRow>();
	Dictionary<string, JsonObject> _shown = new Dictionary<string, JsonObject>();
	int _stamp = -1;
	string _asked = "";
	string _typed = "";
	float _typedAt = -1f;

	public SUNetStaffTab( SUNetSection section )
	{
		_section = section;
		AddClass( "net-tab net-table hidden" );
		_ask = AddChild<Sandbox.UI.Panel>( "net-ask hidden" );
		var bar = AddChild<Sandbox.UI.Panel>( "net-bar" );
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Name, Steam ID or rank" ), "", SuperuserMenuQuery.MostSearch );
		_search.AddClass( "ui-page-search" );
		_where = SUNetWords.Text( bar, "", "net-hint net-where" );
		System.Action add = () => { Edit( null ); };
		_add = SUNetWords.Button( bar, "Add Staff", "primary", add );
		_table = AddChild( new SuperuserTable() );
		_table.AddClass( "dense" );
		_table.AddPlayerColumn( SuperuserLocale.Text( "Player" ), 0f, false );
		_table.AddCustomColumn( SuperuserLocale.Text( "Rank" ), 130f, view => { SUNetBans.Badge( view, 1 ); } );
		_table.AddCustomColumn( SuperuserLocale.Text( "Scope" ), 118f, view => { SUNetBans.Badge( view, 2 ); } );
		_table.AddCustomColumn( SuperuserLocale.Text( "Global Bans" ), 130f, view => { SUNetBans.Badge( view, 3 ); } );
		_table.AddColumn( SuperuserLocale.Text( "On this server" ), 170f, false, false );
		_table.ActivateOnClick = true;
		System.Action<string> open = id => { if ( _shown.ContainsKey( id ) ) Edit( _shown[id] ); };
		_table.RowActivated = open;
		_pager = AddChild( new SuperuserPager() );
		System.Action<int> turn = page => { _query.Page = page; _stamp = -1; Refresh(); };
		_pager.Changed = turn;
	}

	// Network ranks belong to the main server. The network owner may change them anywhere, on the confirmation page
	string WhyNot()
	{
		var network = _section.Network;
		if ( !_section.MayManage ) return "Your rank can't manage the network.";
		if ( network.Main == network.Here || network.IsNetworkOwner ) return "";
		var main = network.Server( network.Main );
		return main is null ? "The network has no main server. The owner chooses one under Sync & Settings." : "Network ranks are given and removed on the main server, " + main.Name + ".";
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
		_query.Search = _typed.Trim();
		_query.Page = 0;
		_stamp = -1;
		Refresh();
	}

	public void Refresh()
	{
		var why = WhyNot();
		_where.Text = why == "" ? "" : SuperuserLocale.Text( why );
		_add.SetEnabled( why == "", SuperuserLocale.Text( why ) );
		Questions();
		Ranks();
		_page = _section.Data.Page( _query );
		_table.Loading( _page.State == "pending" );
		if ( _page.Stamp == _stamp ) return;
		_stamp = _page.Stamp;
		_rows.Clear();
		_shown.Clear();
		foreach ( var item in _page.Items )
		{
			if ( item is not JsonObject json ) continue;
			var id = SUNetJson.Text( json, "steamId" );
			_shown[id] = json;
			var scoped = SUNetJson.Flag( json, "scoped" );
			var servers = SUNetJson.Texts( SuperuserRemoteReply.Field( json, "servers" ), 200 );
			var everywhere = SUNetJson.Flag( json, "everywhere" );
			var name = SUNetJson.Text( json, "name" );
			var row = new SuperuserTableRow { Key = id };
			row.Cells.AddRange( new string[] { name == "" ? id : name, SUNetJson.Text( json, "rankTitle" ),
				!scoped ? SuperuserLocale.Text( "All Servers" ) : servers.Count + " " + SuperuserLocale.Text( servers.Count == 1 ? "Server" : "Servers" ),
				SuperuserLocale.Text( everywhere ? "Allowed" : "Own server only" ), Here( SUNetJson.Text( json, "here" ), SUNetJson.Flag( json, "waiting" ) ) } );
			row.SteamIds.Add( id );
			row.Tones.AddRange( new string[] { "", "permissions", scoped ? "muted" : "info", everywhere ? "ok" : "muted", "" } );
			var names = new List<string>();
			foreach ( var server in servers ) names.Add( _section.Network.Server( server )?.Name ?? SuperuserLocale.Text( "Removed server" ) );
			row.Tips.AddRange( new string[] { id, "", string.Join( "\n", names ), "network.ban_global", "" } );
			_rows.Add( row );
		}
		_table.Empty = _page.State == "failed" ? _page.Problem : _page.State == "pending" ? SuperuserLocale.Text( "Loading…" )
			: SuperuserLocale.Text( _query.Search != "" ? "Nobody matches." : "Nobody has a network rank yet. Add staff to give them the same rank on all your servers." );
		_table.SetRows( _rows );
		_pager.Set( _query.Page, _page.State == "ok" ? _page.Pages : 1 );
	}

	// Every rank of this server: the list comes in pages
	List<object> Ranks()
	{
		var ranks = new List<object>();
		_ranks.Page = 0;
		var pages = 1;
		for ( ; _ranks.Page < pages && _ranks.Page < 8; _ranks.Page++ )
		{
			var page = _section.Data.Page( _ranks );
			if ( page.State != "ok" ) break;
			pages = page.Pages;
			ranks.AddRange( page.Items );
		}
		return ranks;
	}

	static string Here( string state, bool waiting )
	{
		if ( waiting ) return SuperuserLocale.Text( "Being sent" );
		switch ( state )
		{
			case "ok": return SuperuserLocale.Text( "In use" );
			case "missing": return SuperuserLocale.Text( "Rank not available here" );
			case "ask": return SuperuserLocale.Text( "Waits for the owner" );
			case "refused": return SuperuserLocale.Text( "Ignored here" );
		}
		return SuperuserLocale.Text( "Not for this server" );
	}

	// A network rank with the id of a rank that exists here: never merged without asking
	void Questions()
	{
		var ranks = _section.Data.IsOwner() ? _section.Network.RanksToAsk : new List<string>();
		var text = string.Join( ",", ranks );
		if ( text == _asked ) return;
		_asked = text;
		_ask.DeleteChildren( true );
		_ask.SetClass( "hidden", ranks.Count == 0 );
		foreach ( var rank in ranks )
		{
			var row = _ask.AddChild<Sandbox.UI.Panel>( "net-ask-row" );
			SUNetWords.Text( row, "", "net-ask-text" ).Text = $"The network rank \"{rank}\" has the same id as a rank on this server. Should network staff with it get this server's \"{rank}\", with its permissions here?";
			System.Action use = () => { _section.Run( "network rank " + rank + " use", "" ); };
			SUNetWords.Button( row, "Use It", "primary", use );
			System.Action ignore = () => { _section.Run( "network rank " + rank + " ignore", "" ); };
			SUNetWords.Button( row, "Ignore", "secondary", ignore );
		}
	}

	void Edit( JsonObject json )
	{
		if ( WhyNot() != "" ) return;
		var adding = json is null;
		var steamId = adding ? "" : SUNetJson.Text( json, "steamId" );
		var name = adding ? "" : SUNetJson.Text( json, "name" );
		var modal = SuperuserModal.Open( _section.Body, "md", SuperuserLocale.Text( adding ? "Add Network Staff" : "Edit Network Rank" ) + (name == "" ? "" : ": " + name), steamId );
		modal.StyleSheet.Load( "/Code/UI/Network/SUNet.scss" );
		SuperuserTextField steam = null;
		if ( adding )
		{
			SUNetWords.Text( modal.Body, "Steam ID or profile link", "net-label" );
			steam = SuperuserSearchInput.Plain( modal.Body, "7656119…", "", 128 );
		}
		SUNetWords.Text( modal.Body, "Rank", "net-label" );
		var rank = modal.Body.AddChild( new SuperuserDropdown() );
		rank.Placeholder = SuperuserLocale.Text( "Choose a rank" );
		foreach ( var item in Ranks() )
			if ( item is SuperuserMenuRank row && row.Id != SuperuserGroup.OwnerId && row.Id != SuperuserRanks.PlayerGroup ) rank.Add( row.Id, row.Title == "" ? row.Id : row.Title );
		if ( !adding ) rank.Set( SUNetJson.Text( json, "rank" ), false );
		SUNetWords.Text( modal.Body, "The rank's permissions are each server's own. What it may do on the network is set on the main server, under Ranks.", "net-hint" );
		SUNetWords.Text( modal.Body, "Scope", "net-label" );
		var scope = modal.Body.AddChild( new SuperuserSegmented() );
		scope.Add( "all", SuperuserLocale.Text( "All Servers" ), "", "" );
		scope.Add( "some", SuperuserLocale.Text( "Chosen Servers" ), "", "" );
		var chosen = new HashSet<string>( adding ? new List<string>() : SUNetJson.Texts( SuperuserRemoteReply.Field( json, "servers" ), 200 ) );
		scope.Set( !adding && SUNetJson.Flag( json, "scoped" ) ? "some" : "all", false );
		var list = modal.Body.AddChild<Sandbox.UI.Panel>( "net-checks" );
		foreach ( var server in _section.Network.Servers )
		{
			var id = server.Id;
			SuperuserButton box = null;
			System.Action flip = () =>
			{
				if ( !chosen.Remove( id ) ) chosen.Add( id );
				box.SetClass( "checked", chosen.Contains( id ) );
			};
			box = SuperuserButton.Checkbox( list, server.Name, chosen.Contains( id ), flip );
		}
		list.SetClass( "hidden", scope.Value == "all" );
		System.Action<string> scoped = value => { list.SetClass( "hidden", value == "all" ); };
		scope.Changed = scoped;
		var error = SUNetWords.Text( modal.Body, "", "net-hint error hidden" );
		System.Action<string> wrong = text =>
		{
			error.Text = SuperuserLocale.Text( text );
			error.RemoveClass( "hidden" );
		};
		if ( !adding )
		{
			System.Action remove = () =>
			{
				modal.Close();
				System.Action yes = () => { _section.Run( "network staff " + steamId + " none", "" ); };
				SuperuserModal.Confirm( _section.Body, SuperuserLocale.Text( "Remove Everywhere" ) + ": " + (name == "" ? steamId : name), SuperuserLocale.Text( "Takes the network rank away on every linked server at once. Ranks a server gave them itself stay." ), SuperuserLocale.Text( "Remove Everywhere" ), yes );
			};
			modal.AddAction( SuperuserLocale.Text( "Remove Everywhere" ), "destructive", remove );
		}
		System.Action save = () =>
		{
			var target = adding ? ReadId( steam.Text ) : steamId;
			if ( target == "" ) { wrong( "Type a Steam ID or a profile link." ); return; }
			if ( rank.Value == "" ) { wrong( "Choose a rank." ); return; }
			if ( scope.Value == "some" && chosen.Count == 0 ) { wrong( "Choose at least one server." ); return; }
			var line = "network staff " + target + " " + rank.Value + " " + (scope.Value == "all" ? "all" : string.Join( ",", chosen ));
			if ( _section.Run( line, "" ) != 0 ) modal.Close();
		};
		modal.AddAction( SuperuserLocale.Text( "Save" ), "primary", save );
		if ( adding ) steam.Focus();
	}

	static string ReadId( string text )
	{
		var found = SuperuserSteamIdText.Find( text );
		return found != "" ? found : SuperuserSteamId.IsValid( (text ?? "").Trim() ) && (text ?? "").Trim().Length == 17 ? text.Trim() : "";
	}
}
