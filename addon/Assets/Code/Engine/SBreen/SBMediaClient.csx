/// <summary>The UI never sees a service key, fetches an unverified origin, or chooses who receives a search result.</summary>
public sealed class SBMediaClient
{
	public const int MaxReply = 16384;
	public const string RequestPrefix = "chat.media:";
	const int Outstanding = 8;
	const string Unavailable = "GIF search is unavailable. You can still paste an allowed image link.";
	static readonly SuperuserRemoteNativeText Text = new SuperuserRemoteNativeText();
	SBRegistryHost _service;
	SuperuserRateLimiter _requests = new SuperuserRateLimiter( 4, 2 );
	SuperuserRateLimiter _total = new SuperuserRateLimiter( 12, 5 );
	Dictionary<SuperuserRemoteRequest, Connection> _to = new Dictionary<SuperuserRemoteRequest, Connection>();
	Dictionary<SuperuserRemoteRequest, JsonObject> _results = new Dictionary<SuperuserRemoteRequest, JsonObject>();
	float _idle;

	public static bool Allowed( string url, SBChatLayout layout ) => SBMediaPolicy.Allowed( url, layout );

	public static string Url( string url, SBChatLayout layout )
	{
		var path = SBMediaPolicy.Path( url, layout, Text );
		return path == "" ? "" : SBRegistryHost.DefaultUrl + path;
	}

	public static void Search( string provider, string query )
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null || Connection.Local is null ) return;
		if ( host.State is not null && host.State.IsReady ) host.Chatbox.Search( host, Connection.Local, provider, query ?? "" );
		else host.MenuAsk( RequestPrefix + provider + ":" + query );
	}

	public static void Receive( SuperuserHost host, Connection caller, string request )
	{
		var start = RequestPrefix.Length;
		if ( request.Length < start + 6 || request.Length > start + 6 + SBMediaPolicy.QueryLimit || request[start + 5] != ':' ) return;
		host.Chatbox.Search( host, caller, request.Substring( start, 5 ), request.Substring( start + 6 ) );
	}

	public void Forget( string key ) => _requests.Forget( key );

	public void Stop()
	{
		_service?.Link.Clear();
		_service = null;
		_to.Clear();
		_results.Clear();
	}

	public void SearchFor( SuperuserHost host, Connection caller, SBChatLayout layout, string provider, string query )
	{
		if ( (provider != "tenor" && provider != "giphy") || query is null || query.Length > SBMediaPolicy.QueryLimit ) return;
		var player = SuperuserHostState.PlayerId( caller );
		if ( player is null || !_requests.Allow( caller.Id.ToString(), RealTime.Now, 1 ) ) return;
		query = SBChatText.Clean( query, SBMediaPolicy.QueryLimit ).Trim();
		var result = new JsonObject();
		result["provider"] = JsonValue.Create( provider );
		result["query"] = JsonValue.Create( query );
		result["items"] = new JsonArray();
		if ( _to.Count >= Outstanding || !_total.Allow( "search", RealTime.Now, 1 ) )
		{
			Reply( host, caller, result, "Search is busy. Try again in a moment." );
			return;
		}
		if ( host.Chatbox.Blocked( host, caller ) ) return;
		if ( _service is null )
		{
			try { _service = SBRegistryHost.Transport(); }
			catch ( Exception ) { Reply( host, caller, result, Unavailable ); return; }
		}
		var request = new SuperuserRemoteRequest { Op = "media-search", Query = "provider=" + provider
			+ "&q=" + Text.Text64( query ) + "&mb=" + layout.MediaMB + "&player=" + SBRegistryWire.Hash( Text, _service.Selector + ":" + player ) + "&a=" + _service.Selector };
		_to[request] = caller;
		_results[request] = result;
		_service.Link.Send( request );
	}

	public void Tick( SuperuserHost host )
	{
		if ( _service is null ) return;
		if ( _to.Count == 0 )
		{
			if ( RealTime.Now > _idle ) Stop();
			return;
		}
		var link = _service.Link;
		link.Tick( RealTime.Now );
		for ( var response = link.Next(); response is not null; response = link.Next() )
		{
			var caller = _to[response];
			var result = _results[response];
			_to.Remove( response );
			_results.Remove( response );
			_idle = RealTime.Now + 30f;
			var id = SuperuserHostState.PlayerId( caller );
			if ( id is null || host.State.FindPlayer( id ) != caller ) continue;
			var error = Unavailable;
			if ( !string.IsNullOrEmpty( response.Answer ) && response.Answer.Length <= MaxReply )
			{
				try
				{
					var body = SuperuserJson.Parse( response.Answer );
					var items = SuperuserJson.Array( body, "items", SBMediaPolicy.Results, "search" );
					var safe = new JsonArray();
					for ( int i = 0; i < items.Count; i++ )
					{
						var item = SuperuserJson.Item( items, i, "search" );
						var url = SuperuserJson.Text( item, "url", SBMediaPolicy.MaxUrl, "search" );
						if ( !host.Chatbox.AllowsMedia( url ) ) continue;
						var row = new JsonObject();
						row["url"] = JsonValue.Create( url );
						row["title"] = JsonValue.Create( SBChatText.Clean( SuperuserJson.Text( item, "title", 96, "search" ), 96 ) );
						safe.Add( row );
					}
					error = SBChatText.Clean( SuperuserJson.Text( body, "error", 160, "search" ), 160 );
					result["items"] = safe;
				}
				catch ( Exception ) { error = Unavailable; }
			}
			Reply( host, caller, result, error );
		}
	}

	static void Reply( SuperuserHost host, Connection caller, JsonObject result, string error )
	{
		result["error"] = JsonValue.Create( error );
		var json = result.ToJsonString();
		if ( json.Length > MaxReply )
		{
			result["items"] = new JsonArray();
			result["error"] = JsonValue.Create( Unavailable );
			json = result.ToJsonString();
		}
		using ( Rpc.FilterInclude( caller ) ) host.ChatChannels( json );
	}
}
