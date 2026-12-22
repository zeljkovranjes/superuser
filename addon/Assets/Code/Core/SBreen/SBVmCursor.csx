/// <summary>Only a display template can yield. Keep its lexical scope and loop position between slices.</summary>
public sealed class SBVmCursor
{
	public List<SBNode> Body;
	public SBNode Loop;
	public int Index, Start;
	public long Next, End;
}
