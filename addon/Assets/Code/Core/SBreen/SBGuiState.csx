/// <summary>Module-private local state, discarded with the permission lease.</summary>
public sealed class SBGuiState
{
	Dictionary<string, string> _values = new Dictionary<string, string>();
	int _size;
	public int Revision;
	public bool Contains( string key ) => _values.ContainsKey( key );
	public string Get( string key ) => _values.ContainsKey( key ) ? _values[key] : "";

	public void Set( string key, string value )
	{
		// Preview values use "sample:" followed by a public key of up to 129 characters.
		if ( key.Length < 1 || key.Length > 136 || value.Length > 4096 ) throw new Exception( "Invalid GUI state value." );
		var exists = _values.ContainsKey( key );
		if ( exists && _values[key] == value ) return;
		var size = _size + value.Length + (exists ? -_values[key].Length : key.Length);
		if ( !exists && _values.Count >= 256 || size > 32768 ) throw new Exception( "GUI state limit exceeded." );
		_values[key] = value;
		_size = size;
		Revision++;
	}
}
