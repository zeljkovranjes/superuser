/// <summary>Something one staff member asked the network for, as their menu shows it until the next one.</summary>
public sealed class SUNetJob
{
	public int Number { get; set; }
	public string Actor { get; set; } = "";
	/// <summary>link, unlink, owner, history or remote.</summary>
	public string Kind { get; set; } = "";
	/// <summary>pending, ok or failed.</summary>
	public string State { get; set; } = "pending";
	public string Text { get; set; } = "";
	/// <summary>A page to open in the Steam overlay, "" for none.</summary>
	public string Url { get; set; } = "";
	public string Code { get; set; } = "";
	public Action<SUNetReply> Done { get; set; }
}
