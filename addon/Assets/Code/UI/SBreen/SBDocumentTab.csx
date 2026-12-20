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
	}
}
