/// <summary>Only approved images are loaded through the bounded media decoder.</summary>
public static class SBMediaClient
{
	static readonly SuperuserRemoteNativeText Text = new SuperuserRemoteNativeText();

	public static string Url( string url, SBChatLayout layout )
	{
		var path = SBMediaPolicy.Path( url, layout, Text );
		return path == "" ? "" : SBRegistryHost.DefaultUrl + path;
	}

	public static string DocumentUrl( string url, List<string> approved )
	{
		var path = SBMediaPolicy.DocumentPath( url, approved, Text );
		return path == "" ? "" : SBRegistryHost.DefaultUrl + path;
	}
}
