/// <summary>Exactly what one viewer received for a connection on one lease.</summary>
public sealed class SBPublicSent
{
	public int Slot;
	public int Used;
	public SBPublicRow Source;
	public int Revision;
	public string Buddy;
	public int[] Numbers = new int[SBPublicRow.Fast];
	public Dictionary<string, string> Values = new Dictionary<string, string>();
	public Dictionary<string, string> Gates = new Dictionary<string, string>();
}
