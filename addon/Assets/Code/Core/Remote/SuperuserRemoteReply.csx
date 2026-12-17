/// <summary>
/// A service's answer, read strictly. Nothing comes back as an exception: an answer that isn't the protocol's is
/// <see cref="Readable"/> false with code "answer", no answer at all is code "offline". A refusal keeps its code and
/// the service's sentence, cut to printable ASCII. Pulled records are checked by the caller.
/// </summary>
public sealed class SuperuserRemoteReply
{
	/// <summary>Records a pull page may hold (a page is about 200 KB; more is no answer).</summary>
	public static readonly int MaximumRecords = 2000;

	public bool Readable { get; private set; }
	public bool Ok { get; private set; }
	public string Code { get; private set; } = "";
	public string Error { get; private set; } = "";
	public string Service { get; private set; } = "";
	public long Records { get; private set; }
	public long Bytes { get; private set; }
	/// <summary>The writer's id, "" for none.</summary>
	public string Writer { get; private set; } = "";
	public long Seq { get; private set; } = -1;
	public bool Complete { get; private set; } = true;
	public bool Done { get; private set; }
	public List<string> Paths { get; private set; } = new List<string>();
	public List<string> Bodies { get; private set; } = new List<string>();
	public string Next { get; private set; } = "";

	/// <summary>Reads the answer to a request of <paramref name="kind"/> (init, claim, push or pull); "" is no answer.</summary>
	public static SuperuserRemoteReply Read( string answer, string kind )
	{
		var reply = new SuperuserRemoteReply();
		if ( string.IsNullOrEmpty( answer ) )
		{
			reply.Code = "offline";
			return reply;
		}
		reply.Code = "answer";
		var json = Parse( answer );
		var ok = json is null ? -1 : Flag( json, "ok" );
		if ( ok < 0 ) return reply;
		if ( ok == 0 )
		{
			reply.Refused( json );
			return reply;
		}
		var read = kind == "pull" ? reply.Pulled( json ) : kind == "push" ? reply.Pushed( json ) : reply.Session( json );
		if ( !read ) return reply;
		reply.Readable = true;
		reply.Ok = true;
		reply.Code = "";
		return reply;
	}

	void Refused( JsonObject json )
	{
		var code = Words( json, "code" ) ?? "";
		Code = code.Length > 0 && code.Length <= 16 && Clean( code, 16 ) == code ? code : "answer";
		Error = Clean( Words( json, "error" ) ?? "", 300 );
		Seq = Number( json, "seq" );
		var writer = Words( json, "writer" ) ?? "";
		Writer = SuperuserRemoteConfig.IsId( writer ) ? writer : "";
		Readable = true;
	}

	bool Session( JsonObject json )
	{
		Service = Clean( Words( json, "service" ) ?? "", 40 );
		Records = Number( json, "records" );
		Bytes = Number( json, "bytes" );
		Seq = Number( json, "seq" );
		var complete = Flag( json, "complete" );
		var writer = Words( json, "writer" );
		if ( Records < 0 || Bytes < 0 || Seq < 0 || complete < 0 || writer is null ) return false;
		if ( writer != "" && !SuperuserRemoteConfig.IsId( writer ) ) return false;
		Writer = writer;
		Complete = complete == 1;
		return true;
	}

	bool Pushed( JsonObject json )
	{
		var done = Flag( json, "done" );
		if ( done < 0 ) return false;
		Done = done == 1;
		Seq = Number( json, "seq" );
		return !Done || Seq >= 0;
	}

	bool Pulled( JsonObject json )
	{
		var complete = Flag( json, "complete" );
		var next = Words( json, "next" );
		Seq = Number( json, "seq" );
		var records = Field( json, "records" ) as JsonArray;
		if ( complete < 0 || Seq < 0 || next is null || next.Length > 2048 || records is null ) return false;
		if ( records.Count > MaximumRecords ) return false;
		Complete = complete == 1;
		Next = next;
		for ( var i = 0; i < records.Count; i++ )
		{
			var pair = records[i] as JsonArray;
			if ( pair is null || pair.Count != 2 ) return false;
			var path = WordsOf( pair[0] );
			var body = WordsOf( pair[1] );
			if ( path is null || body is null ) return false;
			Paths.Add( path );
			Bodies.Add( body );
		}
		return true;
	}

	/// <summary>The JSON object <paramref name="text"/> holds, or null (never an exception).</summary>
	public static JsonObject Parse( string text )
	{
		if ( string.IsNullOrEmpty( text ) || text.Length > SuperuserRemoteFrame.MaximumBytes ) return null;
		try
		{
			var json = JsonNode.Parse( text ) as JsonObject;
			// A repeated name throws when the object is first read: read it here, inside the try
			if ( json is not null && json.Count < 0 ) return null;
			return json;
		}
		catch ( Exception )
		{
			return null;
		}
	}

	/// <summary>A field's node, or null when it is missing or can't be read (never an exception).</summary>
	public static JsonNode Field( JsonObject json, string name )
	{
		try
		{
			return json[name];
		}
		catch ( Exception )
		{
			return null;
		}
	}

	/// <summary>A whole number field; -1 when it is missing, not a whole number or negative.</summary>
	public static long Number( JsonObject json, string name )
	{
		try
		{
			var node = json[name];
			if ( !(node is JsonValue) ) return -1;
			var value = node.GetValue<long>();
			return value < 0 ? -1 : value;
		}
		catch ( Exception )
		{
			return -1;
		}
	}

	/// <summary>A true/false field: 1, 0, or -1 when it is missing or not one.</summary>
	public static int Flag( JsonObject json, string name )
	{
		try
		{
			var node = json[name];
			if ( !(node is JsonValue) ) return -1;
			return node.GetValue<bool>() ? 1 : 0;
		}
		catch ( Exception )
		{
			return -1;
		}
	}

	/// <summary>A text field, or null when it is missing or not text.</summary>
	public static string Words( JsonObject json, string name ) => WordsOf( Field( json, name ) );

	static string WordsOf( JsonNode node )
	{
		try
		{
			if ( !(node is JsonValue) ) return null;
			return node.GetValue<string>();
		}
		catch ( Exception )
		{
			return null;
		}
	}

	/// <summary>Printable ASCII of <paramref name="text"/>, trimmed and cut to <paramref name="most"/> characters.</summary>
	public static string Clean( string text, int most )
	{
		var kept = new StringBuilder();
		var limit = Math.Min( (text ?? "").Length, most * 4 );
		var count = 0;
		for ( var i = 0; i < limit && count < most; i++ )
		{
			var c = text[i];
			if ( c < ' ' || c > '~' ) continue;
			kept.Append( c );
			count++;
		}
		return kept.ToString().Trim();
	}
}
