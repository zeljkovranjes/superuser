/// <summary>Split only at complete, top-level declarations. Tokens and positions stay local
/// to their part, so typing near the start doesn't shift every later token in the file.</summary>
public sealed class SBStudioDraft
{
	public List<SBStudioSource> Parts = new List<SBStudioSource>();
	List<int> _starts = new List<int>();
	string _text;
	public string Module = "";
	public int Offset;

	public SBStudioDraft( string text )
	{
		_text = text;
		var start = 0;
		do
		{
			var part = new SBStudioSource( text, start, text.Length, true );
			if ( part.Module != "" ) Module = part.Module;
			Parts.Add( part );
			_starts.Add( start );
			start += part.Text.Length;
		} while ( start < text.Length );
	}

	int Part( int caret )
	{
		var lo = 0;
		var hi = _starts.Count;
		while ( lo + 1 < hi )
		{
			var mid = (lo + hi) / 2;
			if ( _starts[mid] <= caret ) lo = mid;
			else hi = mid;
		}
		return lo;
	}

	public SBStudioSource At( int caret )
	{
		var index = Part( caret );
		Offset = _starts[index];
		return Parts[index];
	}

	// Compare both outside spans, not just the caret: undo, paste, tab stops and
	// a project reload can affect another declaration or change lexical boundaries.
	public bool Update( string text, int caret )
	{
		if ( _text == text ) return true;
		var delta = text.Length - _text.Length;
		var index = Part( caret - Math.Max( 0, delta ) );
		var start = _starts[index];
		var end = start + Parts[index].Text.Length + delta;
		if ( end <= start || caret > end || string.CompareOrdinal( text, 0, _text, 0, start ) != 0
			|| string.CompareOrdinal( text, end, _text, end - delta, text.Length - end ) != 0 ) return false;
		var part = new SBStudioSource( text, start, end, true );
		if ( part.Text.Length != end - start || index + 1 < Parts.Count && !part.Closed ) return false;
		if ( Parts[index].Module != part.Module && Parts[index].Module != "" ) return false;
		if ( part.Module != "" ) Module = part.Module;
		Parts[index] = part;
		_text = text;
		if ( delta != 0 ) for ( int i = index + 1; i < _starts.Count; i++ ) _starts[i] += delta;
		return true;
	}
}
