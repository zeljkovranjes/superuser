/// <summary>Lazy per-host index shared by HUD, profiles and scoreboards. Only resolved public rows are available here.</summary>
public sealed class SBPlayerTags
{
	Dictionary<string, JsonObject> _rows = new Dictionary<string, JsonObject>();
	string _snapshot;
	long _sample;
	public bool Any { get; private set; }

	public void Read( string text )
	{
		if ( _snapshot == text ) return;
		_snapshot = text;
		_rows.Clear();
		Any = false;
		if ( string.IsNullOrEmpty( text ) ) return;
		var root = SuperuserJson.Parse( text );
		_sample = root.ContainsKey( "sample" ) ? SuperuserJson.Long( root, "sample", "ranks" ) : 0L;
		var players = SuperuserJson.Array( root, "players", SuperuserArgumentParser.MaximumOnlinePlayers, "ranks" );
		for ( int i = 0; i < players.Count; i++ )
		{
			var item = SuperuserJson.Item( players, i, "ranks" );
			var id = SuperuserJson.Text( item, "steamId", 20, "rank" );
			_rows[id] = item;
			if ( item.ContainsKey( "tag" ) && item["tag"].GetValue<string>() != "" ) Any = true;
		}
	}

	// The connection is replicated before the host has assigned its rank. Don't flash a placeholder role.
	public string RosterId( Connection player )
	{
		if ( player.IsDedicatedServer || !player.IsActive && !player.IsHost ) return null;
		var id = SuperuserHostState.PlayerId( player );
		if ( id is null ) return "";
		return _rows.ContainsKey( id ) ? id : null;
	}

	public string Rank( string id ) => _rows.ContainsKey( id ) ? _rows[id]["rank"].GetValue<string>() : SuperuserRanks.PlayerGroup;
	public int Level( string id ) => _rows.ContainsKey( id ) ? (int)SuperuserJson.Long( _rows[id], "immunity", "rank" ) : 0;
	public string Ink( string id ) => _rows.ContainsKey( id ) ? SuperuserMenuHostRows.Text( _rows[id], "ink" ) : "";
	public string Title( string id ) => _rows.ContainsKey( id ) && _rows[id].ContainsKey( "title" ) ? SuperuserMenuHostRows.Text( _rows[id], "title" ) : Rank( id );
	public string Custom( string id ) => _rows.ContainsKey( id ) ? SuperuserMenuHostRows.Text( _rows[id], "custom" ) : "";
	public long Playtime( string id )
	{
		if ( _sample == 0 || !_rows.ContainsKey( id ) || !_rows[id].ContainsKey( "played" ) ) return 0L;
		return SuperuserJson.Long( _rows[id], "played", "rank" ) + Math.Max( 0L, SuperuserHostState.Now() - _sample );
	}

	public string Source( string id, bool board )
	{
		if ( string.IsNullOrEmpty( id ) || !_rows.ContainsKey( id ) ) return "";
		var row = _rows[id];
		return SuperuserMenuHostRows.Text( row, board && row.ContainsKey( "board" ) ? "board" : "tag" );
	}

	// Native rows can be rebound or replaced by the game while the scoreboard stays open.
	public SBStyledText Decorate( Sandbox.UI.Panel row, string id, bool board )
	{
		var source = Source( id, board );
		SBStyledText current = null;
		foreach ( var child in row.Children )
		{
			if ( child is not SBStyledText label || !label.HasClass( "sb-player-tag" ) ) continue;
			current = label;
			break;
		}
		if ( source == "" )
		{
			if ( current is not null ) current.Delete( true );
			return null;
		}
		if ( current is null )
		{
			current = row.AddChild( new SBStyledText() );
			current.AddClass( "sb-player-tag" );
			current.Style.MaxWidth = Length.Percent( 44 );
			current.Style.PointerEvents = PointerEvents.None;
		}
		current.Show( source, Ink( id ) );
		return current;
	}
}
