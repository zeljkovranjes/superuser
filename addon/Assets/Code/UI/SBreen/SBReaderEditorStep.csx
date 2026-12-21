/// <summary>Only unsaved fields are stored. Page bodies are immutable and unchanged styles share a snapshot.</summary>
public sealed class SBReaderEditorStep
{
	public Dictionary<string, string> Changes = new Dictionary<string, string>();
	public SBReaderStyle Design;
	public string StyleProblem, Order;
	public int Selected, Count;

	public SBReaderEditorStep( SBReaderEditorDraft draft, SBReaderStyle design )
	{
		foreach ( var key in draft.Changes.Keys ) Changes[key] = draft.Changes[key];
		Design = design ?? draft.Design.Copy();
		StyleProblem = draft.StyleProblem;
		Order = draft.Order;
		Selected = draft.Selected;
		Count = draft.Count;
	}

	public bool Matches( SBReaderEditorDraft draft )
	{
		if ( StyleProblem != draft.StyleProblem || Changes.Count != draft.Changes.Count ) return false;
		foreach ( var key in Changes.Keys )
			if ( !draft.Changes.ContainsKey( key ) || draft.Changes[key] != Changes[key] ) return false;
		return true;
	}

	public void Restore( SBReaderEditorDraft draft )
	{
		draft.Changes.Clear();
		foreach ( var key in Changes.Keys ) draft.Changes[key] = Changes[key];
		draft.Design = Design.Copy();
		draft.StyleProblem = StyleProblem;
		draft.Order = Order;
		draft.Selected = Selected;
		draft.Count = Count;
	}
}
