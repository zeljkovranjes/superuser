/// <summary>
/// superuser/private/remote.cfg: <c>{"v":1,"url":…,"key":…,"id":…,"on":…,"seq":…}</c>. The address, the access key,
/// this server's id (32 hex digits, its name as a writer), whether remote storage is in use, and the last change
/// number sent. Host-only. Errors reading it never quote it: the key is in it.
/// </summary>
public sealed class SuperuserRemoteConfig
{
	public string Url { get; set; } = "";
	public string Key { get; set; } = "";
	public string Id { get; set; } = "";
	public bool On { get; set; }
	public long Seq { get; set; }

	/// <summary>The next change number: now in milliseconds, and always above the last one. Remembered (save the file).</summary>
	public long NextU( long nowMs )
	{
		Seq = Math.Max( nowMs, Seq + 1 );
		return Seq;
	}

	public string Text()
	{
		var json = new JsonObject();
		json["v"] = JsonValue.Create( 1 );
		json["url"] = JsonValue.Create( Url );
		json["key"] = JsonValue.Create( Key );
		json["id"] = JsonValue.Create( Id );
		json["on"] = JsonValue.Create( On );
		json["seq"] = JsonValue.Create( Seq );
		return json.ToJsonString();
	}

	/// <summary>True for 32 lowercase hex digits.</summary>
	public static bool IsId( string id )
	{
		if ( id is null || id.Length != 32 ) return false;
		for ( var i = 0; i < 32; i++ )
		{
			var c = id[i];
			if ( !(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f') ) return false;
		}
		return true;
	}

	/// <summary>Reads the file's text. Throws a fixed sentence (never the text, which holds the key) when it isn't one.</summary>
	public static SuperuserRemoteConfig Read( string text )
	{
		var config = new SuperuserRemoteConfig();
		var json = SuperuserRemoteReply.Parse( text );
		if ( json is null || json.Count != 6 || SuperuserRemoteReply.Number( json, "v" ) != 1 || SuperuserRemoteReply.Flag( json, "on" ) < 0 )
			throw new Exception( "superuser/private/remote.cfg isn't readable. Connect again to replace it." );
		config.Url = SuperuserRemoteReply.Words( json, "url" ) ?? "";
		config.Key = SuperuserRemoteReply.Words( json, "key" ) ?? "";
		config.Id = SuperuserRemoteReply.Words( json, "id" ) ?? "";
		config.On = SuperuserRemoteReply.Flag( json, "on" ) == 1;
		config.Seq = SuperuserRemoteReply.Number( json, "seq" );
		if ( config.Url == "" || SuperuserRemoteAddress.Tidy( config.Url ) != config.Url || SuperuserRemoteAddress.KeyProblem( config.Key ) is not null
			|| !IsId( config.Id ) || config.Seq < 0 )
			throw new Exception( "superuser/private/remote.cfg holds a value that isn't allowed. Connect again to replace it." );
		return config;
	}
}
