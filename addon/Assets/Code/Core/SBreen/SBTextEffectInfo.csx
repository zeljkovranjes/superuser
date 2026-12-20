/// <summary>One entry shared by tag parsing, completion and effect pickers. Aliases share their entry.</summary>
public sealed class SBTextEffectInfo
{
	public string Name;
	public string Category;
	public string Description;
	public string Parameters;
	public string Hex = "";
	public double Ink = -1;
}
