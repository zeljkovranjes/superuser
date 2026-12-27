/// <summary>Decorate the game's own rows in place. Sandbox ticks siblings in reverse order, so the
/// title bar runs after Razor binds the rows and before layout measures the names.</summary>
public sealed class SBBoardRows : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _original;
	SuperuserHost _host;
	SuperuserSandboxScoreboard _owner;
	List<ScoreboardRow> _rows = new List<ScoreboardRow>();
	List<Connection> _players = new List<Connection>();
	List<int> _cells = new List<int>();
	string _snapshot;
	bool _board;
	int _count = -1;
	int _idleTicks;
	Sandbox.UI.Panel _pending;
	Length? _height;

	public SBBoardRows( Sandbox.UI.Panel original, SuperuserSandboxScoreboard owner )
	{
		_original = original;
		_owner = owner;
		Style.Display = DisplayMode.None;
	}

	public bool Attached() => IsValid && Parent is not null && _original.IsValid() && _original.Parent == Parent.Parent;

	public void Pulse( SuperuserHost host, bool board )
	{
		_host = host;
		_idleTicks = 0;
		// The hidden scoreboard skips child ticks. Its existing rows can paint on the very
		// first frame of the transition, before Razor next visits them.
		if ( !_original.IsVisible && _pending is null && (_count < 0 || Input.Pressed( "Score" )) && MembershipChanged() )
		{
			// Razor can rebind the list while leaving the previous name and avatar in each
			// sleeping row. Clip the whole board until its rows tick; display:none or zero
			// opacity here would prevent those ticks.
			_pending = _original.Parent.Parent;
			_height = _pending.Style.MaxHeight;
			_pending.Style.MaxHeight = Length.Pixels( 0 );
		}
		if ( _count < 0 || _snapshot != host.Ranks || _board != board )
		{
			_board = board;
			Refresh();
		}
	}

	bool MembershipChanged()
	{
		if ( _original.ChildrenCount != Connection.All.Count ) return true;
		for ( int i = 0; i < _original.ChildrenCount; i++ )
		{
			if ( _original.GetChild( i ) is not ScoreboardRow row ) continue;
			if ( row.Connection is null || Connection.Find( row.Connection.Id ) != row.Connection ) return true;
		}
		return false;
	}

	void Reveal()
	{
		if ( _pending is null ) return;
		if ( _pending.IsValid() ) _pending.Style.MaxHeight = _height;
		_pending = null;
	}

	public override void OnDeleted()
	{
		Reveal();
		base.OnDeleted();
	}

	public override void Tick()
	{
		base.Tick();
		if ( IsDeleting ) return;
		if ( !Attached() || !_host.IsValid() || ++_idleTicks > 2 ) { Delete( true ); return; }
		if ( _pending is not null || _count != _original.ChildrenCount )
		{
			Refresh();
			Reveal();
			return;
		}
		// Watch cached bindings, not the panel tree. A sort can reuse a row for another
		// connection without changing the row count.
		for ( int i = 0; i < _rows.Count; i++ )
		{
			var row = _rows[i];
			if ( row.IsValid() && row.Connection == _players[i] && row.ChildrenCount == _cells[i] ) continue;
			Refresh();
			return;
		}
	}

	void Refresh()
	{
		_snapshot = _host.Ranks;
		var tags = _host.PlayerTags;
		tags.Read( _snapshot );
		_owner.Rebound( _host );
		_count = _original.ChildrenCount;
		_rows.Clear();
		_players.Clear();
		_cells.Clear();
		for ( int i = 0; i < _count && i < SuperuserArgumentParser.MaximumOnlinePlayers; i++ )
		{
			if ( _original.GetChild( i ) is not ScoreboardRow row ) continue;
			if ( row.Connection is not null && row.ChildrenCount > 0 ) Decorate( row, tags, _board );
			_rows.Add( row );
			_players.Add( row.Connection );
			_cells.Add( row.ChildrenCount );
		}
	}

	static void Decorate( ScoreboardRow row, SBPlayerTags tags, bool board )
	{
		var id = SuperuserHostState.PlayerId( row.Connection ) ?? "";
		var tag = tags.Decorate( row, id, board );
		if ( tag is not null ) Place( row, tag, false );

		Sandbox.UI.Label badge = null;
		foreach ( var cell in row.Children )
		{
			if ( !cell.HasClass( "sb-score-badge" ) ) continue;
			badge = cell as Sandbox.UI.Label;
			break;
		}
		if ( !board || tag is not null || tags.Rank( id ) == SuperuserRanks.PlayerGroup )
		{
			if ( badge is not null ) badge.Delete( true );
			return;
		}
		if ( badge is null )
		{
			badge = SBScoreboard.Literal( row, "sb-score-badge", "" );
			badge.Style.MaxWidth = Length.Percent( 32f );
			badge.Style.PointerEvents = PointerEvents.None;
			badge.Style.Set( "white-space", "nowrap" );
			badge.Style.Set( "overflow", "hidden" );
			badge.Style.Set( "text-overflow", "ellipsis" );
		}
		Place( row, badge, false );
		badge.Text = tags.Title( id );
		badge.Style.FontColor = SuperuserColours.Parse( tags.Ink( id ) );
	}

	// Razor restores its own child order on every ping/score change. Keep the visual order
	// independent of that list: avatar, role, name, vanish mark, then the stock stats and mute.
	public static void Place( ScoreboardRow row, Sandbox.UI.Panel decoration, bool afterName )
	{
		var order = afterName ? -1 : -3;
		foreach ( var cell in row.Children )
		{
			if ( cell.HasClass( "avatar-column" ) ) cell.Style.Order = -4;
			else if ( cell.HasClass( "name" ) ) cell.Style.Order = -2;
		}
		decoration.Style.Order = order;
	}
}
