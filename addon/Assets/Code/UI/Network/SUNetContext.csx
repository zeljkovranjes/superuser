/// <summary>
/// The other server a menu shows (ActiveServerContext; a menu without one shows the server it is on). Made new with every
/// switch: its <see cref="View"/> is in every message both ways, so an answer for an earlier panel is dropped.
/// </summary>
public sealed class SUNetContext
{
	const float LateSeconds = 30f;

	public string View { get; private set; } = Guid.NewGuid().ToString( "N" );
	public string Server { get; private set; }
	public string Name { get; private set; }
	/// <summary>The network as this server knows it, for the other one's abilities and state.</summary>
	public SUNetClient Network { get; private set; }
	/// <summary>Why the panel can't be shown, "" while it can.</summary>
	public string Refused { get; set; } = "";
	/// <summary>When the first and the last message of that server arrived; -1 before.</summary>
	public float FirstAt { get; private set; } = -1f;
	public float HeardAt { get; private set; } = -1f;
	public float OpenedAt { get; private set; } = RealTime.Now;
	/// <summary>The sections shown now, for the keepalive.</summary>
	public string Sections { get; set; } = "home";

	public SUNetContext( SUNetClient network, SUNetClientServer server )
	{
		Network = network;
		Server = server.Id;
		Name = server.Name;
	}

	public SUNetClientServer State => Network.Server( Server );

	public void Heard()
	{
		HeardAt = RealTime.Now;
		if ( FirstAt < 0f ) FirstAt = HeardAt;
	}

	/// <summary>Another Superuser version whose menu speaks a different format: look, don't touch.</summary>
	public bool OtherFormat => State is SUNetClientServer server && server.Format != SuperuserMenuParts.PanelFormat;

	/// <summary>It missed its check-ins, or this server can't reach the network.</summary>
	public bool Offline
	{
		get
		{
			var server = State;
			if ( !Network.Online || server is null ) return true;
			return server.Live && !server.Online;
		}
	}

	/// <summary>Whether nothing of it arrived yet, though it is online.</summary>
	public bool Waiting => FirstAt < 0f && Refused == "" && !Offline;

	/// <summary>Why nothing can be changed there now, "" when it can.</summary>
	public string ReadOnly()
	{
		if ( Refused != "" ) return Refused;
		if ( Offline ) return "The server is offline. What you see is its last known state.";
		if ( OtherFormat ) return $"{Name} runs another Superuser version ({State.Version}). Update both servers to manage it from here.";
		return FirstAt < 0f ? "Waiting for the server's data." : "";
	}

	/// <summary>Why a command or player action can't be used there now, "" when it can.</summary>
	public string Why( string command )
	{
		var why = SUNetRemoteRules.Why( command );
		if ( why != "" ) return why;
		why = ReadOnly();
		if ( why != "" ) return why;
		var action = SUNetRemoteRules.Action( command );
		return action == "" ? "" : State.Why( action );
	}
}
