/// <summary>Stock preset: use the live game's localized heading, map, sorted connections, theme and
/// row controls. The replacement list owns one row per connection instead of recycling click targets.</summary>
public sealed class SBBoardRows : Sandbox.UI.Panel
{
	Sandbox.UI.Panel _original;
	DisplayMode? _display;
	Dictionary<Guid, ScoreboardRow> _rows = new Dictionary<Guid, ScoreboardRow>();
	HashSet<Guid> _current = new HashSet<Guid>();
	HashSet<Guid> _vanished;
	bool _canSee;
	SuperuserHost _host;
	string _snapshot;
	double _next;
	int _idleTicks;
	int _count = -1;

	public SBBoardRows( Sandbox.UI.Panel original )
	{
		_original = original;
		_display = original.Style.Display;
		AddClass( "rows" );
		CanDragScroll = false;
	}

	List<Guid> _departed = new List<Guid>();
	public bool Attached() => IsValid && _original.IsValid() && _original.Parent == Parent;

	public void Pulse( SuperuserHost host )
	{
		_host = host;
		_idleTicks = 0;
		if ( RealTime.NowDouble < _next && _snapshot == host.Ranks && _count == Connection.All.Count ) return;
		Refresh();
		_original.Style.Display = DisplayMode.None;
	}

	public void Visibility( HashSet<Guid> vanished, bool canSee )
	{
		if ( _vanished == vanished && _canSee == canSee ) return;
		_vanished = vanished;
		_canSee = canSee;
		if ( _host is not null && _host.IsValid() && Attached() ) Refresh();
	}

	void Refresh()
	{
		_count = Connection.All.Count;
		_snapshot = _host.Ranks;
		_next = RealTime.NowDouble + 0.2;
		var tags = _host.PlayerTags;
		tags.Read( _snapshot );
		_current.Clear();
		// Razor rebuilds its children as scores change. Use them for ordering, never for membership.
		foreach ( var connection in Connection.All )
		{
			if ( _current.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			var hidden = _host.Vanish.IsOnlineVanished( connection );
			if ( hidden && !_host.Vanish.CanSee ) continue;
			var key = connection.Id;
			if ( !_rows.ContainsKey( key ) )
			{
				if ( tags.RosterId( connection ) is null ) continue;
				var added = AddChild( new ScoreboardRow { Connection = connection } );
				added.Style.Opacity = 0f;
				_rows[key] = added;
			}
			_current.Add( key );
			var row = _rows[key];
			if ( row.ChildrenCount == 0 ) { _next = 0; continue; }
			Decorate( row, tags, true );
			SuperuserSandboxScoreboard.Mark( row, hidden );
			if ( row.Style.Opacity == 0f ) row.Style.Opacity = null;
		}
		var position = 0;
		foreach ( var child in _original.Children )
		{
			if ( child is not ScoreboardRow original || original.Connection is null ) continue;
			var id = original.Connection.Id;
			if ( !_current.Contains( id ) ) continue;
			var row = _rows[id];
			if ( row.SiblingIndex != position ) SetChildIndex( row, position );
			position++;
		}
		if ( _rows.Count == _current.Count ) return;
		_departed.Clear();
		foreach ( var pair in _rows ) if ( !_current.Contains( pair.Key ) ) _departed.Add( pair.Key );
		foreach ( var id in _departed )
		{
			_rows[id].Delete( true );
			_rows.Remove( id );
		}
	}

	public static void Decorate( ScoreboardRow row, SBPlayerTags tags, bool board )
	{
		var id = SuperuserHostState.PlayerId( row.Connection ) ?? "";
		var tag = tags.Decorate( row, id, board );
		if ( tag is not null ) Place( row, tag, false );
		if ( !board ) return;

		Sandbox.UI.Label badge = null;
		foreach ( var cell in row.Children )
		{
			if ( !cell.HasClass( "sb-score-badge" ) ) continue;
			badge = cell as Sandbox.UI.Label;
			break;
		}
		if ( tag is not null || tags.Rank( id ) == SuperuserRanks.PlayerGroup )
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
		if ( decoration.Style.Order == order ) return;
		foreach ( var cell in row.Children )
		{
			if ( cell.HasClass( "avatar-column" ) ) cell.Style.Order = -4;
			else if ( cell.HasClass( "name" ) ) cell.Style.Order = -2;
		}
		decoration.Style.Order = order;
	}

	public override void Tick()
	{
		base.Tick();
		// A single long render frame isn't a lost owner. Expire only after missed updates.
		if ( !IsDeleting && (!Attached() || !_host.IsValid() || ++_idleTicks > 2) ) Delete( false );
	}

	public override void OnDeleted()
	{
		if ( _original.IsValid() && _original.Style.Display == DisplayMode.None ) _original.Style.Display = _display;
		base.OnDeleted();
	}
}
