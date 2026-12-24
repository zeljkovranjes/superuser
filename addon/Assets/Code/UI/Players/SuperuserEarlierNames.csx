/// <summary>Read only the names already visible to this staff member. Keep a single page of labels mounted.</summary>
public sealed class SuperuserEarlierNames : Sandbox.UI.Panel
{
	const int PageSize = 8;
	List<string> _names;
	List<string> _matches = new List<string>();
	SuperuserTextField _search;
	Sandbox.UI.Panel _rows;
	SuperuserPager _pager;
	string _typed = "";

	public static void Open( Sandbox.UI.Panel from, SuperuserMenuProfile player )
	{
		var modal = SuperuserModal.Open( from, "md", SuperuserLocale.Text( "Earlier names" ), player.Name + " / " + player.SteamId );
		modal.StyleSheet.Load( "/Code/UI/Players/SuperuserPlayers.scss" );
		var view = modal.Body.AddChild( new SuperuserEarlierNames() );
		view.AddClass( "player-aliases" );
		view._names = player.Names;
		view._search = SuperuserSearchInput.Plain( view, SuperuserLocale.Text( "Type to filter" ), "", SuperuserSeenPlayer.MaximumNameLength );
		view._rows = view.AddChild<Sandbox.UI.Panel>( "alias-rows" );
		view._pager = view.AddChild( new SuperuserPager() );
		System.Action<int> turn = view.ShowPage;
		view._pager.Changed = turn;
		view.ShowPage( 0 );
	}

	public override void Tick()
	{
		base.Tick();
		var text = _search.Text ?? "";
		if ( text == _typed ) return;
		_typed = text;
		_matches.Clear();
		if ( text != "" )
		{
			var query = text.Trim().ToLowerInvariant();
			foreach ( var name in _names ) if ( name.ToLowerInvariant().Contains( query ) ) _matches.Add( name );
		}
		ShowPage( 0 );
	}

	void ShowPage( int page )
	{
		var names = _typed == "" ? _names : _matches;
		_pager.Set( page, (names.Count + PageSize - 1) / PageSize );
		_rows.DeleteChildren( true );
		if ( names.Count == 0 ) SuperuserEmptyState.Add( _rows, SuperuserLocale.Text( "Nothing matches these filters." ) );
		var first = _pager.Page * PageSize;
		for ( int i = first; i < names.Count && i < first + PageSize; i++ )
		{
			var name = names[i];
			var row = _rows.AddChild<Sandbox.UI.Panel>( "alias-row" );
			row.AddChild( new Sandbox.UI.Label( name ) ).AddClass( "alias-name" );
			System.Action copy = () => { SuperuserPlayerMenu.Copy( this, SuperuserLocale.Text( "Name" ), name ); };
			row.AddChild( new SuperuserIconButton( "copy", SuperuserLocale.Text( "Copy name" ), "", copy ) );
		}
	}
}
