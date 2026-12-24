/// <summary>
/// The commands other servers had this one run, by id: written before one runs, so none ever runs twice, also when its answer
/// got lost, it is offered again, or the server stopped in the middle.
/// </summary>
public sealed class SUNetLog
{
	public const string FileName = "network.commands";
	const int Most = 200;

	List<string> _ids = new List<string>();
	Dictionary<string, JsonArray> _rows = new Dictionary<string, JsonArray>();

	public bool Has( string id ) => _rows.ContainsKey( id );
	public string Status( string id ) => _rows.ContainsKey( id ) ? SUNetJson.TextOf( _rows[id][1] ) : "";
	public string Message( string id ) => _rows.ContainsKey( id ) ? SUNetJson.TextOf( _rows[id][2] ) : "";
	/// <summary>What it was, for one still running: "restart_server", or the map a change goes to.</summary>
	public string About( string id ) => _rows.ContainsKey( id ) ? SUNetJson.TextOf( _rows[id][3] ) : "";

	public List<string> Running()
	{
		var running = new List<string>();
		foreach ( var id in _ids )
			if ( Status( id ) == "running" ) running.Add( id );
		return running;
	}

	public void Set( string id, string status, string message, string about )
	{
		var row = new JsonArray();
		row.Add( JsonValue.Create( id ) );
		row.Add( JsonValue.Create( status ) );
		row.Add( JsonValue.Create( message ?? "" ) );
		row.Add( JsonValue.Create( about ?? "" ) );
		if ( !_rows.ContainsKey( id ) ) _ids.Add( id );
		_rows[id] = row;
		while ( _ids.Count > Most )
		{
			_rows.Remove( _ids[0] );
			_ids.RemoveAt( 0 );
		}
	}

	public string Text()
	{
		var list = new JsonArray();
		foreach ( var id in _ids ) list.Add( _rows[id].DeepClone() );
		var json = new JsonObject();
		json["v"] = JsonValue.Create( 1 );
		json["commands"] = list;
		return json.ToJsonString();
	}

	public static SUNetLog Read( string text )
	{
		var log = new SUNetLog();
		var json = SuperuserRemoteReply.Parse( text );
		var list = json is null ? null : SUNetJson.List( json, "commands" );
		if ( list is null ) return log;
		for ( var i = 0; i < list.Count; i++ )
			if ( list[i] is JsonArray row && row.Count == 4 ) log.Set( SUNetJson.TextOf( row[0] ), SUNetJson.TextOf( row[1] ), SUNetJson.TextOf( row[2] ), SUNetJson.TextOf( row[3] ) );
		return log;
	}
}
