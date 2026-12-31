/// <summary>One successful file scan in the current Studio draft. Parsed programs retain their
/// token sites, so relocating a file must not mutate sites in the last valid preview.</summary>
public sealed class SBStudioTokens
{
	public string Text;
	public int Start;
	public int Line;
	public int Breaks;
	public int LastStart;
	public bool Final;
	public bool Extended;
	public List<SBToken> Tokens;

	public void Append( List<SBToken> target, int start, int line )
	{
		if ( start == Start && line == Line ) { target.AddRange( Tokens ); return; }
		var moved = new List<SBToken>( Tokens.Count );
		foreach ( var token in Tokens )
			moved.Add( new SBToken( token.Kind, token.Text, token.Line + line - Line, token.Column )
			{
				Offset = token.DocumentOffset ? token.Offset + start - Start : token.Offset,
				DocumentOffset = token.DocumentOffset
			} );
		Tokens = moved;
		Start = start;
		Line = line;
		target.AddRange( moved );
	}
}
