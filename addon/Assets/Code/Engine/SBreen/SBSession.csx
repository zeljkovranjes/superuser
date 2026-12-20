/// <summary>Host-owned group. Only the renderer receives a bounded, recipient-specific projection.</summary>
public sealed class SBSession
{
	public SBInstance Script;
	public string Gate;
	public string Permission;
	public Connection Owner;
	public List<Connection> Members = new List<Connection>();
	public float Started;
	public string Title = "";
	public string Buttons = "";
	public bool ReturnAll;
	public bool Isolate;
	public bool Protect;
	public bool Disarm;
	public Vector3 Center;
}
