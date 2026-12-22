public sealed class SuCalMethodGroup
{
	public void Run( Task task )
	{
		Action wait = task.Wait; // expect SCR_MEMBER
		Func<string> text = task.ToString;
	}
}
