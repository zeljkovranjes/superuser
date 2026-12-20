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
	double _expires;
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
		_expires = RealTime.NowDouble + 0.5;
		if ( RealTime.NowDouble < _next && _snapshot == host.Ranks && _count == _original.ChildrenCount ) return;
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
		_count = _original.ChildrenCount;
		_snapshot = _host.Ranks;
		_next = RealTime.NowDouble + 0.2;
		var tags = _host.PlayerTags;
		tags.Read( _snapshot );
		_current.Clear();
		foreach ( var child in _original.Children )
		{
			if ( _current.Count >= SuperuserArgumentParser.MaximumOnlinePlayers ) break;
			if ( child is not ScoreboardRow original ) continue;
			var connection = original.Connection;
			if ( connection is null || connection.IsDedicatedServer ) continue;
			var hidden = _host.Vanish.IsOnlineVanished( connection );
			if ( hidden && !_host.Vanish.CanSee ) continue;
			var key = connection.Id;
			if ( !_current.Add( key ) ) continue;
			if ( !_rows.ContainsKey( key ) ) _rows[key] = AddChild( new ScoreboardRow { Connection = connection } );
			var row = _rows[key];
			if ( row.SiblingIndex != _current.Count - 1 ) SetChildIndex( row, _current.Count - 1 );
			if ( row.ChildrenCount == 0 ) { _next = 0; continue; }
			var id = SuperuserHostState.PlayerId( connection ) ?? "";
			tags.Decorate( row, id, true );
			Badge( row, tags, id );
			SuperuserSandboxScoreboard.Mark( row, hidden );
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

	static void Badge( ScoreboardRow row, SBPlayerTags tags, string id )
	{
		var show = tags.Source( id, true ) == "" && tags.Rank( id ) != SuperuserRanks.PlayerGroup;
		Sandbox.UI.Label badge = null;
		var name = -1;
		foreach ( var cell in row.Children )
		{
			if ( cell.HasClass( "sb-score-badge" ) ) badge = cell as Sandbox.UI.Label;
			if ( cell.HasClass( "name" ) ) name = cell.SiblingIndex;
		}
		if ( !show )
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
			if ( name >= 0 ) row.SetChildIndex( badge, name );
		}
		badge.Text = tags.Title( id );
		badge.Style.FontColor = SuperuserColours.Parse( tags.Ink( id ) );
	}

	public override void Tick()
	{
		base.Tick();
		if ( !IsDeleting && (!Attached() || !_host.IsValid() || RealTime.NowDouble >= _expires) ) Delete( false );
	}

	public override void OnDeleted()
	{
		if ( _original.IsValid() && _original.Style.Display == DisplayMode.None ) _original.Style.Display = _display;
		base.OnDeleted();
	}
}
