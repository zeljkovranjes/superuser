/// <summary>The live store, independent of which setup card the owner is looking at.</summary>
public static class SuperuserStorageRemoteWords
{
	const long TicksAt1970 = 621355968000000000L;
	const long TicksPerSecond = 10000000L;

	/// <summary>Whether <paramref name="status"/> is about a remote database this server is set up with.</summary>
	public static bool Connected( SuperuserStorageRemoteStatus status )
	{
		return status is not null && status.CanUse && status.State != "off";
	}

	public static bool Moving( SuperuserStorageRemoteStatus status )
	{
		return status is not null && (status.State == "connecting" || status.State == "uploading" || status.State == "restoring");
	}

	public static string Where( string mode, SuperuserStorageRemoteStatus status )
	{
		if ( status is not null && status.Mode == "remote" ) return "Remote Database";
		switch ( mode )
		{
			case "sharded": return "Local Disk";
			case "legacy": return "Local Disk · Legacy files";
			case "converting": return "Local Disk · Conversion";
			case "custom": return "Custom provider";
			case "session": return "Session memory";
		}
		return "Server storage";
	}

	public static string Pill( string mode, SuperuserStorageRemoteStatus status )
	{
		if ( Connected( status ) )
		{
			switch ( status.State )
			{
				case "connecting": return "Connecting";
				case "choose": return "Choose a copy";
				case "uploading": return "Uploading";
				case "restoring": return "Restoring";
				case "restart": return "Restart needed";
				case "paused": return "Fallback · Local";
				case "failed": return status.Mode == "remote" ? "Fallback · Local" : "Error";
				case "synced": return status.Pending > 0 ? "Syncing" : "Connected";
				case "pending": return Unanswered( status ) ? "Fallback · Local" : Differs( status ) ? "Copies differ" : "Syncing";
			}
			return "Unknown";
		}
		if ( mode == "session" ) return "Session only";
		if ( mode == "converting" ) return "Converting";
		if ( mode == "custom" ) return "Managed";
		return mode == "" || (mode == "sharded" && status is null) ? "Checking" : "Local only";
	}

	public static string PillTone( string mode, SuperuserStorageRemoteStatus status )
	{
		if ( Connected( status ) )
		{
			if ( status.State == "choose" || status.State == "restart" || Unanswered( status ) || Differs( status ) ) return "warn";
			return Tone( status );
		}
		if ( mode == "session" ) return "warn";
		if ( mode == "converting" || mode == "" || (mode == "sharded" && status is null) ) return "pending";
		return "ok";
	}

	/// <summary>Volume counts eligible record bodies, not the database file or its backups.</summary>
	public static string Volume( long records, long bytes )
	{
		return Count( records, "record", "records" ) + " · " + SuperuserLogsTime.Size( bytes );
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
			case "choose": return "This database already has records. Choose which copy to keep.";
			case "uploading": return "Sending this server's records.";
			case "restoring": return "Fetching the remote records.";
			case "restart": return "The restore is ready. Restart the server to load it.";
			case "paused": return status.Code == "writer" || status.Error == "" ? "Paused. Another server now writes to this database." : status.Error;
			case "synced": return status.Pending > 0 ? Sending( status ) : "Up to date.";
			case "pending": return Waiting( status );
		}
		return "Unknown remote storage state.";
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
		if ( status.Error != "" ) return status.Error;
		if ( Unanswered( status ) ) return "Not answering. Changes wait here and are sent later.";
		return status.Pending > 0 ? Sending( status ) : "Changes are waiting to be sent.";
	}
}
