/// <summary>Text stays in Markdown until inline parsing, except literal code and isolated reader HTML.</summary>
public sealed class SBMarkdownBlock
{
	public string Kind = "p";
	public string Text = "";
	public string Info = "";
	public int Level;
	public bool Header;
	// Only table rows have cells. Rows of one table share their column alignment.
	public List<string> Cells;
	public List<string> Align;
}
