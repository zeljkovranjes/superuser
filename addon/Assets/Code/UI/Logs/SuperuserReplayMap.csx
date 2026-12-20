/// <summary>Shared by the host saving a clip and the viewer. No dependency on the optional Areas or anticheat modules.</summary>
public static class SuperuserReplayMap
{
	public static string Fingerprint( Scene scene )
	{
		var key = Key( scene );
		if ( key == "" || key.Length > 512 ) return "";
		var encoded = JsonValue.Create( Game.Ident + "|" + key ).ToJsonString();
		return encoded.Length > 1024 ? "" : SuperuserSha256.Hex( encoded );
	}

	public static string Key( Scene scene )
	{
		if ( scene is null || !scene.IsValid() ) return "";
		var name = "";
		foreach ( var map in scene.GetAllComponents<MapInstance>() )
		{
			if ( string.IsNullOrEmpty( map.MapName ) ) continue;
			if ( name == "" || map.UseMapFromLaunch ) name = map.MapName;
			if ( map.UseMapFromLaunch ) break;
		}
		if ( name == "" && scene.Source is SceneFile source ) name = source.ResourcePath ?? "";
		if ( name == "" ) name = Networking.MapName ?? "";
		if ( name == "" ) name = scene.Name ?? "";
		var hash = name.IndexOf( '#' );
		return (hash < 0 ? name : name.Substring( 0, hash )).Trim().ToLowerInvariant();
	}
}
