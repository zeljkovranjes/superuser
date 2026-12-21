/// <summary>A held relay waits one tick for the game's other IChatEvent listeners to apply private routing.</summary>
public sealed class SBChatPending
{
	public ChatMessageEvent Event;
	public Connection Sender;
	public string Raw;
	public SBChatChannel Channel;
	public SBSession Group;
	public bool Held;
}
