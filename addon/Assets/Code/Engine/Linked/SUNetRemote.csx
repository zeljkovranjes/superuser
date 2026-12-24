/// <summary>
/// Managing linked servers from each other, on the host. As the server someone looks from: their views, their commands and the
/// Steam pages those need. As the server looked at: the panels it feeds and the commands it runs (<see cref="SUNetActions"/>).
/// What a staff member may do is decided three times: here for a clear answer, by the backend from the person who signed in,
/// and by the target with their rank there.
/// </summary>
public sealed class SUNetRemote
{
	const double LookSeconds = 25.0;
	const double SignInSeconds = 300.0;
	const double KeptSeconds = 120.0;
	const double DoneSeconds = 12.0;
	const int MostViews = 8;
	const int MostOrders = 40;

	Dictionary<string, SUNetView> _views = new Dictionary<string, SUNetView>();
	Dictionary<string, SUNetPanel> _panels = new Dictionary<string, SUNetPanel>();
	List<SUNetOrder> _orders = new List<SUNetOrder>();
	Dictionary<string, double> _lists = new Dictionary<string, double>();
	// Inbox rows as the backend sent them: open sessions started here, and for the network owner every session and command
	JsonArray _sessions = new JsonArray();
	JsonArray _allSessions = new JsonArray();
	JsonArray _allCommands = new JsonArray();
	SUNetActions _actions = new SUNetActions();
	string _details = "";
	double _detailsAt;
	// Panels left while a command of theirs was open: the sign-in ends once it is done
	List<string> _left = new List<string>();

	/// <summary>While it is set, menu parts and lists are being made for someone on another server: nobody who vanished, no owner settings.</summary>
	public bool ForOthers { get; private set; }

	/// <summary>A command confirmed on the backend's page is running: it isn't sent there again.</summary>
	public bool Confirmed { get; set; }

	public SUNetActions Actions => _actions;
	public int PanelCount => _panels.Count;

	// ---- Who may

	static bool Holds( SuperuserHostState state, string steamId, string server, string permission )
	{
		var book = state.Network.Book;
		if ( steamId is null || !state.Network.IsLinked ) return false;
		if ( steamId == book.Rules.Owner ) return true;
		var staff = book.Staff( steamId );
		return staff is not null && (server == "" ? staff.Rank != "" : staff.Counts( server )) && book.Rules.Holds( staff.Rank, permission );
	}

	/// <summary>Whether they may look at some linked server.</summary>
	public bool MayView( SuperuserHostState state, string steamId ) => Holds( state, steamId, "", SuperuserPermissions.RemoteView );

	/// <summary>Whether a player's network rank holds a permission on this server.</summary>
	public static bool HoldsHere( SuperuserHostState state, string steamId, string permission ) => Holds( state, steamId, state.Network.Here, permission );

	// ---- Each frame

	public void Update( SuperuserHostState state, SuperuserHost host )
	{
		var now = RealTime.NowDouble;
		var sync = state.Network.Sync;
		if ( sync.LiveAnswer is JsonObject live )
		{
			sync.LiveAnswer = null;
			TakeLive( state, host, live, now );
		}
		if ( sync.Inbox is JsonObject inbox )
		{
			sync.Inbox = null;
			TakeInbox( state, host, inbox, now - sync.InboxSent );
		}
		if ( _orders.Count > 0 ) Orders( state, host, now );
		for ( var i = _left.Count - 1; i >= 0; i-- ) Leave( state, i );
		foreach ( var id in _views.Keys.ToList() )
			if ( state.FindPlayer( _views[id].SteamId ) is null ) Close( state, id );
		_actions.Update( state, host );
		sync.Watched = _panels.Count > 0;
		if ( _panels.Count > 0 ) Feed( state, host, now );
	}

	void Feed( SuperuserHostState state, SuperuserHost host, double now )
	{
		var sync = state.Network.Sync;
		var on = SUNetSettings.On( state, SUNetSettings.Remote ) && sync.Online;
		if ( !on ) return;
		var pause = Math.Clamp( sync.PollMs / 4000.0, 1.0, 5.0 );
		ForOthers = true;
		try
		{
			foreach ( var panel in _panels.Values ) panel.Push( state, host, sync.Carry, now, pause );
			if ( now >= _detailsAt && _panels.Values.Any( panel => panel.Sections == "inspect" ) )
			{
				_detailsAt = now + pause * 2.0;
				var details = SUNetActions.Details( state, host );
				if ( details != _details ) sync.Carry.Details( details );
				_details = details;
			}
		}
		finally
		{
			ForOthers = false;
		}
	}

	// ---- Looking at another server

	/// <summary>What people here look at, for the sync: "-" for nothing.</summary>
	public string Looking( SuperuserHostState state )
	{
		var now = RealTime.NowDouble;
		var viewer = "";
		foreach ( var steamId in _lists.Keys.ToList() )
		{
			if ( now - _lists[steamId] > LookSeconds || state.FindPlayer( steamId ) is null ) _lists.Remove( steamId );
			// The network owner's answer holds more: every open session and command
			else if ( viewer == "" || steamId == state.Network.Book.Rules.Owner ) viewer = steamId;
		}
		var looks = new JsonArray();
		foreach ( var view in _views.Values )
		{
			if ( now - view.SeenAt > LookSeconds || looks.Count >= MostViews ) continue;
			var look = new JsonArray();
			look.Add( JsonValue.Create( view.Id ) );
			look.Add( JsonValue.Create( view.Server ) );
			look.Add( JsonValue.Create( view.SteamId ) );
			look.Add( JsonValue.Create( view.Got ) );
			look.Add( JsonValue.Create( view.Sections ) );
			looks.Add( look );
		}
		if ( viewer == "" && looks.Count == 0 ) return "-";
		var json = new JsonObject();
		json["list"] = JsonValue.Create( viewer );
		if ( looks.Count > 0 ) json["looks"] = looks;
		return json.ToJsonString();
	}

	/// <summary>Whether someone here looks at another server or the server list now.</summary>
	public bool IsLooking => _views.Count > 0 || _lists.Count > 0;

	/// <summary>A message of a staff member's menu ({"op":"remote", …}) on this server.</summary>
	public void Ask( SuperuserHostState state, SuperuserHost host, Connection caller, string steamId, JsonObject message )
	{
		var act = SUNetJson.Text( message, "act" );
		var now = RealTime.NowDouble;
		if ( !state.Network.IsLinked || !MayView( state, steamId ) && !state.Has( steamId, SuperuserPermissions.NetworkManage ) ) return;
		if ( act == "list" )
		{
			if ( !_lists.ContainsKey( steamId ) ) state.Network.Sync.SyncNow();
			_lists[steamId] = now;
			return;
		}
		if ( act == "cancel" )
		{
			Cancel( state, steamId, SUNetJson.Text( message, "id" ) );
			return;
		}
		if ( act == "end" )
		{
			EndSession( state, host, caller, steamId, SUNetJson.Text( message, "id" ) );
			return;
		}
		var id = SUNetJson.Text( message, "view" );
		if ( !SuperuserRemoteConfig.IsId( id ) ) return;
		if ( act == "open" )
		{
			Open( state, host, caller, steamId, id, SUNetJson.Text( message, "server" ), Sections( message ), now );
			return;
		}
		if ( !_views.ContainsKey( id ) || _views[id].SteamId != steamId ) return;
		var view = _views[id];
		if ( act == "close" )
		{
			Close( state, id );
			_left.Add( steamId + ":" + view.Server );
		}
		else if ( act == "here" )
		{
			var sections = Sections( message );
			var changed = sections != view.Sections || now - view.SeenAt > LookSeconds;
			view.Sections = sections;
			view.SeenAt = now;
			// The first of a while, or another section: don't wait for the next turn
			if ( changed ) state.Network.Sync.SyncNow();
		}
		else if ( act == "ask" ) PassOn( state, host, caller, view, SUNetJson.Text( message, "body" ) );
		else if ( act == "run" ) Run( state, host, caller, view, message );
	}

	static string Sections( JsonObject message )
	{
		var sections = SUNetJson.Text( message, "sections" );
		if ( sections.Length > 200 ) return "";
		foreach ( var character in sections )
			if ( !(character >= 'a' && character <= 'z') && character != ',' ) return "";
		return sections;
	}

	void Open( SuperuserHostState state, SuperuserHost host, Connection caller, string steamId, string id, string serverId, string sections, double now )
	{
		var server = state.Network.Book.Server( serverId );
		var why = server is null || !server.Active ? "This server isn't in the network any more."
			: server.Id == state.Network.Here ? "You are on this server."
			: !Holds( state, steamId, serverId, SuperuserPermissions.RemoteView ) ? $"Your network rank can't look at {server.Name}."
			: !server.Remote ? $"Remote management is off on {server.Name}." : "";
		// One panel and one quick look per person
		foreach ( var old in _views.Keys.ToList() )
			if ( _views[old].SteamId == steamId && (_views[old].Sections == "inspect") == (sections == "inspect") ) Close( state, old );
		if ( why == "" && _views.Count >= MostViews ) why = "Too many people look at other servers from here now. Try again in a moment.";
		if ( why != "" )
		{
			Tell( host, caller, id, "refused", why );
			return;
		}
		_views[id] = new SUNetView { Id = id, SteamId = steamId, Server = serverId, Sections = sections, SeenAt = now };
		state.Network.Sync.SyncNow();
	}

	void Close( SuperuserHostState state, string id )
	{
		_views.Remove( id );
		state.Network.Sync.Carry.Forget( id );
		if ( state.Network.IsLinked ) state.Network.Sync.Carry.Closed( id );
	}

	// Leaving a panel ends the sign-in that belonged to it, after its last command
	void Leave( SuperuserHostState state, int index )
	{
		var parts = _left[index].Split( ':' );
		foreach ( var view in _views.Values )
			if ( view.SteamId == parts[0] && view.Server == parts[1] && view.Sections != "inspect" )
			{
				_left.RemoveAt( index );
				return;
			}
		foreach ( var order in _orders )
			if ( !order.Ended && order.SteamId == parts[0] && order.Server == parts[1] ) return;
		_left.RemoveAt( index );
		EndSessions( state, parts[0], parts[1] );
	}

	void EndSessions( SuperuserHostState state, string steamId, string server )
	{
		for ( var i = 0; i < _sessions.Count; i++ )
			if ( _sessions[i] is JsonObject session && SUNetJson.Text( session, "steam_id" ) == steamId && SUNetJson.Text( session, "target" ) == server )
				state.Network.Sync.Ask( "remote/end", "&c=" + SUNetJson.Text( session, "id" ), "remote:end" );
	}

	// One of the network owner's list, or their own. A session between two other servers needs the owner's confirmation page:
	// those servers can't know who asks here
	void EndSession( SuperuserHostState state, SuperuserHost host, Connection caller, string steamId, string id )
	{
		var owner = steamId == state.Network.Book.Rules.Owner;
		foreach ( var list in new JsonArray[] { _sessions, _allSessions } )
			for ( var i = 0; i < list.Count; i++ )
			{
				if ( list[i] is not JsonObject session || SUNetJson.Text( session, "id" ) != id ) continue;
				if ( !owner && SUNetJson.Text( session, "steam_id" ) != steamId ) return;
				if ( SUNetJson.Text( session, "origin" ) == state.Network.Here || SUNetJson.Text( session, "target" ) == state.Network.Here )
				{
					state.Network.Sync.Ask( "remote/end", "&c=" + id, "remote:end" );
					return;
				}
				var payload = new JsonObject();
				payload["session"] = JsonValue.Create( id );
				payload["name"] = JsonValue.Create( SUNetJson.Text( session, "name" ) );
				var asked = ForOwner( state, steamId, "end_session", payload );
				if ( asked.Outcome != "success" ) state.Notify( host, caller, asked.Message );
				return;
			}
	}

	// Pages go to the other server, except logs: the network's log is already here
	void PassOn( SuperuserHostState state, SuperuserHost host, Connection caller, SUNetView view, string body )
	{
		if ( body.Length > SuperuserMenuRequest.MaximumLength ) return;
		var request = SuperuserMenuRequest.Parse( body );
		if ( request is null ) return;
		if ( request.Op != "log" )
		{
			state.Network.Sync.Carry.Ask( view.Id, body );
			return;
		}
		var answer = state.Menu.Audit.AnswerNetwork( state, request, view.Server );
		answer["op"] = JsonValue.Create( "log" );
		answer["id"] = JsonValue.Create( request.Id );
		Mail( host, caller, view.Id, answer.ToJsonString() );
	}

	void Mail( SuperuserHost host, Connection to, string view, string body )
	{
		var json = new JsonObject();
		json["op"] = JsonValue.Create( "remote" );
		json["view"] = JsonValue.Create( view );
		json["body"] = JsonValue.Create( body );
		host.SendMenu( to, json.ToJsonString() );
	}

	void Tell( SuperuserHost host, Connection to, string view, string what, string text )
	{
		var json = new JsonObject();
		json["op"] = JsonValue.Create( "remote" );
		json["view"] = JsonValue.Create( view );
		json[what] = JsonValue.Create( text );
		host.SendMenu( to, json.ToJsonString() );
	}

	void TakeLive( SuperuserHostState state, SuperuserHost host, JsonObject answer, double now )
	{
		if ( SUNetJson.List( answer, "live" ) is JsonArray live )
		{
			state.Network.Book.TakeLive( live, now );
			if ( SUNetJson.List( answer, "sessions" ) is JsonArray sessions ) _allSessions = sessions;
			if ( SUNetJson.List( answer, "commands" ) is JsonArray commands ) _allCommands = commands;
		}
		if ( SUNetJson.List( answer, "looks" ) is not JsonArray looks ) return;
		for ( var i = 0; i < looks.Count; i++ )
		{
			if ( looks[i] is not JsonObject look ) continue;
			var id = SUNetJson.Text( look, "view" );
			if ( !_views.ContainsKey( id ) ) continue;
			var view = _views[id];
			var to = state.FindPlayer( view.SteamId );
			var refused = SUNetJson.Text( look, "refused" );
			if ( refused != view.Refused )
			{
				view.Refused = refused;
				Tell( host, to, id, "refused", refused );
			}
			if ( SuperuserRemoteReply.Field( look, "live" ) is JsonObject state2 )
			{
				state.Network.Book.Server( view.Server )?.ReadLive( state2, now );
				var text = state2.ToJsonString();
				if ( text != view.Live ) Tell( host, to, id, "live", text );
				view.Live = text;
			}
			if ( SUNetJson.List( look, "mail" ) is not JsonArray mail ) continue;
			for ( var m = 0; m < mail.Count; m++ )
			{
				if ( mail[m] is not JsonArray row || row.Count != 2 || SUNetJson.LongOf( row[0] ) <= view.Got ) continue;
				view.Got = SUNetJson.LongOf( row[0] );
				foreach ( var body in Bodies( SUNetJson.TextOf( row[1] ) ) ) Mail( host, to, id, body );
			}
		}
	}

	static List<string> Bodies( string text )
	{
		try
		{
			return SUNetJson.Texts( JsonNode.Parse( text ), 1000 );
		}
		catch ( Exception )
		{
			return new List<string>();
		}
	}

	// ---- What waits for this server

	void TakeInbox( SuperuserHostState state, SuperuserHost host, JsonObject inbox, double age )
	{
		_sessions = SUNetJson.List( inbox, "sessions" ) ?? new JsonArray();
		if ( SUNetJson.List( inbox, "sent" ) is JsonArray sent )
			for ( var i = 0; i < sent.Count; i++ )
				if ( sent[i] is JsonObject row ) Follow( state, row );

		var open = new HashSet<string>();
		if ( SUNetJson.List( inbox, "views" ) is JsonArray views )
			for ( var i = 0; i < views.Count; i++ )
			{
				if ( views[i] is not JsonObject row ) continue;
				var id = SUNetJson.Text( row, "view" );
				var steamId = SUNetJson.Text( row, "steam" );
				if ( !SUNetSettings.On( state, SUNetSettings.Remote ) || !HoldsHere( state, steamId, SuperuserPermissions.RemoteView ) ) continue;
				open.Add( id );
				if ( !_panels.ContainsKey( id ) )
				{
					_panels[id] = new SUNetPanel( id, steamId );
					_details = "";
					_detailsAt = 0.0;
				}
				var panel = _panels[id];
				panel.Sections = SUNetJson.Text( row, "sections" );
				if ( SUNetJson.List( row, "mail" ) is not JsonArray mail ) continue;
				for ( var m = 0; m < mail.Count; m++ )
				{
					if ( mail[m] is not JsonArray pair || pair.Count != 2 || SUNetJson.LongOf( pair[0] ) <= panel.Heard ) continue;
					panel.Heard = SUNetJson.LongOf( pair[0] );
					state.Network.Sync.Carry.Heard( id, panel.Heard );
					ForOthers = true;
					try
					{
						foreach ( var body in Bodies( SUNetJson.TextOf( pair[1] ) ) ) panel.Take( state, host, state.Network.Sync.Carry, body );
					}
					finally
					{
						ForOthers = false;
					}
				}
			}
		foreach ( var id in _panels.Keys.ToList() )
			if ( !open.Contains( id ) ) _panels.Remove( id );

		if ( SUNetJson.List( inbox, "run" ) is JsonArray run )
			for ( var i = 0; i < run.Count; i++ )
				if ( run[i] is JsonObject command ) _actions.Take( state, host, command, age );
		state.Menu.NetworkChanged();
	}

	/// <summary>The backend forgot a panel: nobody looks through it any more.</summary>
	public void Gone( string view ) => _panels.Remove( view );

	// ---- Commands for other servers

	void Run( SuperuserHostState state, SuperuserHost host, Connection caller, SUNetView view, JsonObject message )
	{
		var request = (int)SUNetJson.Long( message, "id" );
		var lines = SUNetJson.Texts( SuperuserRemoteReply.Field( message, "lines" ), SUNetRemoteRules.MostSettings );
		var seen = SUNetJson.Texts( SuperuserRemoteReply.Field( message, "seen" ), SUNetRemoteRules.MostSettings );
		var order = new SUNetOrder { Id = Guid.NewGuid().ToString( "N" ), SteamId = view.SteamId, View = view.Id, Server = view.Server };
		order.Name = caller.DisplayName;
		order.Requests.Add( request );
		var problem = SUNetRoute.Read( order, lines, seen );
		if ( problem != "" )
		{
			AnswerMenu( host, caller, view.Id, request, false, problem );
			return;
		}
		problem = Give( state, order );
		if ( problem != "" ) AnswerMenu( host, caller, view.Id, request, false, problem );
	}

	// "" when it is on its way
	string Give( SuperuserHostState state, SUNetOrder order )
	{
		var net = state.Network;
		var server = net.Book.Server( order.Server );
		if ( server is null || !server.Active ) return "This server isn't in the network any more.";
		if ( !net.Sync.Online ) return "The network can't be reached now. Nothing was sent.";
		order.ServerName = server.Name;
		order.Text = SUNetRemoteRules.Describe( order.Action, order.Payload );
		order.At = RealTime.NowDouble;
		if ( order.Server != net.Here )
		{
			var permission = order.Action == "restart_server" ? SuperuserPermissions.RemoteRestart : SuperuserPermissions.RemoteManage;
			if ( !Holds( state, order.SteamId, order.Server, permission ) ) return $"Your network rank can't do this on {server.Name} ({permission}).";
			var why = server.Why( order.Action );
			if ( why != "" ) return why;
			if ( server.LiveAt >= 0.0 && !server.Online ) return $"{server.Name} is offline. Nothing was sent.";
			order.State = Session( order.SteamId, order.Server ) == "" ? "signin" : "sending";
		}
		var open = 0;
		foreach ( var other in _orders )
			if ( !other.Ended && other.SteamId == order.SteamId ) open++;
		if ( open >= 10 ) return "Ten of your commands still wait. Cancel one or let them finish.";
		_orders.Add( order );
		if ( order.State == "signin" ) SignIn( state, order );
		else Send( state, order );
		state.Menu.NetworkChanged();
		return "";
	}

	string Session( string steamId, string server )
	{
		for ( var i = 0; i < _sessions.Count; i++ )
			if ( _sessions[i] is JsonObject session && SUNetJson.Text( session, "steam_id" ) == steamId && SUNetJson.Text( session, "target" ) == server ) return SUNetJson.Text( session, "id" );
		return "";
	}

	// One sign-in page for everything they gave meanwhile
	void SignIn( SuperuserHostState state, SUNetOrder order )
	{
		foreach ( var other in _orders )
			if ( other.Id != order.Id && other.State == "signin" && other.SteamId == order.SteamId && other.Server == order.Server )
			{
				order.Url = other.Url;
				order.Code = other.Code;
				return;
			}
		state.Network.Sync.Ask( "remote/open", "&to=" + order.Server + "&steam=" + order.SteamId + "&name=" + state.Network.Sync.Text64( order.Name, 100 ), "remote:open:" + order.Id );
	}

	void Send( SuperuserHostState state, SUNetOrder order )
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( order.Id );
		json["action"] = JsonValue.Create( order.Action );
		json["payload"] = order.Payload.DeepClone();
		if ( order.Server == state.Network.Here )
		{
			json["steam"] = JsonValue.Create( order.SteamId );
			json["name"] = JsonValue.Create( SuperuserAuditEntry.Brief( order.Name, 100 ) );
		}
		else
		{
			json["session"] = JsonValue.Create( Session( order.SteamId, order.Server ) );
			json["target"] = JsonValue.Create( order.Server );
		}
		order.State = "sending";
		order.Url = "";
		order.Code = "";
		if ( !state.Network.Sync.AskWith( "remote/queue", json, "remote:queue:" + order.Id ) ) End( state, order, "failed", "That is too much for one command. Change fewer settings at once." );
	}

	/// <summary>An answer of the backend to something asked here ("remote:…").</summary>
	public void Reply( SuperuserHostState state, SUNetReply reply )
	{
		var parts = reply.Tag.Split( ':' );
		if ( parts.Length < 3 ) return;
		SUNetOrder order = null;
		foreach ( var one in _orders )
			if ( one.Id == parts[2] ) order = one;
		if ( order is null || order.Ended ) return;
		if ( !reply.Ok )
		{
			var failed = reply.Error;
			if ( parts[1] == "queue" )
			{
				End( state, order, "failed", failed );
				return;
			}
			foreach ( var other in _orders )
				if ( !other.Ended && other.State == "signin" && other.SteamId == order.SteamId && other.Server == order.Server ) End( state, other, "failed", failed );
			return;
		}
		if ( parts[1] == "open" )
		{
			foreach ( var other in _orders )
			{
				if ( other.State != "signin" || other.SteamId != order.SteamId || other.Server != order.Server ) continue;
				other.Url = SUNetJson.Text( reply.Json, "url" );
				other.Code = SUNetJson.Text( reply.Json, "code" );
			}
			state.Network.Sync.SyncNow();
		}
		else if ( SuperuserRemoteReply.Field( reply.Json, "command" ) is JsonObject command )
		{
			Follow( state, command );
			if ( order.State == "waiting" ) order.Url = SUNetJson.Text( reply.Json, "url" );
		}
		state.Menu.NetworkChanged();
	}

	// Where a command given here stands, as the backend has it
	void Follow( SuperuserHostState state, JsonObject command )
	{
		var id = SUNetJson.Text( command, "id" );
		foreach ( var order in _orders )
		{
			if ( order.Id != id || order.Ended ) continue;
			var status = SUNetJson.Text( command, "status" );
			if ( status == "waiting" || status == "queued" || status == "running" )
			{
				if ( status != "waiting" ) order.Url = "";
				order.State = status;
				order.Message = SUNetJson.Text( command, "message" );
			}
			else End( state, order, status, SUNetJson.Text( command, "message" ) );
			return;
		}
	}

	void End( SuperuserHostState state, SUNetOrder order, string outcome, string message )
	{
		order.State = outcome;
		order.Message = message == "" ? outcome == "succeeded" ? "Done." : outcome == "expired" ? "The server didn't check in in time. Nothing was done." : outcome == "cancelled" ? "Cancelled." : "It failed." : message;
		order.EndedAt = RealTime.NowDouble;
		order.Url = "";
		order.Code = "";
		if ( order.Server != state.Network.Here )
			state.Audit( Guid.NewGuid().ToString(), SuperuserAuditStage.Outcome, order.SteamId, order.Name, "network", $"[{order.ServerName}] {order.Text}", null,
				outcome == "succeeded" ? "success" : outcome == "cancelled" ? "nochange" : "failed", order.Message );
		var to = state.FindPlayer( order.SteamId );
		var host = SuperuserHost.Find( Game.ActiveScene );
		if ( to is not null && host is not null )
			foreach ( var request in order.Requests ) AnswerMenu( host, to, order.View, request, outcome == "succeeded", (outcome == "succeeded" ? "" : order.ServerName + ": ") + order.Message );
		if ( to is not null && host is not null && order.Requests.Count == 0 ) state.Notify( host, to, order.Text + ": " + order.Message );
		state.Menu.NetworkChanged();
	}

	void AnswerMenu( SuperuserHost host, Connection to, string view, int request, bool ok, string text )
	{
		var json = new JsonObject();
		json["op"] = JsonValue.Create( "remote" );
		json["view"] = JsonValue.Create( view );
		json["request"] = JsonValue.Create( request );
		json["ok"] = JsonValue.Create( ok );
		json["text"] = JsonValue.Create( text );
		host.SendMenu( to, json.ToJsonString() );
	}

	void Orders( SuperuserHostState state, SuperuserHost host, double now )
	{
		for ( var i = _orders.Count - 1; i >= 0; i-- )
		{
			var order = _orders[i];
			if ( order.Ended )
			{
				if ( now - order.EndedAt < KeptSeconds && _orders.Count <= MostOrders && (order.State != "succeeded" || now - order.EndedAt < DoneSeconds) ) continue;
				_orders.RemoveAt( i );
				state.Menu.NetworkChanged();
				continue;
			}
			if ( order.State == "signin" )
			{
				if ( Session( order.SteamId, order.Server ) != "" ) Send( state, order );
				else if ( now - order.At > SignInSeconds ) End( state, order, "failed", "The Steam sign-in took longer than five minutes." );
			}
		}
	}

	void Cancel( SuperuserHostState state, string steamId, string id )
	{
		foreach ( var order in _orders )
		{
			if ( order.Id != id || order.Ended ) continue;
			if ( order.SteamId != steamId ) return;
			if ( order.State == "signin" ) End( state, order, "cancelled", "" );
			else state.Network.Sync.Ask( "remote/cancel", "&c=" + id, "remote:cancel" );
			return;
		}
		// The network owner may cancel what others sent from or to this server
		if ( steamId == state.Network.Book.Rules.Owner && SuperuserModerationRecord.IsId( id ) ) state.Network.Sync.Ask( "remote/cancel", "&c=" + id, "remote:cancel" );
	}

	// ---- This server's own actions that its owner wants confirmed

	/// <summary>
	/// With "Confirm local actions with Steam" on: a restart, map change or module switch by a staff member goes to the
	/// confirmation page first. Null when it may run now, else what they are told. Never for the console, and never for kicks,
	/// bans, gags and warnings.
	/// </summary>
	public SuperuserCommandResult Gate( SuperuserHostState state, Connection caller, string actor, string command, SuperuserArguments arguments )
	{
		if ( Confirmed || actor == SuperuserRankResolver.Console || command != "restartserver" && command != "changemap" && command != "module" ) return null;
		if ( !state.Network.IsLinked || !SUNetSettings.On( state, SUNetSettings.ConfirmLocal ) ) return null;
		if ( command != "module" && arguments.Text( command == "changemap" ? "map" : "when" ) == "cancel" ) return null;
		var tokens = new List<string> { command };
		foreach ( var name in command == "module" ? new string[] { "id", "state" } : command == "changemap" ? new string[] { "map" } : new string[] { "when" } )
			if ( arguments.Has( name ) ) tokens.Add( arguments.Text( name ) );
		var order = new SUNetOrder { Id = Guid.NewGuid().ToString( "N" ), SteamId = actor, Name = caller is null ? "" : caller.DisplayName, Server = state.Network.Here };
		var problem = SUNetRoute.Command( order, tokens, "" );
		if ( problem == "" && !state.Network.Sync.Online )
			problem = "This server asks for a Steam confirmation, and the network that shows the page can't be reached. An owner can turn off Confirm local actions with Steam in Network.";
		if ( problem == "" ) problem = Give( state, order );
		return problem != "" ? SuperuserCommandResult.Refused( "unsupported", problem ) : SuperuserCommandResult.Success( "Confirm it on the page that opens in the Steam overlay. Nothing happened yet." );
	}

	/// <summary>
	/// What only the network owner does, for every server. This server's word isn't enough for it: the backend does it once the
	/// owner pressed Confirm on the page, signed in with their Steam account.
	/// </summary>
	public SuperuserCommandResult ForOwner( SuperuserHostState state, string actor, string action, JsonObject payload )
	{
		if ( actor == SuperuserRankResolver.Console ) return SuperuserCommandResult.Refused( "unsupported", "Join as the network owner and do it there: the page to confirm it opens in your Steam overlay." );
		if ( actor != state.Network.Book.Rules.Owner ) return SuperuserCommandResult.Refused( "denied", "Only the network owner can do that." );
		var order = new SUNetOrder { Id = Guid.NewGuid().ToString( "N" ), SteamId = actor, Server = state.Network.Here, Action = action, Payload = payload };
		order.Name = SuperuserMenuJson.Name( state, actor );
		var problem = Give( state, order );
		order.ServerName = "Whole network";
		return problem != "" ? SuperuserCommandResult.Refused( "unsupported", problem ) : SuperuserCommandResult.Success( "Confirm it on the page that opens in the Steam overlay. Nothing happened yet." );
	}

	/// <summary>A network rank changed by the network owner on a server that isn't the main one.</summary>
	public SuperuserCommandResult ChangeStaff( SuperuserHostState state, string actor, SUNetStaff staff )
	{
		var payload = new JsonObject();
		payload["steam"] = JsonValue.Create( staff.SteamId );
		payload["name"] = JsonValue.Create( staff.Name );
		payload["rank"] = JsonValue.Create( staff.Rank );
		payload["scope"] = JsonValue.Create( staff.Scoped ? "scoped" : "global" );
		payload["servers"] = SuperuserJson.TextArray( staff.Servers );
		return ForOwner( state, actor, "change_staff", payload );
	}

	// ---- What the menu shows of it

	/// <summary>Adds the remote part of a staff member's network data: what they may do, their commands, the network owner's overview.</summary>
	public void Describe( SuperuserHostState state, string id, JsonObject json )
	{
		json["view"] = JsonValue.Create( MayView( state, id ) );
		var now = RealTime.NowDouble;
		var orders = new JsonArray();
		foreach ( var order in _orders )
			if ( order.SteamId == id ) orders.Add( order.Write( now ) );
		if ( orders.Count > 0 ) json["orders"] = orders;
		var may = new JsonObject();
		foreach ( var server in state.Network.Book.Servers() )
		{
			if ( !server.Active || server.Id == state.Network.Here ) continue;
			var text = (Holds( state, id, server.Id, SuperuserPermissions.RemoteView ) ? "v" : "") + (Holds( state, id, server.Id, SuperuserPermissions.RemoteManage ) ? "m" : "")
				+ (Holds( state, id, server.Id, SuperuserPermissions.RemoteRestart ) ? "r" : "");
			if ( text != "" ) may[server.Id] = JsonValue.Create( text );
		}
		json["may"] = may;
		if ( id != state.Network.Book.Rules.Owner || !_lists.ContainsKey( id ) ) return;
		var sessions = new JsonArray();
		for ( var i = 0; i < _allSessions.Count && i < 50; i++ )
		{
			if ( _allSessions[i] is not JsonObject session ) continue;
			var row = new JsonObject();
			row["id"] = JsonValue.Create( SUNetJson.Text( session, "id" ) );
			row["name"] = JsonValue.Create( SUNetJson.Text( session, "name" ) );
			row["from"] = JsonValue.Create( SUNetMenu.Name( state.Network, SUNetJson.Text( session, "origin" ) ) );
			row["to"] = JsonValue.Create( SUNetMenu.Name( state.Network, SUNetJson.Text( session, "target" ) ) );
			row["ends"] = JsonValue.Create( SuperuserMenuJson.Ticks( SUNetJson.Long( session, "expires_at" ) / 1000 ) );
			sessions.Add( row );
		}
		json["sessions"] = sessions;
		var commands = new JsonArray();
		for ( var i = 0; i < _allCommands.Count && i < 50; i++ )
		{
			if ( _allCommands[i] is not JsonObject command ) continue;
			var row = new JsonObject();
			row["id"] = JsonValue.Create( SUNetJson.Text( command, "id" ) );
			row["name"] = JsonValue.Create( SUNetJson.Text( command, "actor_name" ) );
			row["to"] = JsonValue.Create( SUNetMenu.Name( state.Network, SUNetJson.Text( command, "target" ) ) );
			row["state"] = JsonValue.Create( SUNetJson.Text( command, "status" ) );
			row["text"] = JsonValue.Create( SUNetJson.Text( command, "text" ) );
			// Only its own two servers can cancel it. The owner stops any other one by ending its session
			row["here"] = JsonValue.Create( SUNetJson.Text( command, "origin" ) == state.Network.Here || SUNetJson.Text( command, "target" ) == state.Network.Here );
			commands.Add( row );
		}
		json["commands"] = commands;
	}

	/// <summary>This server left the network or was removed from it.</summary>
	public void Unlinked( SuperuserHostState state, SuperuserHost host )
	{
		foreach ( var id in _views.Keys.ToList() ) Tell( host, state.FindPlayer( _views[id].SteamId ), id, "refused", "This server isn't linked to a network any more." );
		_views.Clear();
		_panels.Clear();
		_lists.Clear();
		_left.Clear();
		foreach ( var order in _orders )
			if ( !order.Ended ) End( state, order, "failed", "This server left the network." );
		_sessions = new JsonArray();
		_allSessions = new JsonArray();
		_allCommands = new JsonArray();
	}
}
