/// <summary>Host-paged membership. The same pooled rows serve every role, so actions resolve their target on click.</summary>
public sealed class SuperuserRanksMembers : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	Sandbox.UI.Panel _toolbar;
	SuperuserTextField _search;
	SuperuserIconButton _assign;
	SuperuserButton _direct;
	SuperuserRanksPaged _list;
	SuperuserContextMenu _menu;
	Sandbox.UI.Label _note;
	SuperuserStatusMark _everyone;
	string _rank = "";
	string _typed = "";
	int _version = -1;
	int _access = -1;
	int _shown = -1;
	int _waiting = -1;
	bool _temporary;
	float _tickAt;

	public SuperuserRanksMembers( SuperuserRanksContext context )
	{
		_context = context;
		AddClass( "ranks-members" );
		_toolbar = AddChild<Sandbox.UI.Panel>( "ranks-toolbar" );
		_search = SuperuserSearchInput.Plain( _toolbar, SuperuserLocale.Text( "Search by name or Steam ID" ), "", 64 );
		_search.AddClass( "ui-page-search" );
		System.Action direct = () => { SuperuserRanksPlayers.Open( this, _context, "" ); };
		_direct = _toolbar.AddChild( new SuperuserButton( SuperuserLocale.Text( "Direct permissions" ), "secondary", direct ) );
		System.Action assign = () => { SuperuserRanksGrant.Open( this, _context, _rank, null ); };
		_assign = SuperuserIconButton.Plus( _toolbar, assign );
		SUNetGate.Over( _assign, context.Data, "rank" );
		_note = AddChild( new Sandbox.UI.Label( "", "ranks-note" ) );
		_everyone = SuperuserEmptyState.Add( this, SuperuserLocale.Text( "Everyone without a rank is a player: give a rank from that rank's members." ) );
		_list = AddChild( new SuperuserRanksPaged() );
		var table = _list.Table;
		table.AddClass( "dense" );
		table.SearchNames( _search, null, null );
		table.AddPlayerColumn( SuperuserLocale.Text( "Player" ), 0f, false );
		var status = table.AddColumn( SuperuserLocale.Text( "Status" ), 84f, false, false );
		table.HeaderCell( status ).AddClass( "outcome" );
		System.Action<SuperuserTableRowView> copy = view => { SuperuserPlayerTools.Copy( view ); };
		table.AddCustomColumn( SuperuserLocale.Text( "Steam ID" ), 156f, copy );
		table.SetQuiet( table.AddColumn( SuperuserLocale.Text( "Rank ends" ), 124f, false, false ) );
		System.Func<object, SuperuserTableRow> make = item => Row( item );
		_list.MakeRow = make;
		System.Action filled = () => { Filled(); };
		_list.Filled = filled;
		System.Action<string> menu = key => { Menu( key ); };
		table.RowMenu = menu;
		System.Action<string> open = key => { Profile( key ); };
		table.RowActivated = open;
	}

	public void TakeIn( SuperuserMenuRank rank, bool fresh )
	{
		fresh = fresh || _rank != rank.Id;
		_rank = rank.Id;
		if ( fresh )
		{
			_search.Text = "";
			_list.Table.Select( "" );
			_list.Table.ScrollBody.ScrollOffset = Vector2.Zero;
			ResetRows();
			Search();
		}
		Access();
	}

	void ResetRows()
	{
		if ( _menu is not null && _menu.IsValid() ) _menu.Close();
		_menu = null;
		_list.Table.AddClass( "hidden" );
		_list.Again();
		_shown = -1;
		_temporary = false;
	}

	void Access()
	{
		var data = _context.Data;
		if ( _access >= 0 && _access != data.LogAccessVersion ) ResetRows();
		_access = data.LogAccessVersion;
		_version = data.Version();
		var everyone = _rank == SuperuserRanksRules.Player;
		var owner = _rank == SuperuserRanksRules.Owner;
		var profiles = CanProfile();
		var restricted = everyone && !profiles;
		var refusal = everyone ? "" : SuperuserRanksRules.AssignRefusal( data, _context.Find( _rank ) );
		_toolbar.SetClass( "hidden", restricted && !data.IsOwner() );
		_direct.SetClass( "hidden", !data.IsOwner() );
		_search.SetClass( "hidden", restricted );
		_assign.SetClass( "hidden", everyone || refusal != "" );
		_everyone.SetClass( "hidden", !restricted );
		_list.SetClass( "hidden", restricted || !data.Has( SuperuserPermissions.RanksManage ) );
		_note.SetClass( "hidden", !owner && refusal == "" );
		if ( owner ) _note.Text = SuperuserLocale.Text( "Only the confirmed claimant can remove another saved owner. On dedicated servers, the permission helper grants only the Sandbox permissions the operator allows." );
		else if ( refusal != "" ) _note.Text = refusal;
		SetClass( "default-role", everyone );
		SetClass( "can-profile", profiles );
		SetClass( "can-edit-direct", data.IsOwner() );
		SetClass( "can-assign", refusal == "" );
	}

	void Search()
	{
		_typed = _search.Text ?? "";
		var empty = _rank == SuperuserRanksRules.Player ? "No known players without a rank" : "Nobody has this rank yet";
		_list.Table.Empty = SuperuserLocale.Text( _typed.Trim() == "" ? empty : "No matching members" );
		_list.Ask( "members", _rank, _typed, 0 );
	}

	SuperuserTableRow Row( object item )
	{
		var member = item as SuperuserMenuRankMember;
		if ( member is null ) return null;
		var row = new SuperuserTableRow();
		row.Key = member.SteamId;
		row.SteamIds.Add( member.SteamId );
		row.Cells.Add( member.Name != "" ? member.Name : SuperuserLocale.Text( "Unknown player" ) );
		row.Cells.Add( SuperuserLocale.Text( member.Online ? "Online" : "Offline" ) );
		row.Cells.Add( member.SteamId );
		row.Cells.Add( member.Rank == SuperuserRanksRules.Player && member.ExpiresTicks == 0 ? SuperuserLocale.Text( "Default" ) : SuperuserRanksRules.Until( member.ExpiresTicks ) );
		row.Tones.Add( "" );
		row.Tones.Add( member.Online ? "ok" : "muted" );
		row.Tones.Add( "" );
		row.Tones.Add( member.ExpiresTicks > 0 ? "temporary" : "muted" );
		return row;
	}

	void Filled()
	{
		var page = _list.Page;
		_shown = page.Stamp;
		_list.Table.SetClass( "hidden", page.State != "ok" );
		_temporary = false;
		for ( int i = 0; i < _list.Items.Count; i++ )
		{
			var member = _list.Items[i] as SuperuserMenuRankMember;
			var view = _list.Table.ViewAt( i );
			if ( !view.HasClass( "with-tools" ) ) Tools( view );
			view.SetClass( "editable", SuperuserRanksGrant.MayChange( _context, member ) );
			if ( member.ExpiresTicks > 0 ) _temporary = true;
		}
		_tickAt = RealTime.Now + 5f;
	}

	void Tools( SuperuserTableRowView view )
	{
		view.AddClass( "with-tools" );
		var tools = view.AddChild<Sandbox.UI.Panel>( "ranks-member-tools ui-compact-actions" );
		System.Action profile = () => { Profile( view.Key ); };
		tools.AddChild( new SuperuserIconButton( "person", SuperuserLocale.Text( "Open profile" ), "", profile ) ).AddClass( "member-profile" );
		System.Action direct = () => { Direct( view.Key ); };
		tools.AddChild( new SuperuserIconButton( "lock", SuperuserLocale.Text( "Direct permissions" ), "", direct ) ).AddClass( "member-direct" );
		System.Action change = () => { Change( view.Key, false ); };
		var edit = tools.AddChild( new SuperuserIconButton( "edit", SuperuserLocale.Text( "Reassign or change length" ), "", change ) );
		edit.AddClass( "member-edit" );
		SUNetGate.Over( edit, _context.Data, "rank" );
		System.Action remove = () => { Remove( view.Key ); };
		var gone = tools.AddChild( new SuperuserIconButton( "remove", SuperuserLocale.Text( "Remove from rank" ), "", remove ) );
		gone.AddClass( "member-edit destructive" );
		SUNetGate.Over( gone, _context.Data, "rank" );
	}

	// Refreshes keep old rows on screen. They must not be used as grants for a different rank or a newer answer.
	SuperuserMenuRankMember Member( string steamId )
	{
		var page = _list.Page;
		var data = _context.Data;
		if ( _access != data.LogAccessVersion || !data.Has( SuperuserPermissions.RanksManage ) || page is null || page.Query.Key != _rank || page.Query.Search != (_search.Text ?? "").Trim() ) return null;
		if ( _rank == SuperuserRanksRules.Player && !CanProfile() ) return null;
		if ( page.Stamp != _shown || _waiting == _shown || page.State != "ok" || !page.Sent || page.Stale || data.Pages().IndexOf( page ) < 0 ) return null;
		return _list.Item( steamId ) as SuperuserMenuRankMember;
	}

	bool CanProfile()
	{
		var root = SuperuserMenuSections.Root( this );
		return root is not null && root.Allowed( "players" );
	}

	void Profile( string steamId )
	{
		if ( CanProfile() && Member( steamId ) is not null ) SuperuserMenuSections.Go( this, "players", steamId );
	}

	void Direct( string steamId )
	{
		if ( Member( steamId ) is not null ) SuperuserRanksPlayers.Open( this, _context, steamId );
	}

	bool MayChange( SuperuserMenuRankMember member ) => SuperuserRanksGrant.MayChange( _context, member )
		&& (_rank == SuperuserRanksRules.Player || SuperuserRanksRules.AssignRefusal( _context.Data, _context.Find( _rank ) ) == "");

	void Menu( string steamId )
	{
		var member = Member( steamId );
		if ( member is null ) return;
		var menu = SuperuserContextMenu.OpenAt( this, Mouse.Position );
		_menu = menu;
		menu.AddPlayerHeading( steamId, SuperuserRanksRules.Name( member ) );
		System.Action open = () => { Profile( steamId ); };
		if ( CanProfile() ) menu.Add( "person", SuperuserLocale.Text( "Open profile" ), "", true, "", open );
		System.Action copy = () => { if ( Member( steamId ) is not null ) SuperuserPlayerMenu.Copy( this, SuperuserLocale.Text( "Steam ID" ), steamId ); };
		menu.Add( "copy", SuperuserLocale.Text( "Copy Steam ID" ), "", true, "", copy );
		System.Action direct = () => { Direct( steamId ); };
		if ( _context.Data.IsOwner() ) menu.Add( "lock", SuperuserLocale.Text( "Direct permissions" ), "", true, "", direct );
		if ( !MayChange( member ) ) return;
		var why = SuperuserLocale.Text( _context.Data.WhyNot( "rank" ) );
		var stamp = _shown;
		System.Action change = () => { if ( stamp == _shown ) Change( steamId, false ); };
		menu.Add( "edit", SuperuserLocale.Text( "Reassign" ), "", why == "", why, change );
		if ( _rank == SuperuserRanksRules.Player ) return;
		System.Action length = () => { if ( stamp == _shown ) Change( steamId, true ); };
		if ( member.Rank != SuperuserRanksRules.Owner ) menu.Add( "timer", SuperuserLocale.Text( "Change length" ), "", why == "", why, length );
		System.Action remove = () => { if ( stamp == _shown ) Remove( steamId ); };
		menu.Add( "remove", SuperuserLocale.Text( "Remove from rank" ), "", why == "", why, remove );
	}

	void Change( string steamId, bool lengthOnly )
	{
		var member = Member( steamId );
		if ( MayChange( member ) ) SuperuserRanksGrant.Open( this, _context, lengthOnly ? _rank : "", member );
	}

	void Remove( string steamId )
	{
		if ( _rank == SuperuserRanksRules.Player || !MayChange( Member( steamId ) ) ) return;
		SuperuserMenuSections.Change( this, "rank " + steamId + " " + SuperuserRanksRules.Player, "", "" );
	}

	public void Pulse()
	{
		if ( _rank == "" ) return;
		var data = _context.Data;
		if ( _version != data.Version() ) Access();
		if ( _list.HasClass( "hidden" ) ) return;
		if ( (_search.Text ?? "") != _typed ) Search();
		if ( _temporary && RealTime.Now >= _tickAt )
		{
			_temporary = false;
			_list.Again();
		}
		_list.Pulse( data );
		var page = _list.Page;
		if ( page is not null && !page.Sent ) _waiting = page.Stamp;
	}

	public bool Back()
	{
		if ( (_search.Text ?? "") == "" ) return false;
		_search.Text = "";
		return true;
	}
}
