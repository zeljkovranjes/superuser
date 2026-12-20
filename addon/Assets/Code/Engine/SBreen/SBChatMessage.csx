/// <summary>A short-lived VM capability. Sender, channel membership and the audit snapshot are never script-writable.</summary>
public sealed class SBChatMessage
{
	public string Sender;
	public string Text;
	public string Channel = "public";
	public SBChatChannel Route;
	public bool Cancelled;
	public SBValue Segments;
}
