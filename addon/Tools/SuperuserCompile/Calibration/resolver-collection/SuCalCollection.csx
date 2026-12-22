public sealed class SuCalCollection
{
	public object Bad() => new List<string> { 42 }; // expect SCR_MEMBER
	public object Good() => new Dictionary<string, int> { { "x", 1 } };
	public object Index() => new List<int> { ["bad"] = 1 }; // expect SCR_MEMBER
}
