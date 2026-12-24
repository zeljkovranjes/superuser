/// <summary>
/// The menu's real data: the host's. On every machine it says hello to the host once per host (the host enlists
/// anyone made staff later itself); the
/// host answers only staff, pushing what they may see as it changes, and the version of every paged list. Requests
/// the menu queues go to the host as commands (answered to the menu, not the chat box); pages screens ask for go one
/// at a time, the next page fetched ahead once; a list whose version moved is fetched again only where screens still
/// show it. Losing staff access wipes everything held.
/// </summary>
public sealed class SuperuserMenuHostFeed : SuperuserMenuFeed
{
	const int MostAsked = 64;
	const int MostMessages = 64;

	const float AnswerSeconds = 5f;
	// Another server answers with its next check-in; what is on its way is kept by the network, not lost
	const float RemoteAnswerSeconds = 180f;
	const float HereSeconds = 10f;
	const float ReadSeconds = 20f;

	/// <summary>The other server this feed fills a menu from; null for the host.</summary>
	public SUNetContext Remote { get; set; }

	/// <summary>The host's messages about other servers' panels, for the feed of the one shown.</summary>
	public List<string> Incoming { get; private set; } = new List<string>();
	float _hereAt = -100f;
	string _hereSections = "";
	bool _wasOffline;
	float _readAt = -1f;

	Guid _hostId;
	bool _hello;
	List<float> _askedTimes = new List<float>();
	int _nextId = 1;
	List<int> _askedIds = new List<int>();
	List<SuperuserMenuPage> _askedPages = new List<SuperuserMenuPage>();
	List<string> _commandIds = new List<string>();
	List<int> _commandRequests = new List<int>();
	Dictionary<string, int> _versions = new Dictionary<string, int>();
	List<int> _logIds = new List<int>();
	List<SuperuserMenuLogPage> _logPages = new List<SuperuserMenuLogPage>();
	HashSet<string> _prefetched = new HashSet<string>();

	public override void Update( object data )
	{
		var menu = data as SuperuserMenuData;
		if ( menu is null ) return;
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is null ) return;
		if ( Remote is not null )
		{
			UpdateRemote( menu, host );
			return;
		}
		if ( !_hello || !_hostId.Equals( host.Id ) )
		{
			if ( _hello )
			{
				// Permissions, views, snapshots and pending request ids belong to one host.
				menu.Forget();
				_versions.Clear();
				_askedIds.Clear();
				_askedTimes.Clear();
				_askedPages.Clear();
				_commandIds.Clear();
				_commandRequests.Clear();
				_prefetched.Clear();
				_logIds.Clear();
				_logPages.Clear();
			}
			_hello = true;
			_hostId = host.Id;
			Send( host, "{\"op\":\"hello\"}" );
		}

		Receive( menu, host );
		Ask( menu, host );
		Fetch( menu, host );
		FetchLogs( menu, host );
	}

	// ---- Another server, through the host this player is on

	void UpdateRemote( SuperuserMenuData menu, SuperuserHost host )
	{
		var messages = Incoming.ToList();
		Incoming.Clear();
		foreach ( var text in messages ) FromRemote( menu, text );
		if ( Remote.Refused != "" ) return;
		var sections = Remote.Sections + (_readAt >= 0f && !SettingsOpen() ? ",settings" : "");
		if ( !_hello )
		{
			_hello = true;
			_hereAt = RealTime.Now;
			_hereSections = sections;
			var open = About( "open" );
			open["server"] = JsonValue.Create( Remote.Server );
			open["sections"] = JsonValue.Create( sections );
			Send( host, open.ToJsonString() );
		}
		else if ( _hereSections != sections || RealTime.Now - _hereAt > HereSeconds )
		{
			_hereAt = RealTime.Now;
			_hereSections = sections;
			var here = About( "here" );
			here["sections"] = JsonValue.Create( sections );
			Send( host, here.ToJsonString() );
		}
		// Back again: everything is read anew before anyone acts on it
		var offline = Remote.Offline;
		if ( _wasOffline && !offline )
		{
			menu.ForgetPages( "" );
			menu.ForgetLogs();
			Pass( host, "{\"op\":\"hello\"}" );
		}
		_wasOffline = offline;
		AskRemote( menu, host );
		if ( offline )
		{
			// Lists that never came say so instead of loading for ever. They are asked for again once it is back
			foreach ( var page in menu.Pages().ToList() )
			{
				if ( page.State != "pending" ) continue;
				page.Sent = true;
				page.State = "failed";
				page.Problem = SuperuserLocale.Text( "The server went offline before this was loaded." );
				page.Retries = 99;
				menu.Answered( page );
			}
			return;
		}
		Fetch( menu, host );
		FetchLogs( menu, host );
	}

	JsonObject About( string act )
	{
		var json = new JsonObject();
		json["op"] = JsonValue.Create( "remote" );
		json["act"] = JsonValue.Create( act );
		json["view"] = JsonValue.Create( Remote.View );
		return json;
	}

	// One of the menu's own messages, wrapped for the server shown
	void Pass( SuperuserHost host, string body )
	{
		if ( Remote is null )
		{
			Send( host, body );
			return;
		}
		var ask = About( "ask" );
		ask["body"] = JsonValue.Create( body );
		Send( host, ask.ToJsonString() );
	}

	void FromRemote( SuperuserMenuData menu, string text )
	{
		var json = SuperuserRemoteReply.Parse( text );
		// An answer for a panel that was closed or switched away from
		if ( json is null || SUNetJson.Text( json, "view" ) != Remote.View ) return;
		if ( json.ContainsKey( "refused" ) )
		{
			Remote.Refused = SUNetJson.Text( json, "refused" );
			menu.Changed();
			return;
		}
		if ( json.ContainsKey( "live" ) )
		{
			menu.Changed();
			return;
		}
		if ( json.ContainsKey( "request" ) )
		{
			menu.Answer( (int)SUNetJson.Long( json, "request" ), SUNetJson.Flag( json, "ok" ), SUNetJson.Text( json, "text" ) );
			return;
		}
		Remote.Heard();
		Message( menu, SUNetJson.Text( json, "body" ) );
	}

	// Commands go to the queue of the server shown. Settings saved together go as one command with the values seen
	void AskRemote( SuperuserMenuData menu, SuperuserHost host )
	{
		var lines = new JsonArray();
		var seen = new JsonArray();
		var first = 0;
		var requests = menu.Requests();
		for ( int i = 0; i < requests.Count; i++ )
		{
			var request = requests[i];
			if ( request.Sent ) continue;
			var name = request.Command.Split( ' ' )[0].ToLowerInvariant();
			var why = Remote.Why( name );
			if ( why != "" )
			{
				request.Sent = true;
				menu.Answer( request.Request, false, why == SUNetRemoteRules.NotRemote || why == SUNetRemoteRules.LocalOnly ? $"/{name}: {why}." : why );
				continue;
			}
			var setting = name == "set" || name == "reset";
			if ( first != 0 && !setting ) break;
			if ( setting && first == 0 && Reading( menu, host ) )
			{
				if ( RealTime.Now - _readAt < ReadSeconds ) break;
				_readAt = -1f;
				request.Sent = true;
				menu.Answer( request.Request, false, SuperuserLocale.Text( "The setting's value now couldn't be read. Nothing was sent." ) );
				continue;
			}
			request.Sent = true;
			lines.Add( JsonValue.Create( request.Command ) );
			seen.Add( JsonValue.Create( setting ? Seen( menu, request.Command ) : "" ) );
			if ( first == 0 ) first = request.Request;
			else _together[request.Request] = first;
			if ( !setting || lines.Count >= SUNetRemoteRules.MostSettings ) break;
		}
		foreach ( var other in _together.Keys.ToList() )
		{
			var leader = menu.Result( _together[other] );
			if ( leader is not null && leader.State == "pending" ) continue;
			menu.Answer( other, leader is not null && leader.State == "ok", leader is null ? "" : leader.Text );
			_together.Remove( other );
		}
		if ( first == 0 ) return;
		_readAt = -1f;
		var json = About( "run" );
		json["id"] = JsonValue.Create( first );
		json["lines"] = lines;
		json["seen"] = seen;
		Send( host, json.ToJsonString() );
	}

	// Whether the other server keeps the settings up to date in this menu
	bool SettingsOpen() => Remote.Sections == "server" || Remote.Sections.Contains( "settings" );

	// A setting typed as a command while no open section shows the settings: their values now are fetched first
	bool Reading( SuperuserMenuData menu, SuperuserHost host )
	{
		if ( _readAt < 0f )
		{
			if ( SettingsOpen() && menu.Settings().Count > 0 ) return false;
			_readAt = RealTime.Now;
			menu.ClearSettings();
			Pass( host, "{\"op\":\"hello\"}" );
			return true;
		}
		return menu.Settings().Count == 0;
	}

	Dictionary<int, int> _together = new Dictionary<int, int>();

	// The value of the setting as this menu shows it (or one rank's own value): the other server refuses when it changed
	static string Seen( SuperuserMenuData menu, string command )
	{
		var line = SuperuserTokenizer.Tokenize( command );
		if ( !line.IsSuccess || line.Tokens.Count < 2 ) return "";
		var rank = line.Tokens.IndexOf( SuperuserSettingActions.RankFlag );
		foreach ( var setting in menu.Settings() )
		{
			if ( setting.Key != line.Tokens[1].ToLowerInvariant() ) continue;
			return rank > 0 && rank + 1 < line.Tokens.Count ? setting.Override( line.Tokens[rank + 1] ) ?? "" : setting.Value;
		}
		return "";
	}

	/// <summary>This panel is left: the other server stops sending.</summary>
	public void Leave()
	{
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( host is not null && Remote is not null && _hello && Remote.Refused == "" ) Send( host, About( "close" ).ToJsonString() );
	}

	// ---- To the host

	void Send( SuperuserHost host, string json )
	{
		if ( Connection.Local is null ) return;
		if ( host.State is not null ) host.State.Menu.Ask( host.State, host, Connection.Local, json );
		else host.MenuAsk( json );
	}

	// Commands go as the command bar's do, under ids whose answers come back to the menu
	void Ask( SuperuserMenuData menu, SuperuserHost host )
	{
		var requests = menu.Requests();
		for ( int i = 0; i < requests.Count; i++ )
		{
			var request = requests[i];
			if ( request.Sent ) continue;
			request.Sent = true;
			if ( host.State is not null )
			{
				var result = SuperuserCommandRunner.Run( host.State, host, Connection.Local, request.Command );
				if ( result.Outcome == "success" ) request.Undo = result.Undo;
				request.Listing = result.Listing;
				menu.Answer( request.Request, result.Outcome == "success", result.Message );
				break;
			}

			var id = Guid.NewGuid().ToString();
			var wire = SuperuserRequest.Write( id, request.Command );
			if ( wire.Length > SuperuserRequest.MaximumLength )
			{
				menu.Answer( request.Request, false, SuperuserLocale.Text( "That command is too long." ) );
				continue;
			}
			host.Client.Quiet( id );
			_commandIds.Add( id );
			_commandRequests.Add( request.Request );
			if ( _commandIds.Count > MostAsked )
			{
				_commandIds.RemoveAt( 0 );
				_commandRequests.RemoveAt( 0 );
			}

			host.Ask( wire );
		}
	}

	// Pages screens asked for (and the next one after each, once)
	void Fetch( SuperuserMenuData menu, SuperuserHost host )
	{
		Expire();
		var pages = menu.Pages();
		for ( int i = 0; i < pages.Count; i++ )
		{
			var page = pages[i];
			if ( page.Sent ) continue;
			page.Sent = true;
			string list = page.Query.List;
			if ( list == "commands" )
			{
				SuperuserMenuCommandPages.Fill( menu, page );
				menu.Answered( page );
				continue;
			}

			var id = _nextId++;
			_askedIds.Add( id );
			_askedPages.Add( page );
			_askedTimes.Add( RealTime.Now );
			if ( _askedIds.Count > MostAsked ) Unask( 0 );

			Pass( host, PageJson( id, page.Query ) );
		}
	}

	// Log pages the Logs section asked for, each once (the data asks again for one that failed or got no answer)
	void FetchLogs( SuperuserMenuData menu, SuperuserHost host )
	{
		var pages = menu.LogPages();
		for ( int i = 0; i < pages.Count; i++ )
		{
			var page = pages[i];
			if ( page.State != "pending" || _logPages.IndexOf( page ) >= 0 ) continue;
			var id = _nextId++;
			var json = LogJson( id, page.Query );
			if ( json.Length > SuperuserMenuRequest.MaximumLength )
			{
				page.State = "failed";
				page.Problem = "These filters are too long. Shorten the search or names.";
				menu.LogAnswered( page );
				continue;
			}
			_logIds.Add( id );
			_logPages.Add( page );
			if ( _logIds.Count > MostAsked )
			{
				_logIds.RemoveAt( 0 );
				_logPages.RemoveAt( 0 );
			}

			Pass( host, json );
		}
	}

	static string LogJson( int id, SuperuserMenuLogQuery query )
	{
		var json = new JsonObject();
		json["op"] = JsonValue.Create( "log" );
		json["id"] = JsonValue.Create( id );
		json["kind"] = JsonValue.Create( query.Kind );
		json["search"] = JsonValue.Create( query.Search );
		json["player"] = JsonValue.Create( query.Player );
		json["category"] = JsonValue.Create( query.Category );
		if ( query.Stream != "" ) json["stream"] = JsonValue.Create( query.Stream );
		if ( query.Since != 0 ) json["since"] = JsonValue.Create( query.Since );
		if ( query.Through != 0 ) json["through"] = JsonValue.Create( query.Through );
		json["around"] = JsonValue.Create( query.AroundTicks );
		if ( query.Expanded.Count > 0 )
		{
			var expanded = new JsonArray();
			foreach ( var key in query.Expanded ) expanded.Add( JsonValue.Create( key ) );
			json["expanded"] = expanded;
		}
		json["command"] = JsonValue.Create( query.Command );
		json["actor"] = JsonValue.Create( query.Actor );
		json["target"] = JsonValue.Create( query.Target );
		json["outcome"] = JsonValue.Create( query.Outcome );
		json["page"] = JsonValue.Create( query.Page );
		return json.ToJsonString();
	}

	// A page whose answer didn't come (lost, or the host was busy) is asked for again
	void Expire()
	{
		for ( int i = _askedIds.Count - 1; i >= 0; i-- )
		{
			if ( RealTime.Now - _askedTimes[i] < (Remote is null ? AnswerSeconds : RemoteAnswerSeconds) ) continue;
			_askedPages[i].Sent = false;
			Unask( i );
		}
	}

	void Unask( int index )
	{
		_askedIds.RemoveAt( index );
		_askedPages.RemoveAt( index );
		_askedTimes.RemoveAt( index );
	}

	static string PageJson( int id, SuperuserMenuQuery query )
	{
		var json = new JsonObject();
		json["op"] = JsonValue.Create( "page" );
		json["id"] = JsonValue.Create( id );
		json["list"] = JsonValue.Create( query.List );
		json["key"] = JsonValue.Create( query.Key );
		json["search"] = JsonValue.Create( query.Search );
		json["page"] = JsonValue.Create( query.Page );
		return json.ToJsonString();
	}

	// ---- From the host

	void Receive( SuperuserMenuData menu, SuperuserHost host )
	{
		foreach ( var json in host.Client.TakeMenuAnswers() ) Answered( menu, json );
		var messages = host.Client.TakeMenu();
		for ( int i = 0; i < messages.Count && i < MostMessages; i++ )
		{
			if ( messages[i].StartsWith( "{\"op\":\"remote\"" ) ) Incoming.Add( messages[i] );
			else Message( menu, messages[i] );
		}
		while ( Incoming.Count > MostMessages * 4 ) Incoming.RemoveAt( 0 );
	}

	void Message( SuperuserMenuData menu, string text )
	{
		try
		{
			var message = SuperuserJson.Parse( text );
			string op = SuperuserMenuHostRows.Text( message, "op" );
			if ( op == "state" ) SuperuserMenuHostState.Apply( menu, message, _versions );
			else if ( op == "page" ) Paged( menu, message );
			else if ( op == "log" ) LogPaged( menu, message );
		}
		catch ( Exception e )
		{
			Log.Warning( "Superuser: menu data from the host couldn't be read: " + e.Message );
		}
	}

	void Answered( SuperuserMenuData menu, string json )
	{
		try
		{
			var answer = SuperuserJson.Parse( json );
			var index = _commandIds.IndexOf( SuperuserMenuHostRows.Text( answer, "id" ) );
			if ( index < 0 ) return;
			var result = menu.Result( _commandRequests[index] );
			if ( result is not null )
			{
				result.Undo = SuperuserMenuHostRows.Text( answer, "undo" );
				result.Listing = answer["listing"] as JsonObject;
			}
			menu.Answer( _commandRequests[index], SuperuserMenuHostRows.Text( answer, "outcome" ) == "success", SuperuserMenuHostRows.Text( answer, "text" ) );
			_commandIds.RemoveAt( index );
			_commandRequests.RemoveAt( index );
		}
		catch ( Exception e )
		{
			Log.Warning( "Superuser: an answer to the menu couldn't be read: " + e.Message );
		}
	}

	void Paged( SuperuserMenuData menu, JsonObject answer )
	{
		var index = _askedIds.IndexOf( SuperuserMenuHostRows.Int( answer, "id" ) );
		if ( index < 0 ) return;
		var page = _askedPages[index];
		Unask( index );
		if ( menu.Pages().IndexOf( page ) < 0 ) return;
		SuperuserMenuHostPages.Fill( page, answer );
		menu.Answered( page );
		Prefetch( menu, page );
	}

	void LogPaged( SuperuserMenuData menu, JsonObject answer )
	{
		var index = _logIds.IndexOf( SuperuserMenuHostRows.Int( answer, "id" ) );
		if ( index < 0 ) return;
		var page = _logPages[index];
		_logIds.RemoveAt( index );
		_logPages.RemoveAt( index );
		if ( menu.LogPages().IndexOf( page ) < 0 ) return;
		SuperuserMenuHostRows.LogPage( page, answer );
		menu.LogAnswered( page );
	}

	// The next page of what a screen shows comes ahead of time, once (a prefetched page doesn't fetch another)
	void Prefetch( SuperuserMenuData menu, SuperuserMenuPage page )
	{
		var query = page.Query;
		if ( query.List == "canticheat.clip" || Remote is not null ) return;
		var key = query.List + "|" + query.Key + "|" + query.Search + "|" + query.Page;
		if ( page.State != "ok" || query.Page + 1 >= page.Pages || _prefetched.Contains( key ) ) return;
		var next = new SuperuserMenuQuery();
		next.CopyFrom( query );
		next.Page = query.Page + 1;
		if ( _prefetched.Count > MostAsked ) _prefetched.Clear();
		_prefetched.Add( query.List + "|" + query.Key + "|" + query.Search + "|" + next.Page );
		menu.Page( next );
	}
}
