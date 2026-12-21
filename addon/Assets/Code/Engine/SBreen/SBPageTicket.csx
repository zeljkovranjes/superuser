public sealed class SBPageTicket
{
	public string Id = Guid.NewGuid().ToString();
	public Connection Client;
	public SBInstance Script;
	public string Gate;
	public List<string> Urls;
	public List<string> Images;
	public double Expiry;
	public int Used;
}
