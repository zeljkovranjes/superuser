/// <summary>
/// A network backend in memory, as far as a game server's side of the protocol needs one (services/network/README.md): linking,
/// loading in pages and syncing with uploads. The real one has its own suite in services/network/test.
/// </summary>
public sealed class SUNetFakeNetwork
{
	public const string Id = "0123456789abcdef0123456789abcdef";
	public const string Url = "https://network.example.com";
	SuperuserRemoteText _text = new SuperuserRemoteText();
	List<JsonArray> _rows = new List<JsonArray>();
	HashSet<string> _applied = new HashSet<string>();
	Dictionary<string, string> _pieces = new Dictionary<string, string>();

	public long Seq { get; set; } = 1;
	public bool Offline { get; set; }
	/// <summary>The next upload is applied, but its answer never arrives.</summary>
	public bool LoseAnswer { get; set; }
	/// <summary>Network-wide punishments are refused.</summary>
	public bool Deny { get; set; }
	/// <summary>Punishments applied, by id, with how often.</summary>
	public Dictionary<string, int> Taken { get; private set; } = new Dictionary<string, int>();
	public List<string> Ops { get; private set; } = new List<string>();
	public List<JsonArray> Rows => _rows;

	public static string Player( int number ) => "7656119" + (9000000000L + number);

	/// <summary>A ban made on another server.</summary>
	public void Add( string id, string steamId, string origin )
	{
		var row = JsonNode.Parse( "[" + ++Seq + ",\"" + id + "\",\"ban\",\"" + steamId + "\",\"Ralph\",\"cheating\",0,\"" + Player( 1 ) + "\",\"Hoar\",\"" + origin + "\",\"\",0,0,\"\",\"\",1796472000000,1796472000000]" );
		_rows.Add( row as JsonArray );
	}

	public string Answer( SuperuserRemoteRequest request )
	{
		Ops.Add( request.Op );
		if ( Offline ) return "";
		var query = SuperuserRemoteFakeService.Query( request.Query );
		if ( request.Op == "pair/start" )
			return "{\"ok\":true,\"server_id\":\"" + Id + "\",\"token\":\"" + Id + "." + new string( 'a', 64 ) + "\",\"code\":\"123456\",\"device\":\"d\",\"url\":\"" + Url + "/steam/link?c=1\"}";
		if ( request.Op == "pair/poll" ) return "{\"ok\":true,\"linked\":true}";
		if ( request.Op == "load" ) return query["z"] == "0" ? Plan() : "{\"ok\":true,\"punishments\":" + Between( long.Parse( query["a"] ), long.Parse( query["z"] ) ) + "}";
		if ( request.Op == "piece" )
		{
			_pieces[query["i"]] = query["d"];
			return "{\"ok\":true}";
		}
		return Sync( query );
	}

	// A mark after every second change
	string Plan()
	{
		var marks = new JsonArray();
		for ( long mark = 2; mark < Seq; mark += 2 ) marks.Add( JsonValue.Create( mark ) );
		return "{\"ok\":true,\"seq\":" + Seq + ",\"marks\":" + marks.ToJsonString() + ",\"staff\":[],\"servers\":[],\"audit\":[],\"config\":{\"host_mode\":\"self_hosted\"}}";
	}

	string Between( long after, long to )
	{
		var rows = new JsonArray();
		foreach ( var row in _rows )
			if ( row[0].GetValue<long>() > after && row[0].GetValue<long>() <= to ) rows.Add( row.DeepClone() );
		return rows.ToJsonString();
	}

	string Sync( Dictionary<string, string> query )
	{
		var refused = new JsonArray();
		var count = int.Parse( query["c"] );
		if ( count > 0 )
		{
			var text = new StringBuilder();
			for ( var i = 0; i < count - 1; i++ ) text.Append( _pieces["" + i] );
			text.Append( query["d"] );
			var bytes = _text.FromBase64Url( text.ToString() );
			var batch = JsonNode.Parse( _text.FromUtf8( bytes, 0, bytes.Length ) ) as JsonObject;
			if ( batch["changes"] is JsonArray changes )
				for ( var i = 0; i < changes.Count; i++ ) Apply( changes[i] as JsonArray, refused );
			if ( LoseAnswer )
			{
				LoseAnswer = false;
				return "";
			}
		}
		var since = long.Parse( query["s"] );
		return "{\"ok\":true,\"cursor\":" + Seq + ",\"next_poll_ms\":3000,\"used\":0,\"punishments\":" + Between( since, Seq ) + ",\"refused\":" + refused.ToJsonString() + "}";
	}

	void Apply( JsonArray change, JsonArray refused )
	{
		var id = change[1].GetValue<string>();
		if ( change[0].GetValue<string>() != "p" ) return;
		var everywhere = change[12].GetValue<int>() == 1;
		if ( Deny && everywhere )
		{
			refused.Add( JsonNode.Parse( "[\"" + id + "\",\"denied\",\"Not allowed.\"]" ) );
			return;
		}
		if ( !_applied.Add( id ) ) return;
		Taken[id] = Taken.ContainsKey( id ) ? Taken[id] + 1 : 1;
		var row = JsonNode.Parse( "[" + ++Seq + ",\"" + id + "\",\"" + change[2].GetValue<string>() + "\",\"" + change[3].GetValue<string>() + "\",\"\",\"" + change[5].GetValue<string>()
			+ "\",0,\"" + change[8].GetValue<string>() + "\",\"\",\"" + Id + "\",\"" + (everywhere ? "" : Id) + "\",0,0,\"\",\"\",1796472000000,1796472000000]" );
		_rows.Add( row as JsonArray );
	}
}
