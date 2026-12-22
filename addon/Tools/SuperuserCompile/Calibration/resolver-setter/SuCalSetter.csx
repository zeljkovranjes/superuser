public sealed class SuCalSetter
{
	public void Run( List<int> values )
	{
		values.Count = 9; // expect SCR_MEMBER
		values.Count++; // expect SCR_MEMBER
		var other = new List<int> { Count = 1 }; // expect SCR_MEMBER
		values.Capacity = 42;
		values.Capacity = "oops"; // expect SCR_MEMBER
	}
}
