/// <summary>One clock for the whole scene. Direct damage participants take precedence over observers within 768 units.</summary>
public static class CAnticheatReplayCast
{
	public const int Maximum = 458752;

	public static string Capture( Dictionary<Guid, CAnticheatRecording> tracks, Connection target, double now )
	{
		var main = tracks[target.Id].Buffer;
		var text = main.Freeze( now );
		if ( string.IsNullOrEmpty( text ) ) return null;
		var host = SuperuserHost.Find( Game.ActiveScene );
		var actors = new JsonArray();
		var remaining = Maximum - text.Length - 32;
		var omitted = false;
		for ( int pass = 0; pass < 2; pass++ )
		{
			foreach ( var player in Connection.All )
			{
				if ( player == target || player.IsDedicatedServer || !tracks.ContainsKey( player.Id ) ) continue;
				var other = tracks[player.Id].Buffer;
				var victim = other.Events.HurtBy( target.Id, main.StartTime );
				var involved = victim || main.Events.HurtBy( player.Id, main.StartTime );
				if ( involved != (pass == 0) || (!involved && !main.Near( other, main.StartTime )) ) continue;
				var steam = player.SteamId.ToString();
				if ( host.State.Vanish.IsVanished( steam ) ) continue;
				if ( actors.Count >= 32 || remaining < 512 ) { omitted = true; continue; }
				var payload = other.Freeze( now );
				if ( string.IsNullOrEmpty( payload ) ) continue;
				var actor = new JsonObject();
				actor["id"] = JsonValue.Create( steam );
				actor["name"] = JsonValue.Create( SuperuserAuditEntry.Brief( player.DisplayName ?? "", 64 ) );
				actor["offset"] = JsonValue.Create( Math.Round( (other.StartTime - main.StartTime) * 1000.0 ) / 1000.0 );
				actor["victim"] = JsonValue.Create( victim );
				actor["size"] = JsonValue.Create( payload.Length );
				var cost = payload.Length + actor.ToJsonString().Length + 16;
				if ( cost > remaining ) { omitted = true; continue; }
				actor["clip"] = JsonNode.Parse( payload );
				actors.Add( actor );
				remaining -= cost;
			}
		}
		if ( actors.Count == 0 && !omitted ) return text;
		return text.Substring( 0, text.Length - 1 ) + ",\"actors\":" + actors.ToJsonString() + (omitted ? ",\"partial\":true}" : "}");
	}
}
