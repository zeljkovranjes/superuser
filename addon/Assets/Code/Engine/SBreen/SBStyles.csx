/// <summary>Per-module source storage and query context. Only the module chooses which source to show.</summary>
public sealed class SBStyles
{
	SBInstance _module;
	string _file;
	SBStyleBook _book;
	string _query;
	string _answer;

	public SBStyles( SBInstance module )
	{
		_module = module;
		_file = (module.Registry ? "" : "local-") + "sbreen-styles-v1";
	}

	public SBStyleBook Book
	{
		get
		{
			if ( _book is not null ) return _book;
			var fresh = new SBStyleBook();
			fresh.Load( _module.State.ReadModuleData( _module.Program.Id, _file ) );
			_book = fresh;
			return fresh;
		}
	}

	// Ranks without custom ink use the same role swatches as the native Ranks list.
	public static string Color( SuperuserHostState state, string rank )
	{
		var group = state.Data.Ranks.Group( rank );
		if ( rank == SuperuserGroup.OwnerId ) return state.OwnerStyle.ColorHex != "" ? state.OwnerStyle.ColorHex : SuperuserOwnerStyle.DefaultColor;
		if ( group is null ) return "";
		if ( group.ColorHex != "" ) return group.ColorHex;
		return rank == "admin" ? "#c7b7ef" : rank == "moderator" ? "#91c9ff" : "#b2bfce";
	}

	public static SBValue Rank( SuperuserHostState state, string name, string id )
	{
		var exists = id == SuperuserGroup.OwnerId || state.Data.Ranks.Group( id ) is not null;
		if ( name == "ranks.exists" ) return SBDataValue.Bool( exists );
		if ( name == "ranks.color" ) return SBDataValue.Text( Color( state, id ) );
		return SBDataValue.Text( exists ? SuperuserMenuJson.Title( state, id ) : "" );
	}

	public string Query( string key, string id, int open )
	{
		var before = _module.Open;
		_query = key;
		_answer = null;
		try
		{
			_module.Open = open;
			_module.Event( "label.resolve", new List<SBValue> { new SBValue( "player", id ) } );
			return _module.Failed ? "" : _answer ?? "";
		}
		finally { _module.Open = before; _query = null; _answer = null; }
	}

	public SBValue Answer( string key, string source )
	{
		if ( key == _query && _answer is null && source.Length <= SBStyleBook.Limit ) _answer = SBChatText.Clean( source, SBStyleBook.Limit );
		return null;
	}

	public bool MayAssign( string actor, string permission, string key )
	{
		var state = _module.State;
		return actor is not null && SuperuserSteamId.IsValid( key ) && !SuperuserMenuPlayerLists.Hidden( state, actor, key )
			&& (state.FindPlayer( key ) is not null || Book.Get( "player", key ) != "")
			&& state.Resolver.MayAct( actor, permission, key ).IsAllowed;
	}

	public bool Save( string permission, List<SBValue> args )
	{
		var state = _module.State;
		var actor = SuperuserHostState.PlayerId( _module.Caller );
		var scope = args[0].Text;
		var key = args[1].Text;
		var source = args[2].Text;
		if ( actor is null || state.FindPlayer( actor ) != _module.Caller || !state.Has( actor, permission ) || scope == "player" && !MayAssign( actor, permission, key ) ) return false;
		if ( !Book.Save( scope, key, source, text => state.WriteModuleData( _module.Program.Id, _file, text ) ) ) return false;
		state.LabelsChanged = true;
		state.Menu.Bump( "profile" );
		return true;
	}

	// Editor-only, recipient-filtered snapshot. Player overrides and draft sources never enter the public roster.
	public static JsonObject Read( SuperuserHostState state, Connection caller, string module )
	{
		var actor = SuperuserHostState.PlayerId( caller );
		if ( actor is null || !state.IsReady || state.FindPlayer( actor ) != caller || !state.IsStaff( actor ) ) throw new Exception( "Staff access required." );
		foreach ( var instance in state.Modules.Scripts.Active )
		{
			if ( instance.Failed || instance.Program.Id != module ) continue;
			foreach ( var declaration in instance.Program.Ui )
			{
				if ( declaration.Kind != "ui.assignments" ) continue;
				var view = new SBViewWire { Spec = declaration };
				var permission = view.Arg( "perm", -1, "" );
				var command = module + "." + view.Arg( "command", 0, "" );
				if ( !state.Has( actor, permission ) || state.Dispatcher.OwnerOf( command ) != module || state.Dispatcher.Find( command )?.Disabled != false ) break;
				return instance.Styles.Snapshot( actor, permission );
			}
		}
		throw new Exception( "Style assignment access denied." );
	}

	static void Row( JsonArray rows, string scope, string key, string title, string rank, string color, string source )
	{
		var row = new JsonObject();
		row["scope"] = JsonValue.Create( scope );
		row["key"] = JsonValue.Create( key );
		row["title"] = JsonValue.Create( SBChatText.Clean( title, 96 ) );
		row["rank"] = JsonValue.Create( rank );
		row["color"] = JsonValue.Create( color );
		row["source"] = JsonValue.Create( source );
		rows.Add( row );
	}

	JsonObject Snapshot( string actor, string permission )
	{
		var state = _module.State;
		var rows = new JsonArray();
		foreach ( var id in SuperuserMenuRankLists.Ids( state ) )
			Row( rows, "rank", id, SuperuserMenuJson.Title( state, id ), id, Color( state, id ), Book.Get( "rank", id ) );
		var ids = new HashSet<string>( SBDataApi.VisibleRoster( state, actor ) );
		foreach ( var id in Book.Keys( "player" ) ) ids.Add( id );
		foreach ( var id in ids )
		{
			if ( !MayAssign( actor, permission, id ) ) continue;
			var rank = state.Resolver.RankGroup( id );
			Row( rows, "player", id, state.FindPlayer( id )?.DisplayName ?? id, rank, Color( state, rank ), Book.Get( "player", id ) );
		}
		foreach ( var key in Book.Keys( "preset" ) ) Row( rows, "preset", key, key, "", "", Book.Get( "preset", key ) );
		foreach ( var spec in _module.Program.Ui )
		{
			if ( spec.Kind != "ui.stylePreset" ) continue;
			var preset = new SBViewWire { Spec = spec };
			var name = preset.Arg( "title", 0, "" );
			Row( rows, "example", name, name, "", "", preset.Arg( "source", 1, "" ) );
		}
		var result = new JsonObject();
		result["version"] = JsonValue.Create( 1 );
		result["error"] = JsonValue.Create( "" );
		result["rows"] = rows;
		return result;
	}
}
