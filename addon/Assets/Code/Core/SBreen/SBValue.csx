public sealed class SBValue
{
	public string Kind;
	public string Text;
	public List<SBValue> Items;
	public Dictionary<string, SBValue> Fields;

	public SBValue( string kind, string text )
	{
		Kind = kind;
		Text = text ?? "";
	}
}
