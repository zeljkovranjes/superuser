/// <summary>
/// The answer of <c>storage remote</c>, which the Storage page reads:
/// <c>{"mode","state","url","service","hasKey","local":{"records","bytes"},"remote":{"records","bytes","writer","complete"},
/// "pending","skipped","done","total","lastOk","latencyMs" (if measured),"error","code","canUse","why"}</c>. Never the key: only whether there is
/// one. <c>skipped</c>: local records the protocol can't carry (too large, or holding U+0000), which stay local.
/// </summary>
public static class SuperuserRemoteStatus
{
	/// <summary>The status of <paramref name="sync"/> (null while remote storage was never set up on this run).</summary>
	public static string Json( SuperuserRemoteSync sync, long localRecords, long localBytes, long skipped, bool canUse, string why )
	{
		var config = sync is null ? null : sync.Config;
		var json = new JsonObject();
		json["mode"] = JsonValue.Create( config is not null && config.On ? "remote" : "local" );
		json["state"] = JsonValue.Create( sync is null ? "off" : sync.State );
		json["url"] = JsonValue.Create( config is null ? "" : config.Url );
		json["service"] = JsonValue.Create( sync is null || config is null ? "" : sync.Service );
		json["hasKey"] = JsonValue.Create( config is not null && config.Key != "" );
		var local = new JsonObject();
		local["records"] = JsonValue.Create( localRecords );
		local["bytes"] = JsonValue.Create( localBytes );
		json["local"] = local;
		var remote = new JsonObject();
		var known = sync is not null && config is not null;
		remote["records"] = JsonValue.Create( known ? sync.RemoteRecords : 0L );
		remote["bytes"] = JsonValue.Create( known ? sync.RemoteBytes : 0L );
		remote["writer"] = JsonValue.Create( known ? sync.Writer : "none" );
		remote["complete"] = JsonValue.Create( !known || sync.RemoteComplete );
		json["remote"] = remote;
		json["pending"] = JsonValue.Create( known ? sync.Pending.Count : 0 );
		json["skipped"] = JsonValue.Create( skipped );
		json["done"] = JsonValue.Create( known ? sync.Done : 0 );
		json["total"] = JsonValue.Create( known ? sync.Total : 0 );
		json["lastOk"] = JsonValue.Create( known ? sync.LastOk : 0L );
		if ( known && sync.LatencyMs >= 0 ) json["latencyMs"] = JsonValue.Create( sync.LatencyMs );
		if ( known && sync.Test != "" ) json["test"] = JsonValue.Create( sync.Test );
		json["error"] = JsonValue.Create( sync is null ? "" : sync.Error );
		json["code"] = JsonValue.Create( sync is null ? "" : sync.Code );
		json["canUse"] = JsonValue.Create( canUse );
		json["why"] = JsonValue.Create( canUse ? "" : why ?? "" );
		return json.ToJsonString();
	}
}
