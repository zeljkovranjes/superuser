/// <summary>Completion works on unfinished source. Signatures and event argument types come from the compiler,
/// not from a second API list. Token scanning is tolerant, never used to authorize or execute anything.</summary>
public sealed class SBStudioHints
{
	SBStudioAssist _assist = new SBStudioAssist();
	public List<SBStudioChoice> Rows => _assist.Rows;
	public int Start => _assist.Start;
	public int End => _assist.End;
	public string Signature => _assist.Signature;
	public string Module => _assist.Module;

	public SBStudioAssist Assist => _assist;

	public void Find( SBStudioProject project, string text, int caret ) => _assist.Find( project.Files, project.Active, text, caret );

	public static int[] Highlight( string text )
	{
		var paint = new int[text.Length];
		for ( int i = 0; i < text.Length; )
		{
			var next = Math.Min( text.Length, SBStudioSource.TokenEnd( text, i, text.Length ) );
			var c = text[i];
			var kind = 0;
			if ( c == '"' ) kind = 4;
			else if ( c == '/' && next > i + 1 ) kind = 5;
			else if ( c >= '0' && c <= '9' ) kind = 3;
			else if ( SuperuserCodeText.IsWordCharacter( c ) )
			{
				var word = text.Substring( i, next - i );
				if ( word == "module" || word == "command" || word == "settings" || word == "on" || word == "let" || word == "true" || word == "false" || word == "fn" || word == "data" || word == "table" ) kind = 1;
				else if ( word == "while" || word == "return" || word == "if" || word == "else" || word == "for" || word == "in" || word == "break" || word == "continue" ) kind = 2;
				else if ( next < text.Length && text[next] == '(' ) kind = 6;
				else if ( next < text.Length && text[next] == '.' ) kind = 7;
				else kind = 8;
			}
			if ( kind != 0 ) for ( int p = i; p < next; p++ ) paint[p] = kind;
			i = next;
		}
		return paint;
	}
}
