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

	public static int[] Highlight( string text ) => SBStudioSource.HighlightWindow( text, 0, text.Length );
}
