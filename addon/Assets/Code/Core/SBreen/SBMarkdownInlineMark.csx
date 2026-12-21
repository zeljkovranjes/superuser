/// <summary>A literal piece until a matching delimiter proves it is syntax.</summary>
public sealed class SBMarkdownInlineMark
{
	public string Kind;
	public int Piece;
	public int Size;
	public bool Open;
	public bool Close;
	public string Link = "";
	public string Title = "";

	// Bracket openers remember where their label and its own delimiters start.
	public int Label;
	public int Floor;
}
