/// <summary>Consumed after a successful callback; no reentrant dispatch into a running VM.</summary>
public sealed class SBGuiEffect
{
	public string Kind, Topic, Value;
	public bool Gesture;
}
