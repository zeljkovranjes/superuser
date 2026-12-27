/// <summary>One selection in a host-issued document. Keep local text even after receiving the remote view.</summary>
public sealed class SBDocumentTab
{
	public string Label;
	public string Address;
	public string Host;
	public string Path;
	public string Content;
	public string Format;
	public string Remote;
	public string RemoteFormat;
	public float Deadline;

	/// <summary>The site this page's button opens in the browser, or "".</summary>
	public string Site = "";

	/// <summary>Opens in the player's browser panel. Text files are read by the host instead, and drawn like local pages.</summary>
	public bool Website;

	/// <summary>The website didn't load or left its site: the local page shows instead.</summary>
	public bool Failed;

	public SBDocumentTab( string label, string url, string content, string format )
	{
		Label = label;
		Content = content;
		Format = format;
		Address = url;
		var host = SBWebPolicy.DocumentHost( url );
		if ( host == "" ) return;
		Host = host;
		var start = 8 + Host.Length;
		if ( start < url.Length && url[start] == ':' ) start += 4;
		var end = start;
		while ( end < url.Length && url[end] != '?' && url[end] != '#' ) end++;
		Path = end == start ? "/" : url.Substring( start, end - start );
		var path = Path.ToLowerInvariant();
		Website = !path.EndsWith( ".md" ) && !path.EndsWith( ".markdown" ) && !path.EndsWith( ".txt" ) && !path.EndsWith( ".json" );
	}
}
