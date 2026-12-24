/// <summary>Owner-only direct permissions. Browse every saved entry or open any online player or offline Steam ID.</summary>
public sealed class SuperuserRanksPlayers : Sandbox.UI.Panel
{
	SuperuserRanksContext _context;
	SuperuserModal _modal;
	Sandbox.UI.Panel _directory;
	SuperuserButton _back;
	SuperuserTextField _search;
	SuperuserUserPicker _find;
	SuperuserRanksPaged _list;
	SuperuserRanksDirect _direct;
	string _typed = "";
	int _access;

	public static void Open( Sandbox.UI.Panel parent, SuperuserRanksContext context, string steamId )
	{
		if ( !context.Data.IsOwner() || !context.Data.Has( SuperuserPermissions.RanksDefine ) ) return;
		var modal = SuperuserModal.Open( parent, "lg", SuperuserLocale.Text( "Direct permissions" ), SuperuserLocale.Text( "Player permissions override rank permissions." ) );
		modal.StyleSheet.Load( "/Code/UI/Ranks/SuperuserRanks.scss" );
		modal.AddClass( "ranks-player-modal" );
		var players = modal.Body.AddChild( new SuperuserRanksPlayers( context ) );
		players.Attach( modal, steamId );
	}

	void Attach( SuperuserModal modal, string steamId )
	{
		_modal = modal;
		System.Action back = () => { Back(); };
		_back = modal.Tools.AddChild( new SuperuserButton( SuperuserLocale.Text( "All players" ), "secondary", back ) );
		_back.AddClass( "hidden" );
		System.Func<bool> escape = () => Back();
		modal.Layer.KeepOpenOnEscape = escape;
		System.Action closed = () => { _find.Close(); _direct.Back(); };
		modal.Layer.Closed = closed;
		if ( SuperuserSteamId.IsValid( steamId ) ) Pick( steamId );
		else _search.Focus();
	}

	public SuperuserRanksPlayers( SuperuserRanksContext context )
	{
		_context = context;
		_access = context.Data.LogAccessVersion;
		AddClass( "ranks-players" );
		_directory = AddChild<Sandbox.UI.Panel>( "ranks-directory" );
		var bar = _directory.AddChild<Sandbox.UI.Panel>( "ranks-toolbar" );
		_search = SuperuserSearchInput.Plain( bar, SuperuserLocale.Text( "Search saved players" ), "", 64 );
		_search.AddClass( "ranks-member-search" );
		_find = bar.AddChild( new SuperuserUserPicker( SuperuserLocale.Text( "Online player or Steam ID" ) ) );
		_find.AddClass( "ranks-find" );
		System.Action<string> asked = text => { if ( Allowed() ) _find.Show( text, Online( _context.Data, text ), "" ); };
		_find.Asked = asked;
		System.Action<SuperuserUserSuggestion> picked = user => { Pick( user.SteamId ); };
		_find.Picked = picked;
		System.Action<string> resolved = id => { Pick( id ); };
		_find.Resolved = resolved;
		_list = _directory.AddChild( new SuperuserRanksPaged() );
		var table = _list.Table;
		table.AddClass( "dense" );
		table.SearchNames( _search, null, null );
		table.AddPlayerColumn( SuperuserLocale.Text( "Player" ), 0f, false );
		table.AddColumn( SuperuserLocale.Text( "Rank" ), 160f, false, false );
		table.AddColumn( SuperuserLocale.Text( "Direct" ), 72f, false, true );
		System.Func<object, SuperuserTableRow> make = item => Row( item );
		_list.MakeRow = make;
		System.Action filled = () => { table.SetClass( "hidden", _list.Page.State == "failed" ); };
		_list.Filled = filled;
		table.ActivateOnClick = true;
		System.Action<string> open = key => { Pick( key ); };
		table.RowActivated = open;
		_direct = AddChild( new SuperuserRanksDirect( context ) );
		_direct.AddClass( "hidden" );
		Search();
	}

	bool Allowed()
	{
		var data = _context.Data;
		return _access == data.LogAccessVersion && data.IsOwner() && data.Has( SuperuserPermissions.RanksDefine );
	}

	void Search()
	{
		_typed = _search.Text ?? "";
		_list.Table.Empty = SuperuserLocale.Text( _typed.Trim() == "" ? "Nobody has a rank or permissions of their own yet" : "No matching players" );
		_list.Ask( "members", "", _typed, 0 );
	}

	SuperuserTableRow Row( object item )
	{
		var member = item as SuperuserMenuRankMember;
		if ( member is null ) return null;
		var row = new SuperuserTableRow();
		row.Key = member.SteamId;
		row.Cells.Add( SuperuserRanksRules.Name( member ) );
		row.Cells.Add( member.Rank == SuperuserRanksRules.Player ? SuperuserLocale.Text( "No rank" ) : _context.Title( member.Rank ) + (member.ExpiresTicks > 0 ? ", " + SuperuserLocale.Text( "temporary" ) : "") );
		row.Cells.Add( member.Direct == 0 ? "" : member.Direct.ToString() );
		row.SteamIds.Add( member.SteamId );
		return row;
	}

	public static List<SuperuserUserSuggestion> Online( SuperuserMenuData data, string text )
	{
		var found = new List<SuperuserUserSuggestion>();
		var lower = text.ToLowerInvariant();
		var players = data.Players();
		for ( int i = 0; i < players.Count && i < 256 && found.Count < 8; i++ )
		{
			var player = players[i];
			if ( !player.Name.ToLowerInvariant().Contains( lower ) && !player.SteamId.Contains( lower ) ) continue;
			var user = new SuperuserUserSuggestion();
			user.SteamId = player.SteamId;
			user.Name = player.Name;
			user.Role = player.RankTitle;
			found.Add( user );
		}
		return found;
	}

	public void Pick( string steamId )
	{
		if ( !Allowed() || !SuperuserSteamId.IsValid( steamId ) ) return;
		_find.Close();
		_find.Text = "";
		_list.Table.Select( steamId );
		_directory.AddClass( "hidden" );
		_back.RemoveClass( "hidden" );
		_direct.RemoveClass( "hidden" );
		_direct.Open( steamId );
		_modal.Focus();
	}

	public override void Tick()
	{
		base.Tick();
		if ( _modal is not null && !_modal.Layer.IsClosing ) Pulse();
	}

	public void Pulse()
	{
		if ( !Allowed() ) { _modal.Close(); return; }
		if ( _direct.SteamId != "" ) { _direct.Pulse(); return; }
		if ( (_search.Text ?? "") != _typed ) Search();
		_list.Pulse( _context.Data );
	}

	public bool Back()
	{
		if ( _direct.Back() )
		{
			_direct.AddClass( "hidden" );
			_back.AddClass( "hidden" );
			_directory.RemoveClass( "hidden" );
			_search.Focus();
			return true;
		}
		if ( _find.Text != "" ) { _find.Text = ""; return true; }
		if ( (_search.Text ?? "") == "" ) return false;
		_search.Text = "";
		return true;
	}
}
