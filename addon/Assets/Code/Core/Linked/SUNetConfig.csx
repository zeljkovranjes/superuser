/// <summary>
/// superuser/private/network.cfg: the backend's address, this server's id and its token. Host-only, like remote.cfg: never
/// sent to players, never in a backup, an export, the remote copy, the audit or the log.
/// </summary>
public sealed class SUNetConfig
{
	public const string Path = "superuser/private/network.cfg";

	public string Url { get; set; } = "";
	public string Id { get; set; } = "";
	public string Token { get; set; } = "";

	public string Text()
	{
		var json = new JsonObject();
		json["v"] = JsonValue.Create( 1 );
		json["url"] = JsonValue.Create( Url );
		json["id"] = JsonValue.Create( Id );
		json["token"] = JsonValue.Create( Token );
		return json.ToJsonString();
	}

	/// <summary>The file's content, null when it isn't one. Never quote it: the token is in it.</summary>
	public static SUNetConfig Read( string text )
	{
		var json = SuperuserRemoteReply.Parse( text );
		if ( json is null || SUNetJson.Long( json, "v" ) != 1 ) return null;
		var config = new SUNetConfig();
		config.Url = SUNetJson.Text( json, "url" );
		config.Id = SUNetJson.Text( json, "id" );
		config.Token = SUNetJson.Text( json, "token" );
		return SUNetAddress.Tidy( config.Url, true ) == config.Url && SuperuserRemoteConfig.IsId( config.Id ) && config.Token.StartsWith( config.Id + "." ) ? config : null;
	}
}
