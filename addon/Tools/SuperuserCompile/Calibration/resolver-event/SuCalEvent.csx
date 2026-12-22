public sealed class SuCalEvent
{
	public void Subscribe( Action<string> handler )
	{
		FileSystem.Data.FileWritten += handler; // expect SCR_MEMBER
		FileSystem.Data.FileWritten -= handler; // expect SCR_MEMBER
	}
}
