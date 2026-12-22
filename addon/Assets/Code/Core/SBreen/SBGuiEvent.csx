/// <summary>Player callbacks share the rendering scheduler, including callbacks from other modules' RPCs.</summary>
public sealed class SBGuiEvent
{
	public string Name;
	public SBGuiRun Origin;
	public SBValue First, Second, Third, Fourth;
	public bool ReplacesChat;
	public string ChatLine() => (Third.Text == "public" ? "" : "[" + Third.Text + "] ") + Second.Text + ": " + Fourth.Text;
}
