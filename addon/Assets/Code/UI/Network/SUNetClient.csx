/// <summary>What the host told this menu about the network: always this server's view of it, also while another server is shown.</summary>
public sealed class SUNetClient
{
	public string State { get; private set; } = SUNetSync.Unlinked;
	public string Error { get; private set; } = "";
	/// <summary>Why this staff member can't punish on the whole network, "" when they can.</summary>
	public string WhyNotEverywhere { get; private set; } = "";
	public string Here { get; private set; } = "";
	public string Main { get; private set; } = "";
	public bool IsNetworkOwner { get; private set; }
	public bool Online { get; private set; }
	public bool MayView { get; private set; }
	public long PollMs { get; private set; }
	public int Waiting { get; private set; }
	public long SyncedTicks { get; private set; }
	public string Address { get; private set; } = "";
	public string Mode { get; private set; } = "";
	public string Service { get; private set; } = "";
	public long Budget { get; private set; }
	public long BasePollMs { get; private set; }
	public long Used { get; private set; }
	public bool ConfirmAll { get; private set; }
	/// <summary>Network ranks that wait for this server's owner to say whether they are the rank of the same id here.</summary>
	public List<string> RanksToAsk { get; private set; } = new List<string>();
	public List<SUNetClientServer> Servers { get; private set; } = new List<SUNetClientServer>();

	/// <summary>The last thing this staff member asked the network for: its number, kind, state (pending, ok, failed), text, and the page and code to show.</summary>
	public int JobNumber { get; private set; }
	public string JobKind { get; private set; } = "";
	public string JobState { get; private set; } = "";
	public string JobText { get; private set; } = "";
	public string JobUrl { get; private set; } = "";
	public string JobCode { get; private set; } = "";

	/// <summary>Their commands for other servers, oldest first ({"id","server","serverName","action","text","state","message","url","code"}).</summary>
	public List<JsonObject> Orders { get; private set; } = new List<JsonObject>();
	/// <summary>For the network owner: every open remote session and command.</summary>
	public List<JsonObject> Sessions { get; private set; } = new List<JsonObject>();
	public List<JsonObject> Commands { get; private set; } = new List<JsonObject>();

	public bool IsLinked => State != SUNetSync.Unlinked && State != SUNetSync.Pairing;

	public SUNetClientServer Server( string id )
	{
		foreach ( var server in Servers )
			if ( server.Id == id ) return server;
		return null;
	}

	/// <summary>Servers other than this one whose panel this person may open.</summary>
	public List<SUNetClientServer> Others()
	{
		var others = new List<SUNetClientServer>();
		foreach ( var server in Servers )
			if ( server.Id != Here && server.MayView ) others.Add( server );
		return others;
	}

	public void Read( JsonObject json )
	{
		State = SUNetJson.Text( json, "state" );
		Error = SUNetJson.Text( json, "error" );
		Here = SUNetJson.Text( json, "here" );
		WhyNotEverywhere = SUNetJson.Text( json, "why" );
		Main = SUNetJson.Text( json, "main" );
		IsNetworkOwner = SUNetJson.Flag( json, "networkOwner" );
		Online = SUNetJson.Flag( json, "online" );
		MayView = SUNetJson.Flag( json, "view" );
		PollMs = SUNetJson.Long( json, "poll" );
		Waiting = (int)SUNetJson.Long( json, "waiting" );
		SyncedTicks = SUNetJson.Long( json, "synced" );
		Address = SUNetJson.Text( json, "address" );
		Mode = SUNetJson.Text( json, "mode" );
		Service = SUNetJson.Text( json, "service" );
		Budget = SUNetJson.Long( json, "budget" );
		BasePollMs = SUNetJson.Long( json, "base" );
		Used = SUNetJson.Long( json, "used" );
		ConfirmAll = SUNetJson.Flag( json, "confirmAll" );
		RanksToAsk = SUNetJson.Texts( SuperuserRemoteReply.Field( json, "ask" ), 64 );
		Servers.Clear();
		var may = SuperuserRemoteReply.Field( json, "may" ) as JsonObject ?? new JsonObject();
		if ( SUNetJson.List( json, "servers" ) is JsonArray servers )
			for ( var i = 0; i < servers.Count && i < 200; i++ )
				if ( servers[i] is JsonObject row ) Servers.Add( SUNetClientServer.Read( row, SUNetJson.Text( may, SUNetJson.Text( row, "id" ) ) ) );
		var job = SuperuserRemoteReply.Field( json, "job" ) as JsonObject ?? new JsonObject();
		JobNumber = (int)SUNetJson.Long( job, "number" );
		JobKind = SUNetJson.Text( job, "kind" );
		JobState = SUNetJson.Text( job, "state" );
		JobText = SUNetJson.Text( job, "text" );
		JobUrl = SUNetJson.Text( job, "url" );
		JobCode = SUNetJson.Text( job, "code" );
		Orders = Rows( json, "orders" );
		Sessions = Rows( json, "sessions" );
		Commands = Rows( json, "commands" );
	}

	static List<JsonObject> Rows( JsonObject json, string name )
	{
		var rows = new List<JsonObject>();
		if ( SUNetJson.List( json, name ) is JsonArray list )
			for ( var i = 0; i < list.Count && i < 64; i++ )
				if ( list[i] is JsonObject row ) rows.Add( row );
		return rows;
	}

	/// <summary>The quick look that is open; null for none.</summary>
	public SUNetLook Look { get; set; }

	public void EndLook()
	{
		Look?.Close();
		Look = null;
	}

	// ---- Pages in the Steam overlay

	HashSet<string> _opened = new HashSet<string>();

	/// <summary>Opens each sign-in or confirmation page once, as soon as the host names it. The person reads and decides there.</summary>
	public void OpenPages()
	{
		Page( JobUrl );
		foreach ( var order in Orders ) Page( SUNetJson.Text( order, "url" ) );
	}

	void Page( string url )
	{
		if ( url == "" || !_opened.Add( url ) ) return;
		if ( _opened.Count > 200 ) _opened.Clear();
		Show( url );
	}

	public static void Show( string url )
	{
		if ( url.StartsWith( "https://" ) || url.StartsWith( "http://" ) ) Game.Overlay.OpenUrl( url );
	}
}
