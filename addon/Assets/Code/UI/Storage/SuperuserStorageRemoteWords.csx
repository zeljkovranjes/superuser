/// <summary>What the Storage page says: the one-line answer to "where is my data?", its pill, and remote storage's state line.</summary>
public static class SuperuserStorageRemoteWords
{
	const long TicksAt1970 = 621355968000000000L;
	const long TicksPerSecond = 10000000L;

	/// <summary>Whether <paramref name="status"/> is about a remote database this server is set up with.</summary>
	public static bool Connected( SuperuserStorageRemoteStatus status )
	{
		return status is not null && status.CanUse && status.State != "off";
	}

	/// <summary>The header's line: where this server's data is, for local storage <paramref name="mode"/> and the remote status (may be null).</summary>
	public static string Where( string mode, SuperuserStorageRemoteStatus status )
	{
		if ( status is not null && status.Mode == "remote" )
		{
			var service = status.Service != "" ? status.Service : "the remote database";
			if ( status.State == "paused" ) return "Your data is on this server. Sending it to " + service + " is paused.";
			if ( status.State == "restart" ) return "Your data is on this server. A restore from " + service + " is ready.";
			if ( Unanswered( status ) ) return "Your data is on this server. " + service + " isn't answering right now.";
			return "Your data is on this server, with a live copy in " + service + ".";
		}
		switch ( mode )
		{
			case "sharded":
			case "legacy":
				return "Your data is kept on this server.";
			case "converting": return "Your data is moving into this server's database.";
			case "custom": return "A custom provider keeps your data.";
			case "session": return "Your data is kept in memory for this session only.";
		}
		return "Checking where your data is kept...";
	}

	/// <summary>The header pill's words; its tone is <see cref="PillTone"/>.</summary>
	public static string Pill( string mode, SuperuserStorageRemoteStatus status )
	{
		if ( Connected( status ) )
		{
			string state = status.State;
			switch ( state )
			{
				case "connecting": return "Connecting";
				case "failed": return "Can't connect";
				case "choose": return "Choose a copy";
				case "uploading": return "Uploading";
				case "restoring": return "Restoring";
				case "restart": return "Restart needed";
				case "paused": return "Paused";
				case "synced": return status.Pending > 0 ? "Sending" : "Up to date";
				case "pending": return Unanswered( status ) ? "Not answering" : Differs( status ) ? "Needs upload" : "Sending";
			}
		}
		if ( mode == "session" ) return "Session only";
		if ( mode == "converting" ) return "Converting";
		return mode == "" ? "Checking" : "On this server";
	}

	/// <summary>"ok", "pending", "error" or "" for the header pill.</summary>
	public static string PillTone( string mode, SuperuserStorageRemoteStatus status )
	{
		if ( Connected( status ) ) return Tone( status );
		if ( mode == "session" || mode == "converting" ) return "pending";
		return mode == "" ? "" : "ok";
	}

	/// <summary>Remote storage's state line, short; "" when there is nothing to say (not connected).</summary>
	public static string Doing( SuperuserStorageRemoteStatus status )
	{
		string state = status.State;
		switch ( state )
		{
			case "off": return "";
			case "connecting": return "Connecting to the storage service...";
			case "failed": return status.Error != "" ? status.Error : "Couldn't connect to the storage service.";
			case "choose": return "This database already holds another server's records.";
			case "uploading": return "Sending this server's records.";
			case "restoring": return "Fetching the remote records.";
			case "restart": return "The restore is ready. Restart the server to load it.";
			case "paused": return status.Code == "writer" || status.Error == "" ? "Paused. Another server now writes to this database." : status.Error;
			case "synced": return status.Pending > 0 ? Sending( status ) : "Up to date.";
			case "pending": return Waiting( status );
		}
		return "Unknown state: " + status.State + ".";
	}

	/// <summary>"ok" (green), "pending" (amber), "error" (red) or "" (plain), for <see cref="Doing"/>.</summary>
	public static string Tone( SuperuserStorageRemoteStatus status )
	{
		string state = status.State;
		switch ( state )
		{
			case "failed":
			case "paused":
				return "error";
			case "synced": return status.Pending > 0 ? "pending" : "ok";
			case "off": return "";
		}
		return "pending";
	}

	/// <summary>Whether the service isn't answering (so Try now makes sense).</summary>
	public static bool Unanswered( SuperuserStorageRemoteStatus status )
	{
		return status.State == "pending" && (status.Code == "offline" || status.Code == "answer");
	}

	/// <summary>Whether the remote copy differs from this server and only an upload puts it right.</summary>
	public static bool Differs( SuperuserStorageRemoteStatus status )
	{
		return status.State == "pending" && status.Error != "" && !Unanswered( status );
	}

	/// <summary>"1 record", "343 records"; with a separator for thousands.</summary>
	public static string Count( long count, string one, string many )
	{
		return count.ToString( "N0" ) + " " + (count == 1 ? one : many);
	}

	/// <summary>How long ago unix second <paramref name="unixSeconds"/> was ("just now", "6 min ago"); "never" for 0.</summary>
	public static string Ago( long unixSeconds )
	{
		return unixSeconds > 0 ? SuperuserMenuTime.Ago( TicksAt1970 + unixSeconds * TicksPerSecond ) : "never";
	}

	static string Sending( SuperuserStorageRemoteStatus status )
	{
		return "Sending " + Count( status.Pending, "change", "changes" ) + ".";
	}

	static string Waiting( SuperuserStorageRemoteStatus status )
	{
		if ( Unanswered( status ) ) return "Not answering. Changes wait here and are sent later.";
		if ( status.Error != "" ) return status.Error;
		return status.Pending > 0 ? Sending( status ) : "Changes are waiting to be sent.";
	}
}
