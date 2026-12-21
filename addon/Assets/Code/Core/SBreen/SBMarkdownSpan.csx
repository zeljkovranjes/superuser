/// <summary>Literal display data. Text holds the alt text of an image; Link can wrap either text or an image.</summary>
public sealed class SBMarkdownSpan
{
	public string Text = "";
	public string Link = "";
	public string Image = "";
	public string Title = "";
	public bool Bold;
	public bool Italic;
	public bool Strike;
	public bool Code;
	public bool Sub;
	public bool Sup;
	public bool Break;
}
