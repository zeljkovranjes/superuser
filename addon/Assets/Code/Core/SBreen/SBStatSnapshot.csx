/// <summary>Private, revision-bound view. Only the selected profile's changes cross the wire.</summary>
public sealed class SBStatSnapshot
{
	public List<SBStatItem> Items { get; set; } = new List<SBStatItem>();
	public List<string> Profiles { get; set; } = new List<string>();
	public string Active { get; set; } = "";
	public string Revision { get; set; } = "";
	public Dictionary<string, Dictionary<string, string>> Overrides { get; set; } = new Dictionary<string, Dictionary<string, string>>();
}
