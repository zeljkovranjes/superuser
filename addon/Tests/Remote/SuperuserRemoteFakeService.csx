/// <summary>
/// A storage service in memory that keeps the protocol's rules (services/storage/README.md): records, writer, seq,
/// complete and the pieces of the upload under way; init, claim, push (pieces in any order, the last applies the batch
/// as one change) and pull (path order, pages of about <see cref="PageBytes"/>). It answers JSON text as the picture
/// would hold it. <see cref="Offline"/> answers nothing. Signatures are tested on their own (the shared vectors).
/// </summary>
public sealed class SuperuserRemoteFakeService
{
	SuperuserRemoteText _text = new SuperuserRemoteText();
	Dictionary<string, string> _pieces = new Dictionary<string, string>();
	long _piecesU = -1;

	public Dictionary<string, string> Records { get; set; } = new Dictionary<string, string>();
	public string Writer { get; set; } = "";
	public long Seq { get; set; }
	public bool Complete { get; set; } = true;
	public bool Offline { get; set; }
	public int PageBytes { get; set; } = 200000;
	/// <summary>Every request's op, in order.</summary>
	public List<string> Ops { get; set; } = new List<string>();
	/// <summary>Batches applied.</summary>
	public int Applied { get; set; }

	/// <summary>How often a claim emptied the database.</summary>
	public int Resets { get; set; }
	/// <summary>The next this many batches lose their pieces when the last arrives (a <c>pieces</c> refusal).</summary>
	public int LosePieces { get; set; }
	/// <summary>When above 0: after this many more pulls, another writer changes the database (seq goes up).</summary>
	public int ChangeAfterPulls { get; set; }
	/// <summary>The next this many last pieces are answered "stored" without applying the batch (a broken service).</summary>
	public int NotDoneLast { get; set; }
	/// <summary>Every push is refused with <c>seq</c> (a service stuck on its change number).</summary>
	public bool AlwaysSeq { get; set; }

	public string Answer( SuperuserRemoteRequest request )
	{
		Ops.Add( request.Op );
		if ( Offline ) return "";
		var query = Query( request.Query );
		if ( !query.ContainsKey( "w" ) || !SuperuserRemoteConfig.IsId( query["w"] ) ) return Refuse( "bad", "" );
		switch ( request.Op )
		{
			case "session/init": return Session();
			case "session/claim": return Claim( query );
			case "records/push": return Push( query );
			case "records/pull": return Pull( query );
		}
		return Refuse( "bad", "" );
	}

	public static Dictionary<string, string> Query( string query )
	{
		var values = new Dictionary<string, string>();
		foreach ( var part in query.Split( '&' ) )
		{
			var equals = part.IndexOf( '=' );
			if ( equals > 0 ) values[part.Substring( 0, equals )] = part.Substring( equals + 1 );
		}
		return values;
	}

	string Session()
	{
		long bytes = 0;
		foreach ( var body in Records.Values ) bytes += _text.ByteCount( body );
		var json = new JsonObject();
		json["ok"] = JsonValue.Create( true );
		json["v"] = JsonValue.Create( 1 );
		json["service"] = JsonValue.Create( "Fake\nservice in memory" );
		json["records"] = JsonValue.Create( (long)Records.Count );
		json["bytes"] = JsonValue.Create( bytes );
		json["writer"] = JsonValue.Create( Writer );
		json["seq"] = JsonValue.Create( Seq );
		json["complete"] = JsonValue.Create( Complete );
		json["now"] = JsonValue.Create( 1797500012345L );
		return json.ToJsonString();
	}

	string Claim( Dictionary<string, string> query )
	{
		var u = long.Parse( query["u"] );
		if ( u <= Seq ) return Refuse( "seq", "" );
		var mode = query["mode"];
		if ( mode != "take" && mode != "reset" ) return Refuse( "bad", "" );
		Writer = query["w"];
		Seq = u;
		if ( mode == "reset" )
		{
			Resets++;
			Records.Clear();
			_pieces.Clear();
			Complete = false;
		}
		return Session();
	}

	string Push( Dictionary<string, string> query )
	{
		if ( query["w"] != Writer ) return Refuse( "writer", "" );
		var u = long.Parse( query["u"] );
		if ( u <= Seq || AlwaysSeq ) return Refuse( "seq", "" );
		var index = int.Parse( query["i"] );
		var count = int.Parse( query["c"] );
		if ( count < 1 || count > 400 || index < 0 || index >= count ) return Refuse( "bad", "" );
		if ( u != _piecesU )
		{
			_pieces.Clear();
			_piecesU = u;
		}
		_pieces["" + index] = query["d"];
		if ( index < count - 1 ) return "{\"ok\":true,\"done\":false}";
		if ( LosePieces > 0 )
		{
			LosePieces--;
			_pieces.Clear();
			return Refuse( "pieces", "" );
		}
		if ( NotDoneLast > 0 )
		{
			NotDoneLast--;
			return "{\"ok\":true,\"done\":false}";
		}
		var joined = new StringBuilder();
		for ( var i = 0; i < count; i++ )
		{
			if ( !_pieces.ContainsKey( "" + i ) ) return Refuse( "pieces", "" );
			joined.Append( _pieces["" + i] );
		}
		_pieces.Clear();
		var bytes = _text.FromBase64Url( joined.ToString() );
		var batch = JsonNode.Parse( _text.FromUtf8( bytes, 0, bytes.Length ) ) as JsonObject;
		Apply( batch );
		Seq = u;
		Applied++;
		return "{\"ok\":true,\"done\":true,\"seq\":" + u + "}";
	}

	void Apply( JsonObject batch )
	{
		var puts = batch["put"] as JsonArray;
		for ( var i = 0; i < puts.Count; i++ )
		{
			var pair = puts[i] as JsonArray;
			Records[pair[0].GetValue<string>()] = pair[1].GetValue<string>();
		}
		var deletes = batch["del"] as JsonArray;
		for ( var i = 0; i < deletes.Count; i++ ) Records.Remove( deletes[i].GetValue<string>() );
		if ( batch["complete"] is JsonValue ) Complete = true;
	}

	string Pull( Dictionary<string, string> query )
	{
		var after = query["a"] == "" ? "" : _text.FromUtf8( _text.FromBase64Url( query["a"] ), 0, _text.FromBase64Url( query["a"] ).Length );
		var paths = Records.Keys.ToList();
		paths.Sort( ( a, b ) => string.CompareOrdinal( a, b ) );
		var records = new JsonArray();
		long bytes = 0;
		var last = "";
		for ( var i = 0; i < paths.Count; i++ )
		{
			if ( after != "" && string.CompareOrdinal( paths[i], after ) <= 0 ) continue;
			if ( records.Count > 0 && bytes >= PageBytes ) break;
			var pair = new JsonArray();
			pair.Add( JsonValue.Create( paths[i] ) );
			pair.Add( JsonValue.Create( Records[paths[i]] ) );
			records.Add( pair );
			bytes += _text.ByteCount( Records[paths[i]] );
			last = paths[i];
		}
		var more = last != "" && string.CompareOrdinal( last, paths.Count == 0 ? "" : paths[paths.Count - 1] ) < 0;
		var json = new JsonObject();
		json["ok"] = JsonValue.Create( true );
		json["complete"] = JsonValue.Create( Complete );
		json["seq"] = JsonValue.Create( Seq );
		json["records"] = records;
		if ( ChangeAfterPulls > 0 && --ChangeAfterPulls == 0 ) Seq++;
		json["next"] = JsonValue.Create( more ? _text.Text64( last ) : "" );
		return json.ToJsonString();
	}

	string Refuse( string code, string writer )
	{
		var json = new JsonObject();
		json["ok"] = JsonValue.Create( false );
		json["code"] = JsonValue.Create( code );
		json["error"] = JsonValue.Create( "Refused: " + code + "." );
		if ( code == "seq" ) json["seq"] = JsonValue.Create( Seq );
		if ( code == "writer" ) json["writer"] = JsonValue.Create( Writer );
		return json.ToJsonString();
	}
}
