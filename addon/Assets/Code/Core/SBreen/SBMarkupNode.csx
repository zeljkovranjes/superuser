/// <summary>Compiled once per layout. The same tree is shared by all row instances.</summary>
public sealed class SBMarkupNode
{
	public string Tag;
	public bool Repeated;
	public string Slot;
	public List<SBMarkupNode> Children;
	public Dictionary<string, string> Style;
	public string Literal;
	// Alternating text and host keys, always starting and ending with text.
	public List<string> Parts;

	public void Append( SBMarkupNode child )
	{
		Children ??= new List<SBMarkupNode>();
		Children.Add( child );
	}

	// Substitutions are terminal strings. In particular, never rescan a player's name for markup or keys.
	public string Expand( Func<string, string> text )
	{
		if ( Parts is null ) return Literal;
		if ( Parts.Count == 3 && Parts[0] == "" && Parts[2] == "" ) return SBChatText.Clean( text( Parts[1] ), 256 );
		var result = new StringBuilder();
		result.Append( Parts[0] );
		for ( int i = 1; i < Parts.Count; i += 2 )
		{
			result.Append( SBChatText.Clean( text( Parts[i] ), 256 ) );
			result.Append( Parts[i + 1] );
		}
		return SBChatText.Clean( result.ToString(), 512 );
	}
}
