/// <summary>
/// The answer of <c>storage remote</c> as the Storage page reads it (see <see cref="SuperuserRemoteStatus"/>): plain
/// data, never the access key.
/// </summary>
public sealed class SuperuserStorageRemoteStatus
{
	/// <summary>"remote" once remote storage is in use, else "local".</summary>
	public string Mode { get; set; } = "local";

	/// <summary>off, connecting, choose, uploading, synced, pending, restoring, restart, paused or failed.</summary>
	public string State { get; set; } = "off";

	public string Url { get; set; } = "";
	public string Service { get; set; } = "";
	public bool HasKey { get; set; }
	public bool Complete { get; set; }
	public long Skipped { get; set; }
	public float LatencyMs { get; set; } = -1f;
	public string Test { get; set; } = "";
	public long LocalRecords { get; set; }
	public long LocalBytes { get; set; }
	public long RemoteRecords { get; set; }
	public long RemoteBytes { get; set; }

	/// <summary>none, mine or other.</summary>
	public string Writer { get; set; } = "none";

	public long Pending { get; set; }
	public long Done { get; set; }
	public long Total { get; set; }

	/// <summary>Unix seconds of the last answered request; 0 when never.</summary>
	public long LastOk { get; set; }

	public string Error { get; set; } = "";
	public string Code { get; set; } = "";
	public bool CanUse { get; set; } = true;
	public string Why { get; set; } = "";

	/// <summary>Reads the status text; null when it isn't one.</summary>
	public static SuperuserStorageRemoteStatus Parse( string text )
	{
		if ( string.IsNullOrEmpty( text ) || !text.StartsWith( "{" ) ) return null;
		JsonObject json;
		try
		{
			json = JsonNode.Parse( text ) as JsonObject;
		}
		catch ( Exception )
		{
			return null;
		}
		if ( json is null || json["state"] is null ) return null;
		var status = new SuperuserStorageRemoteStatus();
		status.Mode = SuperuserMenuHostRows.Text( json, "mode" ) == "remote" ? "remote" : "local";
		status.State = SuperuserMenuHostRows.Text( json, "state" );
		status.Url = SuperuserMenuHostRows.Text( json, "url" );
		status.Service = SuperuserMenuHostRows.Text( json, "service" );
		status.HasKey = SuperuserMenuHostRows.Bool( json, "hasKey" );
		status.Test = SuperuserMenuHostRows.Text( json, "test" );
		status.Skipped = SuperuserMenuHostRows.Long( json, "skipped" );
		if ( json["latencyMs"] is not null ) status.LatencyMs = SuperuserMenuHostRows.Float( json, "latencyMs" );
		var local = json["local"] as JsonObject;
		status.LocalRecords = SuperuserMenuHostRows.Long( local, "records" );
		status.LocalBytes = SuperuserMenuHostRows.Long( local, "bytes" );
		var remote = json["remote"] as JsonObject;
		status.RemoteRecords = SuperuserMenuHostRows.Long( remote, "records" );
		status.RemoteBytes = SuperuserMenuHostRows.Long( remote, "bytes" );
		status.Writer = SuperuserMenuHostRows.Text( remote, "writer" );
		status.Complete = remote is not null && SuperuserMenuHostRows.Bool( remote, "complete" );
		status.Pending = SuperuserMenuHostRows.Long( json, "pending" );
		status.Done = SuperuserMenuHostRows.Long( json, "done" );
		status.Total = SuperuserMenuHostRows.Long( json, "total" );
		status.LastOk = SuperuserMenuHostRows.Long( json, "lastOk" );
		status.Error = SuperuserMenuHostRows.Text( json, "error" );
		status.Code = SuperuserMenuHostRows.Text( json, "code" );
		status.CanUse = json["canUse"] is null || SuperuserMenuHostRows.Bool( json, "canUse" );
		status.Why = SuperuserMenuHostRows.Text( json, "why" );
		return status;
	}
}
