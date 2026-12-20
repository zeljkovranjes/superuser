/// <summary>
/// A menu request from a client, read strictly; nothing in it is trusted further. {"op":"hello"} subscribes the
/// sender's menu; {"op":"page","id":7,"list":"players","key":"","search":"","page":0} asks for one page of a list;
/// {"op":"log","id":8,"kind":"audit","command":"","actor":"","target":"","outcome":"","page":0} for one page of a log.
/// </summary>
public sealed class SuperuserMenuRequest
{
	public const int MaximumLength = 1024;
	public const int MaximumText = 64;
	public const int MaximumPage = 100000;
	public const int MaximumId = 1000000000;

	public string Op { get; private set; } = "";
	public int Id { get; private set; }
	public string List { get; private set; } = "";
	public string Key { get; private set; } = "";
	public string Search { get; private set; } = "";
	public int Page { get; private set; }

	/// <summary>Log filters ("log" only): the command's key, the actor and target (a Steam ID or part of a name), the outcome group.</summary>
	public string Command { get; private set; } = "";
	public string Actor { get; private set; } = "";
	public string Target { get; private set; } = "";
	public string Outcome { get; private set; } = "";
	public string Player { get; private set; } = "";
	public string Category { get; private set; } = "";
	public string Stream { get; private set; } = "";
	/// <summary>Exclusive lower bound for a count-only query, or inclusive upper bound for a frozen page.</summary>
	public long Since { get; private set; }
	public long Through { get; private set; }
	public long AroundTicks { get; private set; }
	public bool Grouped { get; private set; }
	public const int MostExpanded = 8;
	public List<string> Expanded { get; private set; } = new List<string>();

	/// <summary>The request, or null when it is malformed in any way (it is then ignored).</summary>
	public static SuperuserMenuRequest Parse( string json )
	{
		if ( string.IsNullOrEmpty( json ) || json.Length > MaximumLength ) return null;
		try
		{
			var root = SuperuserJson.Parse( json );
			var request = new SuperuserMenuRequest();
			string op = SuperuserJson.Text( root, "op", 8, "request" );
			request.Op = op;
			switch ( op )
			{
				case "hello": SuperuserJson.Fields( root, "op", "request" ); return request;
				case "page": request.ReadPage( root ); return request;
				case "log": request.ReadLog( root ); return request;
			}
		}
		catch ( Exception )
		{
		}

		return null;
	}

	void ReadPage( JsonObject root )
	{
		SuperuserJson.Fields( root, "op,id,list,key,search,page", "request" );
		Common( root );
		List = Text( root, "list" );
		Key = List == "module" ? LimitedText( root, "key", SuperuserKey.MaximumLength ) : Text( root, "key" );
		if ( Key.Length > MaximumText && !SuperuserKey.IsValid( Key ) ) throw new Exception( "Invalid module key." );
		Search = List == "rankaccess" ? SuperuserJson.Text( root, "search", SuperuserKey.MaximumLength, "request" ) : Text( root, "search" );
		if ( List == "rankaccess" && Search != "" && !SuperuserKey.IsValid( Search ) ) throw new Exception( "Invalid permission key." );
		if ( List == "" ) throw new Exception( "A page needs a list." );
	}

	void ReadLog( JsonObject root )
	{
		// Keep accepting the original eight-field request, including its ungrouped paging.
		var fields = "op,id,kind,command,actor,target,outcome,page";
		if ( root.ContainsKey( "search" ) ) fields += ",search";
		if ( root.ContainsKey( "player" ) ) fields += ",player";
		if ( root.ContainsKey( "category" ) ) fields += ",category";
		if ( root.ContainsKey( "stream" ) ) fields += ",stream";
		if ( root.ContainsKey( "since" ) ) fields += ",since";
		if ( root.ContainsKey( "through" ) ) fields += ",through";
		if ( root.ContainsKey( "around" ) ) fields += ",around";
		if ( root.ContainsKey( "expanded" ) ) fields += ",expanded";
		SuperuserJson.Fields( root, fields, "request" );
		Common( root );
		List = Text( root, "kind" );
		Command = LimitedText( root, "command", SuperuserKey.MaximumCommandLength );
		if ( Command.Length > MaximumText && !SuperuserKey.IsCommand( Command ) ) throw new Exception( "Invalid command name." );
		Actor = Text( root, "actor" );
		Target = Text( root, "target" );
		Outcome = Text( root, "outcome" );
		if ( !SuperuserLogFilter.CanRead( List, true, true, true ) ) throw new Exception( "Unknown log." );
		if ( Outcome != "" && Outcome != "success" && Outcome != "nochange" && Outcome != "refused" && Outcome != "failed" && Outcome != "unknown" )
			throw new Exception( "Unknown outcome." );
		Grouped = root.Count > 8 || List == "all" || List == "anticheat";
		if ( root.ContainsKey( "search" ) ) Search = Text( root, "search" );
		if ( root.ContainsKey( "player" ) ) Player = Text( root, "player" );
		if ( root.ContainsKey( "category" ) ) Category = Text( root, "category" );
		if ( root.ContainsKey( "stream" ) )
		{
			Stream = Text( root, "stream" );
			if ( Stream == "all" || !SuperuserLogFilter.CanRead( Stream, true, true, true ) ) throw new Exception( "Unknown log stream." );
		}
		if ( root.ContainsKey( "since" ) )
		{
			Since = SuperuserJson.Long( root, "since", "request" );
			if ( Since <= 0 || Page != 0 || root.ContainsKey( "expanded" ) ) throw new Exception( "Invalid log count request." );
		}
		if ( root.ContainsKey( "through" ) )
		{
			Through = SuperuserJson.Long( root, "through", "request" );
			if ( Through <= 0 || Since != 0 ) throw new Exception( "Invalid log snapshot." );
		}
		if ( root.ContainsKey( "around" ) ) AroundTicks = SuperuserJson.Long( root, "around", "request" );
		if ( root.ContainsKey( "expanded" ) )
		{
			var keys = root["expanded"] as JsonArray;
			if ( keys is null || keys.Count > MostExpanded ) throw new Exception( "Invalid expanded log groups." );
			for ( int i = 0; i < keys.Count; i++ )
			{
				var key = keys[i].GetValue<string>();
				if ( string.IsNullOrEmpty( key ) || key.Length > 128 || Expanded.Contains( key ) ) throw new Exception( "Invalid log group." );
				Expanded.Add( key );
			}
		}
		if ( Player != "" && !SuperuserSteamId.IsValid( Player ) ) throw new Exception( "A player needs a Steam ID." );
		if ( Category != "" && Category != "anticheat" && Category != "punishments" && Category != "admin" && Category != "failed" )
			throw new Exception( "Unknown category." );
		if ( AroundTicks < 0 || AroundTicks > DateTime.MaxValue.Ticks || (AroundTicks != 0 && List != "all") )
			throw new Exception( "The time window needs a valid UTC time and all logs." );
	}

	void Common( JsonObject root )
	{
		var id = SuperuserJson.Long( root, "id", "request" );
		var page = SuperuserJson.Long( root, "page", "request" );
		if ( id < 1 || id > MaximumId || page < 0 || page > MaximumPage ) throw new Exception( "The id or page is out of range." );
		Id = (int)id;
		Page = (int)page;
	}

	// Trimmed, without control characters
	static string Text( JsonObject root, string name ) => LimitedText( root, name, MaximumText );

	static string LimitedText( JsonObject root, string name, int maximum )
	{
		var text = SuperuserJson.Text( root, name, maximum, "request" );
		for ( var i = 0; i < text.Length; i++ )
			if ( char.IsControl( text[i] ) ) throw new Exception( $"'{name}' holds a control character." );
		return text.Trim();
	}
}
