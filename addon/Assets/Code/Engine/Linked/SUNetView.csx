/// <summary>One staff member's window on another server, on the server they play on: what they look at and what came back.</summary>
public sealed class SUNetView
{
	/// <summary>32 hex digits their menu made up. A new one with every switch, so a late answer never lands in another panel.</summary>
	public string Id { get; set; } = "";
	public string SteamId { get; set; } = "";
	public string Server { get; set; } = "";
	/// <summary>The open sections, comma separated; "inspect" for the quick look.</summary>
	public string Sections { get; set; } = "";
	/// <summary>The last message taken in.</summary>
	public long Got { get; set; }
	/// <summary>When their menu last said it is open.</summary>
	public double SeenAt { get; set; }
	public string Live { get; set; } = "";
	/// <summary>Why the server can't be looked at, "" when it can.</summary>
	public string Refused { get; set; } = "";
}
