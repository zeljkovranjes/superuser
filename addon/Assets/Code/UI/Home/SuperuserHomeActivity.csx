/// <summary>A preview of the same cached, permission-filtered first page that All activity opens.</summary>
public sealed class SuperuserHomeActivity : Sandbox.UI.Panel
{
	const int Limit = 8;
	SuperuserMenuLogQuery _query = new SuperuserMenuLogQuery();
	SuperuserMenuLogPage _shown;
	List<SuperuserActivityRow> _rows = new List<SuperuserActivityRow>();
	SuperuserButton _all;
	SuperuserStatusMark _empty;
	int _access = -1;

	public SuperuserHomeActivity()
	{
		AddClass( "home-activity" );
		_query.Kind = "all";
		var heading = SuperuserSectionHeader.Add( this, SuperuserLocale.Text( "Recent activity" ) );
		System.Action logs = () => { SuperuserMenuSections.Go( this, "logs", "activity/" ); };
		_all = heading.AddChild( new SuperuserButton( SuperuserLocale.Text( "All activity" ), "ghost", logs ) );
		SuperuserIcons.Add( _all, "chevron-right" );
		_empty = SuperuserEmptyState.Add( this, "" );
	}

	SuperuserActivityRow Row( int i )
	{
		if ( i == _rows.Count )
		{
			var row = AddChild( new SuperuserActivityRow() );
			row.SetClass( "alt", i % 2 == 1 );
			_rows.Add( row );
		}
		return _rows[i];
	}

	public void Refresh( SuperuserMenuData data )
	{
		var allowed = data.Has( SuperuserPermissions.AuditRead ) || data.Has( SuperuserPermissions.ResultsOwn );
		_all.SetClass( "hidden", !allowed );
		if ( !allowed || _access != data.LogAccessVersion ) _shown = null;
		_access = data.LogAccessVersion;
		var page = allowed ? data.Log( _query ) : null;
		if ( _shown is not null && (page == _shown || page.State == "pending") ) return;
		var ready = page is not null && page.State == "ok";
		_shown = ready ? page : null;
		var count = 0;
		if ( ready )
		{
			count = Math.Min( Limit, page.Entries.Count );
			for ( int i = 0; i < count; i++ ) Row( i ).Bind( page.Entries[i] );
		}
		else
		{
			// Some ranks only receive the host's brief activity feed, not the Logs workspace.
			var brief = data.Activity();
			count = Math.Min( Limit, brief.Count );
			for ( int i = 0; i < count; i++ ) Row( i ).Brief( brief[i], allowed );
		}
		for ( int i = count; i < _rows.Count; i++ ) _rows[i].AddClass( "hidden" );
		_empty.SetClass( "hidden", count != 0 );
		var waiting = count == 0 && page is not null && page.State == "pending";
		_empty.Loading( waiting );
		if ( count == 0 ) _empty.Text = SuperuserLocale.Text( waiting ? "Loading…" : ready ? "Nothing logged yet." : "No staff actions yet" );
	}
}
