/// <summary>A punishment made here that the network doesn't have yet: which ledger record, and what the record itself doesn't say.</summary>
public sealed class SUNetMade
{
	public string Id { get; set; } = "";
	/// <summary>For the whole network, else for this server only.</summary>
	public bool Everywhere { get; set; }
	public string Name { get; set; } = "";
	public string ActorName { get; set; } = "";
	/// <summary>The rank its author held here.</summary>
	public string Rank { get; set; } = "";
}
