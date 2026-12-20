public sealed class SBToken
{
	public string Kind;
	public string Text;
	public int Line;
	public int Column;
	public int Offset;

	public SBToken( string kind, string text, int line, int column )
	{
		Kind = kind;
		Text = text;
		Line = line;
		Column = column;
	}

	public string At => Line + ":" + Column + ": ";
}
