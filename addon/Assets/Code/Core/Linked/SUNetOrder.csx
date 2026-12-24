/// <summary>A command given on this server for another one (or for this one, when its owner wants it confirmed), and where it stands.</summary>
public sealed class SUNetOrder
{
	/// <summary>Also the command's id at the backend.</summary>
	public string Id { get; set; } = "";
	public string SteamId { get; set; } = "";
	public string Name { get; set; } = "";
	/// <summary>The server it is for, fixed when it was given.</summary>
	public string Server { get; set; } = "";
	public string ServerName { get; set; } = "";
	public string Action { get; set; } = "";
	public JsonObject Payload { get; set; }
	public string Text { get; set; } = "";
	/// <summary>signin (needs a Steam sign-in first), sending, waiting (for the confirmation page), queued, running, succeeded, failed, expired or cancelled.</summary>
	public string State { get; set; } = "sending";
	public string Message { get; set; } = "";
	/// <summary>The page to open in the Steam overlay now, "" for none, and the code it shows.</summary>
	public string Url { get; set; } = "";
	public string Code { get; set; } = "";
	/// <summary>The caller's clock when it was given and when it ended.</summary>
	public double At { get; set; }
	public double EndedAt { get; set; } = -1.0;
	/// <summary>The view and the menu requests that wait for the outcome.</summary>
	public string View { get; set; } = "";
	public List<int> Requests { get; private set; } = new List<int>();

	public bool Ended => EndedAt >= 0.0;

	public JsonObject Write( double now )
	{
		var json = new JsonObject();
		json["id"] = JsonValue.Create( Id );
		json["server"] = JsonValue.Create( Server );
		json["serverName"] = JsonValue.Create( ServerName );
		json["action"] = JsonValue.Create( Action );
		json["text"] = JsonValue.Create( Text );
		json["state"] = JsonValue.Create( State );
		json["message"] = JsonValue.Create( Message );
		json["url"] = JsonValue.Create( Url );
		json["code"] = JsonValue.Create( Code );
		return json;
	}
}
