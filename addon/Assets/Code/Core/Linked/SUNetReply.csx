/// <summary>The backend's answer to something a staff member asked for (history, an owner's action, a remote command).</summary>
public sealed class SUNetReply
{
	/// <summary>What the caller named the question.</summary>
	public string Tag { get; set; } = "";
	public bool Ok { get; set; }
	public string Code { get; set; } = "";
	/// <summary>Why not, in a sentence for people.</summary>
	public string Error { get; set; } = "";
	public JsonObject Json { get; set; }
}
