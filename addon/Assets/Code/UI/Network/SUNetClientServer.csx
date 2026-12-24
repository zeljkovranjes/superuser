/// <summary>A linked server as this staff member's menu knows it.</summary>
public sealed class SUNetClientServer
{
	public string Id { get; set; } = "";
	public string Name { get; set; } = "";
	public string Gamemode { get; set; } = "";
	public string Version { get; set; } = "";
	public int Format { get; set; }
	/// <summary>Remote management is on there.</summary>
	public bool Remote { get; set; }
	/// <summary>Whether the live numbers below have arrived.</summary>
	public bool Live { get; set; }
	public bool Online { get; set; }
	public long SeenTicks { get; set; }
	public int Players { get; set; }
	public int MaxPlayers { get; set; }
	public long PollMs { get; set; }
	public int Punishments { get; set; }
	public string Map { get; set; } = "";
	public float Tickrate { get; set; }
	public float FrameMs { get; set; }
	public long UptimeSeconds { get; set; }
	Dictionary<string, string> _abilities = new Dictionary<string, string>();
	string _may = "";

	public bool MayView => _may.Contains( "v" );
	public bool MayManage => _may.Contains( "m" );
	public bool MayRestart => _may.Contains( "r" );

	/// <summary>Why this staff member can't open its panel, "" when they can.</summary>
	public string WhyNotView()
	{
		if ( !MayView ) return "Your network rank can't look at this server.";
		return Remote ? "" : "Remote management is off on this server.";
	}

	/// <summary>Why an action of the queue can't be used there, "" when it can: the server's own report, then this person's rank.</summary>
	public string Why( string action )
	{
		if ( !Remote ) return "Remote management is off on this server.";
		if ( !(action == "restart_server" ? MayRestart : MayManage) ) return "Your network rank can't do this on this server.";
		return _abilities.ContainsKey( action ) ? _abilities[action] : "This server doesn't support this action.";
	}

	public string Count() => !Live ? "" : Online ? Players + "/" + MaxPlayers : "Offline";

	public static SUNetClientServer Read( JsonObject json, string may )
	{
		var read = new SUNetClientServer();
		read._may = may;
		read.Id = SUNetJson.Text( json, "id" );
		read.Name = SUNetJson.Text( json, "name" );
		read.Gamemode = SUNetJson.Text( json, "gamemode" );
		read.Version = SUNetJson.Text( json, "version" );
		read.Format = (int)SUNetJson.Long( json, "format" );
		read.Remote = SUNetJson.Flag( json, "remote" );
		if ( SuperuserRemoteReply.Field( json, "abilities" ) is JsonObject abilities )
			foreach ( var pair in abilities ) read._abilities[pair.Key] = SUNetJson.TextOf( pair.Value );
		read.Live = SUNetJson.Flag( json, "live" );
		if ( !read.Live ) return read;
		read.Online = SUNetJson.Flag( json, "online" );
		read.SeenTicks = SUNetJson.Long( json, "seen" );
		read.Players = (int)SUNetJson.Long( json, "players" );
		read.MaxPlayers = (int)SUNetJson.Long( json, "maxPlayers" );
		read.PollMs = SUNetJson.Long( json, "poll" );
		read.Punishments = (int)SUNetJson.Long( json, "punishments" );
		read.Map = SUNetJson.Text( json, "map" );
		read.Tickrate = SuperuserMenuHostRows.Float( json, "tickrate" );
		read.FrameMs = SuperuserMenuHostRows.Float( json, "frame" );
		read.UptimeSeconds = SUNetJson.Long( json, "uptime" );
		return read;
	}
}
