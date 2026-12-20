/// <summary>Display names only. Stable IDs, never these strings, route tab selections and commands.</summary>
public sealed class SBLabels
{
	Dictionary<string, int> _used = new Dictionary<string, int>();

	public void Reserve( string text )
	{
		if ( string.IsNullOrWhiteSpace( text ) ) return;
		var key = text.Trim().TrimEnd( '…' ).ToLowerInvariant();
		if ( !_used.ContainsKey( key ) ) _used[key] = 0;
	}

	public string Take( string text )
	{
		var label = text.Trim();
		var key = label.TrimEnd( '…' ).ToLowerInvariant();
		if ( !_used.ContainsKey( key ) )
		{
			_used[key] = 0;
			return label;
		}
		var index = _used[key] + 1;
		while ( _used.ContainsKey( key + " (" + index + ")" ) ) index++;
		_used[key] = index;
		_used[key + " (" + index + ")"] = 0;
		return label + " (" + index + ")";
	}
}
