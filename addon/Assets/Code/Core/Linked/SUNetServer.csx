/// <summary>A linked server: what every server knows of it, and its live state while someone looks at the list.</summary>
public sealed class SUNetServer
{
	public string Id { get; private set; } = "";
	public string Name { get; private set; } = "";
	public string Address { get; private set; } = "";
	public bool Active { get; private set; }
	public string Gamemode { get; private set; } = "";
	public bool Remote { get; private set; }
	public string Version { get; private set; } = "";
	public int Format { get; private set; }
	/// <summary>Action, then why it can't be done there ("" when it can).</summary>
	public Dictionary<string, string> Abilities { get; private set; } = new Dictionary<string, string>();
	public string Text { get; private set; } = "";

	/// <summary>When the live state arrived (the caller's clock); -1 before any did.</summary>
	public double LiveAt { get; private set; } = -1.0;
	public bool Online { get; private set; }
	public int Players { get; private set; }
	public int MostPlayers { get; private set; }
	/// <summary>Milliseconds since 1970, by the backend's clock.</summary>
	public long LastSeenMs { get; private set; }
	public long PollMs { get; private set; }
	public int Punishments { get; private set; }
	public string Map { get; private set; } = "";
	public double Tickrate { get; private set; }
	public double FrameMs { get; private set; }
	public long UptimeSeconds { get; private set; }

	/// <summary>Why the server can't do this action, "" when it can. Never guessed from its gamemode.</summary>
	public string Why( string action )
	{
		if ( !Remote ) return "Remote management is off on this server.";
		return Abilities.ContainsKey( action ) ? Abilities[action] : "This server doesn't support this action.";
	}

	public static SUNetServer Read( JsonObject json )
	{
		var read = new SUNetServer();
		read.Id = SUNetJson.Text( json, "server_id" );
		if ( !SuperuserRemoteConfig.IsId( read.Id ) ) return null;
		read.Name = SUNetJson.Text( json, "name" );
		read.Address = SUNetJson.Text( json, "address" );
		read.Active = SUNetJson.Text( json, "status" ) == "active";
		read.Gamemode = SUNetJson.Text( json, "gamemode" );
		read.Remote = SUNetJson.Flag( json, "remote_enabled" );
		read.Version = SUNetJson.Text( json, "version" );
		read.Format = (int)SUNetJson.Long( json, "format" );
		var abilities = SUNetJson.List( json, "abilities" );
		if ( abilities is not null )
			for ( var i = 0; i < abilities.Count && i < 16; i++ )
				if ( abilities[i] is JsonArray pair && pair.Count == 2 ) read.Abilities[SUNetJson.TextOf( pair[0] )] = SUNetJson.TextOf( pair[1] );
		read.Text = json.ToJsonString();
		return read;
	}

	/// <summary>The live state of the server list; the rest stays.</summary>
	public void ReadLive( JsonObject json, double now )
	{
		LiveAt = now;
		Online = SUNetJson.Flag( json, "online" );
		Players = (int)SUNetJson.Long( json, "player_count" );
		MostPlayers = (int)SUNetJson.Long( json, "max_players" );
		LastSeenMs = SUNetJson.Long( json, "last_seen_at" );
		PollMs = SUNetJson.Long( json, "poll_ms" );
		Punishments = (int)SUNetJson.Long( json, "punishment_count" );
		Map = SUNetJson.Text( json, "current_map" );
		Tickrate = SUNetJson.Double( SuperuserRemoteReply.Field( json, "tickrate" ) );
		FrameMs = SUNetJson.Double( SuperuserRemoteReply.Field( json, "avg_frame_ms" ) );
		UptimeSeconds = SUNetJson.Long( json, "uptime_sec" );
	}

	/// <summary>Keeps the live state of the row this one replaces.</summary>
	public void TakeLive( SUNetServer old )
	{
		if ( old is null ) return;
		LiveAt = old.LiveAt;
		Online = old.Online;
		Players = old.Players;
		MostPlayers = old.MostPlayers;
		LastSeenMs = old.LastSeenMs;
		PollMs = old.PollMs;
		Punishments = old.Punishments;
		Map = old.Map;
		Tickrate = old.Tickrate;
		FrameMs = old.FrameMs;
		UptimeSeconds = old.UptimeSeconds;
	}
}
