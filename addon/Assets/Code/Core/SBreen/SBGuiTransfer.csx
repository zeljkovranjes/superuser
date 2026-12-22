/// <summary>Reliable, ordered chunks only. Never execute a truncated or mixed revision.</summary>
public sealed class SBGuiTransfer
{
	public Guid Version;
	public double Until;
	int _count, _index;
	StringBuilder _text;

	public string Add( Guid version, int index, int count, string piece, double now )
	{
		if ( piece is null || piece.Length == 0 || piece.Length > 6000 || version == Guid.Empty || index < 0 || index >= count || count > 18 ) return null;
		if ( index == 0 )
		{
			Version = version;
			Until = now + 10;
			_index = 0;
			_count = count;
			_text = new StringBuilder();
		}
		if ( now > Until || version != Version || _index != index || count != _count || _text is null ) return null;
		if ( _text.Length + piece.Length > SBCompiler.MaximumBytes + 16 ) { _text = null; return null; }
		_text.Append( piece );
		_index++;
		if ( _index != _count ) return null;
		var complete = _text.ToString();
		_text = null;
		return complete;
	}
}
