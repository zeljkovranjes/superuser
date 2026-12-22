/// <summary>A lease owns only a cursor and references to shared immutable payloads.</summary>
public sealed class SBDesignMessage
{
	public List<string> Parts;
	public int Index;
	public bool Private;
	public HashSet<string> Published;
}
