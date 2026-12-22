public sealed class SuCalUnknown
{
	public object Read() => missingReceiver.NoSuchMethod(); // expect SCR_NAME // expect SCR_UNCHECKED
}
